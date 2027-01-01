import Foundation

struct EngineLage: Equatable {
    var level: Int
    var xp: Int?
    var gold: Int
    var hp: Int
    var serie: Int?
    var brett: [String: Double] = [:]
    var traits: [String: Int] = [:]
    var traitFolge: [String] = []
    var kopien: [String: Int] = [:]
    var gesehen: [String: Int] = [:]
    var komponenten: [String] = []
    var fertig: [String] = []
    var figuren: Int?
    var runde: Runde
    var shop: [String?] = []
    var stueck: [String: Int] = [:]
}

enum EngineZug: String {
    case sparen = "SPAREN", level = "LEVEL", rollen = "ROLLEN", levelRollen = "LEVEL_ROLLEN", xpTeil = "XP_TEIL"
}

enum EngineWert: Hashable {
    case zahl(Int)
    case text(String)
    case liste([String])
}

struct EngineMarker: Hashable {
    let id: String
    let staerke: Double
    let richtung: String
    let werte: [String: EngineWert]
}

struct EngineAnteil: Hashable {
    let comp: String
    let wert: Double
}

struct EngineKarte: Hashable {
    let platz: Int
    let unit: String
    let wert: Double
    let spaeter: Bool
    let grund: String
}

struct EngineZiel: Hashable {
    let unit: String
    let habe: Int
    let will: Int
}

struct EngineFaelle: Hashable {
    let n, xp, roll, sparen: Int
}

struct EngineUrteil: Hashable {
    let zug: EngineZug
    let xp, level: Double
    let teil: Int
    let roll: Double
    let plan: String
    let wechsel: Bool
    let kompass: [EngineAnteil]
    let boden: Int
    let xpgold: Int
    let treffer: Double?
    let trefferNachLevel: Double?
    let ziel: EngineZiel
    let karten: [EngineKarte]
    let faelle: EngineFaelle
    let marker: [EngineMarker]
}

struct EngineBaum: Decodable {
    let basis: Double
    let baeume: [[[Double]]]

    func wert(_ x: [Double]) -> Double {
        var s = basis
        for t in baeume {
            var i = 0
            while t[i][0] >= 0 { i = Int(x[Int(t[i][0])] <= t[i][1] + 1e-9 ? t[i][2] : t[i][3]) }
            s += t[i][1]
        }
        return s
    }
}

struct EngineModell: Decodable {
    struct Kompass: Decodable {
        let w: [Double]
        let baum: EngineBaum
        let schaerfe: [Double]
    }
    struct Schnitt: Decodable {
        let level: Int
        let hp, gold: [Int]
    }
    let level, xp, roll, kauf: EngineBaum
    let kompass: Kompass
    let tabelle: [String: Schnitt]
    let faelle: [[Int]]
    let goldziel: [String: Int]
    let wechsel, zurueck, offen, rollschwelle, levelschwelle: Double
    let fahrplan: [String: [String: [Int]]]
    let langsamroll: [String: Int]
}

struct EngineComp: Decodable {
    let titel, stufe, stil: String
    let haupt: String?
    let board: [String]
}

struct EngineStrategie: Decodable {
    let units: [String: UnitKurz]
    let comps: [String: EngineComp]
    let items: [String: [String]]
}

struct EngineBuch {
    struct Gewicht {
        let unit: String
        let wert: Double
    }
    struct Plan {
        let comp: EngineComp
        let haupt: String
        let gew: [Gewicht]
        let summe: Double
        let traits: [(name: String, zahl: Int)]

        func hat(_ b: String) -> Bool { gew.contains { $0.unit == b } }
    }

    let units: [String: UnitKurz]
    let namen: [String]
    let plaene: [String: Plan]
    let traits: [String: Int]
    let von: [String: [String]]
    let bis: [String: [String]]
    let items: [String: [String]]
    let frei: [String: Int]
    let anzahl: [Int: Int]
    let beliebt: [String: Double]

    static let kwert: [Int: Double] = [1: 1.0, 2: 1.3, 3: 1.8, 4: 2.2, 5: 2.2, 7: 2.2]

    init(strategie: EngineStrategie, traits buch: TraitBuch, items liste: [ItemEintrag], frei: [String: Int]) {
        units = strategie.units
        namen = strategie.comps.keys.sorted()
        traits = buch.traits
        von = buch.units
        bis = strategie.items
        items = Dictionary(liste.map { ($0.bild, $0.aus ?? []) }) { _, b in b }
        self.frei = frei
        let nach = Dictionary(strategie.units.keys.sorted().map { (strategie.units[$0]!.name, $0) }) { a, _ in a }
        var plaene: [String: Plan] = [:], beliebt: [String: Double] = [:]
        for c in namen {
            let x = strategie.comps[c]!, haupt = x.haupt ?? ""
            let brett = x.board.compactMap { nach[$0] }.filter { strategie.units[$0]!.kosten > 0 }
            var gew: [Gewicht] = [], zahl: [String: Int] = [:]
            for b in brett {
                if !gew.contains(where: { $0.unit == b }) {
                    gew.append(Gewicht(unit: b, wert: Self.kwert[strategie.units[b]!.kosten]! * (b == haupt ? 1.8 : 1.0)))
                }
                for t in buch.units[b] ?? [] { zahl[t, default: 0] += 1 }
                beliebt[b, default: 0] += 1 / Double(strategie.comps.count)
            }
            let ct = zahl.filter { $0.value >= buch.traits[$0.key] ?? 99 }.sorted { $0.key < $1.key }.map { (name: $0.key, zahl: $0.value) }
            plaene[c] = Plan(comp: x, haupt: haupt, gew: gew, summe: Engine.summe(gew.map(\.wert)), traits: ct)
        }
        self.plaene = plaene
        self.beliebt = beliebt
        anzahl = Dictionary(uniqueKeysWithValues: (1...5).map { k in (k, strategie.units.values.filter { $0.kosten == k }.count) })
    }

    func kosten(_ b: String) -> Int { units[b]?.kosten ?? 0 }
}

struct Engine {
    let buch: EngineBuch
    let modell: EngineModell

    static let xps = [0, 0, 2, 6, 10, 20, 36, 60, 68, 68]
    static let stufen: [String: Double] = ["S": 2.0, "A": 1.5, "B": 1.0, "C": 0.5, "X": 0.0]
    static let stilzahl: [String: Double] = ["reroll": 0.0, "fast8": 1.0, "fast9": 2.0]
    static let odds: [Int: [Int]] = [2: [100, 0, 0, 0, 0], 3: [75, 25, 0, 0, 0], 4: [55, 30, 15, 0, 0], 5: [45, 33, 20, 2, 0], 6: [30, 40, 25, 5, 0],
                                     7: [16, 30, 43, 10, 1], 8: [15, 20, 32, 30, 3], 9: [10, 17, 25, 33, 15], 10: [5, 10, 20, 40, 25]]
    static let pool: [Int: Int] = [1: 30, 2: 25, 3: 18, 4: 10, 5: 9]

    init(buch: EngineBuch, modell: EngineModell) {
        self.buch = buch
        self.modell = modell
    }

    init?(ordner: URL) {
        func lies<T: Decodable>(_ datei: String, _ typ: T.Type) -> T? {
            (try? Data(contentsOf: ordner.appending(path: datei))).flatMap { try? JSONDecoder().decode(typ, from: $0) }
        }
        struct Frei: Decodable {
            struct Unit: Decodable { let unit: String; let level: Int }
            let units: [Unit]
        }
        guard let s = lies("strategie.json", EngineStrategie.self), let t = lies("traits.json", TraitBuch.self),
              let i = lies("items.json", [ItemEintrag].self), let m = lies("engine.json", EngineModell.self) else { return nil }
        let frei = Dictionary((lies("freischalt.json", Frei.self)?.units ?? []).map { ($0.unit, $0.level) }) { _, b in b }
        buch = EngineBuch(strategie: s, traits: t, items: i, frei: frei)
        modell = m
    }

    static func zeit(_ r: Runde) -> Int { r.stage * 7 + r.round }
    static func rund(_ x: Double, _ stellen: Int) -> Double { Double(String(format: "%.*f", Int32(stellen), x))! }
    static func sigma(_ x: Double) -> Double { x > -700 ? 1 / (1 + exp(-x)) : 0 }

    static func summe(_ werte: some Sequence<Double>) -> Double {
        var s = 0.0, rest = 0.0
        for x in werte {
            let t = s + x
            rest += abs(s) >= abs(x) ? (s - t) + x : (x - t) + s
            s = t
        }
        return rest.isFinite ? s + rest : s
    }

    private static func norm(_ v: [Double]) -> [Double] {
        let m = summe(v) / Double(v.count)
        let s = (summe(v.map { ($0 - m) * ($0 - m) }) / Double(v.count)).squareRoot()
        return v.map { s > 1e-9 ? ($0 - m) / s : 0 }
    }

    private static func weich(_ v: [Double], _ t: Double = 1) -> [Double] {
        let m = v.max() ?? 0
        let e = v.map { exp(($0 - m) * t) }
        let s = summe(e)
        return e.map { $0 / s }
    }

    private static func rang(_ w: [(name: String, wert: Double)]) -> [(name: String, wert: Double)] {
        w.sorted { ($1.wert, $0.name) < ($0.wert, $1.name) }
    }

    func passung(_ q: [String: Double], _ c: String) -> Double {
        let p = buch.plaene[c]!
        return p.summe > 0 ? Self.summe(p.gew.map { (q[$0.unit] ?? 0) * $0.wert }) / p.summe : 0
    }

    func besitz(_ st: EngineLage) -> [String: Double] {
        var q = st.brett
        for (b, n) in st.kopien where n > 0 { q[b] = max(q[b] ?? 0, min(1.0, 0.5 + 0.25 * Double(n))) }
        return q
    }

    func itemwert(_ komp: [String], _ fertig: [String], _ haupt: String) -> Double {
        guard let b = buch.bis[haupt], !b.isEmpty, !komp.isEmpty || !fertig.isEmpty else { return 0 }
        var s = 0.0, k: [String: Int] = [:]
        for x in komp { k[x, default: 0] += 1 }
        for x in fertig { if let i = b.firstIndex(of: x) { s += 1 - 0.12 * Double(i) } }
        for (i, x) in b.enumerated() {
            let a = buch.items[x] ?? []
            if a.isEmpty { continue }
            let n = a.reduce(into: [String: Int]()) { $0[$1, default: 0] += 1 }
            if n.allSatisfy({ (k[$0.key] ?? 0) >= $0.value }) {
                for (y, z) in n { k[y, default: 0] -= z }
                s += (1 - 0.12 * Double(i)) * 0.8
            }
        }
        for x in b.prefix(4) {
            for y in buch.items[x] ?? [] where (k[y] ?? 0) > 0 { s += 0.12 }
        }
        return min(s, 3.0) / 3
    }

    func kompassMerkmale(_ st: EngineLage) -> (linear: [[Double]], baum: [[Double]]) {
        let p = st.brett, tr = st.traits
        let kw = { (b: String) in EngineBuch.kwert[buch.kosten(b)] ?? 0 }
        let brett = p.keys.sorted()
        let wert = brett.reduce(0.0) { $0 + kw($1) * p[$1]! }
        let q = besitz(st), z = Self.zeit(st.runde)
        var F: [[Double]] = []
        for c in buch.namen {
            let plan = buch.plaene[c]!, x = plan.comp, h = plan.haupt
            let hk = buch.kosten(h) == 0 ? 3 : buch.kosten(h)
            let n = Double(plan.gew.count), stil = x.stil
            let soll = plan.traits.reduce(0) { $0 + $1.zahl }
            let rein = wert != 0 ? Self.summe(brett.filter { plan.hat($0) }.map { kw($0) * p[$0]! }) / wert : 0
            let billig = stil == "reroll" && hk <= 2
            var f: [Double] = [passung(p, c), passung(q, c), rein, p[h] ?? 0]
            f.append(Double(min(st.kopien[h] ?? 0, 3)) / 3)
            f.append(Double(min(st.gesehen[h] ?? 0, 4)) / 4)
            f.append(Double(plan.gew.filter { (st.kopien[$0.unit] ?? 0) > 0 }.count) / n)
            f.append(Self.stufen[x.stufe] ?? 0)
            f.append(soll > 0 ? Double(plan.traits.reduce(0) { $0 + min($1.zahl, tr[$1.name] ?? 0) }) / Double(soll) : 0)
            f.append(itemwert(st.komponenten, st.fertig, h))
            f.append(billig ? 1 : 0)
            f.append(billig ? Double(z - 21) / 7 : 0)
            f.append(stil == "reroll" && hk >= 3 ? 1 : 0)
            f.append(stil == "fast9" ? 1 : 0)
            f.append(stil == "fast9" && st.level >= 8 ? 1 : 0)
            f.append(stil == "reroll" ? Double(st.serie ?? 0) / 5 : 0)
            F.append(f)
        }
        let R = [0, 1, 2, 8].map { j in F.map { $0[j] }.sorted(by: >)[2] }
        let g = [z, st.level, st.hp, st.serie ?? 0, p.values.filter { $0 > 0.5 }.count].map(Double.init)
        let T = zip(buch.namen, F).map { c, f -> [Double] in
            let plan = buch.plaene[c]!
            let hk = buch.kosten(plan.haupt)
            var t = f
            t += [f[0] - R[0], f[1] - R[1], f[2] - R[2], f[8] - R[3], Double(hk == 0 ? 3 : hk), Self.stilzahl[plan.comp.stil] ?? 1]
            return t + g
        }
        return (F, T)
    }

    func schaerfestufe(_ st: EngineLage, _ c: String) -> Int {
        let h = buch.plaene[c]!.haupt
        guard st.runde.stage >= 2 else { return 0 }
        return (min(st.runde.stage, 4) - 2) * 2 + ((st.kopien[h] ?? 0) > 0 || (st.brett[h] ?? 0) >= 0.4 ? 1 : 0)
    }

    func auswahl(dazu: [String?] = []) -> Set<String> {
        Set(buch.namen.filter { ["S", "A"].contains(buch.plaene[$0]!.comp.stufe) })
            .union(dazu.compactMap { $0 }.filter { buch.plaene[$0] != nil })
    }

    func kompass(_ st: EngineLage, bonus: [String: Double] = [:], nur: Set<String>? = nil) -> [(name: String, wert: Double)] {
        let (F, T) = kompassMerkmale(st)
        let w = modell.kompass.w
        let a = Self.norm(F.map { f in Self.summe(zip(w, f).map { $0 * $1 }) })
        let b = Self.norm(T.map { modell.kompass.baum.wert($0) })
        let s = buch.namen.indices.map { nur?.contains(buch.namen[$0]) == false ? -.infinity : a[$0] + b[$0] + (bonus[buch.namen[$0]] ?? 0) }
        guard let c = Self.rang(zip(buch.namen, s).map { ($0, $1) }).first?.name else { return [] }
        let anteile = Self.weich(s, modell.kompass.schaerfe[schaerfestufe(st, c)])
        return Self.rang(zip(buch.namen, anteile).filter { nur?.contains($0.0) ?? true }.map { ($0, $1) })
    }

    static func xprest(_ lv: Int, _ xp: Int) -> Int { (2..<10).contains(lv) ? max(0, xps[lv] - xp) : 99 }
    static func xpgold(_ rest: Int) -> Int { (min(rest, 80) + 3) / 4 * 4 }

    static func notfall(_ stage: Int, _ hp: Int) -> Bool { stage >= 4 && hp <= 20 }

    static func untergrenze(_ lv: Int, _ hp: Int, _ rest: Int) -> Int {
        if lv >= 9 || hp <= 20 || rest < 8 { return 0 }
        if lv == 8 || hp <= 35 || rest < 45 { return 5 }
        return rest < 60 ? 20 : 30
    }

    private func besten(_ q: [String: Double]) -> [(name: String, wert: Double)] {
        Self.rang(buch.namen.map { ($0, passung(q, $0)) })
    }

    func tempoMerkmale(_ st: EngineLage) -> [Double] {
        let lv = st.level, gold = st.gold, r = min(Self.xprest(lv, st.xp ?? 0), 80), xg = Self.xpgold(r), q = st.brett
        let w = besten(q).prefix(3)
        let ko = q.filter { $0.value > 0.6 }.map { buch.kosten($0.key) }
        let ganz = [Self.zeit(st.runde), st.runde.stage, st.runde.round, lv, r, xg, gold, gold - xg, st.hp, st.serie ?? 0].map(Double.init)
        let reroll = Double(w.filter { buch.plaene[$0.name]!.comp.stil == "reroll" }.count) / 3
        let zahlen = [ko.filter { $0 == 1 }.count, ko.filter { $0 == 2 }.count, ko.filter { $0 == 3 }.count, ko.filter { $0 >= 4 }.count, ko.count].map(Double.init)
        return ganz + [w[0].wert, w[0].wert - w[1].wert, reroll] + zahlen
    }

    func kaufMerkmale(_ st: EngineLage) -> [[Double]?] {
        let w = besten(besitz(st)), top = Array(w.prefix(8))
        let e = Self.weich(top.map(\.wert), 8)
        let tr = st.traits, g = st.gold, z = Self.zeit(st.runde)
        let erste = buch.plaene[top[0].name]!
        let aufBoard = st.brett.values.filter { $0 > 0.6 }.count
        return st.shop.map { karte -> [Double]? in
            guard let b = karte, !b.isEmpty else { return nil }
            let ko = buch.kosten(b), ts = buch.von[b] ?? []
            var drin: [Double] = [], haupt: [Double] = []
            for (x, p) in zip(top, e) {
                let plan = buch.plaene[x.name]!
                if plan.hat(b) { drin.append(p) }
                if b == plan.haupt { haupt.append(p) }
            }
            var v: [Double] = [z, st.level, g, ko, min(st.kopien[b] ?? 0, 4)].map(Double.init)
            v.append(st.brett[b] ?? 0)
            v.append(Double(st.shop.filter { $0 == b }.count))
            v += [Self.summe(drin), Self.summe(haupt), erste.hat(b) ? 1 : 0, w[0].wert]
            v.append(Double(ts.filter { st.brett[b] == nil && (tr[$0] ?? 0) + 1 == buch.traits[$0] ?? 99 }.count))
            v.append(Double(ts.filter { (tr[$0] ?? 0) > 0 }.count))
            v += [Double(ts.count), Double(g - ko), erste.comp.stil == "reroll" && ko <= 3 ? 1 : 0, buch.beliebt[b] ?? 0]
            v.append(Double(ts.filter { (tr[$0] ?? 0) >= buch.traits[$0] ?? 99 }.count))
            v += [min(st.gesehen[b] ?? 0, 6), st.level - aufBoard, min(g, 50) / 10 - min(max(g - ko, 0), 50) / 10, g % 10].map(Double.init)
            return v
        }
    }

    func slot(_ level: Int, _ kosten: Int, _ weg: Int, andere: Double = 0.25) -> Double {
        let voll = Double(Self.pool[kosten]!), rest = max(0, voll - Double(weg)), ges = Double(buch.anzahl[kosten] ?? 0) * voll * (1 - andere)
        return Double(Self.odds[level]![kosten - 1]) / 100 * min(1, rest / max(ges, rest, 1))
    }

    static func chance(_ level: Int, _ kosten: Int) -> Int { (1...5).contains(kosten) ? odds[level]?[kosten - 1] ?? 0 : 0 }

    func treffer(level: Int, kosten: Int, habe: Int, will: Int, gold: Int, weg: Int = 0, andere: Double = 0.25) -> Double {
        let n = will - habe
        if n <= 0 { return 1 }
        guard gold >= 2 else { return 0 }
        var zust = [Double](repeating: 0, count: n * (gold + 1))
        zust[gold * n] = 1
        var fertig = 0.0
        let wahl = [1.0, 5, 10, 10, 5, 1]
        for g in stride(from: gold, through: 2, by: -1) {
            for k in 0..<n {
                let p = zust[g * n + k]
                if p == 0 { continue }
                let q = slot(level, kosten, habe + weg + k, andere: andere), g2 = g - 2
                for x in 0..<6 {
                    let w = wahl[x] * pow(q, Double(x)) * pow(1 - q, Double(5 - x))
                    if w < 1e-9 { continue }
                    let kx = min(x, n - k, g2 / kosten)
                    if k + kx >= n { fertig += p * w } else { zust[(g2 - kx * kosten) * n + k + kx] += p * w }
                }
            }
        }
        return fertig
    }

    func lageTabelle(_ r: Runde) -> EngineModell.Schnitt? {
        if let t = modell.tabelle["\(r.stage)-\(r.round)"] { return t }
        let davor = modell.tabelle.compactMap { k, t -> (zeit: Int, t: EngineModell.Schnitt)? in
            let z = k.split(separator: "-").compactMap { Int($0) }
            guard z.count == 2, z[0] * 7 + z[1] <= Self.zeit(r) else { return nil }
            return (z[0] * 7 + z[1], t)
        }
        return davor.max { $0.zeit < $1.zeit }?.t
    }

    func aehnlich(_ st: EngineLage) -> EngineFaelle {
        let xg = Self.xpgold(Self.xprest(st.level, st.xp ?? 0)), z = Self.zeit(st.runde)
        var n = 0, x = 0, r = 0, s = 0
        for f in modell.faelle where f[1] == st.level && abs(f[0] - z) <= 2 && abs(f[2] - st.gold) <= 12 && abs(f[3] - st.hp) <= 22 && abs(f[4] - xg) <= 8 {
            n += 1
            x += f[5]
            r += f[6]
            if f[5] == 0 && f[6] == 0 { s += 1 }
        }
        return EngineFaelle(n: n, xp: x, roll: r, sparen: s)
    }

    func stueck(_ st: EngineLage, _ b: String) -> Int {
        st.stueck[b] ?? max(st.kopien[b] ?? 0, (st.brett[b] ?? 0) > 0.6 ? 1 : 0)
    }

    func ziel(_ c: String, _ b: String) -> Int {
        let p = buch.plaene[c]!
        return p.comp.stil == "reroll" && b == p.haupt && buch.kosten(b) <= 3 ? 9 : 3
    }

    func fahrplan(_ c: String, _ level: Int) -> (ueblich: Int, spaetestens: Int)? {
        guard let p = buch.plaene[c] else { return nil }
        let stil = p.comp.stil == "reroll" ? "reroll\(buch.kosten(p.haupt))" : p.comp.stil
        return modell.fahrplan[stil]?["\(level)"].map { ($0[0], $0[1]) }
    }

    func urteil(_ st: EngineLage, comp: String? = nil, bonus: [String: Double] = [:], fest: Bool = false, nur: Set<String>? = nil) -> EngineUrteil {
        let ko = kompass(st, bonus: bonus, nur: nur)
        let p = Dictionary(uniqueKeysWithValues: ko.map { ($0.name, $0.wert) })
        let top = ko[0].name
        let aktuell = comp.flatMap { p[$0] != nil ? $0 : nil } ?? top
        let halten = fest || aktuell == top || p[top]! < p[aktuell]! + modell.wechsel
        let plan = halten ? aktuell : top
        let P = buch.plaene[plan]!, x = P.comp, h = P.haupt, hk = buch.kosten(h)
        let t = tempoMerkmale(st)
        let lv = st.level, gold = st.gold, hp = st.hp, serie = st.serie ?? 0, stage = st.runde.stage
        let r = Self.xprest(lv, st.xp ?? 0), xg = Self.xpgold(r)
        let px = lv < 10 && gold >= 4 ? Self.sigma(modell.xp.wert(t)) : 0
        let pl = lv < 10 && gold >= xg ? Self.sigma(modell.level.wert(t)) : 0
        let pr = gold >= 2 ? Self.sigma(modell.roll.wert(t)) : 0
        let spaet = stage >= 5 && hp <= 20
        let teil = lv < 10 ? min(max(0, (gold - 50) / 4), (r + 3) / 4) : 0
        let faellig = fahrplan(plan, lv + 1).map { Self.zeit(st.runde) >= $0.spaetestens && gold - xg >= 20 && pl >= 0.2 } ?? false
        let leveln = lv < 10 && gold >= xg && (pl >= modell.levelschwelle || spaet || faellig), rollen = pr >= modell.rollschwelle
        var zug: EngineZug
        if lv == 10 && stage >= 5 { zug = gold >= 2 ? .rollen : .sparen }
        else if leveln && rollen && gold - xg >= 10 { zug = .levelRollen }
        else if rollen && !(leveln && pr < pl * 0.8) { zug = .rollen }
        else if leveln { zug = .level }
        else if px >= 0.5 && teil >= 1 { zug = .xpTeil }
        else { zug = .sparen }
        let notfall = Self.notfall(stage, hp)
        if notfall && gold >= 2 {
            if lv < 10 && gold - xg >= (leveln ? 2 : 10) { zug = .levelRollen } else if zug == .sparen || zug == .xpTeil { zug = .rollen }
        }
        let langsam = !notfall && (zug == .sparen || zug == .xpTeil) && x.stil == "reroll" && lv == hk + 4 && stage <= 4 && gold >= 54 && stueck(st, h) < 9 && p[plan]! >= 0.25
            && modell.langsamroll["\(hk)"].map { stage >= $0 } ?? false
        if langsam { zug = .rollen }
        let pyke = P.gew.first { modell.goldziel[$0.unit] != nil }?.unit
        let pz = pyke.flatMap { modell.goldziel[$0] } ?? 0
        let pyke85 = pyke.map { u in
            lv == buch.frei[u] ?? 0 && stage >= 3 && hp > 20 && (st.kopien[u] ?? 0) + (st.gesehen[u] ?? 0) == 0
                && (st.brett[u] ?? 0) < 0.4 && gold <= pz + 7 && gold >= pz - 15
        } ?? false
        if pyke85 && gold >= pz - 4 { zug = .sparen }
        let hab = stueck(st, h)
        var will = ziel(plan, h)
        let boden = langsam ? 50 : Self.untergrenze(zug == .levelRollen ? lv + 1 : lv, hp, zug == .levelRollen ? gold - xg : gold)
        if hab >= will { will = hk <= 3 ? 9 : hab }
        let stern = EngineWert.zahl(will == 9 ? 3 : 2)
        let aus = max(0, gold - boden)
        let tf: Double? = (2...10).contains(lv) && Self.pool[hk] != nil && will > hab ? treffer(level: lv, kosten: hk, habe: hab, will: will, gold: aus) : nil
        let tn: Double? = tf != nil && lv < 10 && xg <= gold ? treffer(level: lv + 1, kosten: hk, habe: hab, will: will, gold: max(0, aus - xg)) : nil

        var mk: [EngineMarker] = []
        func m(_ id: String, _ s: Double, _ richtung: String, _ werte: [String: EngineWert]) {
            mk.append(EngineMarker(id: id, staerke: Self.rund(s, 2), richtung: richtung, werte: werte))
        }
        func prozent(_ a: Double) -> Int { Int((a * 100).rounded(.toNearestOrEven)) }
        if gold < 50 && gold % 10 >= 7 && lv < 10 { m("zins_nah", 0.5 + 0.1 * Double(gold % 10 - 7), "SPAREN", ["fehlt": .zahl(10 - gold % 10)]) }
        if gold >= 50 && lv < 10 { m("zins_voll", 0.6, "AUSGEBEN", ["gold": .zahl(gold)]) }
        if lv < 10 && r <= 4 && gold >= 4 { m("level_nah", 0.8, "LEVEL", ["xp": .zahl(r)]) }
        if lv < 10 && xg > gold { m("level_teuer", 0.7, "SPAREN", ["gold": .zahl(xg)]) }
        if let tab = lageTabelle(st.runde) {
            if lv < tab.level { m("level_hinten", 0.55 + 0.2 * Double(min(2, tab.level - lv)), "LEVEL", ["profi": .zahl(tab.level), "level": .zahl(lv)]) }
            if lv > tab.level { m("level_vorn", 0.45, "SPAREN", ["profi": .zahl(tab.level), "level": .zahl(lv)]) }
            if hp <= tab.hp[0] { m("hp_tief", hp <= 30 ? 0.85 : 0.65, "ROLLEN", ["hp": .zahl(hp), "profi": .zahl(tab.hp[1])]) }
            if hp >= tab.hp[2] { m("hp_hoch", 0.5, "SPAREN", ["hp": .zahl(hp)]) }
            if gold <= tab.gold[0] - 8 { m("gold_hinten", 0.45, "SPAREN", ["gold": .zahl(gold), "profi": .zahl(tab.gold[1])]) }
            if gold >= tab.gold[2] + 10 { m("gold_vorn", 0.55, "AUSGEBEN", ["gold": .zahl(gold), "profi": .zahl(tab.gold[1])]) }
        }
        if serie >= 3 { m("siegesserie", 0.5 + 0.05 * Double(min(serie, 6)), "LEVEL", ["zahl": .zahl(serie)]) }
        if serie <= -3 { m("niederlagenserie", 0.5 + 0.05 * Double(min(-serie, 6)), "SPAREN", ["zahl": .zahl(-serie)]) }
        if spaet || notfall { m("letzte_chance", 0.9, zug == .level ? "LEVEL" : "ROLLEN", ["hp": .zahl(hp)]) }
        let fig = st.figuren.flatMap { $0 == 0 ? nil : $0 }
        let summe = Self.summe(st.brett.values)
        let sicher = !st.brett.isEmpty && abs(summe - Double(fig ?? lv)) <= 1.5
        if let fig, fig < lv { m("platz_frei", 0.75, "KAUFEN", ["frei": .zahl(lv - fig)]) }
        if pyke85, let pyke { m("gold_ziel", 0.9, "SPAREN", ["unit": .text(pyke), "ziel": .zahl(pz), "fehlt": .zahl(max(0, pz - gold))]) }
        if zug == .xpTeil { m("xp_ueberschuss", 0.7, "LEVEL", ["zahl": .zahl(teil), "gold": .zahl(gold - 4 * teil)]) }
        if (st.brett[h] ?? 0) > 0.6 {
            m("carry_da", 0.6, "BLEIBEN", ["unit": .text(h)])
        } else if sicher && stage >= 4 && hk != 0 {
            let chance = Self.pool[hk] != nil && (Self.odds[lv]?[hk - 1] ?? 0) >= 10
            m("carry_fehlt", 0.7, chance ? "ROLLEN" : "LEVEL", ["unit": .text(h)])
        }
        if tf != nil && Self.odds[lv]![hk - 1] == 0 { m("odds_null", 0.8, "LEVEL", ["unit": .text(h), "level": .zahl(lv)]) }
        if let tf, tf >= 0.5, aus >= 10 { m("treffer_hoch", 0.5 + 0.4 * tf, "ROLLEN", ["unit": .text(h), "chance": .zahl(prozent(tf)), "gold": .zahl(aus), "stern": stern]) }
        if let tf, tf < 0.25, aus >= 20 { m("treffer_tief", 0.6, "SPAREN", ["unit": .text(h), "chance": .zahl(prozent(tf)), "gold": .zahl(aus), "stern": stern]) }
        if let tn, let tf, tn > tf + 0.05 { m("level_vor_roll", 0.7, "LEVEL", ["unit": .text(h), "jetzt": .zahl(prozent(tf)), "danach": .zahl(prozent(tn)), "stern": stern]) }
        if p[top]! >= 0.45 && stage >= 3 && top == plan { m("richtung_klar", 0.5 + 0.4 * p[top]!, halten ? "BLEIBEN" : "WECHSELN", ["comp": .text(top)]) }
        if p[top]! < 0.2 { m("richtung_offen", 0.6, "OFFEN", ["comp": .liste(ko.prefix(3).map(\.name))]) }
        if !halten { m("richtung_dreht", 0.9, "WECHSELN", ["von": .text(aktuell), "nach": .text(top)]) }
        let iw = Dictionary(uniqueKeysWithValues: ko.prefix(5).map { ($0.name, itemwert(st.komponenten, st.fertig, buch.plaene[$0.name]!.haupt)) })
        if let w = iw[plan], w >= 0.6 { m("items_passen", 0.5 + 0.3 * w, "BLEIBEN", ["unit": .text(h)]) }
        if !st.fertig.isEmpty, let w = iw[plan], w < 0.2, let beste = iw.max(by: { ($0.value, $0.key) < ($1.value, $1.key) }), beste.value >= 0.55 {
            m("items_falsch", 0.6, "WECHSELN", ["comp": .text(beste.key)])
        }
        let akt = st.traits.filter { e in e.value >= buch.traits[e.key] ?? 99 && P.traits.contains { $0.name == e.key } }.keys.sorted()
        if akt.count >= 2 { m("traits_aktiv", 0.45 + 0.05 * Double(akt.count), "BLEIBEN", ["traits": .liste(Array(akt.prefix(3)))]) }
        if x.stil == "reroll" {
            let rl = [1: 5, 2: 6, 3: 7][hk] ?? 8
            if lv == rl && (stage == 3 || stage == 4) && hab < 9 { m("reroll_fenster", 0.75, "ROLLEN", ["unit": .text(h), "level": .zahl(rl)]) }
            if lv < rl { m("reroll_level", 0.6, "LEVEL", ["level": .zahl(rl)]) }
        }

        var karten: [EngineKarte] = []
        for (i, v) in kaufMerkmale(st).enumerated() {
            guard let v, let b = st.shop[i] else { continue }
            var s = Self.sigma(modell.kauf.wert(v))
            let n = stueck(st, b)
            let spaeter = buch.kosten(b) == gold + 1
            if buch.kosten(b) > gold + 1 { s = 0 }
            let grund = n % 3 == 2 ? "upgrade" : b == h ? "carry" : P.hat(b) ? "plan" : v[11] > 0 ? "trait" : "stark"
            karten.append(EngineKarte(platz: i, unit: b, wert: Self.rund(s, 3), spaeter: spaeter, grund: grund))
            if n % 3 == 2 && n < 9 && P.hat(b) { m("shop_upgrade", 0.8, "KAUFEN", ["unit": .text(b)]) }
        }
        return EngineUrteil(zug: zug, xp: Self.rund(px, 3), level: Self.rund(pl, 3), teil: zug == .xpTeil ? teil : 0, roll: Self.rund(pr, 3), plan: plan, wechsel: !halten,
                            kompass: ko.prefix(5).map { EngineAnteil(comp: $0.name, wert: Self.rund($0.wert, 3)) }, boden: boden, xpgold: xg,
                            treffer: tf.map { Self.rund($0, 3) }, trefferNachLevel: tn.map { Self.rund($0, 3) }, ziel: EngineZiel(unit: h, habe: hab, will: will),
                            karten: karten.sorted { (-$0.wert, $0.platz) < (-$1.wert, $1.platz) }, faelle: aehnlich(st),
                            marker: mk.sorted { (-$0.staerke, $0.id) < (-$1.staerke, $1.id) })
    }
}
