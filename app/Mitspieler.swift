import Foundation

struct MitZug: Hashable {
    var runde: Runde
    var item: String?
    var unit: String?
    var lager: [String]
    var naechste: String?
    var warum: String?

    var wartet: Bool { item == nil }
}

enum Mitspieler {
    static let zeitlimit = 40.0, fragen = 90, vorschlaege = 4, textlaenge = 90, jeRunde = 3
    private static let goldwort = try! NSRegularExpression(pattern: #"\b(spar\w*|roll\w*|level\w*|zins\w*|gold|sav(e|ing)|interest|econ\w*)\b"#, options: .caseInsensitive)

    private static let unitFolge: [String] = schluesselfolge([UInt8]((try? Data(contentsOf: Daten.ordner.appending(path: "strategie.json"))) ?? Data()), in: "units")

    private static func schluesselfolge(_ json: [UInt8], in feld: String) -> [String] {
        var aus: [String] = [], tiefe = 0, imFeld = false, imText = false, flucht = false
        var text: [UInt8] = []
        for z in json {
            if imText {
                if flucht { flucht = false }
                else if z == UInt8(ascii: "\\") { flucht = true; continue }
                else if z == UInt8(ascii: "\"") { imText = false; continue }
                text.append(z)
                continue
            }
            switch z {
            case UInt8(ascii: "\""):
                imText = true
                text.removeAll(keepingCapacity: true)
            case UInt8(ascii: ":"):
                if tiefe == 1 { imFeld = String(decoding: text, as: UTF8.self) == feld }
                else if tiefe == 2 && imFeld { aus.append(String(decoding: text, as: UTF8.self)) }
            case UInt8(ascii: "{"), UInt8(ascii: "["): tiefe += 1
            case UInt8(ascii: "}"), UInt8(ascii: "]"): tiefe -= 1
            default: break
            }
        }
        return aus
    }

    private static func unitName(_ key: String) -> String { Daten.unitOderStart(key)?.name ?? key }
    private static func namen(_ bilder: [String]) -> String { bilder.map(ItemBuch.name).joined(separator: ", ") }
    private static func prozent(_ wert: Double) -> Int { Int((100 * wert).rounded(.toNearestOrEven)) }

    static func system(_ sprache: Sprache, comps liste: [Comp] = Daten.plan.comps, wissen: WissensBasis? = Wissen.basis(fuer: .engine)) -> String {
        let basis = StrategieBasis.basis
        let units = unitFolge.compactMap { k in basis.units[k].map { (key: k, unit: $0) } }.filter { Traits.buch.units[$0.key] != nil && $0.unit.kosten > 0 }
        let rezepte = ItemBuch.alle.filter { $0.aus?.count == 2 && $0.stamm == nil }.map { "\($0.name) = \(ItemBuch.name($0.aus![0])) + \(ItemBuch.name($0.aus![1]))" }.joined(separator: "; ")
        let beste = units.compactMap { u in basis.items[u.key].map { "\(unitName(u.key)): \(namen(Array($0.prefix(5))))" } }.joined(separator: "; ")
        let kosten = Set(units.map(\.unit.kosten)).sorted().map { k in "\(k): \(units.filter { $0.unit.kosten == k }.map(\.unit.name).joined(separator: ", "))" }.joined(separator: "; ")
        let traits = units.map { "\(unitName($0.key)) (\((Traits.buch.units[$0.key] ?? []).joined(separator: ", ")))" }.joined(separator: "; ")
        let comps = liste.map { c in
            "- \(c.name) [\(c.stil)] Board: \(c.board.map(\.name).joined(separator: ", ")). Items: \(c.items.prefix(3).map { k in "\(k.unit.name): \(k.items.map(\.name).joined(separator: ", "))" }.joined(separator: "; "))"
        }.joined(separator: "\n")
        let regeln = ((wissen?.grundlagen ?? []) + (wissen?.denkweise ?? [])).map { "- " + $0.de }.joined(separator: "\n")
        let sprache = sprache == .en ? "English" : "Deutsch"
        return """
        Du spielst Teamfight Tactics Set 19 als Challenger-Spieler mit. Du siehst eine Partie Runde für Runde und behältst deinen Plan über die ganze Partie im Kopf. Du prüfst ihn an jeder neuen Lage und wechselst ihn nur, wenn die Lage es wirklich verlangt.

        AUFGABEN
        Gold und Comp hat der RECHNER entschieden, daran änderst du nichts. Du entscheidest die Items und spielst den nächsten Zug voraus.
        1. Woran gewinnst oder verlierst du diese Partie gerade: HP, Gold, Board-Stärke, Items?
        2. Spiele den Zug des Rechners zwei bis drei Runden weiter: Gold, Level, HP, was wird stärker?
        3. Leite daraus ab, welches Item jetzt auf welche Unit gehört oder welche Teile liegen bleiben, und was du für die nächste Runde vorbereitest.

        GRUNDLAGEN
        \(regeln)
        - Zinsen: 1 Gold je 10 Gold, höchstens 5. XP: 4 Gold für 4 XP, 2 XP kommen je Runde von selbst.

        ITEMS
        - Plane alle Items als Ganzes. Zuerst drei Items für den Haupt-Carry, dann der Haupttank, erst danach andere.
        - Ein Item gehört auf eine Unit, die es bis zum Schluss trägt, oder auf einen Platzhalter mit derselben Rolle und Schadensart, der später verkauft wird. Verkaufte Units geben ihre Items zurück.
        - AP-Items nie auf AD-Units, Schadensitems nie auf Tanks, Tankitems nie auf Carries.
        - Bevor du etwas baust: Braucht der Carry eine der Komponenten für eines seiner drei Items? Dann baue das nur, wenn die Komponente doppelt da ist oder du mit den HP in Not bist.
        - Früh ein gutes Item anzulegen spart HP. Ab vier losen Komponenten wird gebaut.
        - Ins fertige Team gehören genau ein Antiheal (Red Buff, Morellonomicon oder Sunfire Cape) und eine Senkung von Rüstung oder Magieresistenz passend zum Schaden.
        - Der RECHNER nennt Bauten nach Häufigkeit bei starken Spielern. Er kennt den Zusammenhang nicht, den prüfst du.

        REZEPTE: \(rezepte)
        BESTE ITEMS JE CHAMPION: \(beste)
        CHAMPIONS NACH KOSTEN: \(kosten)
        TRAITS: \(traits)

        COMPS DER META (Stil):
        \(comps)

        Eine Comp ist eine Richtung, kein Zwang. Solange sie nicht steht, spielst du das stärkste Board aus dem, was du hast.

        ANTWORT: nur ein JSON-Objekt ohne Markdown, in dieser Reihenfolge:
        {"bauen":{"item":"Name","auf":"Unit auf dem Feld"} oder null,"warum":"höchstens 10 Wörter","naechste":"höchstens 12 Wörter: worauf du dich für die nächste Runde vorbereitest"}
        "bauen" gilt nur, wenn beide Komponenten auf der Item-Bank liegen oder dort ein fertiges Item liegt. Null heißt: Teile liegen lassen.
        "naechste" nennt eine Sache, die der RECHNER nicht sagt: welche Unit du suchst und wen sie ersetzt, auf wen ein Item später wandert, welches Teil du beim Karussell oder bei Monstern brauchst, welcher Tank dahinter rückt. Kein Wort zu Sparen, Rollen, Level, Zinsen oder Gold und nichts, was jetzt sofort zu kaufen oder aufzustellen ist, denn das steht schon darüber.
        Schreibe "warum" und "naechste" auf \(sprache), einfach und direkt an den Spieler, ohne Regeln zu zitieren.
        Beginnt die Nachricht mit START, antworte nur mit {}.
        """
    }

    private static func einkommen(_ gold: Int, _ serie: Int) -> Int {
        let s = abs(serie)
        return 5 + min(5, gold / 10) + (s >= 6 ? 3 : s == 5 ? 2 : s >= 2 ? 1 : 0)
    }

    static func zuege(_ st: EngineLage, _ ziele: [String], _ kern: Engine) -> [String] {
        let lv = st.level, g = st.gold, serie = st.serie ?? 0
        let rest = lv >= 2 && lv < 10 ? max(0, Engine.xps[lv] - (st.xp ?? 0)) : 99, xg = Int((Double(min(rest, 80)) / 4.0).rounded(.up)) * 4
        func treffer(_ level: Int, _ gold: Int) -> String {
            let t = ziele.compactMap { u -> String? in
                let da = st.stueck[u] ?? 0, kosten = StrategieBasis.basis.units[u]?.kosten ?? 0
                guard (1...5).contains(kosten), da < 9 else { return nil }
                return "\(unitName(u))\(da < 3 ? "**" : "***") \(prozent(kern.treffer(level: min(level, 10), kosten: kosten, habe: da, will: da < 3 ? 3 : 9, gold: gold)))%"
            }
            return t.isEmpty ? "keine Ziele" : t.joined(separator: ", ")
        }
        var aus = ["SPAREN: nächste Runde etwa \(g + einkommen(g, serie)) Gold"]
        if lv < 10 { aus.append(g >= xg ? "LEVEL \(lv + 1) für \(xg) Gold: bleiben \(g - xg), nächste Runde etwa \(g - xg + einkommen(g - xg, serie))" : "LEVEL \(lv + 1): kostet noch \(xg), nicht bezahlbar") }
        for boden in [50, 30, 10, 0] where g - boden >= 6 { aus.append("ROLLEN bis \(boden): \((g - boden) / 2) Shops, Treffer \(treffer(lv, g - boden))") }
        if lv < 10 && g - xg >= 10 { aus.append("LEVEL \(lv + 1) UND ROLLEN bis 0: \((g - xg) / 2) Shops, Treffer \(treffer(lv + 1, g - xg))") }
        return aus
    }

    static func lage(_ q: ZugFrage, _ st: EngineLage, _ plan: Zugplan, _ kern: Engine, zusatz: [String] = [], letzter: MitZug? = nil, comps: [Comp] = Daten.plan.comps) -> String {
        let stand = q.stand ?? EigenerStand(runde: st.runde, brett: [], bank: [])
        func unit(_ u: String?, _ sterne: Int) -> String { u.map { unitName($0) + String(repeating: "*", count: max(1, sterne)) } ?? "unerkannte Unit" }
        func mit(_ items: [String]) -> String { items.isEmpty ? "" : " [\(namen(items))]" }
        let reihen = ["vorne", "zweite Reihe", "dritte Reihe", "hinten"]
        let serie = st.serie ?? 0
        let xp = st.xp.flatMap { x in st.level < 10 ? ", XP \(x)/\(Engine.xps[st.level])" : nil } ?? ""
        var z = ["RUNDE \(st.runde.text): Level \(st.level)\(xp), \(st.gold) Gold, \(st.hp) HP, \(serie > 1 ? "\(serie) Siege in Folge" : serie < -1 ? "\(-serie) Niederlagen in Folge" : "keine Serie")"]
        z += zusatz
        z.append("FELD (\(stand.brett.count) von \(st.level)): " + stand.brett.map { f in "\(unit(f.unit, f.sterne)) \((0..<4).contains(f.row) ? reihen[f.row] : "")\(mit(f.items))" }.joined(separator: "; "))
        z.append("BANK: " + (stand.bank.isEmpty ? "leer" : stand.bank.map { unit($0.unit, $0.sterne) + mit($0.items) }.joined(separator: "; ")))
        let traitFolge = st.traitFolge.filter { st.traits[$0] != nil }
        let traits = traitFolge + st.traits.keys.filter { !traitFolge.contains($0) }.sorted()
        if !traits.isEmpty { z.append("TRAITS: " + traits.map { "\($0) \(st.traits[$0]!)" }.joined(separator: ", ")) }
        z.append("ITEM-BANK: " + (q.lager.isEmpty ? "leer" : namen(q.lager)))
        if st.shop.contains(where: { $0 != nil }) {
            z.append("SHOP: " + st.shop.map { s in s.map { "\(unitName($0)) (hast \(st.stueck[$0] ?? 0))" } ?? "leer" }.joined(separator: ", "))
        }
        let richtungen = q.rat.kompass.prefix(4).compactMap { k in comps.first { $0.quelle == k.comp }.map { (comp: $0, wert: k.wert) } }
        if !richtungen.isEmpty { z.append("COMPS, die zu deinen Units und Items passen: " + richtungen.map { "\($0.comp.name) \(prozent($0.wert))%" }.joined(separator: ", ")) }
        var folge: [String] = []
        for u in stand.brett.map(\.unit) + stand.bank.map(\.unit) {
            if let u, st.stueck[u] != nil, !folge.contains(u) { folge.append(u) }
        }
        folge += st.stueck.keys.filter { !folge.contains($0) }.sorted()
        var ziele: [String] = []
        let paare = stabil(folge.filter { st.stueck[$0]! >= 2 }) { st.stueck[$0]! > st.stueck[$1]! }
        for u in richtungen.prefix(2).compactMap({ $0.comp.items.first?.unit.bild }) + paare where ziele.count < 4 && !ziele.contains(u) { ziele.append(u) }
        z.append("MÖGLICHE ZÜGE:\n" + zuege(st, ziele, kern).map { "- " + $0 }.joined(separator: "\n"))
        z.append("RECHNER: Comp: \(q.comp.name)")
        z.append("RECHNER: Gold: " + ZugTexte.goldMarke(plan.gold, .de) + (ZugTexte.rollziel(plan.gold, .de).map { " " + $0 } ?? ""))
        let bauten = ZugPlaner.bauwahl(q).prefix(vorschlaege)
        if !bauten.isEmpty { z.append("RECHNER: Items: " + bauten.map { "\(ItemBuch.name($0.item)) auf \(unitName($0.unit))" }.joined(separator: "; ")) }
        if let letzter, let n = letzter.naechste { z.append("DEIN PLAN AUS \(letzter.runde.text): \(n)") }
        return z.joined(separator: "\n")
    }

    static func schluessel(_ q: ZugFrage) -> String {
        [q.runde.text, q.comp.quelle ?? "", q.lager.sorted().joined(separator: ","),
         (q.stand?.brett ?? []).map { "\($0.unit ?? "")\($0.sterne)\($0.items.sorted().joined(separator: "+"))" }.sorted().joined(separator: ",")].joined(separator: "|")
    }

    static func lies(_ antwort: String, _ runde: Runde, _ lager: [String]) -> MitZug? {
        guard let json = LiveRat.extrahiereJsonObjekt(aus: antwort),
              let w = try? JSONSerialization.jsonObject(with: Data(json.utf8)) as? [String: Any],
              let bau = w["bauen"] else { return nil }
        func text(_ e: [String: Any], _ feld: String) -> String? {
            (e[feld] as? String).map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.flatMap { $0.isEmpty ? nil : $0 }
        }
        var item: String?, unit: String?
        if let bau = bau as? [String: Any] {
            item = text(bau, "item").flatMap { name in ItemBuch.alle.first { $0.name.compare(name, options: [.caseInsensitive, .literal]) == .orderedSame }?.bild }
            unit = text(bau, "auf").flatMap { auf in
                var name = Substring(auf)
                while name.last == "*" || name.last == " " { name = name.dropLast() }
                return Bank.championKey(String(name)).flatMap { $0.count > 1 ? $0 : nil }
            }
            if item == nil || unit == nil { return nil }
        }
        let naechste = text(w, "naechste").flatMap { n in goldwort.firstMatch(in: n, range: NSRange(n.startIndex..., in: n)) == nil ? n : nil }
        return MitZug(runde: runde, item: item, unit: unit, lager: lager, naechste: naechste.flatMap { $0.utf16.count <= textlaenge ? $0 : nil }, warum: text(w, "warum"))
    }
}
