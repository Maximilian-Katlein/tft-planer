import AppKit
import Accelerate
import CoreText

struct ItemEintrag: Codable, Hashable {
    enum Art: String, Codable { case komponente, fertig, radiant, artefakt, emblem, werkzeug }
    let bild, name: String
    let art: Art
    var aus: [String]? = nil
    var stamm: String? = nil
    var zaehltAls: String { stamm ?? bild }
    var info: ItemInfo { ItemInfo(name: name, bild: bild) }
}

enum ItemBuch {
    static let alle: [ItemEintrag] = (try? JSONDecoder().decode([ItemEintrag].self, from: Data(contentsOf: Daten.ordner.appending(path: "items.json")))) ?? []
    static let nach: [String: ItemEintrag] = Dictionary(alle.map { ($0.bild, $0) }) { a, _ in a }
    static func rezept(_ bild: String) -> [String]? { nach[bild]?.aus }
    static func name(_ bild: String) -> String { nach[bild]?.name ?? bild }
}

struct ItemTraeger: Hashable {
    let balken: CGPoint
    let items: [String]
    let unbekannt: Int
    let bankplatz: Int?
    var aufBank: Bool { bankplatz != nil }
    var anzahl: Int { items.count + unbekannt }
}

struct Figur: Hashable {
    let balken: CGPoint
    let sterne: Int
}

struct ItemStand: Hashable {
    let traeger: [ItemTraeger]
    let lager: [String]
    var kampf = false
    var balken = 0
    var imSpiel = true
    var brett: [Figur] = []
}

enum ItemLeser {
    private static let breite = 1920, hoehe = 1080, kante = 22, grob = 11
    static let mindest = 0.70, mindestLager = 0.80, mindestTafel = 0.75

    private struct Muster {
        let bild: String
        let werkzeug: Bool
        let fein, farbe, klein: [Float]
    }

    struct Pixel {
        let b, h: Int
        let roh: [UInt8]

        init?(_ bild: CGImage, breite b: Int, hoehe h: Int) {
            var px = [UInt8](repeating: 0, count: b * h * 4)
            let ok = px.withUnsafeMutableBytes { p -> Bool in
                guard let c = CGContext(data: p.baseAddress, width: b, height: h, bitsPerComponent: 8, bytesPerRow: b * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return false }
                c.interpolationQuality = .high
                c.draw(bild, in: CGRect(x: 0, y: 0, width: b, height: h))
                return true
            }
            guard ok else { return nil }
            (self.b, self.h, roh) = (b, h, px)
        }

        func bild() -> CGImage? {
            guard let d = CGDataProvider(data: Data(roh) as CFData) else { return nil }
            return CGImage(width: b, height: h, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: b * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.noneSkipLast.rawValue), provider: d, decode: nil, shouldInterpolate: false, intent: .defaultIntent)
        }

        func innen(_ x: Int, _ y: Int) -> Bool { x >= 0 && y >= 0 && x < b && y < h }

        func farbe(_ x: Int, _ y: Int) -> (r: Int, g: Int, b: Int) {
            let i = (y * b + x) * 4
            return (Int(roh[i]), Int(roh[i + 1]), Int(roh[i + 2]))
        }

        func summe(_ x: Int, _ y: Int) -> Int {
            let c = farbe(x, y)
            return c.r + c.g + c.b
        }

        func gruen(_ x: Int, _ y: Int) -> Bool {
            let i = (y * b + x) * 4
            let r = Int(roh[i]), g = Int(roh[i + 1]), bl = Int(roh[i + 2])
            return g > 110 && g * 2 > r * 3 && g * 2 > bl * 3
        }

        func rot(_ x: Int, _ y: Int) -> Bool {
            let i = (y * b + x) * 4
            let r = Int(roh[i]), g = Int(roh[i + 1]), bl = Int(roh[i + 2])
            return r > 105 && r * 2 > g * 5 && r * 2 > bl * 5
        }

        func rotBalken(_ x: Int, _ y: Int) -> Bool {
            let i = (y * b + x) * 4
            let r = Int(roh[i]), g = Int(roh[i + 1]), bl = Int(roh[i + 2])
            return r > 95 && r * 2 > g * 5 && r * 2 > bl * 5
        }

        func feld(x: Double, y: Double, seite: Double, punkte: Int) -> [Float]? {
            guard x >= 0, y >= 0, x + seite < Double(b), y + seite < Double(h) else { return nil }
            var v = [Float](repeating: 0, count: punkte * punkte * 3)
            let schritt = seite / Double(punkte)
            for j in 0..<punkte {
                let y0 = Int(y + Double(j) * schritt), y1 = max(y0 + 1, Int(y + Double(j + 1) * schritt))
                for i in 0..<punkte {
                    let x0 = Int(x + Double(i) * schritt), x1 = max(x0 + 1, Int(x + Double(i + 1) * schritt))
                    var s = (0, 0, 0)
                    for yy in y0..<y1 { for xx in x0..<x1 {
                        let k = (yy * b + xx) * 4
                        s = (s.0 + Int(roh[k]), s.1 + Int(roh[k + 1]), s.2 + Int(roh[k + 2]))
                    } }
                    let n = Float((y1 - y0) * (x1 - x0)), o = (j * punkte + i) * 3
                    v[o] = Float(s.0) / n; v[o + 1] = Float(s.1) / n; v[o + 2] = Float(s.2) / n
                }
            }
            return v
        }
    }

    private static func genormt(_ v: [Float], jeFarbe: Bool = false) -> [Float]? {
        var m: [Float] = [0, 0, 0]
        for i in v.indices { m[i % 3] += v[i] }
        for c in 0..<3 { m[c] /= Float(v.count / 3) }
        if !jeFarbe { let g = (m[0] + m[1] + m[2]) / 3; m = [g, g, g] }
        var q: Float = 0
        for i in v.indices { let d = v[i] - m[i % 3]; q += d * d }
        let n = q.squareRoot()
        guard n / Float(v.count).squareRoot() > 7 else { return nil }
        return v.indices.map { (v[$0] - m[$0 % 3]) / n }
    }

    private static func gleich(_ a: [Float], _ b: [Float]) -> Float {
        var s: Float = 0
        vDSP_dotpr(a, 1, b, 1, &s, vDSP_Length(a.count))
        return s
    }

    private static let muster: [Muster] = ItemBuch.alle.compactMap { e in
        guard let bild = Daten.bild(e.bild).cgImage(forProposedRect: nil, context: nil, hints: nil),
              let px = Pixel(bild, breite: 132, hoehe: 132) else { return nil }
        let rand = 6.0
        guard let roh = px.feld(x: rand, y: rand, seite: 120, punkte: kante), let f = genormt(roh), let c = genormt(roh, jeFarbe: true),
              let k = px.feld(x: rand, y: rand, seite: 120, punkte: grob).flatMap({ genormt($0) }) else { return nil }
        return Muster(bild: e.bild, werkzeug: e.art == .werkzeug, fein: f, farbe: c, klein: k)
    }

    struct Fund { let bild: String; let wert: Double; let x, y: Double }

    private static func suche(_ px: Pixel, x: Double, y: Double, seite: Double, spiel: Int, lager: Bool = false) -> Fund? {
        var kandidaten: [(Float, Int, Double, Double)] = []
        for dy in -spiel...spiel { for dx in -spiel...spiel {
            let xx = x + Double(dx), yy = y + Double(dy)
            guard let f = px.feld(x: xx, y: yy, seite: seite, punkte: grob).flatMap({ genormt($0) }) else { continue }
            for (i, m) in muster.enumerated() where lager || !m.werkzeug {
                let w = gleich(f, m.klein)
                if w > 0.45 { kandidaten.append((w, i, xx, yy)) }
            }
        } }
        var bester: Fund?
        for k in kandidaten.sorted(by: { $0.0 > $1.0 }).prefix(24) {
            guard let roh = px.feld(x: k.2, y: k.3, seite: seite, punkte: kante), let f = genormt(roh), let c = genormt(roh, jeFarbe: true), gleich(c, muster[k.1].farbe) > 0.55 else { continue }
            let w = Double(gleich(f, muster[k.1].fein))
            if w > (bester?.wert ?? 0) { bester = Fund(bild: muster[k.1].bild, wert: w, x: k.2, y: k.3) }
        }
        return bester
    }

    private static func balken(_ px: Pixel) -> [CGPoint] {
        var funde: [CGPoint] = []
        for y in 290..<765 {
            var x = 200
            while x < 1560 {
                guard px.gruen(x, y), !px.gruen(x - 1, y) else { x += 1; continue }
                var ende = x, luecke = 0, n = 0
                while ende < 1600, luecke < 3 {
                    if px.gruen(ende, y) { n += 1; luecke = 0 } else { luecke += 1 }
                    ende += 1
                }
                if n >= 18, ende - x <= 80 {
                    if let i = funde.firstIndex(where: { abs($0.x - Double(x)) < 40 && abs($0.y - Double(y)) < 14 }) {
                        let alt = funde[i]
                        if CGFloat(y) - alt.y <= 2 && alt.x - CGFloat(x) > 1 { funde[i] = CGPoint(x: x, y: y) }
                    } else { funde.append(CGPoint(x: x, y: y)) }
                }
                x = ende
            }
        }
        return funde
    }

    private static func abzeichen(_ px: Pixel, _ p: CGPoint) -> (bronze: Int, silber: Int, gold: Int, dunkel: Int) {
        var z = (bronze: 0, silber: 0, gold: 0, dunkel: 0)
        for y in Int(p.y) - 6...Int(p.y) + 8 {
            for x in Int(p.x) - 21...Int(p.x) - 4 {
                guard x >= 0, y >= 0, x < px.b, y < px.h else { continue }
                let k = (y * px.b + x) * 4, r = Int(px.roh[k]), g = Int(px.roh[k + 1]), b = Int(px.roh[k + 2])
                if r + g + b < 130 { z.dunkel += 1 }
                else if r > 130, g > 110, g * 5 > r * 4, b * 4 < g * 3 { z.gold += 1 }
                else if g > 110, b >= r, b * 5 < r * 8, abs(b - g) < 40 { z.silber += 1 }
                else if r > 85, r * 4 > g * 5, g > b, r * 10 < b * 32 { z.bronze += 1 }
            }
        }
        return z
    }

    private static func sterne(_ px: Pixel, _ p: CGPoint, rot: Bool = false) -> Int? {
        let z = abzeichen(px, p)
        func summe(_ x: Int, _ y: Int) -> Int { let k = (y * px.b + x) * 4; return Int(px.roh[k]) + Int(px.roh[k + 1]) + Int(px.roh[k + 2]) }
        let bx = Int(p.x), by = Int(p.y)
        guard bx >= 24, by >= 8, bx + 60 < px.b, by + 10 < px.h else { return nil }
        let rand = (1...4).map { d in (0..<60).filter { summe(bx + $0, by - d) < 150 }.count }.max()!
        func farbig(_ x: Int, _ y: Int) -> Bool { rot ? px.rotBalken(x, y) : px.gruen(x, y) }
        let gruen = (0..<60).filter { farbig(bx + $0, by + 1) }.count
        let dick = (0..<17).filter { farbig(bx + $0, by + 8) }.count
        guard rand >= 55 || gruen >= 55, gruen >= 17, dick < 12 else { return nil }
        func gold(_ x: Int, _ y: Int) -> Bool { let k = (y * px.b + x) * 4, r = Int(px.roh[k]), g = Int(px.roh[k + 1]); return r > 130 && g > 110 && Int(px.roh[k + 2]) * 4 < g * 3 }
        if z.silber >= 42 { return z.dunkel < 138 ? 2 : nil }
        let rahmen = (by - 5...by - 2).reduce(0) { n, y in n + (bx...bx + 6).filter { gold($0, y) }.count }
        if z.gold >= 30, z.silber < 30, rahmen >= 6, !(gold(bx - 21, by - 6) && gold(bx - 21, by + 8)) { return 3 }
        var kupfer = 0
        for y in by - 1...by + 7 {
            for x in bx - 12...bx - 5 {
                let k = (y * px.b + x) * 4, r = Int(px.roh[k])
                if r > 60, r * 4 > Int(px.roh[k + 2]) * 5 { kupfer += 1 }
            }
        }
        return gruen >= 30 && kupfer >= (rand >= 55 && gruen >= 55 ? 12 : 25) ? 1 : nil
    }

    static func liesFelder(_ px: Pixel, _ felder: [(x: Double, y: Double, seite: Double)]) -> (items: [String], unklar: Int) {
        var items: [String] = [], unklar = 0
        for f in felder {
            guard let innen = px.feld(x: f.x + f.seite * 0.15, y: f.y + f.seite * 0.15, seite: f.seite * 0.7, punkte: 8) else { continue }
            if innen.reduce(0, +) / Float(innen.count) < 30, innen.max() ?? 0 < 60 { continue }
            if let t = suche(px, x: f.x, y: f.y, seite: f.seite, spiel: 3, lager: true), t.wert >= mindestTafel { items.append(t.bild) } else { unklar += 1 }
        }
        return (items, unklar)
    }

    struct Ausruestung: Hashable { var sterne: Int?; var items: [String]; var unbekannt: Int }

    static func ausruestung(_ px: Pixel, x: Int, y: Int, rot: Bool) -> Ausruestung {
        var a = Ausruestung(sterne: (0...2).lazy.compactMap { sterne(px, CGPoint(x: x, y: y + $0), rot: rot) }.first, items: [], unbekannt: 0)
        if a.sterne == 3, sattesGold(px, x: x, y: y) < 4 { a.sterne = 1 }
        var xx = Double(x) - 8, yy = Double(y) + 13, fest = false
        var offen = 0
        for _ in 0..<3 {
            let f = suche(px, x: xx, y: yy, seite: 23.5, spiel: fest ? 1 : 4)
            if let f, f.wert >= mindest {
                a.items.append(f.bild)
                a.unbekannt += offen
                (xx, yy, fest, offen) = (f.x, f.y, true, 0)
            } else if rahmen(px, x: xx - 1, y: yy - 1) { a.unbekannt += offen + 1; offen = 0 } else { offen += 1 }
            xx += 25.8
        }
        return a
    }

    private static func sattesGold(_ px: Pixel, x: Int, y: Int) -> Int {
        var n = 0
        for yy in max(0, y - 6)..<min(px.h, y + 9) {
            for xx in max(0, x - 34)..<max(1, x - 3) {
                let k = (yy * px.b + xx) * 4
                if px.roh[k] > 170, px.roh[k + 1] > 135, Int(px.roh[k + 2]) * 2 < Int(px.roh[k + 1]) { n += 1 }
            }
        }
        return n
    }

    private static func roteBalken(_ px: Pixel) -> [(Int, Int)] {
        var funde: [(Int, Int)] = []
        for y in stride(from: 130, to: 660, by: 1) {
            var x = 400
            while x < 1500 {
                guard px.rot(x, y) else { x += 1; continue }
                var ende = x
                while ende < 1510, px.rot(ende, y) || px.rot(ende + 1, y) { ende += 1 }
                let n = ende - x
                if (18...80).contains(n), px.rot(x + n / 2, y + 1), px.rot(x + n / 2, y + 2), !px.rot(x + n / 2, y - 6), !px.rot(x + n / 2, y + 8),
                   !funde.contains(where: { abs($0.0 - x) < 60 && abs($0.1 - y) < 14 }) { funde.append((x, y)) }
                x = ende + 1
            }
        }
        return funde
    }

    private static func lagerSichtbar(_ px: Pixel) -> Bool {
        var dunkel = 0
        for reihe in 0..<10 {
            for d in [-27, 27] {
                let x = 32, y = Int(283.5 + 54.0 * Double(reihe)) + d
                let k = (y * px.b + x) * 4
                if Int(px.roh[k]) + Int(px.roh[k + 1]) + Int(px.roh[k + 2]) < 190 { dunkel += 1 }
            }
        }
        return dunkel >= 16
    }

    private static func rahmen(_ px: Pixel, x: Double, y: Double) -> Bool {
        var dunkel = 0, n = 0
        for i in 0..<24 {
            for (xx, yy) in [(Int(x) + i, Int(y)), (Int(x) + i, Int(y) + 25), (Int(x), Int(y) + i)] {
                guard xx >= 0, yy >= 0, xx < px.b, yy < px.h else { continue }
                let k = (yy * px.b + xx) * 4
                n += 1
                if Int(px.roh[k]) + Int(px.roh[k + 1]) + Int(px.roh[k + 2]) < 120 { dunkel += 1 }
            }
        }
        guard Double(dunkel) / Double(max(1, n)) > 0.8, let innen = px.feld(x: x + 4, y: y + 4, seite: 17, punkte: 8) else { return false }
        let m = innen.reduce(0, +) / Float(innen.count)
        let q: Float = innen.reduce(0) { $0 + ($1 - m) * ($1 - m) }
        return m > 45 && (q / Float(innen.count)).squareRoot() > 25
    }

    static func bogen(_ bild: CGImage, inhalt: CGRect, fuer traeger: [Traeger]) -> CGImage? {
        guard !traeger.isEmpty else { return nil }
        let ganz = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height)), k = ganz.width / Double(breite)
        let zelle = 175, h = 220, band = 34
        guard let c = CGContext(data: nil, width: 1400, height: h + band, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.setFillColor(CGColor(gray: 1, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: 1400, height: h + band))
        c.interpolationQuality = .high
        let schrift = CTFontCreateWithName("Helvetica-Bold" as CFString, 28, nil)
        for (i, t) in traeger.prefix(8).enumerated() {
            let r = CGRect(x: ganz.minX + (t.balken.x - 30) * k, y: ganz.minY + (t.balken.y - 6) * k, width: 124 * k, height: 156 * k)
            if let teil = bild.cropping(to: r.integral) { c.draw(teil, in: CGRect(x: i * zelle + 2, y: band, width: zelle - 4, height: h)) }
            c.textPosition = CGPoint(x: i * zelle + 76, y: 8)
            CTLineDraw(CTLineCreateWithAttributedString(NSAttributedString(string: buchstabe(i), attributes: [.font: schrift, .foregroundColor: CGColor(red: 0.75, green: 0, blue: 0.1, alpha: 1)])), c)
        }
        return c.makeImage()
    }

    static func buchstabe(_ i: Int) -> String { String(UnicodeScalar(UInt8(65 + i))) }

    static func untereinander(_ a: CGImage?, _ b: CGImage?) -> CGImage? {
        guard let a else { return b }
        guard let b else { return a }
        let w = max(a.width, b.width)
        guard let c = CGContext(data: nil, width: w, height: a.height + b.height, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return a }
        c.setFillColor(CGColor(gray: 1, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: w, height: a.height + b.height))
        c.draw(a, in: CGRect(x: 0, y: b.height, width: a.width, height: a.height))
        c.draw(b, in: CGRect(x: 0, y: 0, width: b.width, height: b.height))
        return c.makeImage()
    }

    static func lesen(_ bild: CGImage, inhalt: CGRect, melde: ((String) -> Void)? = nil, zeige: ((CGRect, String, Double) -> Void)? = nil) -> ItemStand? {
        let r = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height)).integral
        guard let teil = bild.cropping(to: r), let px = Pixel(teil, breite: breite, hoehe: hoehe) else { return nil }
        var traeger: [ItemTraeger] = []
        let rote = roteBalken(px), gruene = balken(px), sichtbar = lagerSichtbar(px)
        melde?("  rot \(rote.map { "\($0.0),\($0.1)" }) gruen \(gruene.count) lager \(sichtbar)")
        guard sichtbar, gruene.count <= 24 else { return ItemStand(traeger: [], lager: [], kampf: rote.count >= 2, balken: gruene.count, imSpiel: false) }
        for p in rote.count >= 2 ? [] : gruene {
            var items: [String] = [], unbekannt = 0
            var x = p.x - 8, y = p.y + 13
            for platz in 0..<3 {
                let f = suche(px, x: x, y: y, seite: 23.5, spiel: platz == 0 ? 4 : 1)
                melde?("  Balken \(Int(p.x)),\(Int(p.y)) Platz \(platz + 1): \(f.map { "\($0.bild) \(String(format: "%.2f", $0.wert)) @\(Int($0.x - p.x)),\(Int($0.y - p.y))" } ?? "-")")
                if let f, f.wert >= mindest, platz > 0 || (abs(f.x - p.x + 8.5) <= 1.5 && abs(f.y - p.y - 12) <= 1.5) {
                    items.append(f.bild)
                    zeige?(CGRect(x: f.x, y: f.y, width: 23.5, height: 23.5), f.bild, f.wert)
                    (x, y) = (f.x + 25.8, f.y)
                } else if rahmen(px, x: x - 1, y: y - 1) {
                    unbekannt += 1
                    x += 25.8
                } else { break }
            }
            guard !items.isEmpty || unbekannt > 0 else { continue }
            let platz = p.y > 660 ? (1...Bank.anzahl).min { abs(Double(Bank.punkt($0).x) * 1920 - p.x - 30) < abs(Double(Bank.punkt($1).x) * 1920 - p.x - 30) } : nil
            traeger.append(ItemTraeger(balken: p, items: items, unbekannt: unbekannt, bankplatz: platz))
        }
        var lager: [String] = []
        for spalte in 0..<2 {
            for reihe in 0..<10 {
                let mx = 32.5 + 57.0 * Double(spalte), my = 283.5 + 54.0 * Double(reihe)
                let f = suche(px, x: mx - 18.5, y: my - 18.5, seite: 37, spiel: 4, lager: true)
                if let f, f.wert > 0.4 { melde?("  Lager \(spalte + 1)/\(reihe + 1): \(f.bild) \(String(format: "%.2f", f.wert))") }
                if let f, f.wert >= mindestLager { lager.append(f.bild); zeige?(CGRect(x: f.x, y: f.y, width: 37, height: 37), f.bild, f.wert) }
            }
        }
        return ItemStand(traeger: traeger, lager: lager, kampf: rote.count >= 2, balken: gruene.count, brett: rote.count >= 2 ? [] : gruene.filter { $0.y <= 660 }.compactMap { p in (0...2).lazy.compactMap { sterne(px, CGPoint(x: p.x, y: p.y + Double($0))) }.first.map { Figur(balken: p, sterne: $0) } })
    }
}
