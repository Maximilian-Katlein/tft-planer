import Foundation

struct PlatzUnit {
    var unit: String
    var rolle: String
    var carry: Bool
    var gargoyle: Bool
    var feld: [Int]?
    var von: Hexfeld?
}

enum Platzierung {
    static let planwert = 150.0, planweit = 4.0, plandeckung = 0.5, umzug = 450.0, verbot = 2000.0, luecke = 10.0, schutz = 10.0, fremdweg = 60.0

    static func mitte(_ h: Hexfeld) -> Double { Double(h.col) + (h.row % 2 == 0 ? 0 : 0.5) }

    static func weg(_ a: Hexfeld, _ b: Hexfeld) -> Double { Double(abs(a.row - b.row)) * 1.6 + abs(mitte(a) - mitte(b)) }

    private static func einzeln(_ u: PlatzUnit, _ h: Hexfeld, _ plan: [String: Hexfeld], _ gargoyle: Bool, _ lehre: Zuglehre) -> Double {
        var w = u.feld.map { Double($0[h.row * 7 + h.col]) } ?? -fremdweg * weg(h, u.rolle == "tank" ? Hexfeld(row: 0, col: 3) : u.rolle.hasPrefix("nah") ? Hexfeld(row: 2, col: 1) : Hexfeld(row: 3, col: 5))
        if let ziel = plan[u.unit] { w -= planwert * min(planweit, weg(h, ziel)) }
        if gargoyle && u.gargoyle != (h.row == 0) { w -= verbot }
        if gargoyle && !u.gargoyle { w += Double(lehre.dahinter(u.rolle, h.row)) }
        return w
    }

    private static func paar(_ a: PlatzUnit, _ ha: Hexfeld, _ b: PlatzUnit, _ hb: Hexfeld) -> Double {
        let weit = abs(mitte(ha) - mitte(hb))
        var w = ha.row <= 1 && hb.row <= 1 ? -luecke * max(0, weit - 1) : 0
        if a.rolle == "tank" && b.carry && hb.row >= 2 || b.rolle == "tank" && a.carry && ha.row >= 2 { w -= schutz * max(0, weit - 2) }
        return w
    }

    private static func wert(_ units: [PlatzUnit], _ orte: [Hexfeld], _ plan: [String: Hexfeld], _ gargoyle: Bool, _ lehre: Zuglehre) -> Double {
        var w = 0.0
        for i in units.indices {
            w += einzeln(units[i], orte[i], plan, gargoyle, lehre)
            if let von = units[i].von, von != orte[i] { w -= umzug }
            for j in 0..<i { w += paar(units[i], orte[i], units[j], orte[j]) }
        }
        return w
    }

    private static func suche(_ units: [PlatzUnit], _ gesperrt: Set<Hexfeld>, _ plan: [String: Hexfeld], _ umzuege: Int, _ lehre: Zuglehre) -> (wert: Double, orte: [Hexfeld]) {
        let gargoyle = units.contains { $0.gargoyle }
        var orte: [Hexfeld] = []
        var belegt = gesperrt.union(units.compactMap(\.von))
        let alle = (0..<28).map { Hexfeld(row: $0 / 7, col: $0 % 7) }
        for u in units {
            var bester = u.von, hoch = -Double.infinity
            if bester == nil {
                for h in alle where !belegt.contains(h) {
                    let w = einzeln(u, h, plan, gargoyle, lehre)
                    if w > hoch { (bester, hoch) = (h, w) }
                }
            }
            orte.append(bester ?? Hexfeld(row: 0, col: 0))
            belegt.insert(orte[orte.count - 1])
        }
        func gezogen(_ o: [Hexfeld]) -> Int { units.indices.filter { i in units[i].von.map { $0 != o[i] } ?? false }.count }
        var stand = wert(units, orte, plan, gargoyle, lehre)
        while true {
            var bestes: [Hexfeld]?
            var hoch = stand + 0.001
            for i in units.indices {
                for h in alle where h != orte[i] && !gesperrt.contains(h) {
                    let j = orte.firstIndex(of: h)
                    if let j, j < i { continue }
                    var neu = orte
                    if let j { neu[j] = orte[i] }
                    neu[i] = h
                    if gezogen(neu) > umzuege { continue }
                    let w = wert(units, neu, plan, gargoyle, lehre)
                    if w > hoch { (bestes, hoch) = (neu, w) }
                }
            }
            guard let bestes else { return (stand, orte) }
            (orte, stand) = (bestes, hoch)
        }
    }

    static func ordne(_ units: [PlatzUnit], _ gesperrt: Set<Hexfeld>, _ layout: [String: Hexfeld], _ umzuege: Int, _ lehre: Zuglehre = .buch) -> [Hexfeld] {
        if units.isEmpty || units.count + gesperrt.count > 28 { return units.map { $0.von ?? Hexfeld(row: 0, col: 0) } }
        let plan = Double(units.filter { layout[$0.unit] != nil }.count) >= plandeckung * Double(units.count) ? layout : [:]
        let gerade = suche(units, gesperrt, plan, umzuege, lehre)
        if plan.isEmpty { return gerade.orte }
        let gespiegelt = suche(units, gesperrt, plan.mapValues { Hexfeld(row: $0.row, col: 6 - $0.col) }, umzuege, lehre)
        return gespiegelt.wert > gerade.wert + 0.001 ? gespiegelt.orte : gerade.orte
    }
}
