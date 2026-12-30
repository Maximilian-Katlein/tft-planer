import Foundation

struct TraitStand: Hashable {
    let name: String
    let aktiv: Bool
    let zahl: Int?
}

struct TraitLesung: Hashable {
    let traits: [TraitStand]
    let mehr: Bool
    let vollstaendig: Bool
}

struct BrettLoesung: Hashable {
    let units: [String]
    let anteil: Double
    let loesungen: Int
    let je: [String: Double]
    var emblem: String? = nil
    let ganz: Bool
    let punkte: Double
}

enum BrettLoeser {
    static let schritte = 60000
    static let hoechstens = 4000
    static let mitEmblem = 800

    static func embleme(_ brett: [[String]], _ tabelle: [String: String]) -> [String: Int] {
        brett.joined().reduce(into: [:]) { n, item in
            if let t = tabelle[item] { n[t, default: 0] += 1 }
        }
    }

    static func ohne(_ embleme: [String: Int], _ traits: [TraitStand]) -> [TraitStand] {
        traits.compactMap { t in
            guard let n = embleme[t.name], let z = t.zahl, z > 0 else { return t }
            return z > n ? TraitStand(name: t.name, aktiv: t.aktiv, zahl: z - n) : nil
        }
    }

    static func loese(_ traits: [TraitStand], level: Int, mehr: Bool, vor: [String: Double], buch: TraitBuch, kosten: [String: Int], figuren: Int? = nil) -> BrettLoesung? {
        let zaehlbar = buch.brettTraits, eindeutig = buch.eindeutig
        let bekannt = traits.filter { zaehlbar[$0.name] != nil }.sorted { $0.name < $1.name }
        guard !bekannt.isEmpty, level > 0 else { return nil }
        if let l = suche(bekannt, level: level, mehr: mehr, vor: vor, buch: buch, kosten: kosten, figuren: figuren, grenze: hoechstens) { return l }
        var beste: BrettLoesung?
        for (i, t) in bekannt.enumerated() {
            guard let z = t.zahl, z >= 2, eindeutig[t.name] == nil, buch.sterne?.contains(t.name) != true else { continue }
            var weniger = bekannt
            weniger[i] = TraitStand(name: t.name, aktiv: t.aktiv, zahl: z - 1)
            guard var l = suche(weniger, level: level, mehr: mehr, vor: vor, buch: buch, kosten: kosten, figuren: figuren, grenze: mitEmblem), l.punkte > (beste?.punkte ?? -.infinity) + 1e-9 else { continue }
            l.emblem = t.name
            beste = l
        }
        return beste
    }

    private static func suche(_ traits: [TraitStand], level: Int, mehr: Bool, vor: [String: Double], buch: TraitBuch, kosten: [String: Int], figuren: Int?, grenze: Int) -> BrettLoesung? {
        let zaehlbar = buch.brettTraits, brett = buch.brettUnits, frei = Freischalt.fuer(buch.patch)
        let namen = zaehlbar.keys.sorted()
        let nr = Dictionary(uniqueKeysWithValues: namen.enumerated().map { ($1, $0) })
        var unten = [Int](repeating: 0, count: namen.count), oben = [Int](repeating: 1, count: namen.count)
        var sichtbar = [Bool](repeating: false, count: namen.count)
        for t in traits {
            let i = nr[t.name]!, min = zaehlbar[t.name]!
            sichtbar[i] = true
            unten[i] = t.zahl.map { buch.sterne?.contains(t.name) == true ? ($0 + 2) / 3 : $0 } ?? 1
            oben[i] = t.zahl ?? (t.aktiv ? min + 3 : min + 1)
        }
        let limit = level < 7 ? 2 + level / 2 : level < 8 ? 5 : 9
        var units: [String] = [], eigene: [[Int]] = []
        for u in brett.keys.sorted() {
            guard let preis = kosten[u], let t = brett[u], !t.isEmpty, preis <= limit || vor[u] != nil, frei[u]?.level ?? 0 <= level else { continue }
            let ids = t.compactMap { nr[$0] }
            guard mehr || ids.allSatisfy({ sichtbar[$0] }) else { continue }
            units.append(u)
            eigene.append(ids)
        }
        let wert = units.map { vor[$0] ?? -1.2 - 0.25 * max(0, Double(kosten[$0]!) - Double(level) / 2) }
        var jeTrait = [[Int]](repeating: [], count: namen.count)
        for (u, ids) in eigene.enumerated() { for i in ids { jeTrait[i].append(u) } }
        let offen = namen.indices.filter { sichtbar[$0] }.sorted { (jeTrait[$0].count, $0) < (jeTrait[$1].count, $1) }

        var stand = [Int](repeating: 0, count: namen.count)
        var drin = [Bool](repeating: false, count: units.count), gesperrt = drin
        var wahl: [Int] = [], funde: [[Int]] = [], gezaehlt = 0, ganz = true

        func geh(_ ab: Int) {
            gezaehlt += 1
            if gezaehlt > schritte || funde.count >= grenze {
                ganz = false
                return
            }
            var i = ab
            while i < offen.count && stand[offen[i]] >= unten[offen[i]] { i += 1 }
            if i == offen.count {
                funde.append(wahl.sorted())
                return
            }
            if wahl.count >= level + 1 { return }
            var hier: [Int] = []
            for u in jeTrait[offen[i]] where !drin[u] && !gesperrt[u] {
                if eigene[u].allSatisfy({ stand[$0] + 1 <= oben[$0] }) {
                    for x in eigene[u] { stand[x] += 1 }
                    drin[u] = true
                    wahl.append(u)
                    geh(i)
                    wahl.removeLast()
                    drin[u] = false
                    for x in eigene[u] { stand[x] -= 1 }
                }
                gesperrt[u] = true
                hier.append(u)
            }
            for u in hier { gesperrt[u] = false }
        }
        geh(0)
        guard !funde.isEmpty else { return nil }

        let soll = figuren.flatMap { $0 > 0 ? $0 : nil }
        let strafe = soll == nil ? 0.7 : 1.1
        let ziel = soll ?? level
        let punkte = funde.map { s in Engine.summe(s.map { wert[$0] }) - strafe * Double(abs(s.count - ziel)) }
        var beste = 0
        for i in funde.indices.dropFirst() {
            if punkte[i] > punkte[beste] + 1e-9 || abs(punkte[i] - punkte[beste]) <= 1e-9 && funde[i].lexicographicallyPrecedes(funde[beste]) { beste = i }
        }
        let gewichte = punkte.map { exp($0 - punkte[beste]) }
        let summe = Engine.summe(gewichte)
        var je = [Double](repeating: 0, count: units.count)
        for (s, g) in zip(funde, gewichte) {
            for u in s { je[u] += g }
        }
        var anteile: [String: Double] = [:]
        for u in units.indices where je[u] > 0 { anteile[units[u]] = min(1, je[u] / summe) }
        return BrettLoesung(units: funde[beste].map { units[$0] }, anteil: 1 / summe, loesungen: funde.count, je: anteile, ganz: ganz, punkte: punkte[beste])
    }
}

struct BrettKenntnis: Hashable {
    let units: [String: Double]
    let beste: [String]
    let anteil: Double
    let traits: [TraitStand]
    let mehr: Bool
    let ganz: Bool
    let runde: Runde
    var vorsicht = false
    var sicher: [String] { ganz ? units.filter { $0.value >= (vorsicht ? 0.95 : 0.85) }.keys.sorted() : [] }
}

struct BrettWissen: Hashable {
    var kopien: [String: Int] = [:]
    var traeger: [String] = []
    var gesehen: Set<String> = []
    var embleme: [String: Int] = [:]

    func vor(zuletzt: [String]) -> [String: Double] {
        var v: [String: Double] = [:]
        for b in gesehen { v[b] = -0.3 }
        for (b, n) in kopien where n > 0 { v[b] = 1.5 }
        for b in traeger { v[b] = 1.5 }
        for b in zuletzt { v[b] = max(v[b] ?? 1, 1) }
        return v
    }
}

struct BrettGedaechtnis {
    private(set) var kenntnis: BrettKenntnis?
    private var anwaerter: (traits: [TraitStand], mehr: Bool, units: Set<String>, zeit: Double, runde: Runde)?

    func sicher(_ runde: Runde) -> [String] {
        guard let k = kenntnis, k.runde <= runde, k.runde.stage * 7 + k.runde.round + 2 >= runde.stage * 7 + runde.round else { return [] }
        return k.sicher
    }

    private static func abstand(_ a: Set<String>, _ b: Set<String>) -> Int { max(a.subtracting(b).count, b.subtracting(a).count) }

    mutating func neu(_ l: TraitLesung, level: Int, runde: Runde, zeit: Double, eigen: Bool, wissen: BrettWissen, buch: TraitBuch, kosten: [String: Int], figuren: Int? = nil) {
        guard eigen, l.vollstaendig, !l.traits.isEmpty,
              let s = BrettLoeser.loese(BrettLoeser.ohne(wissen.embleme, l.traits), level: level, mehr: l.mehr, vor: wissen.vor(zuletzt: kenntnis?.sicher ?? []), buch: buch, kosten: kosten, figuren: figuren) else { return }
        let neu = Set(s.units), alt = Set(kenntnis?.beste ?? [])
        let nah = kenntnis.map { $0.traits == l.traits && $0.mehr == l.mehr || Self.abstand(neu, alt) <= 3 } ?? false
        if !nah {
            guard let a = anwaerter, a.traits == l.traits && a.mehr == l.mehr || Self.abstand(neu, a.units) <= 2 else {
                anwaerter = (l.traits, l.mehr, neu, zeit, runde)
                return
            }
            let meine = Set(wissen.kopien.filter { $0.value > 0 }.keys).union(wissen.traeger)
            guard zeit - a.zeit >= 3, meine.count < 3 || neu.intersection(meine).count * 2 >= neu.count || a.runde != runde else { return }
        }
        anwaerter = nil
        kenntnis = BrettKenntnis(units: s.je, beste: s.units, anteil: s.anteil, traits: l.traits, mehr: l.mehr, ganz: s.ganz, runde: runde, vorsicht: s.emblem != nil)
    }
}
