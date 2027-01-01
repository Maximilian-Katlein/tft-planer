import Foundation

struct KaderWissen {
    var kopien: [String: Int] = [:]
    var gesehen: Set<String> = []
    var brett: [String: Double] = [:]
    var brettGanz = false
    var kosten: (String) -> Int = { _ in 0 }
    var level: Int? = nil
}

struct Kader {
    static let gewiss = 1.0
    private static let boden = 0.005, scharf = 0.8, genug = 0.6, genugGelesen = 0.25, gleicherOrt = 2.0, grenze = -2.6, gekauft = 1.5, aufBrett = 1.2, nichtAufBrett = -0.8
    private static let unmoeglich = -2.5, ungesehen = -0.5, kaumAufBrett = 0.05, klar = 0.8, fremdling = 0.1, wechsel = 3.0
    private static let blickzahl = 8, verdecktMax = 5, fremdNoetig = 5, fehltLesungen = 12, fehltRunden = 3, sternblicke = 5, genugShops = 12, genugGesehen = 3

    private struct Ort: Hashable { var row = -1, col = -1, bank = 0 }

    private struct Blick {
        let runde: Runde
        let ort: Ort
        var summe: [String: Double] = [:]
        var zahl = 0
    }

    private struct Spur {
        var ort = Ort()
        var items: [String] = []
        var blicke: [Blick] = []
        var sterne: [Int] = []
        var gesagt: String?
        var fehlt = 0, ohne = 0, gesehen = 0
        var ohneBei: Runde?

        var stufe: Int {
            let da = Set(sterne.filter { $0 > 0 })
            return da.max { a, b in
                let x = sterne.filter { $0 == a }.count, y = sterne.filter { $0 == b }.count
                return x != y ? x < y : sterne.lastIndex(of: a)! < sterne.lastIndex(of: b)!
            } ?? 0
        }
    }

    private struct Figur {
        let ort: Ort
        let unit: String?
        let sterne: Int
        let items: [String]
        let sicher: Double
        var moeglich: [UnitWert]
    }

    private typealias Wahl = (unit: String?, wert: Double)

    private var spuren: [Spur] = []
    private var fremd = 0

    mutating func vergiss() { self = Kader() }

    private static func figuren(_ b: GegnerBild) -> [Figur] {
        b.eigene.map { Figur(ort: Ort(row: $0.row, col: $0.col), unit: $0.unit, sterne: $0.sterne, items: $0.items, sicher: $0.sicher, moeglich: kandidaten($0.unit, $0.sicher, $0.moeglich)) }
            + b.bank.map { Figur(ort: Ort(bank: $0.platz), unit: $0.unit, sterne: $0.sterne, items: $0.items, sicher: $0.sicher, moeglich: kandidaten($0.unit, $0.sicher, $0.moeglich)) }
    }

    private static func kandidaten(_ unit: String?, _ sicher: Double, _ moeglich: [UnitWert]) -> [UnitWert] {
        guard let unit, moeglich.isEmpty else { return moeglich }
        return [UnitWert(unit: unit, wert: sicher)]
    }

    private static func vorwissen(_ unit: String, _ brett: Bool, _ w: KaderWissen) -> Double {
        var v = 0.0
        if w.kopien[unit] ?? 0 > 0 { v += gekauft }
        else if let level = w.level, Engine.chance(level, w.kosten(unit)) == 0 { v += unmoeglich }
        else if w.gesehen.count >= genugShops && !w.gesehen.contains(unit) { v += ungesehen }
        if brett && !w.brett.isEmpty {
            let p = w.brett[unit] ?? 0
            v += p >= 0.5 ? aufBrett : w.brettGanz && p < 0.02 ? nichtAufBrett : 0
        }
        return v
    }

    private static func urteil(_ s: Spur, _ w: KaderWissen, _ ohne: Set<String> = []) -> [String: Double] {
        if let g = s.gesagt, !ohne.contains(g) { return [g: gewiss] }
        let units = Set(s.blicke.flatMap(\.summe.keys)).subtracting(ohne).sorted()
        if units.isEmpty { return [:] }
        func gewicht(_ b: Blick) -> Double { scharf * min(1, 0.6 + 0.1 * Double(b.zahl)) }
        let punkte = units.map { u in s.blicke.reduce(0.0) { $0 + gewicht($1) * log(($1.summe[u] ?? 0) / Double($1.zahl) + boden) } + vorwissen(u, s.ort.bank == 0, w) }
        let hoch = punkte.max()!, rest = s.blicke.reduce(0.0) { $0 + gewicht($1) * log(boden * 2) }
        let summe = punkte.reduce(0.0) { $0 + exp($1 - hoch) } + exp(rest - hoch)
        return Dictionary(uniqueKeysWithValues: zip(units, punkte.map { exp($0 - hoch) / summe }))
    }

    private static func passung(_ s: Spur, _ urteil: [String: Double], _ f: Figur) -> Double {
        let gleich = f.moeglich.isEmpty ? 0.3 : f.moeglich.reduce(0.0) { $0 + $1.wert * (urteil[$1.unit] ?? 0) }
        var p = log(gleich + boden)
        if let k = f.moeglich.max(by: { $0.wert < $1.wert }), k.wert >= klar, gleich < fremdling, urteil[k.unit] ?? 0 < fremdling { p -= wechsel }
        if s.ort == f.ort { p += s.fehlt > 3 ? gleicherOrt / 2 : gleicherOrt }
        let stufe = s.stufe
        if f.sterne > 0 && stufe > 0 && f.sterne != stufe { p -= f.sterne < stufe ? 1.2 : 0.4 }
        var rest = f.items, fehlen = 0
        for i in s.items {
            if let k = rest.firstIndex(of: i) { rest.remove(at: k) } else { fehlen += 1 }
        }
        if fehlen > 0 { p -= min(1.5, 0.6 * Double(fehlen)) }
        else if !s.items.isEmpty { p += 0.3 * Double(s.items.count) }
        return p
    }

    mutating func lies(_ bild: GegnerBild, _ runde: Runde, _ wissen: KaderWissen) -> GegnerBild {
        guard bild.ruhig, bild.phase == .planung || bild.phase == .planungEnde else { return bild }
        let figuren = Self.figuren(bild)
        if figuren.isEmpty { return bild }
        let urteile = spuren.map { Self.urteil($0, wissen) }
        var paare: [(i: Int, j: Int, p: Double)] = []
        for i in spuren.indices {
            for j in figuren.indices {
                let p = Self.passung(spuren[i], urteile[i], figuren[j])
                if p > Self.grenze { paare.append((i, j, p)) }
            }
        }
        paare.sort { $0.p != $1.p ? $0.p > $1.p : ($0.i, $0.j) < ($1.i, $1.j) }
        var zu: [Int: Int] = [:], frei = Set(spuren.indices)
        for (i, j, _) in paare where frei.contains(i) && zu[j] == nil {
            zu[j] = i
            frei.remove(i)
        }
        if spuren.count >= 3 && figuren.count >= 3 && zu.count * 2 < figuren.count {
            fremd += 1
            if fremd < Self.fremdNoetig { return bild }
            spuren = []
            (zu, frei) = ([:], [])
        }
        fremd = 0
        for i in frei {
            spuren[i].fehlt += 1
            if spuren[i].ohneBei != runde { (spuren[i].ohne, spuren[i].ohneBei) = (spuren[i].ohne + 1, runde) }
        }
        var meine: [Int] = []
        for j in figuren.indices {
            let i = zu[j] ?? spuren.count
            if i == spuren.count { spuren.append(Spur()) }
            Self.ergaenze(&spuren[i], figuren[j], runde)
            meine.append(i)
        }
        let bleibt = spuren.indices.filter { spuren[$0].fehlt < Self.fehltLesungen && spuren[$0].ohne < Self.fehltRunden }
        let neu = Dictionary(uniqueKeysWithValues: bleibt.enumerated().map { ($1, $0) })
        spuren = bleibt.map { spuren[$0] }
        meine = meine.map { neu[$0]! }

        var verdeckt = verdeckte(bild, meine, wissen.level)
        var namen = benenne(meine + verdeckt, figuren, wissen)
        var weg: Set<Int> = []
        for v in verdeckt.indices.reversed() {
            let unit = namen[meine.count + v].unit, stufe = spuren[verdeckt[v]].stufe
            let faellt = unit.map { u in wissen.brettGanz && wissen.brett[u] ?? 0 < Self.kaumAufBrett || meine.indices.contains { namen[$0].unit == u && spuren[meine[$0]].stufe > stufe } } ?? true
            if !faellt { continue }
            weg.insert(verdeckt[v])
            verdeckt.remove(at: v)
            namen.remove(at: meine.count + v)
        }
        var aus = bild
        let n = bild.eigene.count
        for j in aus.eigene.indices { (aus.eigene[j].unit, aus.eigene[j].sicher, aus.eigene[j].sterne) = (namen[j].unit, namen[j].wert, spuren[meine[j]].stufe) }
        for j in aus.bank.indices { (aus.bank[j].unit, aus.bank[j].sicher, aus.bank[j].sterne) = (namen[n + j].unit, namen[n + j].wert, spuren[meine[n + j]].stufe) }
        for (v, i) in verdeckt.enumerated() {
            let s = spuren[i], w = namen[meine.count + v]
            aus.eigene.append(LeserFigur(unit: w.unit, sterne: s.stufe, items: s.items, row: s.ort.row, col: s.ort.col, sicher: w.wert))
        }
        if !weg.isEmpty { spuren = spuren.indices.filter { !weg.contains($0) }.map { spuren[$0] } }
        return aus
    }

    private func verdeckte(_ bild: GegnerBild, _ meine: [Int], _ level: Int?) -> [Int] {
        let belegt = Set(meine.map { spuren[$0].ort })
        let platz = bild.frei == true ? 0 : (level ?? 0) - bild.eigene.count
        let da = spuren.indices.filter { i in
            let s = spuren[i]
            return s.fehlt > 0 && s.ort.bank == 0 && !belegt.contains(s.ort) && s.gesehen >= Self.genugGesehen && s.fehlt <= Self.verdecktMax && (s.ohne <= 1 || bild.frei == false)
        }
        return Array(stabil(Array(da)) { (spuren[$0].fehlt, spuren[$0].ort.row, spuren[$0].ort.col) < (spuren[$1].fehlt, spuren[$1].ort.row, spuren[$1].ort.col) }.prefix(max(0, platz)))
    }

    private static func ergaenze(_ s: inout Spur, _ f: Figur, _ runde: Runde) {
        (s.ort, s.fehlt, s.ohne, s.ohneBei) = (f.ort, 0, 0, nil)
        s.gesehen += 1
        s.items = f.items
        s.sterne.append(f.sterne)
        if s.sterne.count > sternblicke { s.sterne.removeFirst() }
        var moeglich = f.moeglich
        if f.sicher >= gewiss, let u = f.unit {
            s.gesagt = u
            s.blicke = []
            moeglich = [UnitWert(unit: u, wert: gewiss)]
        } else { s.gesagt = nil }
        if moeglich.isEmpty { return }
        var k = s.blicke.firstIndex { $0.runde == runde && $0.ort == f.ort }
        if k == nil {
            s.blicke.append(Blick(runde: runde, ort: f.ort))
            if s.blicke.count > blickzahl { s.blicke.removeFirst() }
            k = s.blicke.count - 1
        }
        s.blicke[k!].zahl += 1
        for m in moeglich { s.blicke[k!].summe[m.unit, default: 0] += m.wert }
    }

    private func benenne(_ alle: [Int], _ figuren: [Figur], _ wissen: KaderWissen) -> [Wahl] {
        var verboten = [Set<String>](repeating: [], count: alle.count)
        func waehle(_ j: Int) -> Wahl {
            Self.urteil(spuren[alle[j]], wissen, verboten[j]).min { $0.value != $1.value ? $0.value > $1.value : $0.key < $1.key }.map { ($0.key, $0.value) } ?? (nil, 0)
        }
        var wahl = alle.indices.map(waehle)
        for _ in alle.indices {
            var gruppen: [String: [Int]] = [:], reihe: [String] = []
            for j in alle.indices {
                let stufe = spuren[alle[j]].stufe
                guard let u = wahl[j].unit, stufe == 1 || stufe == 2 else { continue }
                let k = "\(u)|\(stufe)"
                if gruppen[k] == nil { reihe.append(k) }
                gruppen[k, default: []].append(j)
            }
            guard let k = reihe.first(where: { gruppen[$0]!.count >= 3 }) else { break }
            let schwach = gruppen[k]!.min { (wahl[$0].wert, $0) < (wahl[$1].wert, $1) }!
            verboten[schwach].insert(wahl[schwach].unit!)
            wahl[schwach] = waehle(schwach)
        }
        return wahl.enumerated().map { j, w in
            w.wert >= (j < figuren.count && figuren[j].unit == w.unit ? Self.genugGelesen : Self.genug) ? w : (nil, w.wert)
        }
    }
}
