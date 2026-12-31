import Foundation

struct EngineKauf: Hashable {
    let unit: UnitInfo
    let zusatz: String?
    let jetzt: Bool
}

struct EngineRichtung: Hashable {
    let index: Int
    let carry: UnitInfo?
    let name: String
    let anteil: Double
    let fest: Bool
}

struct EngineAnsicht: Hashable {
    let titel: String
    let kaeufe: [EngineKauf]
    let gruende: [String]
    let beleg: String?
    let richtungen: [EngineRichtung]
    let offen: Bool
    let suche: Bool
    let rollt: Bool
}

struct EngineKontext {
    let comps: [Comp]
    let texte: EngineTexte
    let sprache: Sprache
    let compIndex: Int
    let fest: Bool
    var suche = true

    func compName(_ quelle: String) -> String? { comps.first { $0.quelle == quelle }?.fuer(sprache).name }
}

enum EngineRat {
    static let belegAb = 12
    static let maxKaeufe = 3

    static func baue(_ r: VerlaufRat, _ lage: EngineLage, hp: Int?, von: String?, _ k: EngineKontext) -> LiveRat {
        let s = k.sprache
        let zug = k.texte.zug(r.zug, boden: r.boden, teil: r.teil, s) ?? r.zug.rawValue
        var reihenfolge: [String] = [], anzahl: [String: Int] = [:]
        for karte in r.karten where !karte.spaeter {
            if anzahl[karte.unit] == nil { reihenfolge.append(karte.unit) }
            anzahl[karte.unit, default: 0] += 1
        }
        let jetzt = Array(reihenfolge.prefix(maxKaeufe))
        var kaeufe = jetzt.map { EngineKauf(unit: unit($0), zusatz: anzahl[$0]! > 1 ? "\(anzahl[$0]!)×" : nil, jetzt: true) }
        if r.zug == .sparen {
            for karte in r.karten where karte.spaeter {
                let u = unit(karte.unit)
                if u.kosten == lage.gold + 1 && !kaeufe.contains(where: { $0.unit.bild == u.bild }) {
                    kaeufe.append(EngineKauf(unit: u, zusatz: L("nach dem Kampf", "after the fight", s), jetzt: false))
                }
            }
        }
        let gruende = passende(r, wechsel: von != nil).compactMap { k.texte.satz($0, s, comp: k.compName) }
        var ablauf = kaeufe.filter(\.jetzt).map { "KAUFEN \($0.unit.name)" }
        if r.zug == .level || r.zug == .levelRollen { ablauf.append("LEVEL \(r.ziellevel)") }
        if r.zug == .xpTeil && r.teil > 0 { ablauf.append("XP \(r.teil)") }
        if r.zug == .rollen || r.zug == .levelRollen {
            ablauf.append("ROLLEN \(r.boden)")
        } else {
            let kosten = r.karten.filter { !$0.spaeter && jetzt.contains($0.unit) }.reduce(0) { $0 + unit($1.unit).kosten }
            ablauf.append("SPAREN \(sparziel(r, lage, kaeufe: kosten))")
        }
        let aktion: LiveAktion = switch r.zug {
        case .level, .levelRollen, .xpTeil: .leveln
        case .rollen: .rollen
        case .sparen: jetzt.isEmpty ? .halten : .kaufen
        }
        let wechsel = von != nil
        let grund = von.map { wechselgrund(r, von: $0, k) } ?? ""
        let ansicht = EngineAnsicht(titel: r.zug == .level ? "\(zug), Level \(r.ziellevel)" : zug, kaeufe: kaeufe, gruende: gruende,
                                    beleg: beleg(r, k), richtungen: richtungen(r, k), offen: lage.runde.stage == 2,
                                    suche: k.suche, rollt: r.zug == .rollen || r.zug == .levelRollen)
        var rat = LiveRat(aktion: aktion, runde: lage.runde.text, level: lage.level, gold: lage.gold, hp: hp,
                          kaufen: kaeufe.filter(\.jetzt).map(\.unit.name), empfehlung: gruende.joined(separator: ". "), itemsTipp: nil, boardTipp: nil, aufstellung: [],
                          pivot: PivotHinweis(empfohlen: wechsel, comp: wechsel && k.comps.indices.contains(k.compIndex) ? k.comps[k.compIndex].fuer(s).name : nil, grund: grund),
                          pivotCompIndex: wechsel ? k.compIndex : nil, dauerMs: nil)
        rat.schritt = zug
        rat.ablauf = ablauf
        rat.rechnung = ansicht
        return rat
    }

    static func unit(_ schluessel: String) -> UnitInfo {
        Daten.unitOderStart(schluessel) ?? UnitInfo(name: schluessel, bild: schluessel, kosten: 1)
    }

    static func sparziel(_ r: VerlaufRat, _ lage: EngineLage, kaeufe: Int) -> Int {
        sparziel(r, rest: max(0, lage.gold - r.noch - 4 * r.teil - kaeufe))
    }

    static func sparziel(_ r: VerlaufRat, rest: Int) -> Int {
        var hoechstens = 50
        if let ziel = r.marker.first(where: { $0.id == "gold_ziel" }) {
            if case .zahl(let z) = ziel.werte["ziel"] { hoechstens = z } else { hoechstens = 85 }
        }
        return min(hoechstens, (rest / 10 + 1) * 10)
    }

    private static func richtung(_ zug: EngineZug) -> [String] {
        switch zug {
        case .sparen: ["SPAREN"]
        case .level, .xpTeil: ["LEVEL"]
        case .rollen: ["ROLLEN"]
        case .levelRollen: ["LEVEL", "ROLLEN"]
        }
    }

    static func passende(_ r: VerlaufRat, wechsel: Bool) -> [EngineMarker] {
        let richtungen = Set(richtung(r.zug) + (wechsel ? ["WECHSELN"] : []))
        func beste(_ m: [EngineMarker]) -> [EngineMarker] {
            Array(m.enumerated().sorted { (-$0.element.staerke, $0.offset) < (-$1.element.staerke, $1.offset) }.prefix(2).map(\.element))
        }
        let passend = beste(r.marker.filter { richtungen.contains($0.richtung) && ($0.id != "items_falsch" || $0.werte["comp"] == .text(r.comp)) })
        return passend.isEmpty ? beste(r.marker.filter { $0.id == "richtung_klar" || $0.id == "carry_da" }) : passend
    }

    private static func wechselgrund(_ r: VerlaufRat, von: String, _ k: EngineKontext) -> String {
        let marker = r.marker.first { $0.richtung == "WECHSELN" && $0.id == "richtung_dreht" }
            ?? EngineMarker(id: "richtung_dreht", staerke: 0, richtung: "WECHSELN", werte: ["nach": .text(r.comp), "von": .text(von)])
        return k.texte.satz(marker, k.sprache, comp: k.compName) ?? ""
    }

    static func beleg(_ r: VerlaufRat, _ k: EngineKontext) -> String? {
        guard !r.erledigt, r.faelle.n >= belegAb, let a = EngineTexte.anteil(r.zug, r.faelle) else { return nil }
        let prozent = a.id == "BELEG_ROLL" ? 30 : 50
        return a.zahl * 100 >= prozent * r.faelle.n ? k.texte.beleg(r.zug, r.faelle, k.sprache) : nil
    }

    private static func richtungen(_ r: VerlaufRat, _ k: EngineKontext) -> [EngineRichtung] {
        func zeile(_ quelle: String, _ anteil: Double) -> EngineRichtung? {
            guard let i = k.comps.firstIndex(where: { $0.quelle == quelle }) else { return nil }
            let comp = k.comps[i].fuer(k.sprache)
            return EngineRichtung(index: i, carry: comp.items.first?.unit, name: comp.name, anteil: anteil, fest: k.fest && quelle == r.comp)
        }
        var liste = r.kompass.compactMap { zeile($0.comp, $0.wert) }
        if !liste.isEmpty && !r.kompass.contains(where: { $0.comp == r.comp }), let eigene = zeile(r.comp, r.anteil) { liste[liste.count - 1] = eigene }
        return liste
    }

    static func ohneKaeufe(_ verkauf: [Verkauf], _ ansicht: EngineAnsicht?) -> [Verkauf] {
        let kaufen = Set((ansicht?.kaeufe ?? []).map(\.unit.bild))
        return verkauf.filter { !kaufen.contains(Daten.unitOderStart($0.unit)?.bild ?? $0.unit) }
    }

    static func mitKi(_ engine: LiveRat, _ ki: LiveRat?) -> LiveRat {
        guard let ki else { return engine }
        var rat = engine
        rat.bank = ki.bank
        rat.verkaufen = ki.verkaufen
        rat.traeger = ki.traeger
        rat.fehlt = ki.fehlt
        rat.itemsTipp = ki.itemsTipp
        rat.boardTipp = ki.boardTipp
        rat.aufstellung = ki.aufstellung
        return rat
    }
}

struct EngineStand {
    private(set) var rechnung: VerlaufRat?
    private(set) var lage: EngineLage?
    private(set) var fehler: String?
    private var hp: Int?
    private var wechsel: (comp: String, runde: Runde)?
    private var ki: (rat: LiveRat, runde: Runde, comp: String)?

    mutating func setze(_ e: EngineErgebnis, fest: Bool) -> Bool {
        let vorher = rechnung?.comp ?? e.anfrage.start
        rechnung = e.rat
        lage = e.anfrage.lage
        hp = e.anfrage.hp
        if let w = wechsel, w.runde != e.anfrage.lage.runde { wechsel = nil }
        guard let vorher, vorher != e.rat.comp else { return false }
        if fest || e.anfrage.lage.runde.stage < 3 {
            wechsel = nil
            return false
        }
        wechsel = (vorher, e.anfrage.lage.runde)
        return true
    }

    mutating func details(_ rat: LiveRat, runde: Runde, comp: String) {
        ki = (rat, runde, comp)
        fehler = nil
    }

    mutating func gescheitert(_ text: String) { fehler = text }

    mutating func neueRunde() { fehler = nil }

    mutating func quittiere() { wechsel = nil }

    func rat(_ k: EngineKontext) -> LiveRat? {
        guard let r = rechnung, let lage else { return nil }
        let rat = EngineRat.baue(r, lage, hp: hp, von: wechsel?.comp, k)
        guard let ki, ki.runde == lage.runde, ki.comp == r.comp else { return rat }
        return EngineRat.mitKi(rat, ki.rat)
    }
}
