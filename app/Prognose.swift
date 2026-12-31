import Foundation

enum Rundenfolge {
    static func index(_ r: Runde) -> Int {
        r.stage <= 1 ? min(max(r.round, 1), 4) - 1 : 4 + (r.stage - 2) * 7 + min(max(r.round, 1), 7) - 1
    }

    static func runde(_ i: Int) -> Runde {
        i < 4 ? Runde(stage: 1, round: i + 1) : Runde(stage: 2 + (i - 4) / 7, round: (i - 4) % 7 + 1)
    }

    static func kampf(_ i: Int) -> Bool { StellungRegeln.kampfrunde(runde(i)) }
}

struct Spielerlage: Hashable, Sendable {
    let werte: [Double]
    let kaempfe: Int

    var lebt: Bool { werte[0] > 0 }
}

struct Spielausgang: Hashable, Sendable {
    var plaetze: [[Double]]
    var sieg: [Int]
    var niederlage: [Int]
    var tod: [Double]

    func top4(_ i: Int) -> Double { plaetze[i][0..<4].reduce(0, +) }
}

struct Spieleingabe: Hashable, Sendable {
    let lage: [[Double]]
    let stage, runde, moeglich: Int
}

private struct Sitz {
    var hp, e0, e1, e2, w0, w1, w2, serie, dm, wd, level: Double
    var lebt: Bool
}

struct PrognoseModell: Sendable {
    struct Brett: Codable, Hashable, Sendable { let lobby, anzahl, sterne: Double }

    private struct Inhalt: Codable {
        let gewichte: [[Double]]
        let schaden: [[Double]]
        let frisch: [Double]
        let brett: Brett
        let ziffern: [[Double]]
        let partien: Int
    }

    let gewichte: [Double]
    let schaden: [[Double]]
    let frisch: [Double]
    let brett: Brett
    let ziffern: [[Double]]
    let partien: Int

    static let anzahl = 20_000, samen: UInt64 = 1, mindestensKaempfe = 2, mindestensZaehler = 300
    static let mitgeliefert = PrognoseModell(Daten.ordner.appending(path: "prognose.json"))

    init?(_ datei: URL) {
        guard let roh = try? Data(contentsOf: datei), let i = try? JSONDecoder().decode(Inhalt.self, from: roh),
              i.gewichte.count == 5, i.gewichte.allSatisfy({ $0.count == 8 }), i.schaden.count == 7, i.schaden.allSatisfy({ $0.count == 21 }),
              i.frisch.count == 5, i.ziffern.count == 10, i.ziffern.allSatisfy({ $0.count == 96 }) else { return nil }
        (gewichte, schaden, frisch, brett, ziffern, partien) = (i.gewichte.flatMap { $0 }, i.schaden, i.frisch, i.brett, i.ziffern, i.partien)
    }

    private static let grundschaden: [Double] = [0, 0, 5, 10, 11.5, 14, 16, 17, 18]
    private static let abklingen: [Double] = [0.5, 0.75, 0.92]

    static func reihe(_ roh: [Int: Int], _ n: Int) -> [Int?] {
        var h = roh.filter { $0.key <= n && $0.key >= 0 }
        let w = h.keys.sorted()
        for j in w where h[j] == 10 && w.filter({ $0 >= j }).map({ h[$0]! }).max()! > 10 { h[j] = 100 }
        for _ in 0..<3 {
            let k = h.keys.sorted()
            var weg: [Int] = []
            for i in stride(from: 0, to: k.count - 2, by: 1) {
                let a = h[k[i]]!, b = h[k[i + 1]]!, c = h[k[i + 2]]!
                if b < c - 3 && a >= c - 3 || b > a + 3 { weg.append(k[i + 1]) }
            }
            if weg.isEmpty { break }
            for b in weg { h[b] = nil }
        }
        let k = h.keys.sorted()
        var aus = [Int?](repeating: nil, count: n + 1)
        for j in k { aus[j] = h[j] }
        for (a, b) in zip(k, k.dropFirst()) {
            let kaempfe = (a..<b).filter(Rundenfolge.kampf)
            if h[a] == h[b] {
                for j in a..<b { aus[j] = h[a] }
            } else if kaempfe.count == 1 {
                for j in a..<kaempfe[0] + 1 { aus[j] = h[a] }
                for j in stride(from: kaempfe[0] + 1, to: b, by: 1) { aus[j] = h[b] }
            } else if kaempfe.isEmpty {
                for j in stride(from: a + 1, to: b, by: 1) { aus[j] = h[a] }
            }
        }
        return aus
    }

    static func zustand(_ h: [Int: Int], _ level: [Int: Int], _ n: Int) -> Spielerlage {
        let o = reihe(h, n)
        var e = [0.0, 0, 0], w = [0.0, 0, 0], serie = 0.0, dm = 0.0, wd = 0.0, hp = 100.0, kaempfe = 0
        for j in 0...n {
            if let v = o[j] { hp = Double(v) }
            guard j < n, Rundenfolge.kampf(j), let a = o[j], let b = o[j + 1], a > 0, b <= a else { continue }
            let verloren = b < a, s = verloren ? -1.0 : 1.0
            kaempfe += 1
            for q in 0..<3 {
                e[q] = e[q] * abklingen[q] + s
                w[q] = w[q] * abklingen[q] + 1
            }
            serie = verloren ? (serie <= 0 ? serie - 1 : -1) : (serie >= 0 ? serie + 1 : 1)
            dm *= 0.7
            wd *= 0.7
            if verloren && a >= 23 && b > 0 {
                dm += (Double(a - b) - grundschaden[min(Rundenfolge.runde(j).stage, 8)]) / 3
                wd += 1
            }
        }
        let l = level.keys.sorted().filter { $0 <= n }.map { level[$0]! }
        var stufe = 3.0
        if let letzte = l.last {
            if l.count < 2 || (0...1).contains(letzte - l[l.count - 2]) {
                stufe = Double(letzte)
            } else {
                let drei = l.suffix(3).sorted()
                stufe = Double(drei[drei.count / 2])
            }
        }
        return Spielerlage(werte: [hp > 0 ? 1 : 0, hp] + e + w + [serie, dm, wd, stufe], kaempfe: kaempfe)
    }

    static func stufe(_ stage: Int) -> Int { min(max(stage, 2), 6) - 2 }

    func staerke(_ a: [Double], stage: Int) -> Double {
        let x = [a[2] / (a[5] + 1), a[3] / (a[6] + 1), a[4] / (a[7] + 1), min(max(a[8], -5), 5) / 5,
                 a[9] / (a[10] + 0.5), a[1] / 100, log(max(a[1], 1) / 50), a[11]]
        let w = Self.stufe(stage) * 8
        return (0..<8).reduce(0) { $0 + x[$1] * gewichte[w + $1] }
    }

    static func begrenzt(_ p: Double) -> Double { min(max(p, 0.03), 0.97) }

    static func chance(_ ich: Double, _ er: Double) -> Double { begrenzt(1 / (1 + exp(er - ich))) }

    func hpVerlust(stage: Int) -> Int {
        let q = schaden[min(max(stage, 2), 8) - 2][1...19]
        return Int((q.reduce(0, +) / Double(q.count)).rounded())
    }

    func spiele(_ e: Spieleingabe, samen: UInt64 = PrognoseModell.samen, anzahl: Int = PrognoseModell.anzahl, ohneZufall: Bool = false) -> Spielausgang {
        let zufall = ohneZufall ? 0 : frisch[Self.stufe(e.stage)]
        return gewichte.withUnsafeBufferPointer { w in
            schaden.flatMap { $0 }.withUnsafeBufferPointer { q in
                simuliere(e, w.baseAddress!, q.baseAddress!, zufall, samen, anzahl)
            }
        }
    }

    static func weiche(_ top4: Double, _ fest: Spielausgang) -> (sieg: Double, niederlage: Double)? {
        guard min(fest.sieg[8], fest.niederlage[8]) >= mindestensZaehler else { return nil }
        func logit(_ v: Double) -> Double {
            let p = min(max(v, 0.004), 0.996)
            return log(p / (1 - p))
        }
        let versatz = logit(top4) - logit(fest.top4(0))
        func angebunden(_ z: [Int]) -> Double { 1 / (1 + exp(-(logit(Double(z[0..<4].reduce(0, +)) / Double(z[8])) + versatz))) }
        return (angebunden(fest.sieg), angebunden(fest.niederlage))
    }

    private func simuliere(_ e: Spieleingabe, _ W: UnsafePointer<Double>, _ Q: UnsafePointer<Double>, _ zufall: Double, _ samen: UInt64, _ anzahl: Int) -> Spielausgang {
        let rundenfolge = (1, 2, 3, 5, 6)
        let a = e.lage.map { x in Sitz(hp: x[1], e0: x[2], e1: x[3], e2: x[4], w0: x[5], w1: x[6], w2: x[7], serie: x[8], dm: x[9], wd: x[10], level: x[11], lebt: x[0] > 0) }
        let b = UnsafeMutablePointer<Sitz>.allocate(capacity: 8)
        let zahlen = UnsafeMutablePointer<Double>.allocate(capacity: 24)
        let ganz = UnsafeMutablePointer<Int>.allocate(capacity: 32)
        let gewonnen = UnsafeMutablePointer<Bool>.allocate(capacity: 8)
        var orte = [Int](repeating: 0, count: 64), auf = [Int](repeating: 0, count: 18), tot = [Int](repeating: 0, count: 8)
        defer {
            b.deallocate()
            zahlen.deallocate()
            ganz.deallocate()
            gewonnen.deallocate()
        }
        let ex = zahlen, z = zahlen + 8, d = zahlen + 16
        let o = ganz, pl = ganz + 8, td = ganz + 16, kl = ganz + 24
        var s: UInt64 = 0
        @inline(__always) func naechste() -> UInt64 {
            s &+= 0x9E3779B97F4A7C15
            var x = s
            x = (x ^ (x >> 30)) &* 0xBF58476D1CE4E5B9
            x = (x ^ (x >> 27)) &* 0x94D049BB133111EB
            return x ^ (x >> 31)
        }
        @inline(__always) func u() -> Double { Double(naechste() >> 11) * (1.0 / 9007199254740992.0) }
        func ab(_ r: Int) -> Int {
            switch r {
            case 0: rundenfolge.0
            case 1: rundenfolge.1
            case 2: rundenfolge.2
            case 3: rundenfolge.3
            default: rundenfolge.4
            }
        }
        for lauf in 0..<anzahl {
            s = samen &+ 0x1000003 &* UInt64(lauf)
            _ = naechste()
            for i in 0..<8 {
                b[i] = a[i]
                pl[i] = 0
                gewonnen[i] = false
            }
            var stage = e.stage, r = 0
            while r < 5 && ab(r) < e.runde { r += 1 }
            if r == 5 {
                stage += 1
                r = 0
            }
            var lebende = 0
            for i in 0..<8 where b[i].lebt { lebende += 1 }
            var erst = true, sieg0 = 0
            for i in 0..<8 {
                var g = 0.0
                for _ in 0..<12 { g += u() }
                ex[i] = (g - 6) * zufall
            }
            var runden = 0
            while runden < 60 && lebende > 1 {
                runden += 1
                var m = 0
                for i in 0..<8 where b[i].lebt {
                    o[m] = i
                    m += 1
                }
                var i = m - 1
                while i > 0 {
                    let j = Int(u() * Double(i + 1))
                    (o[i], o[j]) = (o[j], o[i])
                    i -= 1
                }
                if erst && b[0].lebt && e.moeglich != 0 {
                    var kn = 0
                    for i in 1..<8 where (e.moeglich >> i & 1) != 0 && b[i].lebt {
                        kl[kn] = i
                        kn += 1
                    }
                    if kn > 0 {
                        let g = kl[Int(u() * Double(kn))]
                        var p0 = 0, pg = 0
                        for i in 0..<m where o[i] == 0 { p0 = i }
                        var q = p0 ^ 1
                        if q >= m {
                            let t = o[0]
                            o[0] = o[p0]
                            o[p0] = t
                            p0 = 0
                            q = 1
                        }
                        for i in 0..<m where o[i] == g { pg = i }
                        let t = o[q]
                        o[q] = o[pg]
                        o[pg] = t
                    }
                }
                let gewicht = W + Self.stufe(stage) * 8
                let quantile = Q + (stage > 8 ? 6 : max(stage, 2) - 2) * 21
                for i in 0..<m {
                    let p = b[o[i]]
                    let hp = p.hp > 1 ? p.hp : 1, serie = p.serie > 5 ? 5 : p.serie < -5 ? -5 : p.serie
                    var v = gewicht[0] * p.e0 / (p.w0 + 1)
                    v += gewicht[1] * p.e1 / (p.w1 + 1)
                    v += gewicht[2] * p.e2 / (p.w2 + 1)
                    v += gewicht[3] * serie / 5
                    v += gewicht[4] * p.dm / (p.wd + 0.5)
                    v += gewicht[5] * p.hp / 100
                    v += gewicht[6] * log(hp / 50)
                    v += gewicht[7] * p.level
                    z[o[i]] = v + ex[o[i]]
                }
                for i in 0..<8 { d[i] = 0 }
                i = 0
                while i < m {
                    let x = o[i]
                    var y = 0, geist = false
                    if i + 1 < m {
                        y = o[i + 1]
                    } else {
                        y = o[Int(u() * Double(m - 1))]
                        geist = true
                    }
                    let wx = u() < 1 / (1 + exp(z[y] - z[x]))
                    let f = u() * 20
                    let f0 = Int(f)
                    let dd = floor(quantile[f0] + (quantile[f0 + 1] - quantile[f0]) * (f - Double(f0)) + 0.5)
                    gewonnen[x] = wx
                    if !wx { d[x] = dd }
                    if !geist {
                        gewonnen[y] = !wx
                        if wx { d[y] = dd }
                    }
                    i += 2
                }
                if erst && b[0].lebt { sieg0 = gewonnen[0] ? 1 : 0 }
                var t = 0
                for i in 0..<m {
                    let n = o[i], sieg = gewonnen[n], v = sieg ? 1.0 : -1.0
                    var p = b[n]
                    p.e0 = p.e0 * 0.5 + v
                    p.w0 = p.w0 * 0.5 + 1
                    p.e1 = p.e1 * 0.75 + v
                    p.w1 = p.w1 * 0.75 + 1
                    p.e2 = p.e2 * 0.92 + v
                    p.w2 = p.w2 * 0.92 + 1
                    p.serie = sieg ? (p.serie >= 0 ? p.serie + 1 : 1) : (p.serie <= 0 ? p.serie - 1 : -1)
                    if !sieg {
                        p.dm = p.dm * 0.7 + (d[n] - Self.grundschaden[stage > 8 ? 8 : stage]) / 3
                        p.wd = p.wd * 0.7 + 1
                        p.hp -= d[n]
                    } else {
                        p.dm *= 0.7
                        p.wd *= 0.7
                    }
                    b[n] = p
                    if p.hp <= 0 {
                        td[t] = n
                        t += 1
                        if erst { tot[n] += 1 }
                    }
                }
                for i in 0..<t {
                    var j = i + 1
                    while j < t {
                        if b[td[j]].hp < b[td[i]].hp { (td[i], td[j]) = (td[j], td[i]) }
                        j += 1
                    }
                }
                for i in 0..<t {
                    b[td[i]].lebt = false
                    pl[td[i]] = lebende
                    lebende -= 1
                }
                erst = false
                r += 1
                if r == 5 {
                    r = 0
                    stage += 1
                }
            }
            if lebende > 0 {
                for q in 0..<lebende {
                    var beste = -1
                    for i in 0..<8 where b[i].lebt && (beste < 0 || b[i].hp > b[beste].hp) { beste = i }
                    b[beste].lebt = false
                    pl[beste] = q + 1
                }
            }
            for i in 0..<8 where pl[i] != 0 { orte[i * 8 + pl[i] - 1] += 1 }
            if pl[0] != 0 {
                auf[sieg0 * 9 + pl[0] - 1] += 1
                auf[sieg0 * 9 + 8] += 1
            }
        }
        let n = Double(anzahl)
        return Spielausgang(plaetze: (0..<8).map { i in (0..<8).map { Double(orte[i * 8 + $0]) / n } },
                            sieg: Array(auf[9..<18]), niederlage: Array(auf[0..<9]), tod: tot.map { Double($0) / n })
    }
}

struct Brettwert: Hashable, Sendable {
    let zahl: Int
    let sterne: Double

    init?(_ units: [StellungUnit]) {
        guard !units.isEmpty else { return nil }
        zahl = units.count
        sterne = Double(units.reduce(0) { $0 + $1.sterne }) / Double(units.count)
    }
}

struct PrognoseEingabe: Hashable, Sendable {
    var runde: Runde
    var namen: [String?]
    var hp: [[Int: Int]]
    var level: [[Int: Int]]
    var markiert: Set<Int> = []
    var gegner: Int? = nil
    var eigenes: Brettwert? = nil
    var fremdes: Brettwert? = nil
}

struct PrognoseGegner: Hashable, Sendable {
    let name: String
    let chance: Double
}

struct PrognoseSpieler: Hashable, Sendable, Identifiable {
    let id: Int
    let name: String
    let hp: Int?
    let level: Int?
    let staerke: Double
    var top4: Double? = nil
    var sieg: Double? = nil
    var tod: Double? = nil
    let lebt: Bool

    var ich: Bool { id == 0 }
}

struct PrognosePunkt: Codable, Hashable, Sendable {
    var runde: String
    var top4: Double? = nil
    var sieg: Double? = nil
    var platz: Double? = nil
    var chance: Double? = nil
    var gewonnen: Bool? = nil

    var index: Int { Runde.lesen(runde).map(Rundenfolge.index) ?? 0 }

    func ergaenzt(_ alt: PrognosePunkt) -> PrognosePunkt {
        PrognosePunkt(runde: runde, top4: top4 ?? alt.top4, sieg: sieg ?? alt.sieg, platz: platz ?? alt.platz, chance: chance ?? alt.chance, gewonnen: gewonnen ?? alt.gewonnen)
    }
}

struct Wendepunkt: Hashable {
    let runde: String
    let gewonnen: Bool?
    let von, nach: Double
}

enum PrognoseAuswertung {
    static let wendeAb = 8, wendeHoechstens = 3, trefferAb = 10

    static func punkte(_ p: Double) -> Int { Int((p * 100).rounded()) }

    static func wendepunkte(_ verlauf: [PrognosePunkt]) -> [Wendepunkt] {
        let l = verlauf.filter { $0.top4 != nil }.sorted { $0.index < $1.index }
        let alle = zip(l, l.dropFirst()).map { a, b in Wendepunkt(runde: a.runde, gewonnen: a.gewonnen, von: a.top4!, nach: b.top4!) }
        let gross = alle.enumerated().filter { abs(punkte($0.element.nach) - punkte($0.element.von)) >= wendeAb }
            .sorted { a, b in
                let x = abs(punkte(a.element.nach) - punkte(a.element.von)), y = abs(punkte(b.element.nach) - punkte(b.element.von))
                return x != y ? x > y : a.offset < b.offset
            }
        return gross.prefix(wendeHoechstens).sorted { $0.offset < $1.offset }.map(\.element)
    }

    static func treffer(_ partien: [[PrognosePunkt]]) -> (richtig: Int, gesamt: Int) {
        let l = partien.flatMap { $0 }.compactMap { p -> Bool? in
            guard let c = p.chance, let g = p.gewonnen, c != 0.5 else { return nil }
            return (c > 0.5) == g
        }
        return (l.filter { $0 }.count, l.count)
    }
}

struct Prognose: Hashable, Sendable {
    var runde: Runde
    var gegner: [PrognoseGegner] = []
    var zufall = false
    var chance: Double? = nil
    var hpVerlust: Int? = nil
    var top4: Double? = nil
    var sieg: Double? = nil
    var platz: Double? = nil
    var beiSieg: Double? = nil
    var beiNiederlage: Double? = nil
    var tod: Double? = nil
    var kampf: PrognoseGegner? = nil
    var lobby: [PrognoseSpieler] = []
    var verlauf: [PrognosePunkt] = []

    var zeilen: [PrognoseGegner] {
        guard !zufall else { return [] }
        return Array(gegner.prefix(3))
    }

    var schwerster: PrognoseGegner? { kampf ?? gegner.first }

    var veraenderung: Int? {
        guard let top4 else { return nil }
        let jetzt = Rundenfolge.index(runde)
        guard let alt = verlauf.last(where: { $0.index < jetzt && $0.top4 != nil })?.top4 else { return nil }
        return PrognoseAuswertung.punkte(top4) - PrognoseAuswertung.punkte(alt)
    }

    mutating func ohneKampf() {
        gegner = []
        zufall = false
        chance = nil
        hpVerlust = nil
        kampf = nil
        beiSieg = nil
        beiNiederlage = nil
    }
}

struct PrognoseRechnung: Sendable {
    let prognose: Prognose
    let eingabe: Spieleingabe?
    let ausgang: Spielausgang?
    var fest: Spielausgang? = nil
}

extension PrognoseModell {
    func rechne(_ e: PrognoseEingabe, vorher: PrognoseRechnung? = nil) -> PrognoseRechnung {
        let n = Rundenfolge.index(e.runde), stage = e.runde.stage
        let lagen = (0..<8).map { Self.zustand(e.hp[$0], e.level[$0], n) }
        let z = lagen.map { staerke($0.werte, stage: stage) }
        let lebt = (0..<8).map { e.namen[$0] != nil && lagen[$0].lebt }
        let kampfrunde = StellungRegeln.kampfrunde(e.runde)
        let kaempft = kampfrunde && lagen[0].kaempfe >= Self.mindestensKaempfe && lebt[0]
        let moeglich = e.markiert.filter { $0 > 0 && $0 < 8 && lebt[$0] }.sorted()
        var p = Prognose(runde: e.runde)
        func gegen(_ j: Int) -> PrognoseGegner { PrognoseGegner(name: e.namen[j] ?? "", chance: Self.chance(z[0], z[j])) }
        if kaempft {
            let ziele = moeglich.isEmpty ? (1..<8).filter { lebt[$0] } : moeglich
            p.gegner = ziele.map(gegen).sorted { $0.chance != $1.chance ? $0.chance < $1.chance : $0.name < $1.name }
            p.zufall = moeglich.isEmpty && !ziele.isEmpty
            if !ziele.isEmpty {
                p.chance = p.gegner.reduce(0) { $0 + $1.chance } / Double(p.gegner.count)
                p.hpVerlust = hpVerlust(stage: stage)
            }
            if let j = e.gegner, j > 0, j < 8, lebt[j] {
                if let a = e.eigenes, let b = e.fremdes {
                    var logit = brett.lobby * (z[0] - z[j])
                    logit += brett.anzahl * Double(a.zahl - b.zahl)
                    logit += brett.sterne * (a.sterne - b.sterne)
                    p.kampf = PrognoseGegner(name: e.namen[j] ?? "", chance: Self.begrenzt(1 / (1 + exp(-logit))))
                } else {
                    p.kampf = gegen(j)
                }
            }
        }
        let vollstaendig = stage >= 3 && lebt[0] && (0..<8).allSatisfy { e.namen[$0] != nil && !e.hp[$0].isEmpty } && (1..<8).contains { lebt[$0] }
        var spiel: Spieleingabe?
        var ausgang: Spielausgang?
        var fest: Spielausgang?
        if vollstaendig {
            let maske = moeglich.reduce(0) { $0 | 1 << $1 }
            let s = Spieleingabe(lage: lagen.map(\.werte), stage: stage, runde: e.runde.round, moeglich: maske)
            let a = vorher?.eingabe == s ? vorher!.ausgang! : spiele(s)
            (spiel, ausgang) = (s, a)
            let ich = a.plaetze[0], summe = ich.reduce(0, +)
            p.top4 = a.top4(0)
            p.sieg = ich[0]
            var gewichtet = 0.0
            for i in 0..<8 { gewichtet += ich[i] * Double(i + 1) }
            p.platz = summe > 0 ? gewichtet / summe : nil
            p.tod = a.tod[0]
            if kampfrunde {
                let f = vorher?.eingabe == s && vorher?.fest != nil ? vorher!.fest! : spiele(s, ohneZufall: true)
                fest = f
                if let w = Self.weiche(a.top4(0), f) { (p.beiSieg, p.beiNiederlage) = (w.sieg, w.niederlage) }
            }
        }
        let leben = (0..<8).filter { lebt[$0] }
        let mittel = leben.isEmpty ? 0 : leben.reduce(0) { $0 + z[$1] } / Double(leben.count)
        p.lobby = (0..<8).compactMap { i in
            guard let name = e.namen[i] else { return nil }
            var s = PrognoseSpieler(id: i, name: name, hp: e.hp[i].isEmpty ? nil : Int(lagen[i].werte[1]), level: e.level[i].isEmpty ? nil : Int(lagen[i].werte[11]),
                                    staerke: z[i] - mittel, lebt: lebt[i])
            if let ausgang, lebt[i] {
                s.top4 = ausgang.top4(i)
                s.sieg = ausgang.plaetze[i][0]
                s.tod = ausgang.tod[i]
            }
            return s
        }
        return PrognoseRechnung(prognose: p, eingabe: spiel, ausgang: ausgang, fest: fest)
    }
}
