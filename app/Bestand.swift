import Foundation

struct Bestand {
    static let alter = 1, fremdNoetig = 5, fertigNoetig = 2, fehltRunden = 2, wenigerRunden = 4, zusageLocker = 6, zusageRunden = 3
    private static let mindestAnteil = 0.8, umzugSicher = 0.9

    private var fremdZahl = 0
    private var wartet: String?
    private var vorher: EigenerStand?
    private var merk: [String: Merk] = [:]
    private(set) var stand: EigenerStand?
    private var zusagen: [Zusage] = []
    private var zuletzt: Set<Spur> = []

    private struct Ort: Hashable { var row = -1, col = -1, bank = 0 }

    private struct Spur: Hashable { let ort: Ort, unit: String? }

    private struct Figur {
        let ort: Ort
        var unit: String?
        var sterne: Int
        var items: [String]
        var sicher: Double
    }

    private struct Zusage {
        let unit: String
        var sterne: Int
        let items: [String]
        let unklar: Int
        var ort: Ort
        var roh: Set<String>
        let runde: Runde
        var fehlt = 0
        var ohne = 0
        var ohneBei: Runde?

        var fest: Bool { fehlt < Bestand.zusageLocker }
    }

    private struct Merk {
        var zwei = 0
        var zweiBei: Runde?
        var drei = 0
        var dreiBei: Runde?
        var items: [String] = []
        var fehlt = 0
        var fehltBei: Runde?

        var sterne: Int { drei >= Bestand.fertigNoetig ? 3 : zwei >= Bestand.fertigNoetig ? 2 : 0 }
    }

    var fertig: [String: Int] { merk.compactMapValues { $0.sterne >= 3 ? 9 : $0.sterne == 2 ? 3 : nil } }

    var unsicher: Bool { fremdZahl > 0 || wartet != nil }

    mutating func vergiss() { self = Bestand() }

    private static func figuren(_ b: GegnerBild) -> [Figur] {
        b.eigene.map { Figur(ort: Ort(row: $0.row, col: $0.col), unit: $0.unit, sterne: $0.sterne, items: $0.items, sicher: $0.sicher) }
            + b.bank.map { Figur(ort: Ort(bank: $0.platz), unit: $0.unit, sterne: $0.sterne, items: $0.items, sicher: $0.sicher) }
    }

    private static func mit(_ b: GegnerBild, _ neu: [Ort: Figur]) -> GegnerBild {
        var aus = b
        for i in aus.eigene.indices {
            guard let n = neu[Ort(row: aus.eigene[i].row, col: aus.eigene[i].col)] else { continue }
            (aus.eigene[i].unit, aus.eigene[i].sterne, aus.eigene[i].items, aus.eigene[i].sicher) = (n.unit, n.sterne, n.items, 1)
        }
        for i in aus.bank.indices {
            guard let n = neu[Ort(bank: aus.bank[i].platz)] else { continue }
            (aus.bank[i].unit, aus.bank[i].sterne, aus.bank[i].items, aus.bank[i].sicher) = (n.unit, n.sterne, n.items, 1)
        }
        return aus
    }

    private static func vertraegt(_ gelesen: [String], _ gesagt: [String], _ unklar: Int) -> Bool {
        var rest = gesagt, fremd = 0
        for i in gelesen {
            if let k = rest.firstIndex(of: i) { rest.remove(at: k) } else { fremd += 1 }
        }
        return fremd <= unklar || rest.isEmpty
    }

    private static func erfuellt(_ f: Figur, _ z: Zusage, _ runde: Runde) -> Figur {
        let gesagt = z.runde == runde && z.unklar == 0 && f.items.count <= z.items.count || z.items.count > f.items.count
        return Figur(ort: f.ort, unit: z.unit, sterne: max(f.sterne, z.sterne), items: gesagt ? z.items : f.items, sicher: 1)
    }

    private func gehoertAnderen(_ bild: GegnerBild, _ runde: Runde, _ gekauft: Set<String>) -> Bool {
        gueltig(runde).map { Self.fremd(bild, $0, gekauft) } ?? false
    }

    mutating func zugesagt(_ bild: GegnerBild, _ runde: Runde, gekauft: Set<String>) -> GegnerBild {
        guard !zusagen.isEmpty, bild.ruhig, bild.phase == .planung || bild.phase == .planungEnde, !gehoertAnderen(bild, runde, gekauft) else { return bild }
        let figuren = Self.figuren(bild), gesehen = zuletzt
        var frei = figuren, neu: [Ort: Figur] = [:], treffer: [Int: Figur] = [:]
        func roh(_ z: Zusage, _ f: Figur) -> Bool { f.unit == z.unit || z.fest && (f.unit.map(z.roh.contains) ?? true) }
        func items(_ z: Zusage, _ f: Figur) -> Bool { Self.vertraegt(f.items, z.items, z.unklar) }
        func passt(_ z: Zusage, _ f: Figur) -> Bool { (f.sterne <= 0 || f.sterne >= z.sterne) && items(z, f) }
        func neuDort(_ f: Figur) -> Bool { !gesehen.contains(Spur(ort: f.ort, unit: f.unit)) }
        let regeln: [(Zusage, Figur) -> Bool] = [
            { z, f in f.ort == z.ort && roh(z, f) && items(z, f) },
            { z, f in f.ort != z.ort && f.unit == z.unit && passt(z, f) },
            { z, f in f.ort != z.ort && z.fest && f.unit.map(z.roh.contains) ?? false && passt(z, f) && neuDort(f) },
            { z, f in f.ort != z.ort && f.unit == nil && !z.items.isEmpty && !f.items.isEmpty && passt(z, f) && neuDort(f) },
            { z, f in f.ort == z.ort && z.fest && f.sicher < Self.umzugSicher && passt(z, f) }
        ]
        for regel in regeln {
            for (n, z) in zusagen.enumerated() where treffer[n] == nil {
                guard let i = frei.firstIndex(where: { regel(z, $0) }) else { continue }
                let f = frei.remove(at: i)
                treffer[n] = f
                neu[f.ort] = Self.erfuellt(f, z, runde)
            }
        }
        for n in zusagen.indices {
            guard let f = treffer[n] else {
                zusagen[n].fehlt += 1
                if zusagen[n].ohneBei != runde { (zusagen[n].ohne, zusagen[n].ohneBei) = (zusagen[n].ohne + 1, runde) }
                continue
            }
            (zusagen[n].ohne, zusagen[n].ohneBei) = (0, nil)
            (zusagen[n].ort, zusagen[n].sterne, zusagen[n].fehlt) = (f.ort, max(zusagen[n].sterne, f.sterne), 0)
            if let r = f.unit, r != zusagen[n].unit { zusagen[n].roh.insert(r) }
        }
        zusagen.removeAll { $0.ohne >= Self.zusageRunden }
        zuletzt = Set(figuren.map { Spur(ort: $0.ort, unit: $0.unit) })
        return Self.mit(bild, neu)
    }

    static func getroffen(_ bild: GegnerBild, _ plaetze: [GegnerLeser.Platz]) -> GeleseneFigur? {
        let orte = Set(figuren(bild).map(\.ort))
        return plaetze.first { orte.contains(Ort(row: $0.row, col: $0.col, bank: $0.bank ?? 0)) }.map { GeleseneFigur(name: "", sterne: 0, row: $0.row, col: $0.col, bank: $0.bank, art: .laeuft) }
    }

    static func ergaenzt(_ bild: GegnerBild, _ t: TafelFigur, _ plaetze: [GegnerLeser.Platz]) -> GegnerBild {
        guard let p = plaetze.first, getroffen(bild, plaetze) == nil else { return bild }
        var aus = bild
        if let platz = p.bank { aus.bank.append(BankFigur(unit: t.unit, sterne: t.sterne, items: t.items, platz: platz, sicher: 1)) }
        else { aus.eigene.append(LeserFigur(unit: t.unit, sterne: t.sterne, items: t.items, row: p.row, col: p.col, sicher: 1)) }
        return aus
    }

    mutating func bestaetige(_ bild: GegnerBild, _ t: TafelFigur, _ plaetze: [GegnerLeser.Platz], _ runde: Runde, gekauft: Set<String>) -> (row: Int, col: Int, bank: Int?)? {
        guard bild.phase == .planung || bild.phase == .planungEnde else { return nil }
        let bekannt = gekauft.contains(t.unit) || zusagen.contains { $0.unit == t.unit } || gueltig(runde).map { s in s.brett.contains { $0.unit == t.unit } || s.bank.contains { $0.unit == t.unit } } ?? false
        if !bekannt && gehoertAnderen(bild, runde, gekauft) { return nil }
        let figuren = Self.figuren(bild)
        func wert(_ f: Figur, _ abstand: Double) -> Double {
            abstand + (f.sterne > 0 && f.sterne != t.sterne ? 0.5 : 0) + (Self.vertraegt(f.items, t.items, t.unklar) ? 0 : 0.5) - (f.unit == t.unit ? 0.35 : 0)
        }
        let nah = plaetze.compactMap { p in figuren.first { $0.ort == Ort(row: p.row, col: p.col, bank: p.bank ?? 0) }.map { (figur: $0, wert: wert($0, p.abstand)) } }
        guard let beste = nah.min(by: { $0.wert < $1.wert }), beste.wert <= 1.5 else { return nil }
        let f = beste.figur, falsch = f.unit.flatMap { $0 == t.unit ? nil : $0 }
        let woanders = zusagen.contains { $0.ort != f.ort && $0.unit == f.unit }
        zusagen.removeAll { $0.ort == f.ort }
        zusagen.append(Zusage(unit: t.unit, sterne: t.sterne, items: t.items, unklar: t.unklar, ort: f.ort, roh: falsch.map { [$0] } ?? [], runde: runde))
        if let falsch, !woanders, !figuren.contains(where: { $0.unit == falsch && $0.ort != f.ort && $0.sterne >= 2 }) { merk[falsch] = nil }
        if t.sterne >= 2 {
            merk[t.unit] = Merk(zwei: Self.fertigNoetig, zweiBei: runde, drei: t.sterne >= 3 ? Self.fertigNoetig : 0, dreiBei: t.sterne >= 3 ? runde : nil, items: t.items.count >= f.items.count ? t.items : f.items)
        }
        return (f.ort.row, f.ort.col, f.ort.bank == 0 ? nil : f.ort.bank)
    }

    mutating func merke(_ bild: GegnerBild, _ runde: Runde, level: Int?, gekauft: Set<String>) -> Bool {
        if !bild.ruhig || !(bild.phase == .planung || bild.phase == .planungEnde) { return false }
        if bild.eigene.count + bild.bank.count == 0 || level.map({ bild.eigene.count > $0 + 3 }) ?? false { return false }
        var alt = gueltig(runde)
        var fremd = alt.map { Self.fremd(bild, $0, gekauft) } ?? false
        if fremd, let v = vorher, Self.passt(v, runde), !Self.fremd(bild, v, gekauft) { (alt, fremd, vorher) = (v, false, nil) }
        if fremd {
            fremdZahl += 1
            if fremdZahl < Self.fremdNoetig { return false }
            vorher = alt
        }
        let fortsetzen = alt != nil && !fremd
        fremdZahl = 0
        var brett = fortsetzen ? StellungZuege.ergaenzt(bild.eigene, alt!.brett) : bild.eigene
        var bank = bild.bank.map { b -> BankFigur in
            guard b.unit == nil, fortsetzen, let x = alt!.bank.first(where: { $0.platz == b.platz && $0.sterne == b.sterne }), x.unit != nil else { return b }
            var n = b
            (n.unit, n.sicher) = (x.unit, x.sicher)
            return n
        }
        let eigen = !fremd && !(vorher.map { Self.passt($0, runde) } ?? false)
        if eigen { bessereAus(&brett, &bank) }
        let frei = bild.frei ?? (fortsetzen && alt!.runde == runde && alt!.brett.count == brett.count ? alt!.frei : nil)
        let neu = EigenerStand(runde: runde, brett: stabil(brett) { ($0.row, $0.col) < ($1.row, $1.col) }, bank: bank, frei: frei)
        let schluessel = Self.schluessel(neu)
        if fortsetzen && neu.brett.count + neu.bank.count < alt!.brett.count + alt!.bank.count && wartet != schluessel {
            wartet = schluessel
            return false
        }
        wartet = nil
        if eigen { erinnere(bild, neu, runde) }
        let anders = stand.map { Self.schluessel($0) != schluessel } ?? true
        stand = neu
        return anders
    }

    private func bessereAus(_ brett: inout [LeserFigur], _ bank: inout [BankFigur]) {
        for (unit, m) in merk.filter({ $0.value.sterne >= 2 }).sorted(by: { $0.key < $1.key }) {
            if brett.contains(where: { $0.unit == unit && $0.sterne >= m.sterne }) || bank.contains(where: { $0.unit == unit && $0.sterne >= m.sterne }) { continue }
            var i = brett.firstIndex { $0.unit == unit }
            if i == nil && !m.items.isEmpty { i = brett.firstIndex { $0.unit == nil && ($0.sterne <= 0 || $0.sterne == m.sterne) && $0.items.sorted() == m.items.sorted() } }
            if let i {
                (brett[i].unit, brett[i].sterne) = (unit, m.sterne)
            } else if let j = bank.firstIndex(where: { $0.unit == unit && $0.sterne <= 0 }) {
                bank[j].sterne = m.sterne
            }
        }
    }

    private mutating func erinnere(_ bild: GegnerBild, _ neu: EigenerStand, _ runde: Runde) {
        let roh = bild.eigene.map { ($0.unit, $0.sterne, $0.items) } + bild.bank.map { ($0.unit, $0.sterne, $0.items) }
        let verdeckt = Set(neu.brett.filter { $0.unit == nil }.map(\.sterne) + neu.bank.filter { $0.unit == nil }.map(\.sterne))
        var beste: [String: (sterne: Int, items: [String])] = [:]
        for (u, sterne, items) in roh where sterne >= 2 {
            guard let u else { continue }
            if let b = beste[u], (b.sterne, b.items.count) >= (sterne, items.count) { continue }
            beste[u] = (sterne, items)
        }
        for (u, b) in beste {
            var m = merk[u] ?? Merk()
            if m.zweiBei != runde { (m.zwei, m.zweiBei) = (m.zwei + 1, runde) }
            if b.sterne >= 3 && m.dreiBei != runde { (m.drei, m.dreiBei) = (m.drei + 1, runde) }
            if !b.items.isEmpty { m.items = b.items }
            merk[u] = m
        }
        for (unit, alt) in merk {
            var m = alt
            let sterne = max(2, m.sterne), gelesen = roh.contains { $0.0 == unit }
            if roh.contains(where: { $0.0 == unit && $0.1 >= sterne }) || neu.brett.contains(where: { $0.unit == unit }) && !gelesen {
                (m.fehlt, m.fehltBei) = (0, nil)
                merk[unit] = m
            } else if m.fehltBei != runde && !verdeckt.contains(sterne) && !verdeckt.contains(0) {
                (m.fehlt, m.fehltBei) = (m.fehlt + 1, runde)
                merk[unit] = m.fehlt >= (gelesen ? Self.wenigerRunden : Self.fehltRunden) ? nil : m
            }
        }
    }

    private static func fremd(_ bild: GegnerBild, _ alt: EigenerStand, _ gekauft: Set<String>) -> Bool {
        let kannte = Set(alt.brett.compactMap(\.unit) + alt.bank.compactMap(\.unit)).union(gekauft)
        let jetzt = bild.eigene.compactMap(\.unit) + bild.bank.compactMap(\.unit)
        return kannte.count >= 3 && jetzt.count >= 3 && jetzt.filter(kannte.contains).count * 2 < jetzt.count
    }

    private static func passt(_ s: EigenerStand, _ runde: Runde?) -> Bool {
        guard let runde else { return false }
        return StellungRegeln.abstand(s.runde, runde) <= alter && s.runde <= runde
    }

    func gueltig(_ runde: Runde?) -> EigenerStand? { stand.flatMap { Self.passt($0, runde) ? $0 : nil } }

    static func verlaesslich(_ s: EigenerStand) -> Bool {
        let alle = s.brett.count + s.bank.count
        return alle > 0 && Double(s.brett.filter { $0.unit != nil }.count + s.bank.filter { $0.unit != nil }.count) >= mindestAnteil * Double(alle)
    }

    static func kopien(_ s: EigenerStand) -> [String: Int] {
        var aus: [String: Int] = [:]
        for (u, sterne) in s.brett.map({ ($0.unit, $0.sterne) }) + s.bank.map({ ($0.unit, $0.sterne) }) {
            if let u { aus[u, default: 0] += sterne >= 3 ? 9 : sterne == 2 ? 3 : 1 }
        }
        return aus
    }

    static func schluessel(_ s: EigenerStand) -> String {
        s.brett.map { "\($0.unit ?? ""),\($0.sterne),\($0.row),\($0.col),\($0.items.joined(separator: "+"))" }.joined(separator: ";")
            + "|" + s.bank.map { "\($0.unit ?? ""),\($0.sterne),\($0.platz)" }.joined(separator: ";") + "|\(s.runde.text)|\(s.frei.map { "\($0)" } ?? "")"
    }
}
