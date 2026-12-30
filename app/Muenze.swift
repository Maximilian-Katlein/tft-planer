import AppKit
import Vision

struct MuenzFeld: Equatable {
    let ziffern: Int
    let x: Int
    let y: Int
    let breite: Int
    let hoehe: Int
    var null = false
}

enum Muenze {
    static let feld = CGRect(x: 0.4685, y: 0.8105, width: 0.085, height: 0.0445)

    private struct Teil {
        var links: Int, rechts: Int, oben: Int, unten: Int
        var hoehe: Int { unten - oben + 1 }
    }

    static func finde(breite b: Int, hoehe h: Int, _ farbe: (Int, Int) -> (r: Int, g: Int, b: Int)) -> MuenzFeld? {
        guard b > 24, h > 12 else { return nil }
        let punkte = (0..<(b * h)).map { farbe($0 % b, $0 / b) }
        for stufe in [165, 110, 75] {
            if let fund = finde(b, h, punkte, stufe) { return fund }
        }
        return nil
    }

    private static func finde(_ b: Int, _ h: Int, _ punkte: [(r: Int, g: Int, b: Int)], _ stufe: Int) -> MuenzFeld? {
        let hell = punkte.map { p in
            let m = max(p.r, p.g, p.b)
            return m > stufe && (m - min(p.r, p.g, p.b)) * 25 < 7 * m
        }
        let grau = max(90, stufe * 3 / 5)
        let teile = verbunden(ziffern(b, h, hell), h) { max(punkte[$0 + $1 * b].r, punkte[$0 + $1 * b].g, punkte[$0 + $1 * b].b) > grau }
        var beste: (anteil: Double, feld: MuenzFeld)?
        for (i, t) in teile.enumerated() {
            let hoch = t.hoehe
            var bis = t.rechts, n = 1, oben = t.oben, unten = t.unten
            for w in teile[(i + 1)...] {
                if abs(w.oben - t.oben) * 4 > hoch || abs(w.unten - t.unten) * 4 > hoch || w.rechts <= bis { continue }
                if (w.links - bis) * 5 > hoch * 4 || n == 3 { break }
                (bis, n, oben, unten) = (w.rechts, n + 1, min(oben, w.oben), max(unten, w.unten))
            }
            let von = t.links - hoch * 3 / 2, ende = t.links - hoch / 6, breite = bis - t.links + 1
            guard von >= 0, bis < b - 1, breite * 10 >= 3 * hoch, breite <= n * hoch else { continue }
            let zeilen = t.oben...t.unten
            func zahl(_ spalten: Range<Int>, _ da: (Int) -> Bool) -> Int { zeilen.reduce(0) { s, y in s + spalten.count { da(y * b + $0) } } }
            let rest = min(b, bis + 2)..<max(min(b, bis + 2), min(b, bis + 1 + hoch * 4 / 5))
            if zahl(rest, { hell[$0] }) * 12 > rest.count * hoch || zahl((t.links - hoch * 2 / 5)..<(t.links - 1), { hell[$0] }) * 12 > (hoch * 2 / 5 - 1) * hoch { continue }
            let grund = von..<min(b, bis + 1 + hoch / 3)
            if zahl(grund, { max(punkte[$0].r, punkte[$0].g, punkte[$0].b) < 72 }) * 4 < grund.count * hoch { continue }
            let gold = zahl(von..<ende) { k in
                let p = punkte[k]
                return p.r * 2 > stufe && p.r >= p.g && p.g >= p.b && (p.r - p.b) * 4 > p.r
            }
            let anteil = Double(gold) / Double((ende - von) * hoch)
            if gold * 5 >= (ende - von) * hoch, anteil > beste?.anteil ?? 0 {
                beste = (anteil, MuenzFeld(ziffern: n, x: t.links, y: oben, breite: breite, hoehe: unten - oben + 1, null: n == 1 && istNull(t, b, hell)))
            }
        }
        return beste?.feld
    }

    private static func verbunden(_ teile: [Teil], _ h: Int, _ da: (Int, Int) -> Bool) -> [Teil] {
        var aus: [Teil] = []
        for w in teile {
            guard let t = aus.last, abs(w.oben - t.oben) * 4 <= t.hoehe, abs(w.unten - t.unten) * 4 <= t.hoehe, w.rechts > t.rechts, (w.rechts - t.links + 1) * 20 <= t.hoehe * 17 else {
                aus.append(w)
                continue
            }
            let ganz = Teil(links: t.links, rechts: w.rechts, oben: min(t.oben, w.oben), unten: max(t.unten, w.unten)), rand = ganz.hoehe * 3 / 10
            let luecke = min(t.rechts, w.links)...max(t.rechts, w.links)
            if luecke.allSatisfy({ x in (max(0, ganz.oben - 1)...(ganz.oben + rand)).contains { da(x, $0) } && ((ganz.unten - rand)...min(h - 1, ganz.unten + 1)).contains { da(x, $0) } }) {
                aus[aus.count - 1] = ganz
            } else {
                aus.append(w)
            }
        }
        return aus
    }

    private static func istNull(_ t: Teil, _ b: Int, _ hell: [Bool]) -> Bool {
        let breit = t.rechts - t.links + 1, hoch = t.hoehe
        guard breit * 2 >= hoch, breit >= 5 else { return false }
        let mitte = (t.links + breit * 2 / 5)...(t.rechts - breit * 2 / 5)
        return ((t.oben + hoch * 3 / 10)...(t.unten - hoch * 3 / 10)).allSatisfy { y in
            !mitte.contains { hell[y * b + $0] } && (t.links..<mitte.lowerBound).contains { hell[y * b + $0] } && ((mitte.upperBound + 1)...t.rechts).contains { hell[y * b + $0] }
        }
    }

    private static func ziffern(_ b: Int, _ h: Int, _ hell: [Bool]) -> [Teil] {
        var offen = hell, teile: [Teil] = [], stapel: [Int] = []
        for i in offen.indices where offen[i] {
            offen[i] = false
            stapel.append(i)
            var t = Teil(links: i % b, rechts: i % b, oben: i / b, unten: i / b), n = 0
            while let k = stapel.popLast() {
                let x = k % b, y = k / b
                n += 1
                t = Teil(links: min(t.links, x), rechts: max(t.rechts, x), oben: min(t.oben, y), unten: max(t.unten, y))
                for v in max(0, y - 1)...min(h - 1, y + 1) {
                    for u in max(0, x - 1)...min(b - 1, x + 1) where offen[v * b + u] {
                        offen[v * b + u] = false
                        stapel.append(v * b + u)
                    }
                }
            }
            let hoch = t.hoehe, breit = t.rechts - t.links + 1
            if hoch * 11 >= h * 3, hoch * 2 <= h, breit * 20 <= hoch * 21, breit * 8 >= hoch, n * 5 >= hoch * breit { teile.append(t) }
        }
        return teile.sorted { ($0.links, $0.rechts, $0.oben) < ($1.links, $1.rechts, $1.oben) }
    }

    static func lies(_ bild: CGImage, gelesen: Int?) -> (gold: Int?, ziffern: Int)? {
        let b = bild.width, h = bild.height
        guard let c = CGContext(data: nil, width: b, height: h, bitsPerComponent: 8, bytesPerRow: b * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.draw(bild, in: CGRect(x: 0, y: 0, width: b, height: h))
        guard let roh = c.data?.bindMemory(to: UInt8.self, capacity: b * h * 4),
              let f = finde(breite: b, hoehe: h, { x, y in let p = roh + (y * b + x) * 4; return (Int(p[0]), Int(p[1]), Int(p[2])) }) else { return nil }
        if f.null { return (0, 1) }
        if let gelesen, String(gelesen).count == f.ziffern { return (gelesen, f.ziffern) }
        return (lies(bild, f) ?? (f.ziffern == 1 ? gelesen.map { $0 % 10 } : nil), f.ziffern)
    }

    private static func lies(_ bild: CGImage, _ f: MuenzFeld) -> Int? {
        let rand = 3, k = 48 / Double(f.hoehe), kopien = 3
        guard let teil = bild.cropping(to: CGRect(x: f.x - rand, y: f.y - rand, width: f.breite + rand * 2, height: f.hoehe + rand * 2)) else { return nil }
        let b = Double(teil.width) * k, h = Double(teil.height) * k, vor = 190.0
        guard let c = CGContext(data: nil, width: Int(vor + Double(kopien) * (b + 40)), height: Int(h) + 60, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.setFillColor(CGColor(red: 0.09, green: 0.12, blue: 0.12, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: c.width, height: c.height))
        c.interpolationQuality = .high
        for i in 0..<kopien { c.draw(teil, in: CGRect(x: vor + Double(i) * (b + 40), y: 30, width: b, height: h)) }
        let zeile = CTLineCreateWithAttributedString(NSAttributedString(string: "Gold", attributes: [.font: NSFont.boldSystemFont(ofSize: 60), .foregroundColor: NSColor.white]))
        c.textPosition = CGPoint(x: 24, y: 30 + Double(rand) * k)
        CTLineDraw(zeile, c)
        guard let bild = c.makeImage() else { return nil }
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: bild).perform([req])
        let worte = (req.results ?? []).compactMap { $0.topCandidates(1).first?.string }.flatMap { $0.split(separator: " ") }.map { $0.replacing("O", with: "0").replacing("o", with: "0") }
        var stimmen: [Int: Int] = [:]
        for w in worte where w.count == f.ziffern { if let zahl = Int(w) { stimmen[zahl, default: 0] += 1 } }
        return stimmen.max { ($0.value, -$0.key) < ($1.value, -$1.key) }?.key
    }
}
