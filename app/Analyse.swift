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

struct Anweisung: Codable, Hashable, Identifiable {
    let id: String
    let art: FehlerArt
    let urheber: Urheber
    let ab: String?
    let bis: String?
    let level: Bereich?
    let gold: Bereich?
    let hp: Bereich?
    let text: Zweisprachig
    let grund: Zweisprachig
    let belege: [String]
    var aktiv = true

    var regel: Regel {
        Regel(id: id, thema: art.rawValue, ab: ab, bis: bis, level: level, gold: gold, hp: hp, stil: nil, units: nil, prio: 3, sofort: nil, de: text.de, en: text.en, quelle: nil, patch: nil)
    }

    func bedingung(_ s: Sprache) -> String {
        func spanne(_ name: String, _ b: Bereich?) -> String? {
            switch (b?.von, b?.bis) {
            case let (v?, w?): v == w ? "\(name) \(v)" : L("\(name) \(v) bis \(w)", "\(name) \(v) to \(w)", s)
            case let (v?, nil): L("\(name) ab \(v)", "\(name) \(v) or more", s)
            case let (nil, w?): L("\(name) bis \(w)", "\(name) up to \(w)", s)
            default: nil
            }
        }
        let runden: String? = switch (ab, bis) {
        case let (a?, b?): a == b ? a : L("\(a) bis \(b)", "\(a) to \(b)", s)
        case let (a?, nil): L("ab \(a)", "from \(a)", s)
        case let (nil, b?): L("bis \(b)", "until \(b)", s)
        default: nil
        }
        let teile = [runden, spanne("Level", level), spanne("Gold", gold), spanne("HP", hp)].compactMap { $0 }
        return teile.isEmpty ? L("Immer", "Always", s) : teile.joined(separator: ", ")
    }
}

struct Training: Codable, Hashable {
    var zeit: Date
    var anweisungen: [Anweisung]
    var ausgewertet: [String]
}

struct AnalyseAkte: Codable {
    var analysen: [PartieAnalyse] = []
    var training: Training?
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
    @Published var trainiert = false
    @Published var fehler: [String: String] = [:]
    private var versuche: [String: (zahl: Int, zuletzt: Date)] = [:]
    let ordner: URL
    static let trainingId = "training"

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
    var beschaeftigt: Bool { laufend != nil || trainiert }
    var neue: [PartieAnalyse] { akte.analysen.filter { a in !(akte.training?.ausgewertet.contains(a.id) ?? false) } }
    var trainingFaellig: Bool { neue.count >= Self.takt }
    var anweisungen: [Anweisung] { akte.training?.anweisungen ?? [] }

    func analyse(_ id: String) -> PartieAnalyse? { akte.analysen.first { $0.id == id } }

    func merke(_ a: PartieAnalyse) {
        akte.analysen.removeAll { $0.id == a.id }
        akte.analysen.append(a)
        fertig(a.id)
        sichern()
    }

    func merke(_ t: [Anweisung], aus analysen: [PartieAnalyse]) {
        let aus = Set(anweisungen.filter { !$0.aktiv }.map(\.id))
        let neu = t.map { a in
            var a = a
            a.aktiv = !aus.contains(a.id)
            return a
        }
        let bisher = akte.training?.ausgewertet ?? []
        akte.training = Training(zeit: Date(), anweisungen: neu, ausgewertet: bisher + analysen.map(\.id).filter { !bisher.contains($0) })
        fertig(Self.trainingId)
        sichern()
    }

    func schalte(_ id: String, _ an: Bool) {
        guard let i = akte.training?.anweisungen.firstIndex(where: { $0.id == id }) else { return }
        akte.training?.anweisungen[i].aktiv = an
        sichern()
    }

    func vergissAnweisungen() {
        akte.training?.anweisungen = []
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

    static func trainingPrompt(patch: String, wissen basis: WissensBasis = Wissen.basis, rang: Rang) -> String {
        """
        Du bist der Trainer hinter einem TFT-Live-Coach. Der Live-Coach gibt dem Spieler in jeder Runde innerhalb von drei Sekunden einen Rat. Du liest die Analysen der letzten Partien, findest die Fehler, die sich wiederholen, und schreibst dem Live-Coach dafür persönliche Anweisungen. Rang des Spielers: \(rang.titel(.de)).

        MASSSTAB, Regeln mit Kennung (Patch \(patch)):
        \(regeln(basis.passend(zu: patch), rang))

        ARBEITSWEISE:
        1. Eine Anweisung braucht dasselbe Muster in mindestens 2 Partien. Ein Fehler aus nur einer Partie ist Zufall und bekommt keine Anweisung.
        2. Schreib höchstens 6 Anweisungen, die teuersten und häufigsten zuerst. Wenige klare Anweisungen wirken besser als viele.
        3. Jede Anweisung richtet sich an den Live-Coach und sagt, was er in dieser Lage früher, deutlicher oder anders sagen soll, mit Runde, Level oder Goldgrenze. Sie wiederholt keine allgemeine Regel, sondern passt sie auf die Gewohnheit dieses Spielers an.
        4. urheber "spieler": Der Spieler macht den Fehler trotz oder ohne Rat. urheber "coach": Der Rat des Coaches war mehrfach falsch, zu spät oder unvollständig.
        5. Widersprich nie den Regeln. Überleben geht vor Zinsen.
        6. Schränke jede Anweisung mit ab, bis, level, gold und hp auf die Lage ein, in der der Fehler passiert. Nicht nötige Grenzen sind null.
        7. Bisherige Anweisungen: Behalte eine mit derselben id, wenn der Fehler noch vorkommt, und schärfe sie, wenn sie nicht gewirkt hat. Lass sie weg, wenn der Fehler in den neuen Partien nicht mehr auftritt.
        8. Findest du kein Muster, gib eine leere Liste zurück.
        9. Texte sind kurze, direkte Sätze ohne Gedankenstriche, auf Deutsch und auf natürlichem Englisch.

        ANTWORTFORMAT, ausschließlich ein valides JSON-Objekt ohne Markdown:
        {
          "anweisungen": [{
            "id": "kurze-kennung",
            "art": "\(FehlerArt.allCases.map(\.rawValue).joined(separator: " | "))",
            "urheber": "spieler | coach",
            "ab": "3-2" oder null, "bis": "4-1" oder null,
            "level": {"von": 6, "bis": 7} oder null, "gold": {"von": 50, "bis": null} oder null, "hp": {"von": null, "bis": 50} oder null,
            "text": {"de": "höchstens 170 Zeichen: Anweisung an den Coach", "en": "..."},
            "grund": {"de": "höchstens 150 Zeichen in der Du-Form an den Spieler: welche Gewohnheit dahintersteht", "en": "..."},
            "belege": ["P1", "P3"]
          }]
        }
        """
    }

    static func trainingText(_ analysen: [PartieAnalyse], partien: [Partie], mitschnitte: [String: Mitschnitt], bisher: [Anweisung], neue: Set<String>) -> String {
        var z: [String] = []
        if !bisher.isEmpty {
            z.append("BISHERIGE ANWEISUNGEN:\n" + bisher.map { "- \($0.id) (\($0.art.rawValue), \($0.urheber.rawValue), \($0.bedingung(.de))\($0.aktiv ? "" : ", vom Spieler abgeschaltet")): \($0.text.de)" }.joined(separator: "\n"))
        }
        for (i, a) in analysen.enumerated() {
            let p = partien.first { $0.id == a.id }
            let g = mitschnitte[a.id]?.gefolgt
            z.append("P\(i + 1)\(neue.contains(a.id) ? " (neu)" : " (schon früher ausgewertet)"): \(p?.platz.map { "Platz \($0)" } ?? "Platz unbekannt"), \(p?.comps.map(\.name).joined(separator: " → ") ?? "?")\(g.map { $0.von > 0 ? ", Coach-Rat befolgt \($0.ja) von \($0.von)" : "" } ?? "")\nFazit: \(a.fazit.de)\n" + a.fehler.map { "- \($0.runde) [\($0.art.rawValue), Schwere \($0.schwere), \($0.urheber.rawValue)\($0.regel.map { ", Regel \($0)" } ?? "")] \($0.was.de) Besser: \($0.besser.de)" }.joined(separator: "\n"))
        }
        return z.joined(separator: "\n\n")
    }

    static func liesTraining(_ antwort: String, analysen: [PartieAnalyse]) -> [Anweisung]? {
        guard let o = objekt(antwort), let roh = o["anweisungen"] as? [[String: Any]] else { return nil }
        func bereich(_ w: Any?, _ g: ClosedRange<Int>) -> Bereich?? {
            guard let b = w as? [String: Any] else { return .some(nil) }
            let von = LiveRat.ganzzahl(b["von"]), bis = LiveRat.ganzzahl(b["bis"])
            if von == nil && bis == nil { return .some(nil) }
            guard (von ?? g.lowerBound) <= (bis ?? g.upperBound), von.map(g.contains) ?? true, bis.map(g.contains) ?? true else { return nil }
            return Bereich(von: von, bis: bis)
        }
        var ids = Set<String>()
        let alle = roh.compactMap { a -> Anweisung? in
            guard let art = (a["art"] as? String).flatMap(FehlerArt.init(rawValue:)), let text = zwei(a["text"], 220), let grund = zwei(a["grund"], 200),
                  let level = bereich(a["level"], 1...11), let gold = bereich(a["gold"], 0...200), let hp = bereich(a["hp"], 0...100) else { return nil }
            let belege = Set(((a["belege"] as? [String]) ?? []).compactMap { b in Int(b.drop { !$0.isNumber }).flatMap { analysen.indices.contains($0 - 1) ? analysen[$0 - 1].id : nil } })
            guard belege.count >= 2 else { return nil }
            let ab = (a["ab"] as? String).flatMap(Runde.lesen), bis = (a["bis"] as? String).flatMap(Runde.lesen)
            if let ab, let bis, ab > bis { return nil }
            let id = String(((a["id"] as? String) ?? "").lowercased().filter { $0.isLetter || $0.isNumber || $0 == "-" }.prefix(40))
            guard !id.isEmpty, ids.insert(id).inserted else { return nil }
            return Anweisung(id: id, art: art, urheber: (a["urheber"] as? String).flatMap(Urheber.init(rawValue:)) ?? .spieler, ab: ab?.text, bis: bis?.text, level: level, gold: gold, hp: hp, text: text, grund: grund, belege: belege.sorted())
        }
        return Array(alle.prefix(6))
    }

    static func profil(_ a: [Anweisung]) -> String {
        guard !a.isEmpty else { return "" }
        return """
        SPIELERPROFIL (wiederkehrende Fehler aus den letzten Partien dieses Spielers und Korrekturen an deinem eigenen Rat):
        \(a.map { "- [\($0.bedingung(.de))] \($0.text.de)" }.joined(separator: "\n"))
        Nennt die Lage "Persönlich", trifft einer dieser Punkte jetzt zu. Richte schritt und empfehlung dann so aus, dass der Fehler nicht wieder passiert, ohne ihn dem Spieler vorzuhalten. Das Bild, Überleben, Grundwissen und Antwortformat gehen vor.

        """
    }

    static func passend(_ a: [Anweisung], _ lage: SpielLage) -> [Anweisung] {
        a.compactMap { x in Wissen.punkte(x.regel, lage, nurSicher: true).map { (x, $0) } }.sorted { $0.1 > $1.1 }.prefix(2).map(\.0)
    }
}

actor AnalyseAgent {
    private let ki = ClaudeCoach()

    func analysiere(_ p: Partie, _ m: Mitschnitt, bilder: AnalyseBilder?, plan: Plan, anbieter: AboAnbieter, apiKey: String, rang: Rang) async throws -> PartieAnalyse {
        let antwort = try await ki.denkeNach(anbieter: anbieter, apiKey: apiKey, systemPrompt: Auswertung.partiePrompt(plan: plan, rang: rang), userPrompt: Auswertung.partieText(p, m, plan: plan, bilder: bilder?.text), jpegs: bilder?.jpegs ?? [])
        guard let a = Auswertung.liesPartie(antwort, partie: p.id, mitschnitt: m) else { throw CoachFehler.antwortUnlesbar(antwort) }
        return a
    }

    func trainiere(_ analysen: [PartieAnalyse], text: String, patch: String, anbieter: AboAnbieter, apiKey: String, rang: Rang) async throws -> [Anweisung] {
        let antwort = try await ki.denkeNach(anbieter: anbieter, apiKey: apiKey, systemPrompt: Auswertung.trainingPrompt(patch: patch, rang: rang), userPrompt: text, jpegs: [])
        guard let a = Auswertung.liesTraining(antwort, analysen: analysen) else { throw CoachFehler.antwortUnlesbar(antwort) }
        return a
    }
}
