import Foundation

struct Bestand {
    static let alter = 1, fremdNoetig = 5, fertigNoetig = 2, fehltRunden = 2, wenigerRunden = 4
    private static let mindestAnteil = 0.8

    private var fremdZahl = 0
    private var wartet: String?
    private var vorher: EigenerStand?
    private var merk: [String: Merk] = [:]
    private(set) var stand: EigenerStand?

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
