import Foundation

struct BrettFeld: Codable, Hashable { let row, col: Int }

struct GegnerFigur: Hashable {
    let x, y: Int
    let rot: Bool
    let feld: BrettFeld
    let abstand: Double
    let fuellung: Int
    var sterne: Int?
    var items: [String] = []
    var unbekannt = 0
}

enum GegnerLeser {
    struct Balken: Hashable { let x, y, breite: Int }

    static func balken(_ px: ItemLeser.Pixel, rot: Bool) -> [Balken] {
        let x0 = 330, x1 = 1580
        var funde: [Balken] = []
        func farbig(_ x: Int, _ y: Int) -> Bool { rot ? px.rotBalken(x, y) : px.gruen(x, y) }
        func dunkel(_ x: Int, _ y: Int) -> Bool {
            let i = (y * px.b + x) * 4
            return Int(px.roh[i]) + Int(px.roh[i + 1]) + Int(px.roh[i + 2]) < 200
        }
        func echt(_ x: Int, _ y: Int, _ n: Int) -> Bool {
            let oben = (x - 2..<x + 66).filter { s in (y - 4..<y).contains { dunkel(s, $0) } }.count
            guard Double(oben) / 68 > 0.75 else { return false }
            let links = (y..<y + 4).reduce(0) { s, r in s + (x - 6..<x - 1).filter { dunkel($0, r) }.count }
            guard Double(links) / 20 >= 0.3 else { return false }
            let voll = (y..<y + 4).reduce(0) { s, r in s + (x..<x + n).filter { farbig($0, r) }.count }
            return Double(voll) / Double(4 * n) >= 0.7
        }
        for y in 75..<765 {
            var x = x0
            while x < x1 {
                guard farbig(x, y) else { x += 1; continue }
                var ende = x + 1, letzte = x
                while ende < x1, ende - letzte <= 3 + 1 {
                    if farbig(ende, y) { letzte = ende }
                    ende += 1
                }
                let n = letzte + 1 - x
                if (5...82).contains(n), echt(x, y, n), !funde.contains(where: { abs($0.x - x) < 45 && abs($0.y - y) < 12 }) {
                    funde.append(Balken(x: x, y: y, breite: n))
                }
                x = letzte + 2
            }
        }
        return funde
    }

    private static let raster: [(rot: Bool, feld: BrettFeld, x: Double, y: Double)] = (-4..<4).flatMap { r in
        (0..<7).map { c in
            let m = r >= 0 ? 0.042 : r == -1 ? 0.03 : 0.025, k = r >= 0 ? -31.5 : -27
            let u = (Double(c) + 0.5 + (r % 2 == 0 ? 0 : 0.5)) / 7.5, v = (Double(r) + 0.5) / 4
            let p = BoardTrapez.standard.punkt(u: u, v: v, in: CGSize(width: 1920, height: 1080))
            return (r < 0, r < 0 ? BrettFeld(row: -1 - r, col: 6 - c) : BrettFeld(row: r, col: c), p.x + k + m * (p.x - 961), p.y - ([2, 3, -2].contains(r) ? 64 : 68))
        }
    }

    static func feld(x: Int, y: Int, rot: Bool) -> (feld: BrettFeld, abstand: Double)? {
        var bestes: (BrettFeld, Double, Double)?
        for f in raster where f.rot == rot {
            let dx = f.x - Double(x), dy = f.y - Double(y), d = (dx * dx + dy * dy * 0.2025).squareRoot()
            if d < bestes?.1 ?? .infinity { bestes = (f.feld, d, abs(dy)) }
        }
        return bestes.flatMap { $0.1 < 34 && $0.2 < 62 ? ($0.0, $0.1) : nil }
    }

    static func figuren(_ px: ItemLeser.Pixel) -> [GegnerFigur] {
        [false, true].flatMap { rot in
            balken(px, rot: rot).compactMap { b in
                feld(x: b.x, y: b.y, rot: rot).map { GegnerFigur(x: b.x, y: b.y, rot: rot, feld: $0.feld, abstand: $0.abstand, fuellung: b.breite) }
            }
        }
    }

    private static let bankAb = 656
    private static let bankNah = 48.0

    private static let bankMitten = (1...Bank.anzahl).map { BoardTrapez.standard.punkt(u: Bank.u($0), v: 1.229, in: CGSize(width: 1920, height: 1080)).x - 30 }

    static func bankfiguren(_ px: ItemLeser.Pixel) -> [(figur: GegnerFigur, platz: Int)] {
        var plaetze: [Int: GegnerFigur] = [:]
        for b in balken(px, rot: false) {
            if b.y < bankAb { continue }
            let platz = (1...Bank.anzahl).min { abs(bankMitten[$0 - 1] - Double(b.x)) < abs(bankMitten[$1 - 1] - Double(b.x)) }!
            let abstand = abs(bankMitten[platz - 1] - Double(b.x))
            if abstand >= bankNah || (plaetze[platz].map { $0.abstand <= abstand } ?? false) { continue }
            plaetze[platz] = GegnerFigur(x: b.x, y: b.y, rot: false, feld: BrettFeld(row: -1, col: -1), abstand: abstand, fuellung: b.breite)
        }
        return plaetze.keys.sorted().map { (plaetze[$0]!, $0) }
    }

    struct Platz: Hashable {
        let row, col: Int
        let bank: Int?
        let abstand: Double
    }

    static func plaetze(x: Double, y: Double) -> [Platz] {
        let groesse = CGSize(width: 1920, height: 1080)
        func weite(_ p: CGPoint, _ schub: Double = 0) -> Double { hypot((p.x + schub - x) / 58, (p.y - 24 - y) / 58) }
        let hex = (0..<4).flatMap { r in
            (0..<7).map { c in Platz(row: r, col: c, bank: nil, abstand: weite(BoardTrapez.standard.punkt(u: (Double(c) + 0.5 + (r % 2 == 0 ? 0 : 0.5)) / 7.5, v: (Double(r) + 0.5) / 4, in: groesse))) }
        }
        let bank = (1...Bank.anzahl).map { i in Platz(row: -1, col: -1, bank: i, abstand: weite(BoardTrapez.standard.punkt(u: Bank.u(i), v: 1.229, in: groesse), -17 + 4.5 * Double(i - 1))) }
        return (hex + bank).filter { $0.abstand < 1.35 }.sorted { $0.abstand < $1.abstand }
    }

    static func ruhig(_ figuren: [GegnerFigur]) -> Bool {
        let gruen = figuren.filter { !$0.rot }
        return Double(gruen.filter { $0.abstand < 17 }.count) >= 0.8 * Double(gruen.count)
    }

    static func aufStart(_ f: [GegnerFigur]) -> Bool {
        let r = f.filter(\.rot), g = f.filter { !$0.rot }
        func anteil(_ l: [GegnerFigur], _ p: (GegnerFigur) -> Bool) -> Double { Double(l.filter(p).count) / Double(max(1, l.count)) }
        return r.count >= 3 && g.count >= 3 && anteil(r) { $0.abstand < 17 } >= 0.7 && anteil(g) { $0.abstand < 17 } >= 0.7 && anteil(r) { $0.fuellung >= 52 } >= 0.7
    }

    static func mitAusruestung(_ px: ItemLeser.Pixel, _ f: GegnerFigur) -> GegnerFigur {
        let a = ItemLeser.ausruestung(px, x: f.x, y: f.y, rot: f.rot)
        var n = f
        (n.sterne, n.items, n.unbekannt) = (a.sterne, a.items, a.unbekannt)
        return n
    }
}
