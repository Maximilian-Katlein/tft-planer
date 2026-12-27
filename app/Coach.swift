import Foundation
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers
import Vision

enum CoachFehler: LocalizedError {
    case claudeNichtGefunden
    case bildKodierungFehlgeschlagen
    case prozessFehler(String)
    case antwortUnlesbar(String)
    case zeitueberschreitung

    var errorDescription: String? {
        switch self {
        case .claudeNichtGefunden:
            "Claude CLI nicht gefunden (~/.local/bin/claude)."
        case .bildKodierungFehlgeschlagen:
            "Screenshot konnte nicht als JPEG kodiert werden."
        case .prozessFehler(let text):
            "Claude-Fehler: \(text)"
        case .antwortUnlesbar(let text):
            "Antwort unlesbar: \(text.prefix(80))"
        case .zeitueberschreitung:
            "Claude hat zu lange gebraucht (>25s)."
        }
    }
}

enum HudScanner {
    static func leseShopUndHud(_ bild: CGImage) -> HudStand {
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .fast
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US", "de-DE"]
        try? VNImageRequestHandler(cgImage: bild).perform([req])
        let zeilen = (req.results ?? []).compactMap { $0.topCandidates(1).first?.string }
        return ShopAbgleich.erkenneHud(aus: zeilen)
    }
}

enum BildKompressor {
    static func zuJpegDaten(_ bild: CGImage, maxBreite: Int = 1440, qualitaet: CGFloat = 0.78) -> Data? {
        let skaliert: CGImage
        if bild.width > maxBreite {
            let faktor = Double(maxBreite) / Double(bild.width)
            let zielH = max(1, Int(Double(bild.height) * faktor))
            guard let ctx = CGContext(
                data: nil,
                width: maxBreite,
                height: zielH,
                bitsPerComponent: 8,
                bytesPerRow: 0,
                space: CGColorSpaceCreateDeviceRGB(),
                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
            ) else { return nil }
            ctx.interpolationQuality = .high
            ctx.draw(bild, in: CGRect(x: 0, y: 0, width: maxBreite, height: zielH))
            guard let neu = ctx.makeImage() else { return nil }
            skaliert = neu
        } else {
            skaliert = bild
        }

        let daten = NSMutableData()
        guard let dest = CGImageDestinationCreateWithData(daten, UTType.jpeg.identifier as CFString, 1, nil) else {
            return nil
        }
        let optionen = [kCGImageDestinationLossyCompressionQuality: qualitaet] as CFDictionary
        CGImageDestinationAddImage(dest, skaliert, optionen)
        guard CGImageDestinationFinalize(dest) else { return nil }
        return daten as Data
    }
}

struct CoachAnfrage {
    let bild: CGImage
    let aktiveCompIndex: Int
    let aktivePhaseIndex: Int
    let erkannteRunde: Runde?
    let hudHinweis: HudStand?
    let verlauf: [String]
    let modell: CoachModell
}

actor ClaudeCoach {
    private var laufenderProzess: Process?

    func abbrechen() {
        if let p = laufenderProzess, p.isRunning {
            p.terminate()
        }
        laufenderProzess = nil
    }

    static func findeClaudePfad() -> String? {
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        let kandidaten = [
            "\(home)/.local/bin/claude",
            "/opt/homebrew/bin/claude",
            "/usr/local/bin/claude",
            "/usr/bin/claude"
        ]
        for k in kandidaten where FileManager.default.isExecutableFile(atPath: k) {
            return k
        }
        return nil
    }

    static func baueSystemPrompt(plan: Plan) -> String {
        let compTexte = plan.comps.enumerated().map { idx, c -> String in
            let phasen = c.phasen.map { p in
                "\(p.ab) [\(p.aktion)]: \(p.ziel) (Board: \(p.board.map(\.name).joined(separator: ", ")))"
            }.joined(separator: " | ")
            let kits = c.items.map { k in
                "\(k.unit.name): \(k.items.map(\.name).joined(separator: ", "))"
            }.joined(separator: "; ")
            let pivotZiel = plan.comps.indices.contains(c.pivotZu) ? plan.comps[c.pivotZu].name : "-"
            return """
            [\(idx)] \(c.name) (\(c.stil), Schnitt \(c.schnitt))
              Start: \(c.start)
              Endboard: \(c.board.map(\.name).joined(separator: ", "))
              Items: \(kits)
              Phasen: \(phasen)
              Pivot-Regel: \(c.pivot) -> Standard-Pivot: \(pivotZiel)
            """
        }.joined(separator: "\n")

        return """
        Du bist ein ultraschneller, präziser Live-Coach für Teamfight Tactics (Set 19, Patch \(plan.patch)).
        Du siehst einen Live-Screenshot vom Bildschirm des Spielers und kennst seine 5 Meta-Comps:

        \(compTexte)

        DEINE AUFGABE:
        1. Lies direkt aus dem Screenshot: Runde/Stage, Level, Gold, HP, Shop-Karten (unten), eigenes Board, Bank, Items/Komponenten, aktive Traits, Augments (falls sichtbar) — oder Gegnerboard falls der Spieler gerade scoutet.
        2. Entscheide für DIESE Runde die beste sofortige Aktion:
           - KAUFEN: Konkrete Units im aktuellen Shop kaufen (nur nennen, was wirklich sichtbar im Shop ist!).
           - ROLLEN: Wann und bis zu welcher Goldgrenze rollen (z. B. über 50g slow-rollen, oder All-in bei niedrigem HP / Roll-Runde).
           - LEVELN: Sofort leveln, wenn Gold/XP und Phase passen.
           - HALTEN: Eco über 10/20/30/40/50g halten, nicht unnötig rollen.
           - PIVOT: Nur empfehlen, wenn klare Evidenz im Bild vorliegt (falsche Items für aktuelle Comp, viel bessere Units/2-Sterne-Träger für eine der anderen 4 Comps, schwaches Board/niedrige HP bei Fast-8-Comp, oder beim Scouten klar umkämpft).
        3. Wenn du keinen TFT-Spielbildschirm siehst (z. B. Desktop/Lobby/Ladebildschirm), setze aktion="HALTEN", kaufen=[], empfehlung="Kein aktives TFT-Board im Bild erkannt." und pivot.empfohlen=false.

        ANTWORTFORMAT:
        Antworte AUSSCHLIESSLICH mit einem einzigen validen JSON-Objekt (kein Markdown, kein Text davor/danach):
        {
          "aktion": "KAUFEN" | "ROLLEN" | "LEVELN" | "HALTEN" | "PIVOT",
          "runde": "3-2" oder null,
          "level": 6 oder null,
          "gold": 52 oder null,
          "hp": 74 oder null,
          "kaufen": ["Unit1", "Unit2"],
          "empfehlung": "Maximal 130 Zeichen, direkt & konkret auf Deutsch (was jetzt sofort tun).",
          "items": "Maximal 65 Zeichen: welches Item jetzt bauen/slammen oder welche Komponente im Karussell/Bank halten" oder null,
          "board": "Maximal 65 Zeichen: welche Unit aufs Board, Positionierung oder Eco-Grenze" oder null,
          "pivot": {
            "empfohlen": true | false,
            "comp": "Exakter Name aus den 5 Comps" oder null,
            "grund": "Maximal 55 Zeichen"
          }
        }
        """
    }

    func analysiere(_ anfrage: CoachAnfrage) async throws -> LiveRat {
        abbrechen()
        guard let pfad = Self.findeClaudePfad() else { throw CoachFehler.claudeNichtGefunden }
        guard let jpeg = BildKompressor.zuJpegDaten(anfrage.bild) else { throw CoachFehler.bildKodierungFehlgeschlagen }

        let plan = Daten.plan
        let comp = plan.comps[anfrage.aktiveCompIndex]
        let phase = comp.phasen[anfrage.aktivePhaseIndex]
        let systemPrompt = Self.baueSystemPrompt(plan: plan)

        var kontextZeilen = [
            "Gewählte Comp: [\(anfrage.aktiveCompIndex)] \(comp.name) (\(comp.stil))",
            "Aktuelle Plan-Phase: \(phase.ab) [\(phase.aktion)] — \(phase.ziel)"
        ]
        if let r = anfrage.erkannteRunde {
            kontextZeilen.append("Erkannte Runde (OCR): \(r.text)")
        }
        if let h = anfrage.hudHinweis {
            var teile: [String] = []
            if let k = h.kurz { teile.append(k) }
            if !h.shopNamen.isEmpty { teile.append("Shop-OCR: \(h.shopNamen.joined(separator: ", "))") }
            if !teile.isEmpty { kontextZeilen.append("Lokaler Hinweis: \(teile.joined(separator: " | "))") }
        }
        if !anfrage.verlauf.isEmpty {
            kontextZeilen.append("Vorherige Runden: \(anfrage.verlauf.joined(separator: " -> "))")
        }
        kontextZeilen.append("Gib mir jetzt deine konkrete Live-Empfehlung als JSON.")

        let payload: [String: Any] = [
            "type": "user",
            "message": [
                "role": "user",
                "content": [
                    [
                        "type": "image",
                        "source": [
                            "type": "base64",
                            "media_type": "image/jpeg",
                            "data": jpeg.base64EncodedString()
                        ]
                    ],
                    [
                        "type": "text",
                        "text": kontextZeilen.joined(separator: "\n")
                    ]
                ]
            ]
        ]
        let inputData = try JSONSerialization.data(withJSONObject: payload) + Data([0x0A])

        let start = Date()
        let p = Process()
        p.executableURL = URL(filePath: pfad)
        p.currentDirectoryURL = URL(filePath: "/tmp")
        p.arguments = [
            "-p",
            "--model", anfrage.modell.rawValue,
            "--setting-sources", "",
            "--strict-mcp-config",
            "--system-prompt", systemPrompt,
            "--input-format", "stream-json",
            "--output-format", "stream-json",
            "--verbose",
            "--tools", "",
            "--no-session-persistence",
            "--effort", "low"
        ]

        var env = ProcessInfo.processInfo.environment
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        let extraPath = "\(home)/.local/bin:/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin"
        env["PATH"] = extraPath + (env["PATH"].map { ":\($0)" } ?? "")
        // Sicherstellen, dass kein ANTHROPIC_API_KEY aus der Umgebung das Abo übersteuert
        env.removeValue(forKey: "ANTHROPIC_API_KEY")
        p.environment = env

        let stdinPipe = Pipe()
        let stdoutPipe = Pipe()
        let stderrPipe = Pipe()
        p.standardInput = stdinPipe
        p.standardOutput = stdoutPipe
        p.standardError = stderrPipe

        laufenderProzess = p
        defer { laufenderProzess = nil }

        try p.run()

        let ergebnis: (rc: Int32, out: Data, err: Data) = try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { cont in
                let fertig = NSLock()
                var abgeschlossen = false
                func abschliessen(_ res: Result<(rc: Int32, out: Data, err: Data), Error>) {
                    fertig.lock()
                    defer { fertig.unlock() }
                    guard !abgeschlossen else { return }
                    abgeschlossen = true
                    cont.resume(with: res)
                }

                DispatchQueue.global(qos: .userInitiated).asyncAfter(deadline: .now() + 25) {
                    if p.isRunning { p.terminate() }
                    abschliessen(.failure(CoachFehler.zeitueberschreitung))
                }

                DispatchQueue.global(qos: .userInitiated).async {
                    stdinPipe.fileHandleForWriting.write(inputData)
                    try? stdinPipe.fileHandleForWriting.close()
                }

                DispatchQueue.global(qos: .userInitiated).async {
                    var errData = Data()
                    let errGroup = DispatchGroup()
                    errGroup.enter()
                    DispatchQueue.global(qos: .utility).async {
                        errData = stderrPipe.fileHandleForReading.readDataToEndOfFile()
                        errGroup.leave()
                    }
                    let outData = stdoutPipe.fileHandleForReading.readDataToEndOfFile()
                    errGroup.wait()
                    p.waitUntilExit()
                    abschliessen(.success((p.terminationStatus, outData, errData)))
                }
            }
        } onCancel: {
            if p.isRunning { p.terminate() }
        }

        try Task.checkCancellation()

        let dauerMs = Int(Date().timeIntervalSince(start) * 1000)
        let stdoutText = String(data: ergebnis.out, encoding: .utf8) ?? ""
        let stderrText = String(data: ergebnis.err, encoding: .utf8) ?? ""

        if ergebnis.rc != 0 {
            let meldung = (stderrText.isEmpty ? stdoutText : stderrText).trimmingCharacters(in: .whitespacesAndNewlines)
            throw CoachFehler.prozessFehler(String(meldung.prefix(120)))
        }

        let antwortText = Self.extrahiereStreamAntwort(stdoutText)
        guard let rat = LiveRat.parsen(aus: antwortText, comps: plan.comps, dauerMs: dauerMs) else {
            throw CoachFehler.antwortUnlesbar(antwortText)
        }
        return rat
    }

    static func extrahiereStreamAntwort(_ streamJson: String) -> String {
        var resultText: String?
        var assistantTexte: [String] = []
        for zeile in streamJson.split(whereSeparator: \.isNewline) {
            guard let data = zeile.data(using: .utf8),
                  let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let typ = obj["type"] as? String else { continue }
            if typ == "result", let r = obj["result"] as? String, !r.isEmpty {
                resultText = r
            } else if typ == "assistant",
                      let msg = obj["message"] as? [String: Any],
                      let content = msg["content"] as? [[String: Any]] {
                for block in content where (block["type"] as? String) == "text" {
                    if let t = block["text"] as? String, !t.isEmpty {
                        assistantTexte.append(t)
                    }
                }
            }
        }
        return resultText ?? assistantTexte.joined(separator: "\n")
    }
}
