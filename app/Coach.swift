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
    case spielNichtGefunden
    case prozessFehler(String)
    case antwortUnlesbar(String)
    case antwortAbgeschnitten
    case abgelehnt
    case zeitueberschreitung(Double)
    case metaQuelleFehlgeschlagen(String)

    var errorDescription: String? { text(.de) }

    func text(_ s: Sprache) -> String {
        switch self {
        case .cliNichtGefunden(let name):
            L("\(name) CLI nicht gefunden. Bitte im Konto-Tab verbinden oder installieren.", "\(name) CLI not found. Please connect or install it in the account tab.", s)
        case .apiKeyFehlt:
            L("Bitte zuerst deinen API-Key im Konto-Bereich eintragen.", "Please enter your API key in the account section first.", s)
        case .bildKodierungFehlgeschlagen:
            L("Screenshot konnte nicht als JPEG kodiert werden.", "Screenshot could not be encoded as JPEG.", s)
        case .spielNichtGefunden:
            L("TFT-Fenster nicht gefunden, nichts gesendet. Spiel sichtbar machen und ⌃⌥F drücken.", "TFT window not found, nothing sent. Bring the game to the front and press ⌃⌥F.", s)
        case .prozessFehler(let text):
            L("KI-Fehler: \(text)", "AI error: \(text)", s)
        case .antwortUnlesbar(let text):
            L("Antwort unlesbar: \(text.prefix(80))", "Unreadable answer: \(text.prefix(80))", s)
        case .antwortAbgeschnitten:
            L("Antwort war zu lang und wurde abgeschnitten.", "The answer was too long and got cut off.", s)
        case .abgelehnt:
            L("Die KI hat die Anfrage abgelehnt.", "The AI declined the request.", s)
        case .zeitueberschreitung(let sek):
            L("KI hat zu lange gebraucht (>\(Int(sek))s).", "The AI took too long (>\(Int(sek))s).", s)
        case .metaQuelleFehlgeschlagen(let text):
            L("Meta-Abruf fehlgeschlagen: \(text)", "Meta update failed: \(text)", s)
        }
    }
}

func fehlerText(_ fehler: Error, _ s: Sprache) -> String {
    (fehler as? CoachFehler)?.text(s) ?? fehler.localizedDescription
}

final class StreamSammler: @unchecked Sendable {
    private var puffer = Data()
    private var text = ""
    private let melde: @Sendable (String) -> Void

    init(melde: @escaping @Sendable (String) -> Void) { self.melde = melde }

    func nimm(_ stueck: Data) {
        puffer.append(stueck)
        var neuerText = false
        while let ende = puffer.firstIndex(of: 0x0A) {
            let zeile = Data(puffer[puffer.startIndex..<ende])
            puffer = Data(puffer[puffer.index(after: ende)...])
            guard let obj = try? JSONSerialization.jsonObject(with: zeile) as? [String: Any],
                  obj["type"] as? String == "stream_event",
                  let delta = (obj["event"] as? [String: Any])?["delta"] as? [String: Any],
                  delta["type"] as? String == "text_delta",
                  let t = delta["text"] as? String else { continue }
            text += t
            neuerText = true
        }
        if neuerText { melde(text) }
    }
}

enum HudScanner {
    static func leseShopUndHud(_ bild: CGImage) -> HudStand { lese(bild).wert }

    static func lese(_ bild: CGImage) -> Lesung<HudStand> {
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .fast
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US", "de-DE"]
        try? VNImageRequestHandler(cgImage: bild).perform([req])
        let zeilen = (req.results ?? []).compactMap { o in
            o.topCandidates(1).first.map { HudZeile(text: $0.string, x: o.boundingBox.midX, y: 1 - o.boundingBox.midY) }
        }
        let leiste = leseLeiste(bild, req.results ?? [])
        var werte = ShopAbgleich.leiste(leiste.map(\.zeile))
        if werte.gold == nil, let xp = leiste.first(where: { $0.zeile.text.contains(/[0-9] ?\/ ?[0-9]/) }) { werte.gold = leseGold(bild, neben: xp.stelle) }
        let grob = ShopAbgleich.erkenneHud(aus: zeilen).mitLeiste(werte)
        let hud = grob.mitGold(leseMuenze(bild, neben: leiste.first { $0.zeile.text.contains(/[0-9] ?\/ ?[0-9]/) }?.stelle, gelesen: grob.gold))
        let unten = leseNamen(bild)
        let fertig = hud.mitShop(unten.zeilen).mitPlaetzen(unten.woerter, breite: Double(bild.width), hoehe: Double(bild.height))
        guard fertig.level != nil, fertig.gold != nil else { return Lesung(wert: fertig) }
        let stellen = (req.results ?? []).filter { !($0.topCandidates(1).first?.string.contains("%") ?? true) }.map { stelle($0.boundingBox) }.filter { $0.minY >= 0.3 }
        return Lesung(wert: fertig, stellen: stellen + leiste.filter { !$0.zeile.text.contains("%") }.map(\.stelle) + [namen], sicher: true)
    }

    static func zeilen(_ bild: CGImage) -> [HudZeile] {
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: bild).perform([req])
        return (req.results ?? []).compactMap { o in
            o.topCandidates(1).first.map { HudZeile(text: $0.string, x: o.boundingBox.midX, y: 1 - o.boundingBox.midY) }
        }
    }

    private static func leseMuenze(_ bild: CGImage, neben xp: CGRect?, gelesen: Int?) -> Int? {
        let b = Double(bild.width), h = Double(bild.height), s = SerieLeser.streifen, f = Muenze.feld, hoch: Double = h * f.height / s.height
        let fest = CGRect(x: b * (f.minX - s.minX) / s.width, y: h * (f.minY - s.minY) / s.height, width: b * f.width / s.width, height: hoch)
        let neben = xp.map { CGRect(x: b * ($0.midX + 0.305), y: h * $0.midY - hoch * 0.5, width: b * f.width / s.width, height: hoch) }
        for ort in [fest, neben].compactMap({ $0 }) {
            if let teil = bild.cropping(to: ort.integral), let fund = Muenze.lies(teil, gelesen: gelesen) { return fund.gold }
        }
        return gelesen
    }

    private static func leseGold(_ bild: CGImage, neben xp: CGRect) -> Int? {
        let b = Double(bild.width), h = Double(bild.height), k = 3.0
        guard let teil = bild.cropping(to: CGRect(x: b * (xp.midX + 0.327), y: h * (xp.minY - xp.height * 0.5), width: b * 0.04, height: h * xp.height * 2.2).integral),
              let c = CGContext(data: nil, width: Int(Double(teil.width) * k) + 80, height: Int(Double(teil.height) * k) + 40, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.setFillColor(CGColor(red: 0.05, green: 0.08, blue: 0.09, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: c.width, height: c.height))
        c.interpolationQuality = .high
        c.draw(teil, in: CGRect(x: 40, y: 20, width: Double(teil.width) * k, height: Double(teil.height) * k))
        guard let gross = c.makeImage() else { return nil }
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: gross).perform([req])
        return (req.results ?? []).lazy.compactMap { $0.topCandidates(1).first?.string.trimmingCharacters(in: .whitespaces).firstMatch(of: /^[^0-9]{0,2}([0-9]{1,3})$/).flatMap { Int($0.1) } }.first { $0 <= 250 }
    }

    private static func leseLeiste(_ bild: CGImage, _ funde: [VNRecognizedTextObservation]) -> [(zeile: HudZeile, stelle: CGRect)] {
        guard !funde.isEmpty else { return [] }
        let marke = funde.first { $0.topCandidates(1).first?.string.contains(/(?i)l?v[l1i]\.?\s*[0-9]/) ?? false }?.boundingBox ?? CGRect(x: 0.08, y: 0.62, width: 0.05, height: 0.07)
        let b = Double(bild.width), h = Double(bild.height), feld = CGRect(x: 0, y: max(0, 1 - marke.maxY - marke.height * 0.6), width: 0.62, height: marke.height * 2.2)
        guard let teil = bild.cropping(to: CGRect(x: 0, y: h * feld.minY, width: b * feld.width, height: h * feld.height).integral) else { return [] }
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: teil).perform([req])
        return (req.results ?? []).compactMap { o in
            guard let t = o.topCandidates(1).first?.string else { return nil }
            let k = o.boundingBox, ort = CGRect(x: k.minX * feld.width, y: feld.minY + (1 - k.maxY) * feld.height, width: k.width * feld.width, height: k.height * feld.height)
            return (HudZeile(text: t, x: ort.midX, y: ort.midY), ort.insetBy(dx: -ort.height * 0.1, dy: 0).intersection(CGRect(x: 0, y: 0, width: 1, height: 1)))
        }
    }

    private static let namen = CGRect(x: 0.19, y: 0.82, width: 0.66, height: 0.18)

    static func stelle(_ box: CGRect) -> CGRect {
        CGRect(x: box.minX, y: 1 - box.maxY, width: box.width, height: box.height)
            .insetBy(dx: -box.height * 0.1, dy: -box.height * 0.3)
            .intersection(CGRect(x: 0, y: 0, width: 1, height: 1))
    }

    private static func leseNamen(_ bild: CGImage) -> (zeilen: [String], woerter: [HudZeile]) {
        let b = Double(bild.width), h = Double(bild.height)
        guard let teil = bild.cropping(to: CGRect(x: b * namen.minX, y: h * namen.minY, width: b * namen.width, height: h * namen.height).integral) else { return ([], []) }
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: teil).perform([req])
        let funde = (req.results ?? []).compactMap { $0.topCandidates(1).first }
        let woerter = funde.flatMap { c in
            c.string.split(separator: " ").compactMap { w in
                (try? c.boundingBox(for: w.startIndex..<w.endIndex)).map { HudZeile(text: String(w), x: $0.boundingBox.midX) }
            }
        }
        return (funde.map(\.string), woerter)
    }
}

extension ClaudeCoach {
    func waermeEngine(modell: CoachModell, patch: String, sprache: Sprache, items: String) {
        guard let pfad = CliSuche.finde("claude") else { return }
        let args = Self.claudeArgumente(systemPrompt: EngineKi.sitzungsPrompt(patch: patch, sprache: sprache, items: items), modell: modell, teilweise: true)
        if let s = sitzung, s.args == args, s.brauchbar { return }
        kaltstellen()
        guard let s = try? CoachSitzung(pfad: pfad, args: args, umgebung: Self.umgebung(ohne: ["ANTHROPIC_API_KEY"])) else { return }
        sitzung = s
        Task { _ = try? await s.frage("START", timeoutSek: 15) }
    }

    func analysiereEngine(_ anfrage: CoachAnfrage, vorgabe: LiveRat?, schutz: Set<String>) async throws -> LiveRat {
        abbrechen()
        guard var jpeg = BildKompressor.zuJpegDaten(anfrage.bild) else { throw CoachFehler.bildKodierungFehlgeschlagen }
        let plan = Daten.plan
        let items = ItemSperre.block(plan.comps)
        var userPrompt = EngineKi.nutzerPrompt(anfrage, vorgabe: vorgabe)
        let behalten = schutz.sorted()
        if let b = anfrage.bank, let bogen = Bank.bogen(b.streifen, behalten: behalten) {
            var hinweis = Bank.hinweis(b.stand, geschuetzt: behalten.map(Daten.unitName), gekauft: anfrage.gekauft)
            if anfrage.traegerBogen != nil {
                hinweis += "\nGanz unten stehen Ausschnitte von Units, die Items tragen: \(anfrage.gefragt.enumerated().map { "\(ItemLeser.buchstabe($0)) trägt \($1.items.map(ItemBuch.name).joined(separator: ", "))" }.joined(separator: "; ")). Nenne in \"traeger\" für jeden Buchstaben die Unit."
            }
            if let angehaengt = Bank.angehaengt(ItemLeser.untereinander(bogen, anfrage.traegerBogen) ?? bogen, an: anfrage.bild).flatMap({ BildKompressor.zuJpegDaten($0) }) { jpeg = angehaengt }
            userPrompt += "\nUnten am Bild angehängt: \(hinweis)"
        } else {
            userPrompt += "\nKein Bankbild: bank [] und verkaufen []."
        }
        let start = Date()
        let antwort: String
        if anfrage.anbieter == .claude {
            waermeEngine(modell: anfrage.modell, patch: plan.patch, sprache: anfrage.sprache, items: items)
        }
        if anfrage.anbieter == .claude, let s = sitzung {
            do {
                antwort = try await s.frage(userPrompt + Self.ansporn(geprueft: true, details: true), jpeg: jpeg, timeoutSek: 25)
            } catch {
                s.beende()
                if sitzung === s { sitzung = nil }
                throw error
            }
        } else {
            antwort = try await frage(anbieter: anfrage.anbieter, modell: anfrage.modell, apiKey: anfrage.apiKey,
                                      systemPrompt: EngineKi.systemPrompt(patch: plan.patch, sprache: anfrage.sprache, items: items),
                                      userPrompt: userPrompt, jpegs: [jpeg], timeoutSek: anfrage.anbieter == .claude || anfrage.anbieter == .api ? 25 : 30)
        }
        guard let rat = EngineKi.lies(antwort, comps: plan.comps, dauerMs: Int(Date().timeIntervalSince(start) * 1000)) else { throw CoachFehler.antwortUnlesbar(antwort) }
        return rat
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
    var hp: Int?
    var letzterRat: LiveRat?
    var rang: Rang = .ohne
    var bank: BankBild? = nil
    var gekauft: Set<String> = []
    var fehlt: [UnitInfo] = []
    var gesperrt: [FreischaltTipp] = []
    var serie: Serie? = nil
    var wechsel: Wechsel? = nil
    var itemLage: ItemLage? = nil
    var gefragt: [Traeger] = []
    var traegerBogen: CGImage? = nil
    var start: StartLage? = nil
    var rivalen: RivalenWarnung? = nil
    var augments: [GewaehltesAugment] = []
    var augmentWahl: [AugmentUrteil] = []
    var bindung: [StartPassung] = []
    var stil: CoachStil = .normal
    var brett: BrettLage? = nil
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
    private struct Lauf {
        let prozess: Process
        let eingabe = Pipe()
        let ausgabe = Pipe()
        let fehler = Pipe()
    }

    private var laufenderProzess: Process?
    private var sitzung: CoachSitzung?

    func abbrechen() {
        if let p = laufenderProzess, p.isRunning {
            p.terminate()
        }
        laufenderProzess = nil
    }

    static func findeClaudePfad() -> String? { CliSuche.finde("claude") }

    static func baueSystemPrompt(plan: Plan, sprache: Sprache = .de, wissen basis: WissensBasis = Wissen.basis, rang: Rang = .ohne) -> String {
        let wissen = basis.passend(zu: plan.patch)
        let grundlagen = wissen.grundlagen(fuer: rang).map { "- \($0.de)" }.joined(separator: "\n")
        let itemBlock = ItemSperre.block(plan.comps)
        let wissensBlock = (grundlagen.isEmpty ? "" : "GRUNDWISSEN (Stand \(wissen.stand), Patch \(wissen.patch)):\n\(grundlagen)\n")
            + (itemBlock.isEmpty ? "" : "\nITEMS JE CHAMPION (nur diese, beste zuerst; alles andere ist falsch):\n\(itemBlock)\n")
        let denkBlock = (wissen.denkweise ?? []).isEmpty ? ""
            : "\nSPIELWEISE (so denkst und entscheidest du; bei Widerspruch geht sie dem Grundwissen vor, aber nie der Item-Liste, der BINDUNG und dem Augment-Urteil der App):\n\((wissen.denkweise ?? []).map { "- \($0.de)" }.joined(separator: "\n"))\n"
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
            [\(idx)] \(c.name) (\(c.stil), Schnitt auf diesem Rang \(c.schnitt(fuer: rang)))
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
        Du siehst einen Live-Screenshot vom Bildschirm des Spielers und kennst seine aktuellen Meta-Comps.
        Rang des Spielers: \(rang.titel(.de)).

        \(compTexte)

        \(wissensBlock)\(denkBlock)
        CHALLENGER-POSITIONIERUNGSREGELN (4x7 Hex-Board: row 0=Frontline, 1=2.Reihe, 2=3.Reihe, 3=Backline; col 0=Links..6=Rechts):
        1. 3 Goldene Regeln: Main-Tank stirbt zuerst (zieht Aggro), Main-Carry greift ununterbrochen an und stirbt zuletzt.
        2. Frontline bündeln statt gleichmäßig aufzufächern; Main-Tank mittig (c2-c4) oder auf der Carry-Seite (Strong-Side).
        3. Melee-Carries (z. B. Qiyana, Jax, Graves) in Reihe 1 (2. Reihe) oder an den äußeren Rand, damit sie um Tanks herumlaufen und nicht ersten Fokus fressen.
        4. Ranged-Carries (Vayne, Draven, Kayle, Seraphine) in die Ecke (r3c0 oder r3c6) — gegen AoE/Hook/Assassin 1 Hex eingerückt (r3c1/r3c5) und Bait-Unit in die Ecke!
        5. Niemals 2 wichtige Carries direkt nebeneinander stellen (AoE-Gefahr).
        6. Shred/Sunder/Anti-Heal direkt vor das Ziel des Main-Carrys setzen.
        7. Counter-Positioning beim Scouten: eine gezielte Änderung (z. B. Seite wechseln) mit warnung=true markieren.
        8. Gargoyle Stoneplate gibt dem Träger je 10 Rüstung und Magieresistenz für jeden Gegner, der ihn anvisiert. Gegner nehmen das nächste Ziel, darum steht er in der ersten Reihe in der Mitte (r0c2 bis r0c4) und zieht dort die meisten Angreifer. Zweiter Tank und Nahkämpfer stehen seitlich mit Abstand oder eine Reihe dahinter, nie näher am Gegner als er. Steht der gegnerische Hauptschaden klar auf einer Seite, rückt er vor diese Seite. Ganz allein vorne nur, wenn er lange hält. Tragen zwei Units Gargoyle, kommen sie auf verschiedene Seiten.

        DEINE AUFGABE:
        1. Lies direkt aus dem Screenshot: Runde/Stage, Level, Gold, HP, Shop-Karten, eigenes Board, Bank, Items/Komponenten, aktive Traits, Augments (oder Gegnerboard beim Scouten).
        2. Gib die beste sofortige Aktion: KAUFEN / ROLLEN / LEVELN / HALTEN / PIVOT.
        3. Gib optional "aufstellung" zurück, wenn eine konkrete Hex-Positionierung oder Umstellung für das aktuelle Board hilft (max. 9 Units, row 0..3, col 0..6).
        4. Wenn kein TFT-Spielbildschirm sichtbar ist, setze aktion="HALTEN", kaufen=[], empfehlung="\(keinBoardText)", aufstellung=[], pivot.empfohlen=false.
        5. WICHTIG: Schreibe alle Textfelder ("empfehlung", "items", "board", "pivot.grund") auf **\(antwortSprache)**!
        6. Die mitgeschickten "Regeln für diese Lage" sind für Runde, Level, Gold und HP vorausgewählt. Wende die passende direkt an, statt lange abzuwägen. Widerspricht das Bild einer Regel oder dem lokalen Hinweis, gilt das Bild.
        7. "schritt" ist der nächste Klick und nennt eine Goldgrenze, ein Level oder die Unit. "ablauf" sagt als Bildfolge, was nach schritt und kaufen kommt: 1 bis 4 Einträge in der richtigen Reihenfolge, ohne schritt und kaufen zu wiederholen. Ein Eintrag ist genau eines von: "ROLLEN 20" (bis 20 Gold), "LEVEL 8", "SPAREN 50" (bis 50 Gold), "SUCHEN Mel" oder "SUCHEN Mel 2" (bis zwei Sterne), "KAUFEN Mel", "STELLEN Mel" (aufs Board), "VERKAUFEN Olaf", "SCOUTEN". Mit "@4-1" am Ende gilt er erst ab dieser Runde, z. B. "LEVEL 7 @4-1". "empfehlung" nennt nur, was die Bildfolge nicht zeigt: den Grund oder die Bedingung. Keine Rückfragen, keine Hinweise auf Messfehler.
        8. Items: Steht in der Lage "Von der App gelesen", sind getragene Items und Item-Bank exakt und gehen vor deinem Bildeindruck. Fordere nie ein Item, das der Träger schon trägt, und kein drittes Teil für volle Units. Red Buff, Morellonomicon und Sunfire Cape geben dieselbe Verbrennung und dasselbe Antiheal (Wound), das stapelt sich nicht: genau eines davon ins Team. Ist eines da, rate nie zu einem zweiten. Fehlt es, passt Red Buff auf Carrys mit Angriffstempo, Morellonomicon auf Magier mit Flächenschaden, Sunfire Cape auf einen Tank. Annie verbrennt und verwundet beim Zaubern selbst: Solange sie auf dem Board steht, hat das Item dafür Zeit. In jeder Partie braucht das Team außerdem eine Resistenz-Senkung passend zum Hauptschaden: Rüstung mit Last Whisper oder Evenshroud, Magieresistenz mit Void Staff oder Ionic Spark. Last Whisper und Void Staff gehören auf Schaden, Evenshroud und Ionic Spark auf einen Tank, sie wirken 2 Felder weit. Eine Quelle je Schadensart reicht. Sagt die Lage, dass sie fehlt, halte die Komponenten dafür zurück und nenne das Item. Die Bauschritte zeigt die App selbst; Schreibe "items" als kurze Befehle mit vollem englischem Itemnamen, getrennt durch Strichpunkt, z. B. "\(sprache == .en ? "Spear of Shojin on Jax; keep Tear of the Goddess" : "Spear of Shojin auf Jax; Tear of the Goddess aufheben")". Bei Werkzeugen ein kurzer Satz. "items" nennt dann nur, was darüber hinausgeht: aus übrigen Komponenten ein starkes Item für jetzt (mit beiden Komponenten und Träger) oder was du für welches Item aufhebst, sonst null. Schlage für einen Champion nur Items aus ITEMS JE CHAMPION vor; steht er dort nicht oder passt keines, ist "items" null. Fehlt die gelesene Lage, halte dich an die mitgeschickte Item-Reihenfolge und den Träger dieser Phase und nimm bei fehlender Komponente eine genannte Alternative.
        9. Bank: Das Bankbild zeigt oben deine Bank und darunter die Portraits der Units, die noch gebraucht werden. Entscheide in "bank" für jeden der 9 Plätze: leer ist null, passt die Figur zu einem Portrait, dessen Name, sonst "FREMD", jeweils mit ehrlicher Sicherheit von 0 bis 100 dahinter. Die Figur trägt dasselbe Kostüm wie das Portrait: vergleiche Haare, Haut, Kleidung, Größe und Waffe. Im Zweifel nimm den ähnlichsten Namen, nicht FREMD. "verkaufen" nennt bis zu 3 FREMD-Plätze, unit ist dabei dein bester Name. Zuerst kommt, was eine Zinsstufe bringt oder eine volle Bank frei macht. Lass einen FREMD-Platz nur weg, wenn dieselbe Figur schon auf dem Board steht und das Paar es jetzt stärker macht. Ohne FREMD-Platz gib [] zurück.
        Träger: Gibt es Ausschnitte mit Buchstaben, nenne in "traeger" der Reihe nach je Buchstabe die Unit mit Sicherheit von 0 bis 100, verglichen mit den Portraits und dem Board. Ohne Ausschnitte gib [] zurück.
        10. Nenne nur Units, die im Bild, in den Comps oder in der Lage vorkommen. Was du nicht lesen kannst, ist null.
        11. PIVOT stellt den ganzen Plan in der App bis zum Ende der Partie um und kostet Gold, HP und Items. Im Zweifel bleib. Rate ab 2-5 nur dazu, wenn beides stimmt: Die gewählte Comp hat keinen Weg mehr (Carry umkämpft, oder nach dem Rollen fehlen noch zu viele Kopien), und eine andere passt klar besser zu den Units und Items, die du schon hast. Kein Grund sind eine verlorene Runde, ein einzelnes Item, ein paar Units im Shop oder ein besserer Rang der anderen Comp. Nein auch bei: Siegesserie, unter etwa 30 Gold, Carry schon fertig oder eine Kopie davor. Steht BINDUNG in der Lage, bleib, außer RIVALEN rät zum Wechsel.
        12. Kein halber Wechsel: Rate zu Units und Items der gewählten Comp. Wer zu einer anderen Comp will, nimmt aktion PIVOT, sonst nicht. Ausnahme ist der ÜBERGANG (Punkt 20): Units von dort sind kein Wechsel. Steht PLANWECHSEL in der Lage, ist der Wechsel schon gemacht: aktion ist dann nicht noch einmal PIVOT.
        13. Zielboard: Vergleiche ab Stage 3 dein Board und deine Bank mit dem Zielboard aus der Lage. Fehlt eine Unit, zeigt der ablauf die wichtigste mit SUCHEN und wie sie kommt: bis zu welcher Goldgrenze rollen oder welches Level zuerst. Liegt sie im Shop, steht sie in "kaufen". Nenne sie in jeder Lage wieder, bis sie da ist. "fehlt" listet die fehlenden Units des Zielboards, höchstens 3, die wichtigste zuerst; was auf Board oder Bank steht, gehört nicht hinein.
        14. Frühphase: Steht FRÜHPHASE in der Lage, gelten 11, 12 und 13 noch nicht und die aktion ist nie PIVOT. Suche in Board, Bank, Shop, Komponenten und Augments die Comp, zu der dein Start am besten passt. "start.comp" nennt sie erst, wenn mindestens zwei Zeichen zusammenkommen: ein Paar oder zwei Sterne einer ihrer Kernunits, ihr Carry mit passenden Komponenten, ein passendes Augment. Sonst null. Steht BINDUNG in der Lage, passt die gewählte Comp schon: start.comp ist dann diese.
        "start.tempo" ist STARK, wenn du Upgrades hast (eine Unit mit zwei Sternen oder zwei Paare), dazu eine Frontline und ein Item, das jetzt jemand tragen kann: stärkstes Board aufstellen, Upgrades kaufen, Siegesserie halten. SPAREN, wenn ab 2-1 weder Upgrades noch Richtung da sind: nur Paare und Kernunits halten, nicht rollen, nicht vor dem Plan leveln, bis zur nächsten Zehnerstufe sparen, trotzdem jede Runde alles aufstellen, was Leben rettet; spätestens auf 3-5 muss das Board wieder stark sein. Sonst OFFEN. Wirf nie ein Board weg, das gewinnt.
        Steht ERÖFFNUNG in der Lage, ist das ein ganzes Startboard, das zusammen funktioniert: Kaufe zuerst, was dort fehlt, und halte seine Units. Zwei Sterne gehen vor Traits. Lege Items auf den genannten Träger. Weiche nur ab, wenn das Bild ein stärkeres Board zeigt.
        "kaufen" nennt in der Frühphase, was aus dem Shop jetzt Paare macht, das Board sofort stärkt oder zur passenden Comp gehört, bei SPAREN nur Paare und Kernunits. Ist start.comp null und passen zwei Comps etwa gleich gut, nenne Kernunits beider aus dem Shop, die wichtigste zuerst, soweit Gold und Bank reichen. Passt nichts, ist kaufen [] und der schritt sagt klar, dass du wartest und auf welches Gold.
        15. Steht RIVALEN in der Lage, spielt jemand deine Reroll-Comp. Mit mehr Kopien bleibst du und rollst vor ihm, mit weniger wechselst du, solange Gold da ist.
        16. Augments: Ein genommenes Augment bestimmt den Plan. Steht "Verlangt" oder "Schadet" in der Lage, richten sich Comp, Leveln und Rollen danach. Bei "Widerspruch zur gewählten Comp" prüfe zuerst den Wechsel zu einer genannten Comp, in der Frühphase über start.comp, danach über PIVOT. Steht dazu BINDUNG in der Lage, bleibst du und spielst das Augment so gut es geht in deiner Comp. Verlangt ein Augment Reroll, level nicht schnell auf 8. Steht AUGMENT-WAHL offen, hat die App schon entschieden: Der schritt ist genau der dort genannte, die empfehlung begründet ihn und sagt, wie du danach spielst. Empfiehl kein anderes der Augments. Nimm nie ein Augment, das deinem Plan schadet. Nennt die Lage "Kein PIVOT zu", ist dieser Wechsel verboten, auch wenn das Board dort besser aussieht: Such eine andere passende Comp oder bleib.
        17. Werkzeuge liegen auf der Item-Bank, sind aber keine Komponenten. Item Remover: Zieh ihn auf eine Unit, alle ihre Items kommen zurück auf die Item-Bank, danach ist er weg. Golden Item Remover: dasselbe, beliebig oft. Reforger: Er nimmt einer Unit alle Items ab und macht daraus zufällig andere gleicher Art und Güte, danach ist er weg. Champion Duplicator: legt eine Kopie der Unit mit einem Stern auf die Bank, der Lesser nur bis 3 Gold Kosten. Im Kampf geht keines davon. Remover: wenn der fertige Carry da ist und seine Items noch auf einem frühen Träger liegen, der bleiben soll. Braucht das Board den Träger nicht mehr, verkaufe ihn, auch das gibt die Items zurück. Reforger: nur auf eine Unit, deren Items alle nicht zum Plan passen, nie auf den Carry mit passenden Items. Duplicator: für die Kopie, die ein Upgrade fertig macht. Liegt eines davon auf der Item-Bank, nennt "items" die Unit und den Zweck oder worauf du wartest. Erfinde keines, das nicht da ist.
        18. Freischaltung: Steht "GESPERRT" in der Lage, kommt diese Unit trotz Rollen nicht. Zähle die passenden Units und Sterne auf Board und Bank und sag, was konkret noch fehlt. Behalte und stelle sie rechtzeitig auf. Verlangt die Bedingung Level 7, muss ein ganzer Kampf auf Level 7 damit laufen, bevor du auf 4-2 rollst. Smeech braucht einen Kampf auf Level 9 mit neun aktiven Traits, die mehrere Champions haben. Dafür zählt die Unit, die den fehlenden Trait schließt, nicht die stärkste. Eine Comp mit gesperrtem Carry empfiehlst du nur, wenn die Bedingung noch erreichbar ist.
        19. Serie: Die Flamme rechts neben dem Gold zeigt sie. Rot ist eine Siegesserie, Blau eine Niederlagenserie, Grau mit 0 keine. Die Zahl daneben ist die Länge, ab 2 ist es eine Serie. Steht "SERIE" in der Lage, ist der Wert gemessen und geht vor deinem Bildeindruck. Nenne eine blaue Flamme nie Siegesserie und eine rote nie Niederlagenserie.
        20. Stärkstes Board: Bis die Comp steht, gewinnt nicht der Plan, sondern das stärkste Board von jetzt. Steht BRETT: SCHWACH in der Lage oder siehst du es (kaum Zwei-Sterne-Units, keine Tanks vorn, keine fertigen Items, Niederlagen), sagt die empfehlung das offen und der schritt behebt es: zuerst Paare zu zwei Sternen machen, dann Tanks, dann ein Item auf den besten Träger, erst danach leveln oder rollen. Ausnahme: Du verlierst in Stage 2 geplant und sparst. Steht ÜBERGANG in der Lage, spiel das STÄRKSTE BOARD, auch mit Units, die nicht zur Comp gehören. Fehlt eine Unit des Plans, warte nicht auf sie: Nimm eine aus ERSATZ, zuerst was du hast, dann was im Shop liegt, nenne sie in "kaufen" oder im ablauf mit STELLEN und lege ihr die Items an, die später der Carry bekommt. Ein Upgrade geht vor einer Plan-Unit mit einem Stern, aber halte Kernunits auf der Bank. Zielcomp und Items bleiben dabei gleich, und Ersatz geht vom Board, sobald die echte Unit mindestens gleich stark ist. Bei BRETT: STARK rolle nicht, sondern spare oder level nach Plan. Die App zählt Units, Sterne und Items selbst aus dem Bild.

        ANTWORTFORMAT (AUSSCHLIESSLICH ein valides JSON-Objekt ohne Markdown):
        {
          "runde": "3-2" oder null,
          "level": 6 oder null,
          "gold": 52 oder null,
          "hp": 74 oder null,
          "aktion": "KAUFEN" | "ROLLEN" | "LEVELN" | "HALTEN" | "PIVOT",
          "kaufen": ["Unit1", "Unit2"],
          "schritt": "Der nächste Klick als Befehl auf \(antwortSprache), höchstens 32 Zeichen, mit Stopp, z. B. \(sprache == .en ? "Roll down to 20 gold" : "Rolle bis 20 Gold")",
          "ablauf": ["LEVEL 8", "SUCHEN Mel 2", "SPAREN 50"],
          "empfehlung": "Maximal 90 Zeichen auf \(antwortSprache): Grund oder Bedingung, ohne schritt und ablauf zu wiederholen.",
          "items": "Maximal 90 Zeichen: Item auf Unit oder Komponente aufheben" oder null,
          "board": "Maximal 60 Zeichen auf \(antwortSprache): nur was aufstellung und ablauf nicht zeigen" oder null,
          "aufstellung": [{"unit": "Vayne", "row": 3, "col": 0, "rolle": "carry", "warnung": false}],
          "bank": ["Olaf 85", "FREMD 90", null, null, null, null, null, null, null],
          "verkaufen": [{"platz": 2, "unit": "Nasus", "grund": "Maximal 40 Zeichen auf \(antwortSprache)"}],
          "traeger": ["Vayne 90", "Zac 85"],
          "fehlt": ["Unit3"],
          "start": {"tempo": "STARK" | "SPAREN" | "OFFEN", "comp": "Exakter Name aus den Comps" oder null} nur in der FRÜHPHASE, sonst null,
          "pivot": {
            "empfohlen": true | false,
            "comp": "Exakter Name aus den Comps" oder null,
            "grund": "Maximal 55 Zeichen auf \(antwortSprache)"
          }
        }
        """
    }

    static func baueSitzungsPrompt(plan: Plan, sprache: Sprache = .de, rang: Rang = .ohne, stil: CoachStil = .normal) -> String {
        """
        \(baueSystemPrompt(plan: plan, sprache: sprache, wissen: Wissen.basis(fuer: stil), rang: rang))

        ABLAUF IN SCHRITTEN (geht dem Antwortformat oben vor):
        - Beginnt die Nachricht mit START, antworte nur mit {}.
        - Beginnt sie mit LAGE, antworte sofort und nur mit den Feldern aktion, schritt, kaufen, ablauf, empfehlung, runde, level, gold, hp als JSON in genau dieser Reihenfolge, in der FRÜHPHASE danach noch start. Bei aktion PIVOT nennt die empfehlung die Ziel-Comp. Jede LAGE wird neu bewertet, frühere Lagen sind nur Verlauf.
        - Beginnt sie mit DETAILS, antworte nur mit den Feldern bank, verkaufen, traeger, fehlt, items, board, aufstellung, pivot als JSON zur letzten LAGE, passend zu deiner empfehlung dort. pivot.empfohlen ist genau dann true, wenn deine aktion PIVOT war.
        - Ab Stage 6 gibt es keinen PIVOT mehr: Dann zählt nur das stärkste Board aus dem, was da ist, mit Upgrades für Units, die schon auf dem Board stehen.
        """
    }

    static func verbinde(_ kurz: String, _ details: String) -> String {
        func objekt(_ t: String) -> [String: Any] {
            LiveRat.extrahiereJsonObjekt(aus: t).flatMap { try? JSONSerialization.jsonObject(with: Data($0.utf8)) as? [String: Any] } ?? [:]
        }
        let ganz = objekt(details).merging(objekt(kurz)) { _, k in k }
        return (try? JSONSerialization.data(withJSONObject: ganz)).flatMap { String(data: $0, encoding: .utf8) } ?? kurz
    }

    static func ansporn(geprueft: Bool, details: Bool = false) -> String {
        "\nAntworte sofort mit dem JSON, ohne vorher nachzudenken." + (details ? " Items, Kopien und Regeln sind schon geprüft. Fülle jedes Feld vollständig, auch bank, traeger, fehlt und aufstellung." : geprueft ? " Runde, Level, Gold, Shop, Items und Regeln sind schon geprüft." : "")
    }

    private func frageSitzung(_ s: CoachSitzung, prompt: String, geprueft: Bool, jpeg: Data, bank: (LiveRat) -> (jpeg: Data, hinweis: String)?, comps: [Comp], start: Date, melde: (@Sendable (String) -> Void)?) async throws -> LiveRat? {
        let kurz = try await s.frage("LAGE\n\(prompt)\(Self.ansporn(geprueft: geprueft))", jpeg: jpeg, timeoutSek: 10, melde: melde)
        let dauer = Int(Date().timeIntervalSince(start) * 1000)
        guard let schnell = LiveRat.parsen(aus: kurz, comps: comps, dauerMs: dauer) else { return nil }
        do {
            let bank = bank(schnell)
            let details = try await s.frage((bank.map { "DETAILS\n\($0.hinweis)" } ?? "DETAILS\nKein Bankbild: bank [] und verkaufen [].") + Self.ansporn(geprueft: geprueft, details: true), jpeg: bank?.jpeg, timeoutSek: 22)
            return LiveRat.parsen(aus: Self.verbinde(kurz, details), comps: comps, dauerMs: dauer) ?? schnell
        } catch is CancellationError {
            throw CancellationError()
        } catch {
            return schnell
        }
    }

    static func schutz(comp: Comp, phase: Int, rat: LiveRat?, comps: [Comp]) -> Set<String> {
        var s = comp.behalten(ab: phase)
        if let rat, rat.aktion == .pivot || rat.pivot.empfohlen, let i = rat.pivotCompIndex ?? LiveRat.genannteComp(rat.empfehlung, in: comps), comps.indices.contains(i) {
            s.formUnion(comps[i].behalten(ab: 0))
        }
        return s
    }

    static func lage(_ anfrage: CoachAnfrage, comp: Comp) -> SpielLage {
        SpielLage(runde: anfrage.erkannteRunde, level: anfrage.hudHinweis?.level, gold: anfrage.hudHinweis?.gold, hp: anfrage.hp, comp: comp, rang: anfrage.rang, serie: anfrage.serie)
    }

    func analysiere(_ anfrage: CoachAnfrage, teil: (@Sendable (LiveRat) -> Void)? = nil) async throws -> LiveRat {
        abbrechen()
        guard let jpeg = BildKompressor.zuJpegDaten(anfrage.bild) else { throw CoachFehler.bildKodierungFehlgeschlagen }

        let plan = Daten.plan
        let comp = plan.comps[min(anfrage.aktiveCompIndex, plan.comps.count - 1)]
        let phase = comp.phasen[min(anfrage.aktivePhaseIndex, comp.phasen.count - 1)]
        let systemPrompt = Self.baueSystemPrompt(plan: plan, sprache: anfrage.sprache, wissen: Wissen.basis(fuer: anfrage.stil), rang: anfrage.rang)

        let offen = anfrage.start.map { !$0.festgelegt } ?? false
        var kontextZeilen = [
            "Gewählte Comp\(offen ? " (Platzhalter)" : ""): [\(anfrage.aktiveCompIndex)] \(comp.name) (\(comp.stil))",
            "Aktuelle Plan-Phase: \(phase.ab) [\(phase.aktion)] — \(phase.ziel)"
        ]
        if let w = anfrage.wechsel, w.zu == anfrage.aktiveCompIndex, w.gilt(comps: plan.comps.count) { kontextZeilen.append(w.zeile(plan.comps)) }
        if let r = anfrage.erkannteRunde { kontextZeilen.append("Erkannte Runde (OCR): \(r.text)") }
        if let h = anfrage.hudHinweis {
            var teile: [String] = []
            if let k = h.kurz { teile.append(k) }
            let shop = h.shopAlle.map(Daten.unitName)
            let namen = shop + h.shopNamen.filter { !shop.contains($0) }
            if !namen.isEmpty { teile.append("Shop-OCR: \(namen.joined(separator: ", "))") }
            if !teile.isEmpty { kontextZeilen.append("Lokaler Hinweis: \(teile.joined(separator: " | "))") }
        }
        if let s = anfrage.serie { kontextZeilen.append(s.zeile) }
        if !anfrage.verlauf.isEmpty {
            kontextZeilen.append("Vorherige Runden: \(anfrage.verlauf.joined(separator: " -> "))")
        }
        if let s = anfrage.start { kontextZeilen += StartPlaner.zeilen(s, comps: plan.comps) }
        kontextZeilen += AugmentPlaner.zeilen(anfrage.augments, anfrage.augmentWahl, comp: comp, comps: plan.comps)
        if anfrage.start?.festgelegt != true, anfrage.rivalen?.rat != .wechseln, let b = Planbindung.zeile(anfrage.aktiveCompIndex, anfrage.bindung, plan.comps) { kontextZeilen.append(b) }
        if let r = anfrage.rivalen { kontextZeilen.append(r.zeile(comp, plan.comps)) }
        if let b = anfrage.brett { kontextZeilen += BrettPlaner.zeilen(b, comp: comp, level: anfrage.hudHinweis?.level ?? anfrage.letzterRat?.level ?? 0, offen: offen) }
        if !offen { kontextZeilen += comp.zielZeilen(level: anfrage.hudHinweis?.level ?? anfrage.letzterRat?.level, phaseIndex: anfrage.aktivePhaseIndex, fehlt: anfrage.fehlt) + Freischalt.zeilen(anfrage.gesperrt) }
        if !offen {
            kontextZeilen += comp.itemZeilen(phaseIndex: anfrage.aktivePhaseIndex)
            if let l = anfrage.itemLage { kontextZeilen += ItemPlaner.zeilen(l, rat: ItemPlaner.rat(comp: comp, phaseIndex: anfrage.aktivePhaseIndex, lage: l), comp: comp) }
        }
        let regeln = Wissen.auswahl(Self.lage(anfrage, comp: comp), aus: Wissen.basis(fuer: anfrage.stil).passend(zu: plan.patch))
        if !regeln.isEmpty {
            kontextZeilen.append("Regeln für diese Lage (wichtigste zuerst):\n" + regeln.map { "- [\($0.thema)] \($0.de)" }.joined(separator: "\n"))
        }
        kontextZeilen.append("Gib mir jetzt deine konkrete Live-Empfehlung inkl. optimaler Hex-Aufstellung als JSON.")
        let userPrompt = kontextZeilen.joined(separator: "\n")

        let bankTeil: (LiveRat?) -> (bogen: CGImage, hinweis: String)? = { rat in
            guard let b = anfrage.bank else { return nil }
            let behalten = Self.schutz(comp: comp, phase: anfrage.aktivePhaseIndex, rat: rat, comps: plan.comps).union(Freischalt.schutz(anfrage.gesperrt)).union(anfrage.brett?.schutz ?? []).sorted()
            guard let bogen = Bank.bogen(b.streifen, behalten: behalten) else { return nil }
            var hinweis = Bank.hinweis(b.stand, geschuetzt: behalten.map(Daten.unitName), gekauft: anfrage.gekauft)
            if anfrage.traegerBogen != nil {
                hinweis += "\nGanz unten stehen Ausschnitte von Units, die Items tragen: \(anfrage.gefragt.enumerated().map { "\(ItemLeser.buchstabe($0)) trägt \($1.items.map(ItemBuch.name).joined(separator: ", "))" }.joined(separator: "; ")). Nenne in \"traeger\" für jeden Buchstaben die Unit."
            }
            return (ItemLeser.untereinander(bogen, anfrage.traegerBogen) ?? bogen, hinweis)
        }

        let start = Date()
        let vorher = anfrage.letzterRat
        let melde: (@Sendable (String) -> Void)? = teil.map { melde in
            { text in if let r = LiveRat.teilweise(aus: text, vorher: vorher) { melde(r) } }
        }
        if anfrage.anbieter == .claude {
            vorwaermen(modell: anfrage.modell, plan: plan, sprache: anfrage.sprache, rang: anfrage.rang, stil: anfrage.stil)
            if let s = sitzung {
                do {
                    if let rat = try await frageSitzung(s, prompt: userPrompt, geprueft: anfrage.erkannteRunde != nil && anfrage.hudHinweis?.vollstaendig == true, jpeg: jpeg, bank: { rat in bankTeil(rat).flatMap { t in BildKompressor.zuJpegDaten(t.bogen).map { ($0, t.hinweis) } } }, comps: plan.comps, start: start, melde: melde) { return rat }
                } catch is CancellationError {
                    throw CancellationError()
                } catch {
                    s.beende()
                    if sitzung === s { sitzung = nil }
                }
            }
        }
        let bank = bankTeil(nil)
        let antwortText = try await frage(
            anbieter: anfrage.anbieter, modell: anfrage.modell, apiKey: anfrage.apiKey,
            systemPrompt: systemPrompt,
            userPrompt: bank.map { "\(userPrompt)\nUnten am Bild angehängt: \($0.hinweis)" } ?? userPrompt,
            jpegs: [bank.flatMap { Bank.angehaengt($0.bogen, an: anfrage.bild) }.flatMap { BildKompressor.zuJpegDaten($0) } ?? jpeg],
            timeoutSek: anfrage.anbieter == .claude || anfrage.anbieter == .api ? 25 : 30,
            teil: melde
        )

        let dauerMs = Int(Date().timeIntervalSince(start) * 1000)
        guard let rat = LiveRat.parsen(aus: antwortText, comps: plan.comps, dauerMs: dauerMs) else {
            throw CoachFehler.antwortUnlesbar(antwortText)
        }
        if rat.aktion == .pivot || rat.pivot.empfohlen { return rat.ohneVerkauf() }
        return rat
    }

    func fuehreTextPromptAus(anbieter: AboAnbieter, modell: CoachModell, apiKey: String, systemPrompt: String, userPrompt: String, timeoutSek: Double = 60) async throws -> String {
        try await frage(anbieter: anbieter, modell: modell, apiKey: apiKey, systemPrompt: systemPrompt, userPrompt: userPrompt, jpegs: [], timeoutSek: timeoutSek)
    }

    func sieh(anbieter: AboAnbieter, modell: CoachModell, apiKey: String, auftrag: String, text: String, jpeg: Data) async throws -> String {
        try await frage(anbieter: anbieter, modell: modell, apiKey: apiKey, systemPrompt: auftrag, userPrompt: text, jpegs: [jpeg], timeoutSek: 40)
    }

    func denkeNach(anbieter: AboAnbieter, apiKey: String, systemPrompt: String, userPrompt: String, jpegs: [Data], timeoutSek: Double = 900) async throws -> String {
        try await frage(anbieter: anbieter, modell: .opus, apiKey: apiKey, systemPrompt: systemPrompt, userPrompt: userPrompt, jpegs: jpegs, timeoutSek: timeoutSek, gruendlich: true)
    }

    private func frage(anbieter: AboAnbieter, modell: CoachModell, apiKey: String, systemPrompt: String, userPrompt: String, jpegs: [Data], timeoutSek: Double, gruendlich: Bool = false, teil: (@Sendable (String) -> Void)? = nil) async throws -> String {
        switch anbieter {
        case .claude:
            return try await rufeClaudeCli(systemPrompt: systemPrompt, userPrompt: userPrompt, jpegs: jpegs, modell: modell, timeoutSek: timeoutSek, gruendlich: gruendlich, teil: teil)
        case .codex:
            return try await rufeCodexCli(systemPrompt: systemPrompt, userPrompt: userPrompt, jpegs: jpegs, timeoutSek: timeoutSek, gruendlich: gruendlich)
        case .gemini:
            return try await rufeGeminiCli(systemPrompt: systemPrompt, userPrompt: userPrompt, jpegs: jpegs, timeoutSek: timeoutSek)
        case .api:
            return try await rufeDirektApi(apiKey: apiKey, systemPrompt: systemPrompt, userPrompt: userPrompt, jpegs: jpegs, modell: modell, timeoutSek: timeoutSek, gruendlich: gruendlich)
        }
    }

    private func rufeClaudeCli(systemPrompt: String, userPrompt: String, jpegs: [Data], modell: CoachModell, timeoutSek: Double, gruendlich: Bool, teil: (@Sendable (String) -> Void)?) async throws -> String {
        guard let pfad = CliSuche.finde("claude") else { throw CoachFehler.cliNichtGefunden("Claude") }
        var content: [[String: Any]] = [["type": "text", "text": userPrompt]]
        content.insert(contentsOf: jpegs.map { ["type": "image", "source": ["type": "base64", "media_type": "image/jpeg", "data": $0.base64EncodedString()]] }, at: 0)
        let payload: [String: Any] = ["type": "user", "message": ["role": "user", "content": content]]
        let inputData = try JSONSerialization.data(withJSONObject: payload) + Data([0x0A])
        let args = Self.claudeArgumente(systemPrompt: systemPrompt, modell: modell, teilweise: teil != nil, gruendlich: gruendlich)
        let sammler = teil.map { StreamSammler(melde: $0) }
        let stueck = sammler.map { s in { (d: Data) in s.nimm(d) } }
        let stdout = try await starteProzess(pfad: pfad, args: args, stdinData: inputData, removeKeys: ["ANTHROPIC_API_KEY"], timeoutSek: timeoutSek, stueck: stueck)
        return Self.extrahiereStreamAntwort(stdout)
    }

    static func claudeArgumente(systemPrompt: String, modell: CoachModell, teilweise: Bool, gruendlich: Bool = false, aufwand: String? = nil) -> [String] {
        [
            "-p", "--model", modell.cliName,
            "--setting-sources", "", "--strict-mcp-config",
            "--system-prompt", systemPrompt,
            "--input-format", "stream-json", "--output-format", "stream-json",
            "--verbose", "--tools", "", "--no-session-persistence", "--effort", aufwand ?? (gruendlich ? "high" : modell.effort)
        ] + (teilweise ? ["--include-partial-messages"] : [])
    }

    private static func umgebung(ohne schluessel: [String]) -> [String: String] {
        var env = ProcessInfo.processInfo.environment
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        env["PATH"] = "\(home)/.local/bin:/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin" + (env["PATH"].map { ":\($0)" } ?? "")
        for k in schluessel { env.removeValue(forKey: k) }
        return env
    }

    func vorwaermen(modell: CoachModell, plan: Plan, sprache: Sprache, rang: Rang = .ohne, stil: CoachStil = .normal) {
        guard let pfad = CliSuche.finde("claude") else { return }
        let args = Self.claudeArgumente(systemPrompt: Self.baueSitzungsPrompt(plan: plan, sprache: sprache, rang: rang, stil: stil), modell: modell, teilweise: true)
        if let s = sitzung, s.args == args, s.brauchbar { return }
        kaltstellen()
        guard let s = try? CoachSitzung(pfad: pfad, args: args, umgebung: Self.umgebung(ohne: ["ANTHROPIC_API_KEY"])) else { return }
        sitzung = s
        Task { _ = try? await s.frage("START", timeoutSek: 15) }
    }

    func kaltstellen() {
        sitzung?.beende()
        sitzung = nil
    }

    func waermeMitspieler(modell: CoachModell, system: String) { _ = mitspielersitzung(modell, system) }

    private func mitspielersitzung(_ modell: CoachModell, _ system: String) -> CoachSitzung? {
        guard let pfad = CliSuche.finde("claude") else { return nil }
        let args = Self.claudeArgumente(systemPrompt: system, modell: modell, teilweise: true, aufwand: "medium")
        if let s = sitzung, s.args == args, s.brauchbar { return s }
        kaltstellen()
        guard let s = try? CoachSitzung(pfad: pfad, args: args, umgebung: Self.umgebung(ohne: ["ANTHROPIC_API_KEY"]), hoechstens: Mitspieler.fragen) else { return nil }
        sitzung = s
        Task { _ = try? await s.frage("START", timeoutSek: 15) }
        return s
    }

    func frageMitspieler(anbieter: AboAnbieter, modell: CoachModell, apiKey: String, system: String, lage: String) async throws -> String {
        try Task.checkCancellation()
        guard anbieter == .claude, let s = mitspielersitzung(modell, system) else {
            return try await frage(anbieter: anbieter, modell: modell, apiKey: apiKey, systemPrompt: system, userPrompt: lage, jpegs: [], timeoutSek: Mitspieler.zeitlimit)
        }
        do {
            return try await s.frage(lage, timeoutSek: Mitspieler.zeitlimit)
        } catch let fehler as CoachFehler {
            s.beende()
            if sitzung === s { sitzung = nil }
            throw fehler
        }
    }

    static func codexArgumente(bilder: [String], gruendlich: Bool = false) -> [String] {
        ["exec", "--skip-git-repo-check"] + (gruendlich ? ["-c", "model_reasoning_effort=\"high\""] : []) + bilder.flatMap { ["-i", $0] } + ["--", "-"]
    }

    private func rufeCodexCli(systemPrompt: String, userPrompt: String, jpegs: [Data], timeoutSek: Double, gruendlich: Bool) async throws -> String {
        guard let pfad = CliSuche.finde("codex") else { throw CoachFehler.cliNichtGefunden("Codex (ChatGPT)") }
        return try await mitArbeitsordner { ordner in
            let bilder = try Self.schreibe(jpegs, in: ordner)
            let prompt = Data("\(systemPrompt)\n\n\(userPrompt)".utf8)
            return try await starteProzess(pfad: pfad, args: Self.codexArgumente(bilder: bilder.map(\.path), gruendlich: gruendlich), stdinData: prompt, removeKeys: ["OPENAI_API_KEY"], timeoutSek: timeoutSek, ordner: ordner)
        }
    }

    private func rufeGeminiCli(systemPrompt: String, userPrompt: String, jpegs: [Data], timeoutSek: Double) async throws -> String {
        guard let pfad = CliSuche.finde("gemini") else { throw CoachFehler.cliNichtGefunden("Gemini") }
        return try await mitArbeitsordner { ordner in
            let bilder = try Self.schreibe(jpegs, in: ordner)
            let bildHinweis = bilder.isEmpty ? "" : "Analysiere \(bilder.map { "@\($0.lastPathComponent)" }.joined(separator: " "))\n"
            return try await starteProzess(pfad: pfad, args: ["-p", "\(systemPrompt)\n\n\(bildHinweis)\(userPrompt)"], stdinData: nil, removeKeys: ["GEMINI_API_KEY"], timeoutSek: timeoutSek, ordner: ordner)
        }
    }

    private static func schreibe(_ jpegs: [Data], in ordner: URL) throws -> [URL] {
        try jpegs.enumerated().map { i, d in
            let ziel = ordner.appending(path: "board\(i + 1).jpg")
            try d.write(to: ziel)
            return ziel
        }
    }

    private func mitArbeitsordner(_ arbeit: (URL) async throws -> String) async throws -> String {
        let ordner = FileManager.default.temporaryDirectory.appending(path: "tft-coach-\(UUID().uuidString)", directoryHint: .isDirectory)
        try FileManager.default.createDirectory(at: ordner, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: ordner) }
        return try await arbeit(ordner)
    }

    private func rufeDirektApi(apiKey: String, systemPrompt: String, userPrompt: String, jpegs: [Data], modell: CoachModell, timeoutSek: Double, gruendlich: Bool) async throws -> String {
        let key = apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !key.isEmpty else { throw CoachFehler.apiKeyFehlt }
        let (req, lesen) = try Self.baueApiAnfrage(key: key, systemPrompt: systemPrompt, userPrompt: userPrompt, jpegs: jpegs, modell: modell, timeoutSek: timeoutSek, gruendlich: gruendlich)
        let data: Data, resp: URLResponse
        do {
            (data, resp) = try await URLSession.shared.data(for: req)
        } catch let fehler as URLError where fehler.code == .timedOut {
            throw CoachFehler.zeitueberschreitung(timeoutSek)
        } catch let fehler as URLError where fehler.code == .cancelled {
            throw CancellationError()
        }
        if let http = resp as? HTTPURLResponse, http.statusCode >= 400 {
            let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
            let meldung = (obj?["error"] as? [String: Any])?["message"] as? String ?? ""
            throw CoachFehler.prozessFehler("HTTP \(http.statusCode) \(meldung.prefix(100))".trimmingCharacters(in: .whitespaces))
        }
        guard let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            throw CoachFehler.antwortUnlesbar(String(data: data, encoding: .utf8) ?? "")
        }
        return try lesen(obj)
    }

    static func baueApiAnfrage(key: String, systemPrompt: String, userPrompt: String, jpegs: [Data], modell: CoachModell, timeoutSek: Double, gruendlich: Bool = false) throws -> (URLRequest, ([String: Any]) throws -> String) {
        let url: String
        var kopf: [String: String] = ["content-type": "application/json"]
        let body: [String: Any]
        let lesen: ([String: Any]) throws -> String

        if key.hasPrefix("sk-ant-") {
            url = "https://api.anthropic.com/v1/messages"
            kopf["x-api-key"] = key
            kopf["anthropic-version"] = "2023-06-01"
            var content: [[String: Any]] = [["type": "text", "text": userPrompt]]
            content.insert(contentsOf: jpegs.map { ["type": "image", "source": ["type": "base64", "media_type": "image/jpeg", "data": $0.base64EncodedString()]] }, at: 0)
            body = [
                "model": modell.apiName,
                "max_tokens": gruendlich || jpegs.isEmpty ? 32000 : 4000,
                "output_config": ["effort": gruendlich ? "high" : modell.effort],
                "system": [["type": "text", "text": systemPrompt, "cache_control": ["type": "ephemeral"]]],
                "messages": [["role": "user", "content": content]]
            ]
            lesen = leseAnthropic
        } else if key.hasPrefix("AIza") {
            url = "https://generativelanguage.googleapis.com/v1beta/models/\(gruendlich ? "gemini-3.1-pro-preview" : "gemini-3.5-flash-lite"):generateContent"
            kopf["x-goog-api-key"] = key
            var parts: [[String: Any]] = [["text": "\(systemPrompt)\n\n\(userPrompt)"]]
            parts.insert(contentsOf: jpegs.map { ["inline_data": ["mime_type": "image/jpeg", "data": $0.base64EncodedString()]] }, at: 0)
            body = gruendlich ? ["contents": [["parts": parts]], "generationConfig": ["thinkingConfig": ["thinkingLevel": "high"]]] : ["contents": [["parts": parts]]]
            lesen = leseGemini
        } else {
            url = "https://api.openai.com/v1/chat/completions"
            kopf["Authorization"] = "Bearer \(key)"
            var content: [[String: Any]] = [["type": "text", "text": userPrompt]]
            content.insert(contentsOf: jpegs.map { ["type": "image_url", "image_url": ["url": "data:image/jpeg;base64,\($0.base64EncodedString())"]] }, at: 0)
            body = [
                "model": gruendlich ? "gpt-6-sol" : "gpt-6-luna",
                "reasoning_effort": gruendlich ? "high" : "low",
                "messages": [
                    ["role": "system", "content": systemPrompt],
                    ["role": "user", "content": content]
                ]
            ]
            lesen = leseOpenAi
        }

        var req = URLRequest(url: URL(string: url)!)
        req.httpMethod = "POST"
        req.timeoutInterval = timeoutSek
        for (k, v) in kopf { req.setValue(v, forHTTPHeaderField: k) }
        req.httpBody = try JSONSerialization.data(withJSONObject: body)
        return (req, lesen)
    }

    static func leseAnthropic(_ obj: [String: Any]) throws -> String {
        switch obj["stop_reason"] as? String {
        case "max_tokens": throw CoachFehler.antwortAbgeschnitten
        case "refusal": throw CoachFehler.abgelehnt
        default: break
        }
        let texte = (obj["content"] as? [[String: Any]] ?? []).filter { $0["type"] as? String == "text" }.compactMap { $0["text"] as? String }
        return try nichtLeer(texte.joined(), obj)
    }

    static func leseGemini(_ obj: [String: Any]) throws -> String {
        let kandidat = (obj["candidates"] as? [[String: Any]])?.first
        if kandidat?["finishReason"] as? String == "MAX_TOKENS" { throw CoachFehler.antwortAbgeschnitten }
        let parts = (kandidat?["content"] as? [String: Any])?["parts"] as? [[String: Any]] ?? []
        return try nichtLeer(parts.filter { $0["thought"] as? Bool != true }.compactMap { $0["text"] as? String }.joined(), obj)
    }

    static func leseOpenAi(_ obj: [String: Any]) throws -> String {
        let wahl = (obj["choices"] as? [[String: Any]])?.first
        if wahl?["finish_reason"] as? String == "length" { throw CoachFehler.antwortAbgeschnitten }
        return try nichtLeer((wahl?["message"] as? [String: Any])?["content"] as? String ?? "", obj)
    }

    private static func nichtLeer(_ text: String, _ obj: [String: Any]) throws -> String {
        if text.isEmpty { throw CoachFehler.antwortUnlesbar(obj.keys.sorted().joined(separator: ", ")) }
        return text
    }

    private func starte(pfad: String, args: [String], mitEingabe: Bool, removeKeys: [String], ordner: URL) throws -> Lauf {
        let lauf = Lauf(prozess: Process())
        let p = lauf.prozess
        p.executableURL = URL(filePath: pfad)
        p.currentDirectoryURL = ordner
        p.arguments = args

        p.environment = Self.umgebung(ohne: removeKeys)

        p.standardInput = mitEingabe ? lauf.eingabe : FileHandle.nullDevice
        p.standardOutput = lauf.ausgabe
        p.standardError = lauf.fehler
        _ = fcntl(lauf.eingabe.fileHandleForWriting.fileDescriptor, F_SETFD, FD_CLOEXEC)
        try p.run()
        return lauf
    }

    private func starteProzess(pfad: String, args: [String], stdinData: Data?, removeKeys: [String], timeoutSek: Double, ordner: URL = URL(filePath: "/tmp"), stueck: ((Data) -> Void)? = nil) async throws -> String {
        try Task.checkCancellation()
        let lauf = try starte(pfad: pfad, args: args, mitEingabe: stdinData != nil, removeKeys: removeKeys, ordner: ordner)
        return try await fuehreAus(lauf, stdinData: stdinData, timeoutSek: timeoutSek, stueck: stueck)
    }

    private func fuehreAus(_ lauf: Lauf, stdinData: Data?, timeoutSek: Double, stueck: ((Data) -> Void)?) async throws -> String {
        let p = lauf.prozess
        let stdinPipe = lauf.eingabe, stdoutPipe = lauf.ausgabe, stderrPipe = lauf.fehler
        laufenderProzess = p
        defer { if laufenderProzess === p { laufenderProzess = nil } }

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
                    abschliessen(.failure(CoachFehler.zeitueberschreitung(timeoutSek)))
                }

                if let inputData = stdinData {
                    DispatchQueue.global(qos: .userInitiated).async {
                        let ende = stdinPipe.fileHandleForWriting
                        _ = fcntl(ende.fileDescriptor, F_SETNOSIGPIPE, 1)
                        try? ende.write(contentsOf: inputData)
                        try? ende.close()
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
                    var outData = Data()
                    while true {
                        let neu = stdoutPipe.fileHandleForReading.availableData
                        if neu.isEmpty { break }
                        outData.append(neu)
                        stueck?(neu)
                    }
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
        var quelle: String? = nil
        var zusatz = ""
    }

    static let anzahl = 6

    func aktualisiereMeta(anbieter: AboAnbieter, modell: CoachModell, apiKey: String, sprache: Sprache, rang: Rang = .ohne, fest: [String] = Akademie.standard, fortschritt: @Sendable (String) -> Void) async throws -> Plan {
        fortschritt(L("Lade aktuelle Comps von TFTAcademy…", "Fetching current comps from TFTAcademy…", sprache))
        async let seiteA = ladeOderLeer(Akademie.seite)
        async let seiteB = ladeOderLeer("https://tft.build/comps/")
        async let seiteC = ladeOderLeer("https://tft.build/champions/")
        let (akademieHtml, indexHtml, championHtml) = await (seiteA, seiteB, seiteC)
        try Task.checkCancellation()
        var slugs = Self.extrahiereTopSlugs(aus: indexHtml, maxAnzahl: 100)
        let ordner = indexHtml.firstMatch(of: /src="([^"]*\/champions)\/da_[^"]+\.webp/).map { String($0.1) } ?? ""
        var champions = Akademie.liesChampions(championHtml, bildOrdner: ordner)
        for u in Daten.standardPlan.comps.flatMap({ $0.board + $0.phasen.flatMap(\.board) }) + Daten.alteUnits where champions[u.bild] == nil {
            champions[u.bild] = Champion(name: u.name, kosten: u.kosten, bildpfad: "")
        }
        let (stand, gelesen) = Akademie.lies(akademieHtml, champions: Set(champions.keys))
        let guides = Akademie.waehle(gelesen, fest: fest, anzahl: Self.anzahl)
        let akademie = guides.count >= 3
        let quelle = akademie ? "TFTAcademy" : "tft.build"
        guard akademie || !slugs.isEmpty else {
            throw CoachFehler.metaQuelleFehlgeschlagen(L("Weder TFTAcademy noch tft.build erreichbar. Der bisherige Plan bleibt.", "Neither TFTAcademy nor tft.build can be reached. Your current plan stays.", sprache))
        }

        var gesucht = guides.map { g in (slug: g.slug, traeger: g.traeger.map(\.key), board: Set(g.final.map(\.key))) }
        if !akademie {
            gesucht = fest.compactMap { f in
                (Daten.alterPlan.comps + Daten.standardPlan.comps).first { $0.quelle == f }.map { (slug: f, traeger: $0.items.map(\.unit.bild), board: Set($0.board.map(\.bild))) }
            }
        }
        let passend = slugs.filter { s in gesucht.contains { $0.traeger.contains(String(s.split(separator: "-").last ?? "")) } }
        var gesehen = Set<String>()
        slugs = Array(((akademie ? [] : Array(slugs.prefix(Self.anzahl))) + passend).filter { gesehen.insert($0).inserted }.prefix(16))

        fortschritt(akademie
            ? L("Lese \(guides.count) Comps von TFTAcademy, Patch \(stand)…", "Reading \(guides.count) comps from TFTAcademy, patch \(stand)…", sprache)
            : L("TFTAcademy ist nicht lesbar, nehme tft.build…", "TFTAcademy cannot be read, using tft.build…", sprache))
        var alleBilder: [String: String] = [:]
        var alleKosten: [String: Int] = [:]
        for (k, c) in champions {
            alleKosten[k] = c.kosten
            if !c.bildpfad.isEmpty, !ordner.isEmpty { alleBilder["\(k).webp"] = c.bildpfad }
        }
        let ladend = slugs.map { s in Task { await self.ladeOderLeer("https://tft.build/comps/\(s)/") } }
        var gebaut: [RohComp] = []
        for (s, l) in zip(slugs, ladend) {
            if let rc = Self.parseCompSeite(slug: s, html: await l.value) { gebaut.append(rc) }
        }
        for rc in gebaut {
            for (k, v) in rc.bildUrls { alleBilder[k] = v }
            for (k, v) in rc.kosten { alleKosten[k] = v }
        }
        func partner(_ board: Set<String>) -> RohComp? {
            let w = gebaut.map { r -> (RohComp, Double) in
                let b = Set(r.board.map(Self.key))
                return (r, Double(board.intersection(b).count) / Double(max(1, board.union(b).count)))
            }
            return w.filter { $0.1 >= 0.6 }.max { $0.1 < $1.1 }?.0
        }
        var rohComps: [RohComp]
        if akademie {
            rohComps = guides.map { g in Self.ausAkademie(g, champions, partner(Set(g.final.map(\.key)))) }
        } else {
            var feste: [String: String] = [:]
            for g in gesucht { if let p = partner(g.board), feste[p.slug] == nil { feste[p.slug] = g.slug } }
            rohComps = gebaut.enumerated().filter { $0.offset < Self.anzahl || feste[$0.element.slug] != nil }.map { e in
                var r = e.element
                r.quelle = feste[r.slug]
                return r
            }
        }
        var gebraucht = Set<String>()
        for r in rohComps {
            gebraucht.formUnion(r.hex.map { "\($0.bild).webp" })
            gebraucht.formUnion(r.bildUrls.keys)
        }
        for g in guides { gebraucht.formUnion((g.frueh.map(\.key) + g.spaet).map { "\($0).webp" }) }
        alleBilder = alleBilder.filter { gebraucht.contains($0.key) }
        guard rohComps.count >= 3 else {
            throw CoachFehler.metaQuelleFehlgeschlagen(L("Zu wenige gültige Comp-Seiten geladen.", "Too few valid comp pages loaded.", sprache))
        }

        let patch = akademie && !stand.isEmpty ? stand : rohComps.first(where: { !$0.patch.isEmpty })?.patch ?? Daten.alterPlan.patch
        fortschritt(L("KI-Agent (\(anbieter.kurz)) erstellt Spielpläne & Pivot-Regeln für Patch \(patch)…", "AI agent (\(anbieter.kurz)) is building game plans & pivot rules for patch \(patch)…", sprache))

        let uebersicht = rohComps.enumerated().map { idx, r in
            let hexStr = r.hex.map { "\($0.name)(r\($0.row)c\($0.col),\($0.rolle),\($0.kosten) Kosten,\($0.sterne ?? 2) Sterne)" }.joined(separator: ", ")
            let kitStr = r.kits.map { "\($0.unit.name): \($0.items.map(\.name).joined(separator: "+"))" }.joined(separator: " | ")
            return "[\(idx)] slug=\(r.slug) | \(r.titel) | avg=\(r.avgPlace.isEmpty ? "unbekannt" : r.avgPlace)\(r.zusatz) | Board: \(r.board.joined(separator: ", ")) | Hex: \(hexStr) | Items: \(kitStr)"
        }.joined(separator: "\n")

        let sysPrompt = Self.baueMetaPrompt(patch: patch, rang: rang, kuerzel: Self.bekannteItems(rohComps.flatMap(\.kits)).values.map(\.name).sorted(), quelle: quelle, pflicht: rohComps.filter { $0.quelle.map(fest.contains) ?? false }.map(\.slug))
        let antwort = try await coach.fuehreTextPromptAus(
            anbieter: anbieter,
            modell: modell,
            apiKey: apiKey,
            systemPrompt: sysPrompt,
            userPrompt: "Aktuelle Top-Comps Patch \(patch):\n\(uebersicht)",
            timeoutSek: 600
        )
        return try await uebernimm(antwort, rohComps: rohComps, patch: patch, alleBilder: alleBilder, alleKosten: alleKosten, quelle: quelle, fest: fest, sprache: sprache, fortschritt: fortschritt)
    }

    private func ladeOderLeer(_ url: String) async -> String { (try? await ladeHtml(url)) ?? "" }

    private static func ausAkademie(_ g: AkademieComp, _ champions: [String: Champion], _ partner: RohComp?) -> RohComp {
        func name(_ k: String) -> String { champions[k]?.name ?? k }
        func items(_ bilder: [String]) -> [ItemInfo] { bilder.compactMap { ItemBuch.nach[$0]?.info } }
        func unit(_ u: AkademieUnit) -> String { name(u.key) + (items(u.items).isEmpty ? "" : "(\(items(u.items).map(\.name).joined(separator: "+")))") }
        let traeger = Set(g.traeger.map(\.key))
        let plaetze = Dictionary((partner?.hex ?? []).map { ($0.bild, $0) }, uniquingKeysWith: { a, _ in a })
        let hex = g.final.map { u in
            let p = plaetze[u.key]
            let rolle = p?.rolle ?? (u.key == g.haupt ? "carry" : u.reihe <= 1 ? "tank" : traeger.contains(u.key) ? "carry" : "support")
            return HexPlatz(name: name(u.key), bild: u.key, kosten: champions[u.key]?.kosten ?? 1, row: p?.row ?? u.reihe, col: p?.col ?? u.spalte, rolle: rolle, sterne: max(u.sterne, p?.sterne ?? 1))
        }
        let kits = g.traeger.map { Kit(unit: UnitInfo(name: name($0.key), bild: $0.key, kosten: champions[$0.key]?.kosten ?? 1), items: items($0.items)) }.filter { !$0.items.isEmpty }
        let zusatz = " | Stufe \(g.stufe) | Stil \(g.stil) | Early: \(g.frueh.map(unit).joined(separator: ", ")) | Karussell: \(items(g.karussell).map(\.name).joined(separator: ", ")) | Später: \(g.spaet.map(name).joined(separator: ", ")) | Hinweise: \(g.tipps)"
        return RohComp(slug: g.slug, titel: g.titel, avgPlace: partner?.avgPlace ?? "", patch: "", board: hex.map(\.name), hex: hex, kits: kits, bildUrls: [:], kosten: [:], quelle: g.slug, zusatz: zusatz)
    }

    static func baueAkademie(_ rawList: [[String: Any]], html: String, fest: [String]) -> [Comp] {
        let champions = Dictionary(Daten.alteUnits.map { ($0.bild, Champion(name: $0.name, kosten: $0.kosten, bildpfad: "")) }, uniquingKeysWith: { a, _ in a })
        let roh = Akademie.waehle(Akademie.lies(html, champions: Set(champions.keys)).comps, fest: fest, anzahl: anzahl).map { ausAkademie($0, champions, nil) }
        return Akademie.mitFesten(baueComps(rawList, rohComps: roh, kosten: champions.mapValues(\.kosten), ids: Daten.ladeChampionIds(), fest: fest), fest: fest, quellen: [Daten.alterPlan, Daten.standardPlan])
    }

    static func bekannteItems(_ kits: [Kit]) -> [String: ItemInfo] {
        var alle: [ItemInfo] = kits.flatMap(\.items)
        for c in Daten.alterPlan.comps {
            alle += c.items.flatMap(\.items)
            if let p = c.itemplan { alle += p.reihenfolge + p.alternativen.flatMap(\.items) }
            for p in c.phasen { alle += (p.halter ?? []).flatMap(\.items) }
        }
        return Dictionary(alle.map { (champKey($0.name), $0) }, uniquingKeysWith: { a, _ in a })
    }

    static func baueMetaPrompt(patch: String, rang: Rang, kuerzel: [String], quelle: String = "TFTAcademy", pflicht: [String] = [], wissen: WissensBasis = Wissen.basis) -> String {
        let z = wissen.zeitlos
        let regeln = z.grundlagen(fuer: rang).map { "- \($0.de)" } + z.regeln.filter { $0.rang?.contains(rang.rawValue) ?? true }.map { r in
            let wann = [r.ab, r.bis].compactMap { $0 }.joined(separator: " bis ")
            let stil = (r.stil ?? []).joined(separator: ", ")
            return "- [\(r.thema)\(wann.isEmpty ? "" : ", \(wann)")\(stil.isEmpty ? "" : ", \(stil)")] \(r.de)"
        }
        return """
        Du bist ein TFT-Meta-Research-Agent. Erzeuge aus den Live-Daten von \(quelle) (Patch \(patch)) für die \(anzahl) besten Comps je einen präzisen Spielplan, in der Reihenfolge der Liste. Der Spieler ist: \(rang.titel(.de)).\(pflicht.isEmpty ? "" : "\nDiese Comps sind Pflicht und müssen dabei sein: \(pflicht.joined(separator: ", ")).")

        GEPRÜFTES WISSEN, DAS UNABHÄNGIG VON SET UND PATCH GILT:
        \(regeln.joined(separator: "\n"))\(Freischalt.block(alleFuer: patch))

        Baue Level-Zeitpunkte, Rollen, Sparen, Item-Halter und Pivots nach diesen Regeln. Champions, Traits, Kosten, Werte und Items kommen nur aus den Live-Daten. Widersprechen sich beide, gelten die Live-Daten.
        Den Stil bestimmen Kosten und Sternziel der Carries, beide stehen je Unit in den Live-Daten: Carry mit 1 Kosten auf 3 Sterne = Reroll auf Level 5, mit 2 Kosten auf 3 Sterne = Reroll auf Level 6, mit 3 Kosten auf 3 Sterne = Reroll auf Level 7, Carry mit 4 oder 5 Kosten = Fast 8. Bei Reroll bleibst du auf diesem Level, rollst über 50 Gold, bis Carry und Tank 3 Sterne haben, und levelst erst danach.
        Steht "Early" in den Daten, ist das das Board für Stage 2 samt Item-Haltern. "Später" sind Units für Level 9 und 10. "Hinweise" sind nur Information: Formuliere eigene, kurze Texte und übernimm keine Sätze.
        Alle Texte schreibst du auf Deutsch und zusätzlich im Feld "en" auf natürlichem Englisch, nie gemischt. "aktion" bleibt immer Sammeln, Leveln oder Rollen.
        Antworte AUSSCHLIESSLICH mit validem JSON ohne Markdown:
        {
          "comps": [
            {
              "slug": "exakter-slug-aus-liste",
              "name": "Kurzer Comp-Name",
              "stil": "Reroll auf Level 5 | Reroll auf Level 6 | Reroll auf Level 7 | Fast 8",
              "start": "Kurzer Start-Hinweis (Items & frühe Units)",
              "pivot": "Konkrete Pivot-Regel auf eine andere Comp aus deiner Liste",
              "pivotKurz": "Kurzform max 38 Zeichen",
              "pivotZu": 1,
              "en": {"name": "...", "stil": "Reroll at level 6 | Reroll at level 7 | Fast 8", "start": "...", "pivot": "...", "pivotKurz": "max 38 characters"},
              "reihenfolge": ["die 5 wichtigsten Items der Comp in Baureihenfolge"],
              "phasen": [
                {"ab": "2-1", "aktion": "Sammeln", "kurz": "Paare sammeln", "ziel": "Kurzes Phasenziel", "en": {"kurz": "Collect pairs", "ziel": "Short phase goal"}, "board": ["Unit1","Unit2","Unit3"], "halter": [{"unit": "wer in dieser Phase Items trägt", "items": ["Item1", "Item2"]}], "itemText": {"de": "Item-Hinweis für diese Phase, max 90 Zeichen", "en": "same in English"}},
                {"ab": "2-5", "aktion": "Leveln", "kurz": "Level 5", "ziel": "...", "en": {"kurz": "Level 5", "ziel": "..."}, "board": [...]},
                {"ab": "3-2", "aktion": "Leveln", "kurz": "Level 6", "ziel": "...", "en": {"kurz": "Level 6", "ziel": "..."}, "board": [...]},
                {"ab": "4-2", "aktion": "Rollen", "kurz": "Level 8, rollen", "ziel": "...", "en": {"kurz": "Level 8, roll", "ziel": "..."}, "board": [...]}
              ]
            }
          ]
        }
        Jede Phase bekommt "halter" und "itemText". Kommt der Carry erst später, trägt vorher eine frühe Unit mit gleichem Schadenstyp seine Items.
        Verwende bei "board" und "halter" nur echte Champion-Namen aus den Live-Daten.
        Ab Level 7 hat das "board" jeder Phase genau so viele Units wie das Level der Phase.
        Ist eine Unit anfangs gesperrt (Liste FREISCHALTUNG oder Live-Daten), steht sie erst auf einem "board", nachdem ein früheres "board" auf dem verlangten Level die Bedingung erfüllt, und das "ziel" jener Phase nennt sie.
        Jede Comp hat höchstens eines von Red Buff, Morellonomicon und Sunfire Cape und mindestens eine Resistenz-Senkung passend zum Schaden: Last Whisper oder Evenshroud gegen Rüstung, Void Staff oder Ionic Spark gegen Magieresistenz.
        Erlaubte Items, exakt so geschrieben: \(kuerzel.joined(separator: ", ")).
        """
    }

    private func uebernimm(_ antwort: String, rohComps: [RohComp], patch: String, alleBilder: [String: String], alleKosten: [String: Int], quelle: String, fest: [String], sprache: Sprache, fortschritt: @Sendable (String) -> Void) async throws -> Plan {
        guard let jsonStr = LiveRat.extrahiereJsonObjekt(aus: antwort),
              let data = jsonStr.data(using: .utf8),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let rawList = root["comps"] as? [[String: Any]],
              !rawList.isEmpty else {
            throw CoachFehler.antwortUnlesbar(antwort)
        }

        fortschritt(L("Lade fehlende Champion-/Item-Icons & baue Team-Codes…", "Downloading missing champion/item icons & building team codes…", sprache))
        let fm = FileManager.default
        try fm.createDirectory(at: Daten.benutzerImgOrdner, withIntermediateDirectories: true)
        for (dateiName, relUrl) in alleBilder {
            let ziel = Daten.benutzerImgOrdner.appending(path: dateiName)
            let bundleUrl = Daten.ordner.appending(path: "img/\(dateiName)")
            guard !Daten.istWebp(ziel), !fm.fileExists(atPath: bundleUrl.path) else { continue }
            if let url = Self.bildUrl(relUrl), let imgData = try? await ladeDaten(url), Daten.istWebp(imgData) {
                try? imgData.write(to: ziel, options: .atomic)
            }
        }

        let bereinigt = Self.baueComps(rawList, rohComps: rohComps, kosten: alleKosten, ids: Daten.ladeChampionIds(), fest: fest)
        guard !bereinigt.isEmpty else {
            throw CoachFehler.metaQuelleFehlgeschlagen(L("Antwort passt zu keiner geladenen Comp, alter Plan bleibt.", "The answer matches none of the loaded comps, keeping the old plan.", sprache))
        }

        let fmt = DateFormatter()
        fmt.dateFormat = "dd.MM.yyyy"
        return Plan(patch: patch, stand: fmt.string(from: Date()), comps: Akademie.mitFesten(bereinigt, fest: fest, quellen: [Daten.alterPlan, Daten.standardPlan]), quelle: quelle)
    }

    static func bildUrl(_ pfad: String) -> String? {
        URL(string: pfad, relativeTo: URL(string: "https://tft.build/"))?.absoluteString
    }

    private static func englisch(_ item: [String: Any], _ feld: String) -> String? {
        guard let en = item["en"] as? [String: Any] else { return nil }
        let t = text(en, feld, "")
        return t.isEmpty ? nil : t
    }

    private static func text(_ item: [String: Any], _ feld: String, _ sonst: String) -> String {
        guard let t = (item[feld] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines), !t.isEmpty else { return sonst }
        return t
    }

    private static func baueComps(_ rawList: [[String: Any]], rohComps: [RohComp], kosten: [String: Int], ids: [String: Int], fest: [String] = []) -> [Comp] {
        func istFest(_ r: RohComp) -> Bool { r.quelle.map(fest.contains) ?? false }
        var frei = max(0, anzahl - rohComps.filter(istFest).count)
        let rohBySlug = Dictionary(rohComps.map { ($0.slug.lowercased(), $0) }, uniquingKeysWith: { a, _ in a })
        var neu: [(quelle: Int, comp: Comp)] = []
        var gesehen = Set<String>()
        func unit(_ n: String) -> UnitInfo {
            let k = key(n)
            return UnitInfo(name: n, bild: k, kosten: kosten[k] ?? 1)
        }
        let itemListe = bekannteItems(rohComps.flatMap(\.kits))
        var championNamen = Set(rohComps.flatMap { $0.board + $0.kits.map(\.unit.name) }.map(champKey))
        championNamen.formUnion(Daten.alteUnits.map(\.bild))
        championNamen.formUnion(kosten.keys)
        func items(_ roh: Any?) -> [ItemInfo] {
            ((roh as? [Any]) ?? []).compactMap { ($0 as? String).flatMap { itemListe[champKey($0)] } }
        }
        func halter(_ roh: Any?) -> [Kit]? {
            let k = ((roh as? [Any]) ?? []).compactMap { e -> Kit? in
                guard let h = e as? [String: Any], let n = h["unit"] as? String, championNamen.contains(champKey(n)) else { return nil }
                let i = Array(items(h["items"]).prefix(3))
                return i.isEmpty ? nil : Kit(unit: unit(n), items: i)
            }
            return k.isEmpty ? nil : Array(k.prefix(3))
        }
        func zwei(_ roh: Any?) -> Zweisprachig? {
            guard let t = roh as? [String: Any], let de = t["de"] as? String, let en = t["en"] as? String, !de.isEmpty, !en.isEmpty else { return nil }
            return Zweisprachig(de: de, en: en)
        }

        for (quelle, item) in rawList.enumerated() {
            let slug = text(item, "slug", "").lowercased()
            guard let roh = rohBySlug[slug], gesehen.insert(slug).inserted else { continue }
            if !istFest(roh) {
                guard frei > 0 else { continue }
                frei -= 1
            }
            let start = text(item, "start", "Starker Early-Board-Start.")
            let boardUnits = roh.board.map(unit)
            let hexByKey = Dictionary(roh.hex.map { ($0.bild, $0) }, uniquingKeysWith: { a, _ in a })

            var phasen: [(ab: Runde, phase: Phase)] = []
            for p in (item["phasen"] as? [[String: Any]]) ?? [] {
                guard let ab = Runde.ausPhase(text(p, "ab", "")) else { continue }
                let namen = ((p["board"] as? [Any])?.compactMap { $0 as? String }).flatMap { $0.isEmpty ? nil : $0 } ?? Array(roh.board.prefix(5))
                let units = namen.map(unit)
                let bekannt = units.compactMap { hexByKey[$0.bild] }
                let rest = units.enumerated().filter { hexByKey[$0.element.bild] == nil }.map { idx, u in
                    HexPlatz(name: u.name, bild: u.bild, kosten: u.kosten, row: idx < 4 ? 0 : 3, col: idx % 7, rolle: idx == 0 ? "carry" : "tank")
                }
                let kurz = text(p, "kurz", ab.text)
                phasen.append((ab, Phase(ab: ab.text, aktion: text(p, "aktion", "Leveln"), kurz: kurz, ziel: text(p, "ziel", kurz), board: units, aufstellung: HexOrdnung.entzerren(bekannt + rest), en: PhasenText(kurz: englisch(p, "kurz"), ziel: englisch(p, "ziel")), halter: halter(p["halter"]), itemText: zwei(p["itemText"]))))
            }
            phasen.sort { $0.ab < $1.ab }
            let plan = phasen.isEmpty
                ? [Phase(ab: "2-1", aktion: "Sammeln", kurz: "Aufbau", ziel: start, board: Array(boardUnits.prefix(4)), aufstellung: HexOrdnung.entzerren(Array(roh.hex.prefix(4))), en: PhasenText(kurz: "Build up", ziel: englisch(item, "start")))]
                : phasen.map(\.phase)

            let codeHex = roh.board.prefix(10).compactMap { ids[key($0)] }.map { String(format: "%03x", $0) }.joined()
            neu.append((quelle, Comp(
                name: text(item, "name", roh.titel),
                stil: text(item, "stil", "Fast 8"),
                start: start,
                pivot: text(item, "pivot", "Bei schlechtem Start auf eine offene Comp wechseln."),
                pivotKurz: text(item, "pivotKurz", "Umkämpft: Ausweich-Comp"),
                schnitt: roh.avgPlace.isEmpty ? "–" : roh.avgPlace,
                code: "02" + codeHex.padding(toLength: 30, withPad: "0", startingAt: 0) + "TFTSet19",
                pivotZu: LiveRat.ganzzahl(item["pivotZu"]) ?? -1,
                board: boardUnits,
                aufstellung: HexOrdnung.entzerren(roh.hex),
                items: roh.kits,
                phasen: plan,
                en: CompText(name: englisch(item, "name"), stil: englisch(item, "stil"), start: englisch(item, "start"), pivot: englisch(item, "pivot"), pivotKurz: englisch(item, "pivotKurz")),
                itemplan: items(item["reihenfolge"]).isEmpty ? nil : ItemPlan(reihenfolge: Array(items(item["reihenfolge"]).prefix(5)), komponenten: [], alternativen: []),
                quelle: roh.quelle
            )))
        }

        return neu.enumerated().map { idx, e in
            let c = e.comp
            let gemeint = neu.firstIndex { $0.quelle == c.pivotZu }
            let ziel = gemeint.flatMap { $0 == idx ? nil : $0 } ?? (idx + 1) % neu.count
            var fertig = c
            fertig.pivotZu = ziel
            return fertig
        }
    }

    static func pruefeAufbau(_ rawList: [[String: Any]], slugs: [String]) -> [Comp] {
        let roh = slugs.map { s in
            let units = ["Olaf", "Taric", "Vayne", "Gnar"]
            let hex = units.map { HexPlatz(name: $0, bild: key($0), kosten: 1, row: 0, col: 2, rolle: "tank") }
            return RohComp(slug: s, titel: s, avgPlace: "4.1", patch: "19.2", board: units, hex: hex, kits: [], bildUrls: [:], kosten: [:])
        }
        return baueComps(rawList, rohComps: roh, kosten: [:], ids: [:])
    }

    private func ladeHtml(_ urlStr: String) async throws -> String {
        let data = try await ladeDaten(urlStr)
        return String(data: data, encoding: .utf8) ?? ""
    }

    private func ladeDaten(_ urlStr: String) async throws -> Data {
        guard let url = URL(string: urlStr) else { throw URLError(.badURL) }
        var req = URLRequest(url: url)
        req.timeoutInterval = 20
        req.setValue("Mozilla/5.0", forHTTPHeaderField: "User-Agent")
        let (data, antwort) = try await URLSession.shared.data(for: req)
        if let http = antwort as? HTTPURLResponse, !(200..<300).contains(http.statusCode) {
            throw CoachFehler.metaQuelleFehlgeschlagen("HTTP \(http.statusCode)")
        }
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
                if kits.count >= 3 { break }
            }
        }
        if kits.isEmpty, let first = board.first {
            let k = key(first)
            kits.append(Kit(unit: UnitInfo(name: first, bild: k, kosten: kosten[k] ?? 1), items: []))
        }

        return RohComp(slug: slug, titel: titel, avgPlace: avg, patch: patch, board: board, hex: hex, kits: kits, bildUrls: bildUrls, kosten: kosten)
    }
}
