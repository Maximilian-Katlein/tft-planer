import Foundation

enum FehlerArt: String, Codable, CaseIterable, Identifiable {
    case wirtschaft, level, rollen, leben, items, board, stellung, pivot
    var id: String { rawValue }

    func titel(_ s: Sprache) -> String {
        switch self {
        case .wirtschaft: L("Gold und Zinsen", "Gold and interest", s)
        case .level: L("Leveln", "Leveling", s)
        case .rollen: L("Rollen", "Rolling", s)
        case .leben: L("Lebenspunkte", "Health", s)
        case .items: "Items"
        case .board: L("Board und Units", "Board and units", s)
        case .stellung: L("Aufstellung", "Positioning", s)
        case .pivot: "Pivot"
        }
    }
}

enum Urheber: String, Codable {
    case spieler, coach
}

struct Fehler: Codable, Hashable {
    let runde: String
    let art: FehlerArt
    let schwere: Int
    let urheber: Urheber
    let was: Zweisprachig
    let besser: Zweisprachig
    let regel: String?
}

struct Staerke: Codable, Hashable {
    let runde: String?
    let text: Zweisprachig
}

struct PartieAnalyse: Codable, Hashable, Identifiable {
    let id: String
    let zeit: Date
    let fazit: Zweisprachig
    let fokus: Zweisprachig
    let staerken: [Staerke]
    let fehler: [Fehler]
}

struct AnalyseAkte: Codable {
    var analysen: [PartieAnalyse] = []
}

struct ArtBilanz: Hashable, Identifiable {
    let art: FehlerArt
    let jetzt: Int
    let vorher: Int
    var id: String { art.rawValue }
}

@MainActor final class AnalyseSpeicher: ObservableObject {
    static let takt = 5
    @Published private(set) var akte = AnalyseAkte()
    @Published var laufend: String?
    @Published var fehler: [String: String] = [:]
    private var versuche: [String: (zahl: Int, zuletzt: Date)] = [:]
    let ordner: URL

    init(ordner: URL) {
        self.ordner = ordner
        guard let d = try? Data(contentsOf: datei) else { return }
        do {
            akte = try JSONDecoder().decode(AnalyseAkte.self, from: d)
        } catch {
            try? FileManager.default.moveItem(at: datei, to: ordner.appending(path: "analysen-defekt-\(Int(Date().timeIntervalSince1970))-\(UUID().uuidString.prefix(6)).json"))
        }
    }

    private var datei: URL { ordner.appending(path: "analysen.json") }
    var beschaeftigt: Bool { laufend != nil }

    func analyse(_ id: String) -> PartieAnalyse? { akte.analysen.first { $0.id == id } }

    func merke(_ a: PartieAnalyse) {
        akte.analysen.removeAll { $0.id == a.id }
        akte.analysen.append(a)
        fertig(a.id)
        sichern()
    }

    func loesche(_ id: String) {
        akte.analysen.removeAll { $0.id == id }
        fehler[id] = nil
        sichern()
    }

    private func fertig(_ id: String) {
        fehler[id] = nil
        versuche[id] = nil
    }

    func gescheitert(_ id: String, _ text: String, jetzt: Date = Date()) {
        fehler[id] = text
        versuche[id] = ((versuche[id]?.zahl ?? 0) + 1, jetzt)
    }

    func darf(_ id: String, jetzt: Date = Date()) -> Bool {
        guard let v = versuche[id] else { return true }
        return v.zahl < 3 && jetzt.timeIntervalSince(v.zuletzt) > 600
    }

    func faellig(_ partien: PartienSpeicher, _ rekorder: Rekorder, ab: Date = .distantPast, jetzt: Date = Date()) -> Partie? {
        guard !partien.laeuft else { return nil }
        return partien.partien.enumerated().reversed().first { i, p in
            let beendet = p.platz != nil || i > 0 || jetzt.timeIntervalSince(p.ende) > 15 * 60
            return beendet && p.ende > ab && jetzt.timeIntervalSince(p.ende) < 7 * 86400 && analyse(p.id) == nil && darf(p.id, jetzt: jetzt) && rekorder.lade(p.id)?.reicht == true
        }?.element
    }

    var bilanz: [ArtBilanz] {
        let l = akte.analysen.sorted { $0.zeit < $1.zeit }
        let jetzt = l.suffix(Self.takt), vorher = l.dropLast(Self.takt).suffix(Self.takt)
        func zahl(_ a: some Sequence<PartieAnalyse>, _ art: FehlerArt) -> Int { a.filter { $0.fehler.contains { $0.art == art && $0.urheber == .spieler } }.count }
        return FehlerArt.allCases.map { ArtBilanz(art: $0, jetzt: zahl(jetzt, $0), vorher: zahl(vorher, $0)) }.filter { $0.jetzt + $0.vorher > 0 }.sorted { ($0.jetzt, $0.vorher) > ($1.jetzt, $1.vorher) }
    }

    private func sichern() {
        try? FileManager.default.createDirectory(at: ordner, withIntermediateDirectories: true)
        try? JSONEncoder().encode(akte).write(to: datei, options: .atomic)
    }
}

enum Auswertung {
    private static func kurz(_ s: String, _ n: Int) -> String { String(s.replacingOccurrences(of: "\n", with: " ").prefix(n)) }

    static func zeile(_ m: Mitschnitt, _ i: Int) -> String {
        let n = m.runden[i]
        func spanne(_ a: Int?, _ b: Int?) -> String { a == nil && b == nil ? "?" : a == b || a == nil || b == nil ? "\(b ?? a!)" : "\(a!)→\(b!)" }
        var t = ["\(n.id) | \(n.comp.name)", "Level \(spanne(n.levelStart, n.level))", "Gold \(spanne(n.goldStart, n.goldEnde))", "HP \(n.hp.map(String.init) ?? "?")"]
        if let s = n.serie, abs(s) >= 2 { t.append(s > 0 ? "Siegesserie \(s)" : "Niederlagenserie \(-s)") }
        if n.shopGelesen { t.append("Rolls \(n.rolls)") }
        if !n.gekauft.isEmpty { t.append("gekauft \(n.gekauft.joined(separator: ", "))") }
        if !n.traeger.isEmpty { t.append("Items \(n.traeger.map { "\($0.unit ?? "?"): \($0.items.joined(separator: "+"))" }.joined(separator: "; "))") }
        if !n.lager.isEmpty { t.append("Item-Bank \(n.lager.joined(separator: ", "))") }
        if !n.fehlt.isEmpty { t.append("fehlt im Zielboard \(n.fehlt.joined(separator: ", "))") }
        if let r = n.raete.last {
            let gefolgt = m.befolgt(i).map { $0 ? "befolgt" : "nicht befolgt" } ?? "Befolgung unklar"
            t.append("Coach \(r.aktion)\(r.gold.map { " bei \($0) Gold" } ?? ""): \(kurz(r.schritt ?? "", 40)). \(kurz(r.empfehlung, 170))\(r.kaufen.isEmpty ? "" : " Kaufen: \(r.kaufen.joined(separator: ", ")).")\(r.pivot.map { " Pivot auf \($0)." } ?? "") (\(gefolgt))")
        }
        return t.joined(separator: " | ")
    }

    private static func regeln(_ wissen: WissensBasis, _ rang: Rang) -> String {
        let g = wissen.grundlagen(fuer: rang).map { "- \($0.de)" }
        let r = wissen.regeln.filter { $0.rang?.contains(rang.rawValue) ?? true }.map { r in
            let wann = [r.ab, r.bis].compactMap { $0 }.joined(separator: " bis ")
            return "- \(r.id)\(wann.isEmpty ? "" : " [\(wann)]")\(r.stil.map { " [\($0.joined(separator: ", "))]" } ?? ""): \(r.de)"
        }
        return (g + r).joined(separator: "\n")
    }

    static func partiePrompt(plan: Plan, wissen basis: WissensBasis = Wissen.basis, rang: Rang) -> String {
        """
        Du bist ein erfahrener TFT-Analysecoach. Du bekommst den Mitschnitt einer beendeten Partie (Set 19, Patch \(plan.patch)) und findest die Entscheidungen, die den Spieler am meisten gekostet haben. Rang des Spielers: \(rang.titel(.de)).

        MASSSTAB, Regeln mit Kennung:
        \(regeln(basis.passend(zu: plan.patch), rang))

        SO LIEST DU DEN MITSCHNITT:
        - Eine Zeile je Runde. „Gold 34→12“ ist Anfang und Ende der Runde. Rolls, Käufe, Gold, Level und Items hat die App vom Bildschirm gelesen, einzelne Werte können fehlen oder falsch sein. „?“ heißt nicht gelesen.
        - „Coach“ ist der Rat, den der Live-Coach in dieser Runde gab, mit der Messung, ob der Spieler ihm gefolgt ist.
        - Gegner und Kämpfe siehst du nur in Kampfbildern. Fehlen sie oder ist etwas nicht klar zu erkennen, behaupte nichts darüber.
        - Fehlt ein Bild oder ist es nicht zu erkennen, werte nur den Mitschnitt. Schreib nie über fehlende, schwarze oder unlesbare Bilder und auch nicht, dass du etwas nicht prüfen konntest.
        - Prüfe in den Bildern Aufstellung, Itemträger, Boardstärke und Bank. Ein Bild ist ein Augenblick, kein ganzer Kampf.

        ARBEITSWEISE:
        1. Geh die Partie Runde für Runde durch und vergleiche jede Entscheidung mit den Regeln, die für diese Runde, dieses Level und diese Comp gelten.
        2. Nenne nur Fehler, die du mit Werten aus dem Mitschnitt oder klar aus einem Bild belegen kannst. Ein einzelner unplausibler Wert ist kein Beleg. Lieber zwei sichere Fehler als fünf vermutete.
        3. Trenne die Ursache: Hat der Spieler gegen einen guten Rat oder ohne Rat falsch entschieden, ist der urheber "spieler". War der Rat selbst falsch, zu spät oder fehlte ein wichtiger Hinweis, ist der urheber "coach".
        4. schwere: 3 hat wahrscheinlich Plätze gekostet, 2 spürbar, 1 klein. Der teuerste Fehler steht zuerst.
        5. "besser" nennt die konkrete Handlung für diese Lage mit Runde, Level oder Goldgrenze.
        6. Auch eine gewonnene Partie hat Fehler, und auch eine verlorene hat Stärken. Kein Lob ohne Beleg.
        7. Texte sind kurze, direkte Sätze in der Du-Form ohne Gedankenstriche, auf Deutsch und auf natürlichem Englisch.

        ANTWORTFORMAT, ausschließlich ein valides JSON-Objekt ohne Markdown:
        {
          "fazit": {"de": "höchstens 200 Zeichen: woran die Partie hing", "en": "..."},
          "fokus": {"de": "höchstens 120 Zeichen: die eine Sache für die nächste Partie", "en": "..."},
          "staerken": [{"runde": "3-2" oder null, "text": {"de": "höchstens 140 Zeichen", "en": "..."}}],
          "fehler": [{"runde": "4-2", "art": "\(FehlerArt.allCases.map(\.rawValue).joined(separator: " | "))", "schwere": 3, "urheber": "spieler | coach", "was": {"de": "höchstens 180 Zeichen mit den Werten", "en": "..."}, "besser": {"de": "höchstens 180 Zeichen", "en": "..."}, "regel": "Kennung der Regel" oder null}]
        }
        Höchstens 2 Stärken und 5 Fehler. "runde" ist immer eine Runde aus dem Mitschnitt.
        """
    }

    static func partieText(_ p: Partie, _ m: Mitschnitt, plan: Plan, bilder: String?) -> String {
        let g = m.gefolgt
        var z = ["Ergebnis: \(p.platz.map { "Platz \($0)" } ?? "Platz unbekannt"), letzte Runde \(p.runde.text), \(p.minuten) Minuten", "Gespielte Comps: \(p.comps.map(\.name).joined(separator: " → "))"]
        if g.von > 0 { z.append("Coach-Rat befolgt: \(g.ja) von \(g.von) messbaren Runden") }
        for name in Set(p.comps.map(\.name)).sorted() {
            guard let c = plan.comps.first(where: { $0.name == name }) else { continue }
            z.append("Plan \(c.name) (\(c.stil)): " + c.phasen.map { "\($0.ab) \($0.aktion): \($0.ziel) (Board: \($0.board.map(\.name).joined(separator: ", ")))" }.joined(separator: " | ") + " | Items: " + c.items.map { "\($0.unit.name): \($0.items.map(\.name).joined(separator: ", "))" }.joined(separator: "; "))
        }
        if let bilder { z.append(bilder) }
        z.append("MITSCHNITT:\n" + m.runden.indices.map { zeile(m, $0) }.joined(separator: "\n"))
        return z.joined(separator: "\n")
    }

    private static func objekt(_ antwort: String) -> [String: Any]? {
        LiveRat.extrahiereJsonObjekt(aus: antwort).flatMap { try? JSONSerialization.jsonObject(with: Data($0.utf8)) as? [String: Any] }
    }

    private static func zwei(_ w: Any?, _ max: Int) -> Zweisprachig? {
        guard let o = w as? [String: Any] else { return nil }
        func text(_ k: String) -> String {
            let t = ((o[k] as? String) ?? "").components(separatedBy: .whitespacesAndNewlines).filter { !$0.isEmpty }.joined(separator: " ")
            guard t.count > max else { return t }
            let k = t.prefix(max - 1)
            return (k.lastIndex(of: " ").map { String(k[..<$0]) } ?? String(k)) + "…"
        }
        let de = text("de"), en = text("en")
        guard !de.isEmpty || !en.isEmpty else { return nil }
        return Zweisprachig(de: de.isEmpty ? en : de, en: en.isEmpty ? de : en)
    }

    static func liesPartie(_ antwort: String, partie: String, mitschnitt: Mitschnitt, wissen: WissensBasis = Wissen.basis, jetzt: Date = Date()) -> PartieAnalyse? {
        guard let o = objekt(antwort), let fazit = zwei(o["fazit"], 260), let fokus = zwei(o["fokus"], 170), let roh = o["fehler"] as? [[String: Any]] else { return nil }
        let runden = Set(mitschnitt.runden.map(\.id)), regeln = Set(wissen.regeln.map(\.id))
        func runde(_ w: Any?) -> String? { (w as? String).flatMap(Runde.lesen)?.text }
        let fehler = roh.compactMap { f -> Fehler? in
            guard let r = runde(f["runde"]), runden.contains(r), let art = (f["art"] as? String).flatMap(FehlerArt.init(rawValue:)), let was = zwei(f["was"], 240), let besser = zwei(f["besser"], 240) else { return nil }
            return Fehler(runde: r, art: art, schwere: min(3, max(1, LiveRat.ganzzahl(f["schwere"]) ?? 1)), urheber: (f["urheber"] as? String).flatMap(Urheber.init(rawValue:)) ?? .spieler, was: was, besser: besser, regel: (f["regel"] as? String).flatMap { regeln.contains($0) ? $0 : nil })
        }
        let staerken = ((o["staerken"] as? [[String: Any]]) ?? []).compactMap { s in zwei(s["text"], 190).map { Staerke(runde: runde(s["runde"]).flatMap { runden.contains($0) ? $0 : nil }, text: $0) } }
        return PartieAnalyse(id: partie, zeit: jetzt, fazit: fazit, fokus: fokus, staerken: Array(staerken.prefix(2)), fehler: Array(fehler.prefix(5)))
    }

}

actor AnalyseAgent {
    private let ki = ClaudeCoach()

    func analysiere(_ p: Partie, _ m: Mitschnitt, bilder: AnalyseBilder?, plan: Plan, anbieter: AboAnbieter, apiKey: String, rang: Rang) async throws -> PartieAnalyse {
        let antwort = try await ki.denkeNach(anbieter: anbieter, apiKey: apiKey, systemPrompt: Auswertung.partiePrompt(plan: plan, rang: rang), userPrompt: Auswertung.partieText(p, m, plan: plan, bilder: bilder?.text), jpegs: bilder?.jpegs ?? [])
        guard let a = Auswertung.liesPartie(antwort, partie: p.id, mitschnitt: m) else { throw CoachFehler.antwortUnlesbar(antwort) }
        return a
    }

}
