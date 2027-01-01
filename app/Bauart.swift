import Foundation

enum Bauart {
    static let genug = 2.0, sperre = 4.0, leicht = 0.6, nebentraeger = 0.5

    private static let magie: Set<String> = ["da_jeweledgauntlet", "da_rabadonsdeathcap", "da_voidstaff", "da_morellonomicon", "da_nashorstooth", "da_archangelsstaff", "da_adaptivehelm"]
    private static let angriff: Set<String> = ["da_deathblade", "da_infinityedge", "da_lastwhisper", "da_krakensfury", "da_steraksgage"]

    static func art(_ item: String) -> Int { magie.contains(item) ? 1 : angriff.contains(item) ? -1 : 0 }

    private static func artUnit(_ unit: String) -> Int {
        switch BrettPlaner.rolle(unit) {
        case "magie", "nahap": 1
        case "schuss", "nahad": -1
        default: 0
        }
    }

    static func art(_ comp: Comp) -> Int {
        for k in comp.items where artUnit(k.unit.bild) != 0 { return artUnit(k.unit.bild) }
        return comp.items.flatMap(\.items).reduce(0) { $0 + art($1.bild) }.signum()
    }

    static func gebaut(_ gelesen: [String], _ stand: EigenerStand?) -> [String] {
        func zaehle(_ l: [String]) -> [String: Int] { l.reduce(into: [:]) { $0[ItemBuch.nach[$1]?.zaehltAls ?? $1, default: 0] += 1 } }
        let a = zaehle(gelesen), b = zaehle((stand?.brett.flatMap(\.items) ?? []) + (stand?.bank.flatMap(\.items) ?? []))
        return Set(a.keys).union(b.keys).sorted().flatMap { Array(repeating: $0, count: max(a[$0] ?? 0, b[$0] ?? 0)) }
    }

    static func gegen(_ gebaut: [String], _ comp: Comp) -> Double {
        let eigen = art(comp)
        if eigen == 0 { return 0 }
        let falsch = gebaut.filter { art($0) == -eigen }.count, richtig = gebaut.filter { art($0) == eigen }.count
        let neben = comp.items.contains { artUnit($0.unit.bild) == -eigen }
        return max(0, Double(falsch) * (neben ? nebentraeger : 1) - Double(richtig))
    }

    static func gesperrt(_ gebaut: [String], _ comps: [Comp], aktuell: Int) -> [Int] {
        let hier = gegen(gebaut, comps[aktuell])
        return comps.indices.filter { i in
            let n = gegen(gebaut, comps[i])
            return i != aktuell && n >= genug && n > hier
        }
    }

    static func wende(_ bonus: inout [String: Double], _ gebaut: [String], _ comps: [Comp], _ aktuell: String?, _ runde: Runde) {
        for c in comps {
            let n = gegen(gebaut, c)
            guard let q = c.quelle, n > 0 else { continue }
            let malus = n >= genug ? sperre : n * leicht
            bonus[q, default: 0] -= q != aktuell ? malus : runde.stage <= 2 ? malus / 2 : malus / 4
        }
    }

    static func ohneWiderspruch(_ rat: LiveRat, _ gebaut: [String], _ comps: [Comp], aktuell: Int, _ s: Sprache) -> LiveRat {
        guard rat.pivot.empfohlen, let ziel = rat.pivotCompIndex, comps.indices.contains(ziel), gesperrt(gebaut, comps, aktuell: aktuell).contains(ziel) else { return rat }
        let eigen = art(comps[ziel])
        var items: [String] = []
        for i in gebaut where art(i) == -eigen && !items.contains(i) && items.count < 2 { items.append(i) }
        let namen = items.map { ItemBuch.name($0) }.joined(separator: L(" und ", " and ", s))
        var r = rat
        r.aktion = .halten
        r.pivot = PivotHinweis(empfohlen: false, comp: nil, grund: "")
        r.pivotCompIndex = nil
        r.ablauf = []
        r.schritt = L("Bleib bei deiner Comp", "Stay on your comp", s)
        r.empfehlung = L("\(namen) sind schon gebaut und passen nicht zu \(comps[ziel].name).", "\(namen) are already built and do not fit \(comps[ziel].fuer(.en).name).", s)
        return r
    }
}
