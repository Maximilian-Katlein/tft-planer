import CoreGraphics
import Foundation

enum ListenZeichen: String { case keins = "", weiss = "w", gruen = "g", rot = "r"
    var sieg: Bool? { self == .gruen ? true : self == .rot ? false : nil }
}

struct ZahlenLeser: Sendable {
    static let spalten = 8, zeilen = 12, schwelle = 0.62
    static let mitgeliefert = PrognoseModell.mitgeliefert.map { ZahlenLeser(vorlagen: $0.ziffern) }

    let vorlagen: [[Double]]

    func hp(_ px: ItemLeser.Pixel, _ y: Int, eigen: Bool) -> Int? {
        eigen ? zahl(px, x: 1782..<1826, y: y - 12..<y + 13, hoehe: 11...19)
            : zahl(px, x: 1822..<1853, y: y - 8..<y + 9, hoehe: 6...12, rechts: 1844...1852)
    }

    func level(_ px: ItemLeser.Pixel, _ y: Int, eigen: Bool) -> Int? {
        zahl(px, x: 1889..<1919, y: y + (eigen ? 26 : 18)..<y + (eigen ? 44 : 36), hoehe: 6...12)
    }

    private static func zaehle(_ px: ItemLeser.Pixel, _ xs: Range<Int>, _ ys: Range<Int>, _ tue: (Int, Int, Int) -> Void) {
        for y in ys where y >= 0 && y < px.h {
            for x in xs where x >= 0 && x < px.b {
                let i = (y * px.b + x) * 4
                tue(Int(px.roh[i]), Int(px.roh[i + 1]), Int(px.roh[i + 2]))
            }
        }
    }

    static func zeichen(_ px: ItemLeser.Pixel, _ y: Int, eigen: Bool) -> ListenZeichen {
        var weiss = 0, gruen = 0, rot = 0
        if eigen {
            zaehle(px, 1790..<1830, y + 20..<y + 46) { r, g, b in
                if g > 130 && g - r > 60 && g - b > 15 { gruen += 1 }
                if r > 150 && r - g > 80 && r - b > 60 { rot += 1 }
            }
            return gruen >= 20 && gruen > rot ? .gruen : rot >= 20 ? .rot : .keins
        }
        zaehle(px, 1828..<1849, y + 10..<y + 29) { r, g, b in
            let hoch = max(r, g, b), tief = min(r, g, b)
            if tief > 150 && hoch - tief < 45 { weiss += 1 }
            if g > 130 && g - r > 60 { gruen += 1 }
            if r > 120 && r - g > 60 && r - b > 40 { rot += 1 }
        }
        return gruen >= 12 && gruen > weiss && gruen > rot ? .gruen : rot >= 12 && rot > weiss ? .rot : weiss >= 28 ? .weiss : .keins
    }

    private static func perzentil(_ sortiert: [Double], _ p: Double) -> Double {
        let stelle = Double(sortiert.count - 1) * p / 100, unten = Int(stelle)
        let oben = min(unten + 1, sortiert.count - 1)
        return sortiert[unten] + (sortiert[oben] - sortiert[unten]) * (stelle - Double(unten))
    }

    private struct Fund {
        let von, bis, ziffer: Int
        let wert: Double
        let hoehe: Int
    }

    func zahl(_ px: ItemLeser.Pixel, x: Range<Int>, y: Range<Int>, hoehe: ClosedRange<Int>, rechts: ClosedRange<Int>? = nil) -> Int? {
        guard x.lowerBound >= 0, x.upperBound <= px.b, y.lowerBound >= 0, y.upperBound <= px.h else { return nil }
        let b = x.count, h = y.count
        var t = [Double](repeating: 0, count: b * h)
        for j in 0..<h {
            for i in 0..<b {
                let o = ((y.lowerBound + j) * px.b + x.lowerBound + i) * 4
                t[j * b + i] = Double(min(px.roh[o], px.roh[o + 1], px.roh[o + 2]))
            }
        }
        let sortiert = t.sorted()
        let hi = Self.perzentil(sortiert, 99), lo = Self.perzentil(sortiert, 30)
        guard hi - lo >= 70 else { return nil }
        let grenze = lo + 0.5 * (hi - lo)
        var marke = [Int](repeating: 0, count: b * h)
        var funde: [Fund] = [], minus: [Int] = []
        var nr = 0
        for start in 0..<b * h where marke[start] == 0 && t[start] > grenze {
            nr += 1
            marke[start] = nr
            var stapel = [start]
            var links = b, ende = 0, oben = h, unten = 0
            while let p = stapel.popLast() {
                let px0 = p % b, py0 = p / b
                links = min(links, px0)
                ende = max(ende, px0 + 1)
                oben = min(oben, py0)
                unten = max(unten, py0 + 1)
                for j in max(0, py0 - 1)...min(h - 1, py0 + 1) {
                    for i in max(0, px0 - 1)...min(b - 1, px0 + 1) where marke[j * b + i] == 0 && t[j * b + i] > grenze {
                        marke[j * b + i] = nr
                        stapel.append(j * b + i)
                    }
                }
            }
            let ho = unten - oben, br = ende - links
            if ho <= 4 && (2...8).contains(br) && br >= ho {
                minus.append(ende)
                continue
            }
            guard hoehe.contains(ho), Double(br) <= Double(ho) * 1.15, ende != b, links != 0 else { continue }
            var v = [Double](repeating: 0, count: br * ho)
            for j in 0..<ho {
                for i in 0..<br {
                    let p = (oben + j) * b + links + i
                    if marke[p] == nr || marke[p] == 0 { v[j * br + i] = min(max((t[p] - lo) / (hi - lo), 0), 1) }
                }
            }
            let q = Self.norm(v, breite: br, hoehe: ho)
            var beste = 0, wert = -Double.infinity
            for (d, vorlage) in vorlagen.enumerated() {
                var s = 0.0
                for i in q.indices { s += vorlage[i] * q[i] }
                if s > wert { (beste, wert) = (d, s) }
            }
            if wert > Self.schwelle { funde.append(Fund(von: links, bis: ende, ziffer: beste, wert: wert, hoehe: ho)) }
        }
        funde.sort { ($0.von, $0.bis, $0.ziffer, $0.wert, $0.hoehe) < ($1.von, $1.bis, $1.ziffer, $1.wert, $1.hoehe) }
        var kette: [Fund] = []
        for f in funde.reversed() {
            guard let l = kette.last else {
                kette.append(f)
                continue
            }
            let abstand = l.von - f.bis
            guard abstand >= 0, Double(abstand) <= max(3, Double(f.hoehe) * 0.35) else { break }
            kette.append(f)
        }
        kette.reverse()
        guard let erste = kette.first, let letzte = kette.last, kette.count <= 3, rechts?.contains(letzte.bis + x.lowerBound) != false else { return nil }
        var w = kette.reduce(0) { $0 * 10 + $1.ziffer }
        if minus.contains(where: { (-1...5).contains(erste.von - $0) }) { w = -w }
        return w <= 100 && (kette.count < 2 || erste.ziffer != 0) ? w : nil
    }

    static func norm(_ v: [Double], breite w: Int, hoehe h: Int) -> [Double] {
        var q = [Double](repeating: 0, count: zeilen * spalten)
        let schritt = Double(h) / Double(zeilen)
        let belegt = min(Double(spalten), max(1, Double(w) * Double(zeilen) / Double(h)))
        let rand = (Double(spalten) - belegt) / 2
        for j in 0..<zeilen {
            for i in 0..<spalten {
                let y0 = Double(j) * Double(h) / Double(zeilen), y1 = Double(j + 1) * Double(h) / Double(zeilen)
                let x0 = max(0, (Double(i) - rand) * schritt), x1 = min(Double(w), (Double(i) + 1 - rand) * schritt)
                if x1 <= x0 { continue }
                var s = 0.0
                for y in Int(y0)..<min(h, Int(y1.rounded(.up))) {
                    let wy = min(Double(y + 1), y1) - max(Double(y), y0)
                    for x in Int(x0)..<min(w, Int(x1.rounded(.up))) {
                        let wx = min(Double(x + 1), x1) - max(Double(x), x0)
                        s += v[y * w + x] * (wy * wx)
                    }
                }
                q[j * spalten + i] = s / ((y1 - y0) * schritt)
            }
        }
        let mittel = q.reduce(0, +) / Double(q.count)
        for i in q.indices { q[i] -= mittel }
        let n = q.reduce(0) { $0 + $1 * $1 }.squareRoot()
        if n > 0 { for i in q.indices { q[i] /= n } }
        return q
    }
}
