import CoreGraphics
import Foundation
import Vision

struct TafelLage: Hashable {
    let x, y, breite: Int
    var mass: Double { Double(breite) / 208 }
}

struct TafelFigur: Hashable {
    var unit: String
    var sterne: Int
    var items: [String] = []
    var unklar = 0
}

enum Leseart { case laeuft, erkannt, nichts }

struct Klicktaste {
    private var unten = false
    private var zahl: UInt32?

    mutating func neu(unten jetzt: Bool, zahl n: UInt32) -> Bool {
        let klick = zahl.map { $0 != n } ?? false || jetzt && !unten && zahl == nil
        (unten, zahl) = (jetzt, n)
        return klick
    }
}

struct GeleseneFigur: Hashable {
    let name: String
    let sterne: Int
    let row, col: Int
    let bank: Int?
    var nummer = 0
    var art = Leseart.erkannt
}

struct TextStueck: Hashable {
    let text: String
    let links, y: Double
}

enum TafelLeser {
    static let aehnlich = 0.75
    static let doppelt = ["akalikda": "K/DA", "akali_truedamage": "True Damage"]
    private static let links = 1650, rechts = 1915, oben = 480, unten = 560, luecke = 3, mindest = 185, hoechstens = 222, sicher = 199, voll = 208, ende = 1898

    private static func strich(_ px: ItemLeser.Pixel, _ x: Int, _ y: Int) -> Bool {
        let h = px.summe(x, y), o = px.summe(x, y - 6), u = px.summe(x, y + 5)
        return h > 130 && h < 215 && h - u > 55 && h - o > 55 && u < 130 && o < 130
    }

    static func finde(_ px: ItemLeser.Pixel) -> TafelLage? {
        var beste: TafelLage?, wert = 0.0
        for y in oben..<unten {
            var von = -1, zuletzt = -1, b0 = 0, b1 = -1, anzahl = 0
            for x in links..<rechts where strich(px, x, y) {
                anzahl += 1
                if von < 0 || x - zuletzt > luecke { von = x }
                zuletzt = x
                if x - von > b1 - b0 { (b0, b1) = (von, x) }
            }
            let breite = b1 - b0 + 1
            guard anzahl >= 150, (mindest...hoechstens).contains(breite) else { continue }
            let tiefe = Double((b0...b1).reduce(0) { $0 + px.summe($1, y) - px.summe($1, y + 5) }) / Double(breite)
            if tiefe > wert {
                beste = breite >= sicher ? TafelLage(x: b0, y: y, breite: breite) : TafelLage(x: b1 >= ende ? b1 + 1 - voll : b0, y: y, breite: voll)
                wert = tiefe
            }
        }
        return beste
    }

    static func sterne(_ px: ItemLeser.Pixel, _ l: TafelLage) -> Int {
        let s = l.mass, flaeche = s * s
        let mitte = l.x + l.breite / 2, halb = Int(28 * s), rand = Int(46 * s), hoch = Int((6 * s).rounded())
        var beste = (stufe: 0, zahl: 0)
        func hell(_ y: Int) -> Int { (mitte - halb..<mitte + halb).filter { px.innen($0, y) && px.summe($0, y) > 200 }.count }
        for y0 in Int(Double(l.y) - 334 * s)...Int(Double(l.y) - 294 * s) {
            if hell(y0 - hoch - 2) > 5 || hell(y0 + hoch + 2) > 5 { continue }
            var silber = 0, gold = 0, bronze = 0, fremd = 0
            for y in y0 - hoch...y0 + hoch {
                for x in mitte - rand..<mitte + rand where px.innen(x, y) {
                    let c = px.farbe(x, y), weit = Double(abs(x - mitte))
                    if x < mitte - halb || x >= mitte + halb {
                        if c.r + c.g + c.b > 200 { fremd += 1 }
                    } else if c.g > 110 && c.b >= c.r && abs(c.b - c.g) < 45 {
                        if weit <= 20 * s { silber += 1 } else { fremd += 1 }
                    } else if c.r > 140 && c.g > 110 && c.b * 5 < c.g * 4 && c.g * 50 > c.r * 34 {
                        gold += 1
                    } else if c.r > 90 && c.r * 10 > c.g * 13 && c.g > c.b {
                        if weit <= 11 * s { bronze += 1 } else { fremd += 1 }
                    }
                }
            }
            if Double(fremd) > 30 * flaeche { continue }
            let (stufe, zahl) = Double(gold) >= 90 * flaeche && gold > silber ? (3, gold) : Double(silber) >= 60 * flaeche ? (2, silber) : Double(bronze) >= 15 * flaeche ? (1, bronze) : (0, 0)
            if stufe > 0 && zahl > beste.zahl { beste = (stufe, zahl) }
        }
        return beste.stufe
    }

    static func textfeld(_ l: TafelLage) -> CGRect {
        let s = l.mass
        return CGRect(x: Double(l.x) - 18 * s, y: Double(l.y) - 290 * s, width: 222 * s, height: 174 * s).integral
    }

    static func itemfelder(_ l: TafelLage) -> [(x: Double, y: Double, seite: Double)] {
        let s = l.mass
        let y = Double(l.y) + 19.5 * s
        return (0..<3).map { i in
            let x = Double(l.x) + 72 * s * Double(i) + 1
            return (x: x, y: y, seite: 62 * s)
        }
    }

    static func texte(_ bild: CGImage, _ l: TafelLage) -> [TextStueck] {
        let feld = textfeld(l).intersection(CGRect(x: 0, y: 0, width: bild.width, height: bild.height))
        guard !feld.isEmpty, let teil = bild.cropping(to: feld), let gross = vergroessert(teil, 2) else { return [] }
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: gross).perform([req])
        return (req.results ?? []).compactMap { o in
            let k = o.boundingBox
            return o.topCandidates(1).first.map { TextStueck(text: $0.string, links: feld.minX + k.minX * feld.width, y: feld.minY + (1 - k.midY) * feld.height) }
        }
    }

    private static func vergroessert(_ bild: CGImage, _ mal: Int) -> CGImage? {
        guard let c = CGContext(data: nil, width: bild.width * mal, height: bild.height * mal, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.interpolationQuality = .high
        c.draw(bild, in: CGRect(x: 0, y: 0, width: bild.width * mal, height: bild.height * mal))
        return c.makeImage()
    }

    static func form(_ text: String) -> String {
        String(text.lowercased().map { c in "i1|!".contains(c) ? "l" : c == "0" ? "o" : c == "5" ? "s" : c }.filter(\.isLetter))
    }

    static func unit(_ texte: [TextStueck], _ l: TafelLage, _ units: [(key: String, name: String)], _ traits: [String: String] = doppelt) -> String? {
        let s = l.mass, y = Double(l.y)
        var beste: (name: String, wert: Double)?
        for t in texte where t.y >= y - 182 * s && t.y <= y - 122 * s && t.links <= Double(l.x) + 90 * s {
            var text = Substring(t.text)
            while let z = text.last, " .,0123456789".contains(z) { text.removeLast() }
            for u in units {
                var w = Namensabgleich.aehnlich(String(text), u.name)
                if w < 1, form(String(text)) == form(u.name) || form(t.text) == form(u.name) { w = 0.99 }
                if w >= aehnlich && w > (beste?.wert ?? 0) { beste = (u.name, w) }
            }
        }
        guard let beste else { return nil }
        let keys = Set(units.filter { $0.name == beste.name }.map(\.key))
        if keys.count == 1 { return keys.first }
        let oberhalb = Namensabgleich.kurz(texte.filter { $0.y < y - 182 * s }.map(\.text).joined())
        let passend = keys.filter { k in traits[k].map { oberhalb.contains(Namensabgleich.kurz($0)) } ?? false }
        return passend.count == 1 ? passend.first : nil
    }

    static func lies(_ bild: CGImage, _ px: ItemLeser.Pixel, _ units: [(key: String, name: String)]) -> TafelFigur? {
        guard let l = finde(px) else { return nil }
        let sterne = sterne(px, l)
        guard sterne > 0, let unit = unit(texte(bild, l), l, units) else { return nil }
        let (items, unklar) = ItemLeser.liesFelder(px, itemfelder(l))
        return TafelFigur(unit: unit, sterne: sterne, items: items, unklar: unklar)
    }
}

func tafelVergleich(_ pfad: String) -> Never {
    let units = StrategieBasis.basis.units.map { (key: $0.key, name: $0.value.name) }
    let zeilen = ((try? String(contentsOfFile: pfad, encoding: .utf8)) ?? "").split(separator: "\n").map { $0.split(separator: "|", omittingEmptySubsequences: false).map(String.init) }
    var zahl = 0, abweichend: [String] = []
    for z in zeilen where z.count >= 6 {
        guard let q = CGImageSourceCreateWithURL(URL(filePath: z[0]) as CFURL, nil), let roh = CGImageSourceCreateImageAtIndex(q, 0, nil) else { continue }
        let inhalt = SpielFeld.auf(SpielFeld.inhalt(breite: Double(roh.width), hoehe: Double(roh.height), oben: 0), in: CGRect(x: 0, y: 0, width: roh.width, height: roh.height)).integral
        guard let teil = roh.cropping(to: inhalt), let px = ItemLeser.Pixel(teil, breite: 1920, hoehe: 1080), let klar = px.bild() else { continue }
        zahl += 1
        let t = TafelLeser.lies(klar, px, units), lage = TafelLeser.finde(px)
        let ist = "\(t?.unit ?? "-")|\(lage.map { "\($0.x),\($0.y),\($0.breite)" } ?? "")|\(t?.sterne ?? 0)|\(t?.items.joined(separator: ",") ?? "")"
        let soll = "\(z[2].isEmpty ? "-" : z[2])|\(z[3])|\(z[4])|\(z[5])"
        if ist != soll { abweichend.append("\(URL(filePath: z[0]).lastPathComponent): \(ist) statt \(soll)") }
    }
    abweichend.forEach { print($0) }
    print("Infofenster \(zahl), abweichend \(abweichend.count)")
    exit(zahl > 0 ? 0 : 1)
}
