import Foundation
import AppKit
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers
import Vision

enum CoachFehler: LocalizedError {
    case cliNichtGefunden(String)
    case apiKeyFehlt
    case bildKodierungFehlgeschlagen
    case prozessFehler(String)
    case antwortUnlesbar(String)
    case zeitueberschreitung
    case metaQuelleFehlgeschlagen(String)

    var errorDescription: String? {
        switch self {
        case .cliNichtGefunden(let name):
            "\(name) CLI nicht gefunden — bitte im Konto-Tab verbinden/installieren."
        case .apiKeyFehlt:
            "Bitte zuerst deinen API-Key im Konto-Bereich eintragen."
        case .bildKodierungFehlgeschlagen:
            "Screenshot konnte nicht als JPEG kodiert werden."
        case .prozessFehler(let text):
            "KI-Fehler: \(text)"
        case .antwortUnlesbar(let text):
            "Antwort unlesbar: \(text.prefix(80))"
        case .zeitueberschreitung:
            "KI hat zu lange gebraucht (>25s)."
        case .metaQuelleFehlgeschlagen(let text):
            "Meta-Abruf fehlgeschlagen: \(text)"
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
    let anbieter: AboAnbieter
    let modell: CoachModell
    let apiKey: String
    let sprache: Sprache
}

enum CliSuche {
    static func finde(_ name: String) -> String? {
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        let kandidaten = [
            "\(home)/.local/bin/\(name)",
            "/opt/homebrew/bin/\(name)",
            "/usr/local/bin/\(name)",
            "/usr/bin/\(name)",
            "\(home)/.npm-global/bin/\(name)"
        ]
        for k in kandidaten where FileManager.default.isExecutableFile(atPath: k) {
            return k
        }
        return nil
    }

    static func oeffneLoginImTerminal(fuer anbieter: AboAnbieter) {
        let befehl = anbieter.loginBefehl
        guard !befehl.isEmpty else { return }
        let script = """
        tell application "Terminal"
            activate
            do script "\(befehl)"
        end tell
        """
        let p = Process()
        p.executableURL = URL(filePath: "/usr/bin/osascript")
        p.arguments = ["-e", script]
        try? p.run()
    }
}

actor ClaudeCoach {
    private var laufenderProzess: Process?

    func abbrechen() {
        if let p = laufenderProzess, p.isRunning {
            p.terminate()
        }
        laufenderProzess = nil
    }

    static func findeClaudePfad() -> String? { CliSuche.finde("claude") }

    static func baueSystemPrompt(plan: Plan, sprache: Sprache = .de) -> String {
        let antwortSprache = sprache == .en ? "English" : "Deutsch"
        let keinBoardText = sprache == .en ? "No active TFT board detected on screen." : "Kein aktives TFT-Board im Bild erkannt."
        let compTexte = plan.comps.enumerated().map { idx, c -> String in
            let phasen = c.phasen.map { p in
                "\(p.ab) [\(p.aktion)]: \(p.ziel) (Board: \(p.board.map(\.name).joined(separator: ", ")))"
            }.joined(separator: " | ")
            let kits = c.items.map { k in
                "\(k.unit.name): \(k.items.map(\.name).joined(separator: ", "))"
            }.joined(separator: "; ")
            let hexKurz = (c.aufstellung ?? []).map { "\($0.name):r\($0.row)c\($0.col)(\($0.rolle))" }.joined(separator: ", ")
            let pivotZiel = plan.comps.indices.contains(c.pivotZu) ? plan.comps[c.pivotZu].name : "-"
            return """
            [\(idx)] \(c.name) (\(c.stil), Schnitt \(c.schnitt))
              Start: \(c.start)
              Endboard: \(c.board.map(\.name).joined(separator: ", "))
              Standard-Hex (row 0=Front..3=Back, col 0..6): \(hexKurz)
              Items: \(kits)
              Phasen: \(phasen)
              Pivot-Regel: \(c.pivot) -> Standard-Pivot: \(pivotZiel)
            """
        }.joined(separator: "\n")

        return """
        Du bist ein ultraschneller Challenger-Live-Coach für Teamfight Tactics (Set 19, Patch \(plan.patch)).
        Du siehst einen Live-Screenshot vom Bildschirm des Spielers und kennst seine aktuellen Meta-Comps:

        \(compTexte)

        CHALLENGER-POSITIONIERUNGSREGELN (4x7 Hex-Board: row 0=Frontline, 1=2.Reihe, 2=3.Reihe, 3=Backline; col 0=Links..6=Rechts):
        1. 3 Goldene Regeln: Main-Tank stirbt zuerst (zieht Aggro), Main-Carry greift ununterbrochen an und stirbt zuletzt.
        2. Frontline bündeln statt gleichmäßig aufzufächern; Main-Tank mittig (c2-c4) oder auf der Carry-Seite (Strong-Side).
        3. Melee-Carries (z. B. Qiyana, Jax, Graves) in Reihe 1 (2. Reihe) oder an den äußeren Rand, damit sie um Tanks herumlaufen und nicht ersten Fokus fressen.
        4. Ranged-Carries (Vayne, Draven, Kayle, Seraphine) in die Ecke (r3c0 oder r3c6) — gegen AoE/Hook/Assassin 1 Hex eingerückt (r3c1/r3c5) und Bait-Unit in die Ecke!
        5. Niemals 2 wichtige Carries direkt nebeneinander stellen (AoE-Gefahr).
        6. Shred/Sunder/Anti-Heal direkt vor das Ziel des Main-Carrys setzen.
        7. Counter-Positioning beim Scouten: eine gezielte Änderung (z. B. Seite wechseln) mit warnung=true markieren.

        DEINE AUFGABE:
        1. Lies direkt aus dem Screenshot: Runde/Stage, Level, Gold, HP, Shop-Karten, eigenes Board, Bank, Items/Komponenten, aktive Traits, Augments (oder Gegnerboard beim Scouten).
        2. Gib die beste sofortige Aktion: KAUFEN / ROLLEN / LEVELN / HALTEN / PIVOT.
        3. Gib optional "aufstellung" zurück, wenn eine konkrete Hex-Positionierung oder Umstellung für das aktuelle Board hilft (max. 9 Units, row 0..3, col 0..6).
        4. Wenn kein TFT-Spielbildschirm sichtbar ist, setze aktion="HALTEN", kaufen=[], empfehlung="\(keinBoardText)", aufstellung=[], pivot.empfohlen=false.
        5. WICHTIG: Schreibe alle Textfelder ("empfehlung", "items", "board", "pivot.grund") auf **\(antwortSprache)**!

        ANTWORTFORMAT (AUSSCHLIESSLICH ein valides JSON-Objekt ohne Markdown):
        {
          "aktion": "KAUFEN" | "ROLLEN" | "LEVELN" | "HALTEN" | "PIVOT",
          "runde": "3-2" oder null,
          "level": 6 oder null,
          "gold": 52 oder null,
          "hp": 74 oder null,
          "kaufen": ["Unit1", "Unit2"],
          "empfehlung": "Maximal 210 Zeichen, direkt & konkret auf \(antwortSprache) (kaufen, rollen/leveln, Goldgrenze).",
          "items": "Maximal 110 Zeichen auf \(antwortSprache): Item jetzt bauen/slammen oder Komponente halten" oder null,
          "board": "Maximal 110 Zeichen auf \(antwortSprache): welche Unit aufs Board, Positionierung oder Eco-Grenze" oder null,
          "aufstellung": [{"unit": "Vayne", "row": 3, "col": 0, "rolle": "carry", "warnung": false}],
          "pivot": {
            "empfohlen": true | false,
            "comp": "Exakter Name aus den Comps" oder null,
            "grund": "Maximal 55 Zeichen auf \(antwortSprache)"
          }
        }
        """
    }

    func analysiere(_ anfrage: CoachAnfrage) async throws -> LiveRat {
        abbrechen()
        guard let jpeg = BildKompressor.zuJpegDaten(anfrage.bild) else { throw CoachFehler.bildKodierungFehlgeschlagen }

        let plan = Daten.plan
        let comp = plan.comps[min(anfrage.aktiveCompIndex, plan.comps.count - 1)]
        let phase = comp.phasen[min(anfrage.aktivePhaseIndex, comp.phasen.count - 1)]
        let systemPrompt = Self.baueSystemPrompt(plan: plan, sprache: anfrage.sprache)

        var kontextZeilen = [
            "Gewählte Comp: [\(anfrage.aktiveCompIndex)] \(comp.name) (\(comp.stil))",
            "Aktuelle Plan-Phase: \(phase.ab) [\(phase.aktion)] — \(phase.ziel)"
        ]
        if let r = anfrage.erkannteRunde { kontextZeilen.append("Erkannte Runde (OCR): \(r.text)") }
        if let h = anfrage.hudHinweis {
            var teile: [String] = []
            if let k = h.kurz { teile.append(k) }
            if !h.shopNamen.isEmpty { teile.append("Shop-OCR: \(h.shopNamen.joined(separator: ", "))") }
            if !teile.isEmpty { kontextZeilen.append("Lokaler Hinweis: \(teile.joined(separator: " | "))") }
        }
        if !anfrage.verlauf.isEmpty {
            kontextZeilen.append("Vorherige Runden: \(anfrage.verlauf.joined(separator: " -> "))")
        }
        kontextZeilen.append("Gib mir jetzt deine konkrete Live-Empfehlung inkl. optimaler Hex-Aufstellung als JSON.")
        let userPrompt = kontextZeilen.joined(separator: "\n")

        let start = Date()
        let antwortText: String
        switch anfrage.anbieter {
        case .claude:
            antwortText = try await rufeClaudeCli(systemPrompt: systemPrompt, userPrompt: userPrompt, jpeg: jpeg, modell: anfrage.modell)
        case .codex:
            antwortText = try await rufeCodexCli(systemPrompt: systemPrompt, userPrompt: userPrompt, jpeg: jpeg)
        case .gemini:
            antwortText = try await rufeGeminiCli(systemPrompt: systemPrompt, userPrompt: userPrompt, jpeg: jpeg)
        case .api:
            antwortText = try await rufeDirektApi(apiKey: anfrage.apiKey, systemPrompt: systemPrompt, userPrompt: userPrompt, jpeg: jpeg)
        }

        let dauerMs = Int(Date().timeIntervalSince(start) * 1000)
        guard let rat = LiveRat.parsen(aus: antwortText, comps: plan.comps, dauerMs: dauerMs) else {
            throw CoachFehler.antwortUnlesbar(antwortText)
        }
        return rat
    }

    func fuehreTextPromptAus(anbieter: AboAnbieter, modell: CoachModell, apiKey: String, systemPrompt: String, userPrompt: String, timeoutSek: Double = 60) async throws -> String {
        switch anbieter {
        case .claude:
            guard let pfad = CliSuche.finde("claude") else { throw CoachFehler.cliNichtGefunden("Claude") }
            let payload: [String: Any] = [
                "type": "user",
                "message": ["role": "user", "content": [["type": "text", "text": userPrompt]]]
            ]
            let inputData = try JSONSerialization.data(withJSONObject: payload) + Data([0x0A])
            let args = [
                "-p", "--model", modell.rawValue,
                "--setting-sources", "", "--strict-mcp-config",
                "--system-prompt", systemPrompt,
                "--input-format", "stream-json", "--output-format", "stream-json",
                "--verbose", "--tools", "", "--no-session-persistence", "--effort", "low"
            ]
            let out = try await starteProzess(pfad: pfad, args: args, stdinData: inputData, removeKeys: ["ANTHROPIC_API_KEY"], timeoutSek: timeoutSek)
            return Self.extrahiereStreamAntwort(out)

        case .codex:
            guard let pfad = CliSuche.finde("codex") else { throw CoachFehler.cliNichtGefunden("Codex") }
            let voll = "\(systemPrompt)\n\n\(userPrompt)"
            return try await starteProzess(pfad: pfad, args: ["exec", voll], stdinData: nil, removeKeys: ["OPENAI_API_KEY"], timeoutSek: timeoutSek)

        case .gemini:
            guard let pfad = CliSuche.finde("gemini") else { throw CoachFehler.cliNichtGefunden("Gemini") }
            let voll = "\(systemPrompt)\n\n\(userPrompt)"
            return try await starteProzess(pfad: pfad, args: ["-p", voll], stdinData: nil, removeKeys: ["GEMINI_API_KEY"], timeoutSek: timeoutSek)

        case .api:
            return try await rufeDirektApi(apiKey: apiKey, systemPrompt: systemPrompt, userPrompt: userPrompt, jpeg: nil)
        }
    }

    private func rufeClaudeCli(systemPrompt: String, userPrompt: String, jpeg: Data, modell: CoachModell) async throws -> String {
        guard let pfad = CliSuche.finde("claude") else { throw CoachFehler.cliNichtGefunden("Claude") }
        let payload: [String: Any] = [
            "type": "user",
            "message": [
                "role": "user",
                "content": [
                    ["type": "image", "source": ["type": "base64", "media_type": "image/jpeg", "data": jpeg.base64EncodedString()]],
                    ["type": "text", "text": userPrompt]
                ]
            ]
        ]
        let inputData = try JSONSerialization.data(withJSONObject: payload) + Data([0x0A])
        let args = [
            "-p", "--model", modell.rawValue,
            "--setting-sources", "", "--strict-mcp-config",
            "--system-prompt", systemPrompt,
            "--input-format", "stream-json", "--output-format", "stream-json",
            "--verbose", "--tools", "", "--no-session-persistence", "--effort", "low"
        ]
        let stdout = try await starteProzess(pfad: pfad, args: args, stdinData: inputData, removeKeys: ["ANTHROPIC_API_KEY"], timeoutSek: 25)
        return Self.extrahiereStreamAntwort(stdout)
    }

    private func rufeCodexCli(systemPrompt: String, userPrompt: String, jpeg: Data) async throws -> String {
        guard let pfad = CliSuche.finde("codex") else { throw CoachFehler.cliNichtGefunden("Codex (ChatGPT)") }
        let tmp = FileManager.default.temporaryDirectory.appending(path: "tft-coach-\(UUID().uuidString).jpg")
        try jpeg.write(to: tmp)
        defer { try? FileManager.default.removeItem(at: tmp) }
        let prompt = "\(systemPrompt)\n\n\(userPrompt)"
        return try await starteProzess(pfad: pfad, args: ["exec", "-i", tmp.path, prompt], stdinData: nil, removeKeys: ["OPENAI_API_KEY"], timeoutSek: 30)
    }

    private func rufeGeminiCli(systemPrompt: String, userPrompt: String, jpeg: Data) async throws -> String {
        guard let pfad = CliSuche.finde("gemini") else { throw CoachFehler.cliNichtGefunden("Gemini") }
        let tmp = FileManager.default.temporaryDirectory.appending(path: "tft-coach-\(UUID().uuidString).jpg")
        try jpeg.write(to: tmp)
        defer { try? FileManager.default.removeItem(at: tmp) }
        let prompt = "\(systemPrompt)\n\nAnalysiere das Bild \(tmp.path).\n\(userPrompt)"
        return try await starteProzess(pfad: pfad, args: ["-p", prompt], stdinData: nil, removeKeys: ["GEMINI_API_KEY"], timeoutSek: 30)
    }

    private func rufeDirektApi(apiKey: String, systemPrompt: String, userPrompt: String, jpeg: Data?) async throws -> String {
        let key = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !key.isEmpty else { throw CoachFehler.apiKeyFehlt }

        if key.hasPrefix("sk-ant-") {
            var content: [[String: Any]] = []
            if let jpeg {
                content.append(["type": "image", "source": ["type": "base64", "media_type": "image/jpeg", "data": jpeg.base64EncodedString()]])
            }
            content.append(["type": "text", "text": userPrompt])
            let body: [String: Any] = [
                "model": "claude-sonnet-4-5",
                "max_tokens": 900,
                "system": systemPrompt,
                "messages": [["role": "user", "content": content]]
            ]
            var req = URLRequest(url: URL(string: "https://api.anthropic.com/v1/messages")!)
            req.httpMethod = "POST"
            req.timeoutInterval = 25
            req.setValue(key, forHTTPHeaderField: "x-api-key")
            req.setValue("2023-06-01", forHTTPHeaderField: "anthropic-version")
            req.setValue("application/json", forHTTPHeaderField: "content-type")
            req.httpBody = try JSONSerialization.data(withJSONObject: body)
            let (data, resp) = try await URLSession.shared.data(for: req)
            if let http = resp as? HTTPURLResponse, http.statusCode >= 400 {
                throw CoachFehler.prozessFehler("HTTP \(http.statusCode)")
            }
            if let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
               let blocks = obj["content"] as? [[String: Any]],
               let txt = blocks.compactMap({ $0["text"] as? String }).first {
                return txt
            }
            throw CoachFehler.antwortUnlesbar(String(data: data, encoding: .utf8) ?? "")
        } else if key.hasPrefix("AIza") {
            var parts: [[String: Any]] = [["text": "\(systemPrompt)\n\n\(userPrompt)"]]
            if let jpeg {
                parts.insert(["inline_data": ["mime_type": "image/jpeg", "data": jpeg.base64EncodedString()]], at: 0)
            }
            let body: [String: Any] = ["contents": [["parts": parts]]]
            let url = URL(string: "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key=\(key)")!
            var req = URLRequest(url: url)
            req.httpMethod = "POST"
            req.timeoutInterval = 25
            req.setValue("application/json", forHTTPHeaderField: "content-type")
            req.httpBody = try JSONSerialization.data(withJSONObject: body)
            let (data, resp) = try await URLSession.shared.data(for: req)
            if let http = resp as? HTTPURLResponse, http.statusCode >= 400 {
                throw CoachFehler.prozessFehler("HTTP \(http.statusCode)")
            }
            if let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
               let cands = obj["candidates"] as? [[String: Any]],
               let content = cands.first?["content"] as? [String: Any],
               let rParts = content["parts"] as? [[String: Any]],
               let txt = rParts.compactMap({ $0["text"] as? String }).first {
                return txt
            }
            throw CoachFehler.antwortUnlesbar(String(data: data, encoding: .utf8) ?? "")
        } else {
            var content: [[String: Any]] = [["type": "text", "text": userPrompt]]
            if let jpeg {
                content.insert(["type": "image_url", "image_url": ["url": "data:image/jpeg;base64,\(jpeg.base64EncodedString())"]], at: 0)
            }
            let body: [String: Any] = [
                "model": "gpt-4o-mini",
                "messages": [
                    ["role": "system", "content": systemPrompt],
                    ["role": "user", "content": content]
                ]
            ]
            var req = URLRequest(url: URL(string: "https://api.openai.com/v1/chat/completions")!)
            req.httpMethod = "POST"
            req.timeoutInterval = 25
            req.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization")
            req.setValue("application/json", forHTTPHeaderField: "content-type")
            req.httpBody = try JSONSerialization.data(withJSONObject: body)
            let (data, resp) = try await URLSession.shared.data(for: req)
            if let http = resp as? HTTPURLResponse, http.statusCode >= 400 {
                throw CoachFehler.prozessFehler("HTTP \(http.statusCode)")
            }
            if let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
               let choices = obj["choices"] as? [[String: Any]],
               let msg = choices.first?["message"] as? [String: Any],
               let txt = msg["content"] as? String {
                return txt
            }
            throw CoachFehler.antwortUnlesbar(String(data: data, encoding: .utf8) ?? "")
        }
    }

    private func starteProzess(pfad: String, args: [String], stdinData: Data?, removeKeys: [String], timeoutSek: Double) async throws -> String {
        let p = Process()
        p.executableURL = URL(filePath: pfad)
        p.currentDirectoryURL = URL(filePath: "/tmp")
        p.arguments = args

        var env = ProcessInfo.processInfo.environment
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        let extraPath = "\(home)/.local/bin:/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin"
        env["PATH"] = extraPath + (env["PATH"].map { ":\($0)" } ?? "")
        for k in removeKeys { env.removeValue(forKey: k) }
        p.environment = env

        let stdinPipe = Pipe()
        let stdoutPipe = Pipe()
        let stderrPipe = Pipe()
        if stdinData != nil { p.standardInput = stdinPipe }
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

                DispatchQueue.global(qos: .userInitiated).asyncAfter(deadline: .now() + timeoutSek) {
                    if p.isRunning { p.terminate() }
                    abschliessen(.failure(CoachFehler.zeitueberschreitung))
                }

                if let inputData = stdinData {
                    DispatchQueue.global(qos: .userInitiated).async {
                        stdinPipe.fileHandleForWriting.write(inputData)
                        try? stdinPipe.fileHandleForWriting.close()
                    }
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

        let stdoutText = String(data: ergebnis.out, encoding: .utf8) ?? ""
        let stderrText = String(data: ergebnis.err, encoding: .utf8) ?? ""
        if ergebnis.rc != 0 {
            let meldung = (stderrText.isEmpty ? stdoutText : stderrText).trimmingCharacters(in: .whitespacesAndNewlines)
            throw CoachFehler.prozessFehler(String(meldung.prefix(120)))
        }
        return stdoutText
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

// MARK: - AI Meta-Research Agent (updates app comps.json live from current patch)

actor MetaResearchAgent {
    private let coach = ClaudeCoach()

    private struct RohComp {
        let slug: String
        let titel: String
        let avgPlace: String
        let patch: String
        let board: [String]
        let hex: [HexPlatz]
        let kits: [Kit]
        let bildUrls: [String: String]
        let kosten: [String: Int]
    }

    func aktualisiereMeta(anbieter: AboAnbieter, modell: CoachModell, apiKey: String, sprache: Sprache, fortschritt: @Sendable (String) -> Void) async throws -> Plan {
        fortschritt(L("Lade aktuelle Meta-Übersicht von tft.build…", "Fetching current meta overview from tft.build…", sprache))
        let indexHtml = try await ladeHtml("https://tft.build/comps/")
        let slugs = Self.extrahiereTopSlugs(aus: indexHtml, maxAnzahl: 6)
        guard !slugs.isEmpty else { throw CoachFehler.metaQuelleFehlgeschlagen("Keine Comps auf tft.build gefunden.") }

        fortschritt("Analysiere \(slugs.count) Top-Comps & 4×7-Aufstellungen…")
        var rohComps: [RohComp] = []
        var alleBilder: [String: String] = [:]
        var alleKosten: [String: Int] = [:]
        for slug in slugs {
            if let html = try? await ladeHtml("https://tft.build/comps/\(slug)/"),
               let rc = Self.parseCompSeite(slug: slug, html: html) {
                rohComps.append(rc)
                for (k, v) in rc.bildUrls { alleBilder[k] = v }
                for (k, v) in rc.kosten { alleKosten[k] = v }
            }
        }
        guard rohComps.count >= 3 else {
            throw CoachFehler.metaQuelleFehlgeschlagen("Zu wenige gültige Comp-Seiten geladen.")
        }

        let patch = rohComps.first(where: { !$0.patch.isEmpty })?.patch ?? Daten.plan.patch
        fortschritt("KI-Agent (\(anbieter.kurz)) erstellt Spielpläne & Pivot-Regeln für Patch \(patch)…")

        let uebersicht = rohComps.enumerated().map { idx, r in
            let hexStr = r.hex.map { "\($0.name)(r\($0.row)c\($0.col),\($0.rolle))" }.joined(separator: ", ")
            let kitStr = r.kits.map { "\($0.unit.name): \($0.items.map(\.name).joined(separator: "+"))" }.joined(separator: " | ")
            return "[\(idx)] slug=\(r.slug) | \(r.titel) | avg=\(r.avgPlace) | Board: \(r.board.joined(separator: ", ")) | Hex: \(hexStr) | Items: \(kitStr)"
        }.joined(separator: "\n")

        let zielSprache = sprache == .en ? "English" : "Deutsch"
        let sysPrompt = """
        Du bist ein TFT-Meta-Research-Agent. Aus den frisch geladenen Live-Daten von tft.build (Patch \(patch)) wählst du die 5 besten Comps zum Climben und erzeugst für jede Comp einen präzisen Spielplan auf \(zielSprache).
        Antworte AUSSCHLIESSLICH mit validem JSON ohne Markdown:
        {
          "comps": [
            {
              "slug": "exakter-slug-aus-liste",
              "name": "Kurzer deutscher/englischer Comp-Name",
              "stil": "Reroll auf Level 6 | Reroll auf Level 7 | Fast 8",
              "start": "Kurzer Start-Hinweis (Items & frühe Units)",
              "pivot": "Konkrete Pivot-Regel auf eine andere Comp aus deiner Liste",
              "pivotKurz": "Kurzform max 38 Zeichen",
              "pivotZu": 1,
              "phasen": [
                {"ab": "2-1", "aktion": "Sammeln", "kurz": "Paare sammeln", "ziel": "Kurzes Phasenziel", "board": ["Unit1","Unit2","Unit3"]},
                {"ab": "2-5", "aktion": "Leveln", "kurz": "Level 5", "ziel": "...", "board": [...]},
                {"ab": "3-2", "aktion": "Leveln", "kurz": "Level 6", "ziel": "...", "board": [...]},
                {"ab": "4-2", "aktion": "Rollen", "kurz": "Level 8, rollen", "ziel": "...", "board": [...]}
              ]
            }
          ]
        }
        Verwende bei "board" in den Phasen nur echte Champion-Namen aus den Live-Daten oben.
        """

        let antwort = try await coach.fuehreTextPromptAus(
            anbieter: anbieter,
            modell: modell,
            apiKey: apiKey,
            systemPrompt: sysPrompt,
            userPrompt: "Aktuelle Top-Comps Patch \(patch):\n\(uebersicht)",
            timeoutSek: 60
        )

        guard let jsonStr = LiveRat.extrahiereJsonObjekt(aus: antwort),
              let data = jsonStr.data(using: .utf8),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let rawList = root["comps"] as? [[String: Any]],
              !rawList.isEmpty else {
            throw CoachFehler.antwortUnlesbar(antwort)
        }

        fortschritt("Lade fehlende Champion-/Item-Icons & baue Team-Codes…")
        let fm = FileManager.default
        try fm.createDirectory(at: Daten.benutzerImgOrdner, withIntermediateDirectories: true)
        for (dateiName, relUrl) in alleBilder {
            let ziel = Daten.benutzerImgOrdner.appending(path: dateiName)
            let bundleUrl = Daten.ordner.appending(path: "img/\(dateiName)")
            if !fm.fileExists(atPath: ziel.path) && !fm.fileExists(atPath: bundleUrl.path) {
                if let imgData = try? await ladeDaten("https://tft.build\(relUrl)") {
                    try? imgData.write(to: ziel)
                }
            }
        }

        let ids = Daten.ladeChampionIds()
        let rohBySlug = Dictionary(uniqueKeysWithValues: rohComps.map { ($0.slug, $0) })
        var neueComps: [Comp] = []

        for item in rawList.prefix(5) {
            let slug = (item["slug"] as? String) ?? ""
            guard let roh = rohBySlug[slug] ?? rohComps.first else { continue }
            let name = (item["name"] as? String) ?? roh.titel
            let stil = (item["stil"] as? String) ?? "Fast 8"
            let start = (item["start"] as? String) ?? "Starker Early-Board-Start."
            let pivot = (item["pivot"] as? String) ?? "Bei schlechtem Start auf eine offene Comp wechseln."
            let pivotKurz = (item["pivotKurz"] as? String) ?? "Umkämpft: Ausweich-Comp"
            let pivotZu = (item["pivotZu"] as? Int) ?? 0

            let hexByKey = Dictionary(uniqueKeysWithValues: roh.hex.map { ($0.bild, $0) })
            let boardUnits = roh.board.map { n -> UnitInfo in
                let k = Self.key(n)
                return UnitInfo(name: n, bild: k, kosten: alleKosten[k] ?? 1)
            }

            let rawPhasen = (item["phasen"] as? [[String: Any]]) ?? []
            var phasen: [Phase] = []
            for p in rawPhasen {
                let ab = (p["ab"] as? String) ?? "2-1"
                let aktion = (p["aktion"] as? String) ?? "Leveln"
                let kurz = (p["kurz"] as? String) ?? ab
                let ziel = (p["ziel"] as? String) ?? kurz
                let bNames = (p["board"] as? [String]) ?? Array(roh.board.prefix(5))
                let bUnits = bNames.map { n -> UnitInfo in
                    let k = Self.key(n)
                    return UnitInfo(name: n, bild: k, kosten: alleKosten[k] ?? 1)
                }
                let pHex = bUnits.enumerated().map { idx, u -> HexPlatz in
                    if let h = hexByKey[u.bild] { return h }
                    return HexPlatz(name: u.name, bild: u.bild, kosten: u.kosten, row: idx < 4 ? 0 : 3, col: idx % 7, rolle: idx == 0 ? "carry" : "tank")
                }
                phasen.append(Phase(ab: ab, aktion: aktion, kurz: kurz, ziel: ziel, board: bUnits, aufstellung: pHex))
            }
            if phasen.isEmpty {
                phasen.append(Phase(ab: "2-1", aktion: "Sammeln", kurz: "Aufbau", ziel: start, board: Array(boardUnits.prefix(4)), aufstellung: Array(roh.hex.prefix(4))))
            }

            let codeHex = roh.board.prefix(10).compactMap { ids[Self.key($0)] }.map { String(format: "%03x", $0) }.joined()
            let teamCode = "02" + codeHex.padding(toLength: 30, withPad: "0", startingAt: 0) + "TFTSet19"

            neueComps.append(Comp(
                name: name,
                stil: stil,
                start: start,
                pivot: pivot,
                pivotKurz: pivotKurz,
                schnitt: roh.avgPlace.isEmpty ? "4.3" : roh.avgPlace,
                code: teamCode,
                pivotZu: pivotZu,
                board: boardUnits,
                aufstellung: roh.hex,
                items: roh.kits,
                phasen: phasen
            ))
        }

        // Pivot-Indizes sauber in gültigen Bereich klemmen
        let bereinigt = neueComps.enumerated().map { idx, c in
            let ziel = (c.pivotZu >= 0 && c.pivotZu < neueComps.count && c.pivotZu != idx) ? c.pivotZu : ((idx + 1) % max(1, neueComps.count))
            return Comp(name: c.name, stil: c.stil, start: c.start, pivot: c.pivot, pivotKurz: c.pivotKurz, schnitt: c.schnitt, code: c.code, pivotZu: ziel, board: c.board, aufstellung: c.aufstellung, items: c.items, phasen: c.phasen)
        }

        let fmt = DateFormatter()
        fmt.dateFormat = "dd.MM.yyyy"
        let neuerPlan = Plan(patch: patch, stand: fmt.string(from: Date()), comps: bereinigt)
        try Daten.speichereBenutzerPlan(neuerPlan)
        return neuerPlan
    }

    private func ladeHtml(_ urlStr: String) async throws -> String {
        let data = try await ladeDaten(urlStr)
        return String(data: data, encoding: .utf8) ?? ""
    }

    private func ladeDaten(_ urlStr: String) async throws -> Data {
        var req = URLRequest(url: URL(string: urlStr)!)
        req.timeoutInterval = 20
        req.setValue("Mozilla/5.0", forHTTPHeaderField: "User-Agent")
        let (data, _) = try await URLSession.shared.data(for: req)
        return data
    }

    private static func key(_ name: String) -> String {
        name.lowercased().replacingOccurrences(of: #"[^a-z0-9]"#, with: "", options: .regularExpression)
    }

    private static func extrahiereTopSlugs(aus html: String, maxAnzahl: Int) -> [String] {
        var erg: [String] = []
        var gesehen = Set<String>()
        let regex = try! NSRegularExpression(pattern: #"/comps/([a-z0-9-]+)/"#)
        let matches = regex.matches(in: html, range: NSRange(html.startIndex..., in: html))
        for m in matches {
            guard let r = Range(m.range(at: 1), in: html) else { continue }
            let slug = String(html[r])
            if slug.count >= 4 && gesehen.insert(slug).inserted {
                erg.append(slug)
                if erg.count >= maxAnzahl { break }
            }
        }
        return erg
    }

    private static func parseCompSeite(slug: String, html: String) -> RohComp? {
        let patchRegex = try! NSRegularExpression(pattern: #"patch\s+(\d+\.\d+)"#, options: .caseInsensitive)
        let patch = patchRegex.firstMatch(in: html, range: NSRange(html.startIndex..., in: html))
            .flatMap { Range($0.range(at: 1), in: html).map { String(html[$0]) } } ?? ""

        let avgRegex = try! NSRegularExpression(pattern: #"([\d.]+)\s*avg place"#, options: .caseInsensitive)
        let avg = avgRegex.firstMatch(in: html, range: NSRange(html.startIndex..., in: html))
            .flatMap { Range($0.range(at: 1), in: html).map { String(html[$0]) } } ?? ""

        let titleRegex = try! NSRegularExpression(pattern: #"<h1[^>]*>([^<]+)</h1>"#)
        let titel = titleRegex.firstMatch(in: html, range: NSRange(html.startIndex..., in: html))
            .flatMap { Range($0.range(at: 1), in: html).map { String(html[$0]).trimmingCharacters(in: .whitespacesAndNewlines) } }
            ?? slug.replacingOccurrences(of: "-", with: " ").capitalized

        var kosten: [String: Int] = [:]
        var bildUrls: [String: String] = [:]
        let champRegex = try! NSRegularExpression(pattern: #"class="[^"]*cost-(\d)[^"]*"\s+src="([^"]*champions/[^"]+\.webp)""#)
        for m in champRegex.matches(in: html, range: NSRange(html.startIndex..., in: html)) {
            guard let r1 = Range(m.range(at: 1), in: html), let r2 = Range(m.range(at: 2), in: html) else { continue }
            let c = Int(html[r1]) ?? 1
            let src = String(html[r2])
            let base = URL(filePath: src).deletingPathExtension().lastPathComponent
                .replacingOccurrences(of: #"^da_(19_)?"#, with: "", options: .regularExpression)
                .replacingOccurrences(of: #"19(_indie)?$"#, with: "", options: .regularExpression)
            kosten[base] = c
            bildUrls["\(base).webp"] = src
        }

        // Hex positions from SVG
        let rowMap = ["front row": 0, "second row": 1, "third row": 2, "back row": 3]
        var hex: [HexPlatz] = []
        var board: [String] = []
        let labelRegex = try! NSRegularExpression(pattern: #"aria-label="([^",]+),\s*(Front row|Second row|Third row|Back row),\s*hex\s*(\d)\.\s*([^"]*)""#, options: .caseInsensitive)
        for m in labelRegex.matches(in: html, range: NSRange(html.startIndex..., in: html)) {
            guard let r1 = Range(m.range(at: 1), in: html),
                  let r2 = Range(m.range(at: 2), in: html),
                  let r3 = Range(m.range(at: 3), in: html),
                  let r4 = Range(m.range(at: 4), in: html) else { continue }
            let uname = String(html[r1]).replacingOccurrences(of: "&#x27;", with: "'").trimmingCharacters(in: .whitespaces)
            let row = rowMap[String(html[r2]).lowercased()] ?? 0
            let col = max(0, min(6, (Int(html[r3]) ?? 1) - 1))
            let rest = String(html[r4]).lowercased()
            let rolle = rest.contains("carry") ? "carry" : (rest.contains("tank") ? "tank" : "support")
            let k = key(uname)
            board.append(uname)
            hex.append(HexPlatz(name: uname, bild: k, kosten: kosten[k] ?? 1, row: row, col: col, rolle: rolle, sterne: rest.contains("3-star") ? 3 : 2))
        }
        guard !board.isEmpty else { return nil }

        // Kits
        var kits: [Kit] = []
        let kitRegex = try! NSRegularExpression(pattern: #"<span class="who"><b>([^<]+)</b>\w+.*?<span class="kit">(.*?)</span>"#, options: .dotMatchesLineSeparators)
        let itemRegex = try! NSRegularExpression(pattern: #"src="([^"]*items/[^"]+\.webp)"\s+alt="([^"]*)""#)
        for m in kitRegex.matches(in: html, range: NSRange(html.startIndex..., in: html)) {
            guard let r1 = Range(m.range(at: 1), in: html), let r2 = Range(m.range(at: 2), in: html) else { continue }
            let uname = String(html[r1]).replacingOccurrences(of: "&#x27;", with: "'")
            let body = String(html[r2])
            var items: [ItemInfo] = []
            for im in itemRegex.matches(in: body, range: NSRange(body.startIndex..., in: body)).prefix(3) {
                guard let ir1 = Range(im.range(at: 1), in: body), let ir2 = Range(im.range(at: 2), in: body) else { continue }
                let src = String(body[ir1])
                let alt = String(body[ir2]).replacingOccurrences(of: "&#x27;", with: "'")
                let fname = URL(filePath: src).lastPathComponent
                let bKey = URL(filePath: src).deletingPathExtension().lastPathComponent
                bildUrls[fname] = src
                items.append(ItemInfo(name: alt, bild: bKey))
            }
            if !items.isEmpty {
                let k = key(uname)
                kits.append(Kit(unit: UnitInfo(name: uname, bild: k, kosten: kosten[k] ?? 1), items: items))
                if kits.count >= 2 { break }
            }
        }
        if kits.isEmpty, let first = board.first {
            let k = key(first)
            kits.append(Kit(unit: UnitInfo(name: first, bild: k, kosten: kosten[k] ?? 1), items: []))
        }

        return RohComp(slug: slug, titel: titel, avgPlace: avg, patch: patch, board: board, hex: hex, kits: kits, bildUrls: bildUrls, kosten: kosten)
    }
}
