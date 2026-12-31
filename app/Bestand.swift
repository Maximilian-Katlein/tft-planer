import Foundation

struct Bestand {
    static let alter = 1, fremdNoetig = 5
    private static let mindestAnteil = 0.8

    private var fremdZahl = 0
    private var wartet: String?
    private var vorher: EigenerStand?
    private(set) var stand: EigenerStand?

    var unsicher: Bool { fremdZahl > 0 || wartet != nil }

    mutating func vergiss() { self = Bestand() }

    mutating func merke(_ bild: GegnerBild, _ runde: Runde, level: Int?, gekauft: Set<String>) -> Bool {
        if !bild.ruhig || !(bild.phase == .planung || bild.phase == .planungEnde) { return false }
        if bild.eigene.count + bild.bank.count == 0 || level.map({ bild.eigene.count > $0 + 3 }) ?? false { return false }
        var alt = gueltig(runde)
        var fremd = alt.map { Self.fremd(bild, $0, gekauft) } ?? false
        if fremd, let v = vorher, Self.passt(v, runde), !Self.fremd(bild, v, gekauft) { (alt, fremd) = (v, false) }
        if fremd {
            fremdZahl += 1
            if fremdZahl < Self.fremdNoetig { return false }
            vorher = alt
        }
        let fortsetzen = alt != nil && !fremd
        fremdZahl = 0
        let brett = fortsetzen ? StellungZuege.ergaenzt(bild.eigene, alt!.brett) : bild.eigene
        let bank = bild.bank.map { b -> BankFigur in
            guard b.unit == nil, fortsetzen, let x = alt!.bank.first(where: { $0.platz == b.platz && $0.sterne == b.sterne }), x.unit != nil else { return b }
            var n = b
            (n.unit, n.sicher) = (x.unit, x.sicher)
            return n
        }
        let frei = bild.frei ?? (fortsetzen && alt!.runde == runde && alt!.brett.count == brett.count ? alt!.frei : nil)
        let neu = EigenerStand(runde: runde, brett: stabil(brett) { ($0.row, $0.col) < ($1.row, $1.col) }, bank: bank, frei: frei)
        let schluessel = Self.schluessel(neu)
        if fortsetzen && neu.brett.count + neu.bank.count < alt!.brett.count + alt!.bank.count && wartet != schluessel {
            wartet = schluessel
            return false
        }
        wartet = nil
        let anders = stand.map { Self.schluessel($0) != schluessel } ?? true
        stand = neu
        return anders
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
