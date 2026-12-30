import SwiftUI
import Vision

enum Flamme: String, Codable, Hashable { case sieg, niederlage, keine }

struct Serie: Hashable {
    let flamme: Flamme
    let zahl: Int

    var laeuft: Bool { flamme != .keine && zahl >= 2 }
    var wert: Int { flamme == .niederlage ? -zahl : zahl }

    var zeile: String {
        switch (flamme, zahl) {
        case (.keine, _): "SERIE: keine (graue Flamme)."
        case (.sieg, 1): "SERIE: noch keine, der letzte Kampf war ein Sieg (rote Flamme, 1)."
        case (.niederlage, 1): "SERIE: noch keine, der letzte Kampf war eine Niederlage (blaue Flamme, 1)."
        case (.sieg, _): "SERIE: Siegesserie, \(zahl) Siege in Folge (rote Flamme)."
        case (.niederlage, _): "SERIE: Niederlagenserie, \(zahl) Niederlagen in Folge (blaue Flamme)."
        }
    }

    func text(_ s: Sprache) -> String {
        switch flamme {
        case .keine: L("Keine Serie", "No streak", s)
        case .sieg: L("Siegesserie \(zahl)", "Win streak \(zahl)", s)
        case .niederlage: L("Niederlagenserie \(zahl)", "Loss streak \(zahl)", s)
        }
    }
}

struct SerieGedaechtnis {
    private var letzte: (serie: Serie, zeit: Int)?
    private var anwaerter: (serie: Serie, mal: Int)?

    mutating func gilt(_ neu: Serie, _ runde: Runde?) -> Bool {
        guard let runde else { return true }
        let jetzt = runde.stage < 2 ? runde.round : 4 + (runde.stage - 2) * 7 + runde.round
        let grenze = letzte.map { l in (l.serie.flamme == neu.flamme ? l.serie.zahl : 0) + max(0, jetzt - l.zeit) + 1 } ?? jetzt
        if neu.flamme != .keine, neu.zahl > min(grenze, jetzt) {
            anwaerter = (neu, anwaerter?.serie == neu ? anwaerter!.mal + 1 : 1)
            guard neu.zahl <= jetzt, anwaerter!.mal >= 4 else { return false }
        }
        anwaerter = nil
        letzte = (neu, jetzt)
        return true
    }
}

struct FlammenOrt: Hashable {
    let flamme: Flamme
    let zahl: CGRect
}

enum SerieLeser {
    static let streifen = CGRect(x: 0.08, y: 0.74, width: 0.84, height: 0.26)
    private static let mitten = [1115, 1048]
    private static let mitteY = 891

    private enum Farbe { case dunkel, weiss, rot, blau, andere }

    private static func farbe(_ r: Int, _ g: Int, _ b: Int) -> Farbe {
        let hoch = max(r, g, b), d = hoch - min(r, g, b)
        if hoch < 80 { return .dunkel }
        if d * 100 < hoch * 22, hoch >= 150 { return .weiss }
        if d * 100 < hoch * 40 { return .andere }
        if hoch == r, (g - b) * 100 < d * 78, (b - g) * 100 < d * 25 { return .rot }
        if hoch == b, r <= g { return .blau }
        if hoch == g, (b - r) * 100 >= d * 85 { return .blau }
        return .andere
    }

    static func finde(breite: Int, hoehe: Int, teil: CGRect = CGRect(x: 0, y: 0, width: 1, height: 1), punkt: (Int, Int) -> (Int, Int, Int)) -> FlammenOrt? {
        let w = Double(breite) / teil.width, h = Double(hoehe) / teil.height
        let k = min(w / 1920, h / 1080)
        let links = (w - 1920 * k) / 2 - teil.minX * w, unten = h - teil.minY * h
        func zaehle(_ xs: Range<Int>, _ ys: Range<Int>) -> [Farbe: Int] {
            var n: [Farbe: Int] = [:]
            for y in ys {
                for x in xs {
                    let px = Int(links + (Double(x) + 0.5) * k), py = Int(unten - (1080 - Double(y) - 0.5) * k)
                    guard px >= 0, py >= 0, px < breite, py < hoehe else { continue }
                    let p = punkt(px, py)
                    n[farbe(p.0, p.1, p.2), default: 0] += 1
                }
            }
            return n
        }
        for x in mitten {
            let zahl = zaehle(x + 22 ..< x + 48, mitteY - 9 ..< mitteY + 9)
            guard (12...190).contains(zahl[.weiss] ?? 0) else { continue }
            let bild = zaehle(x - 8 ..< x + 9, mitteY - 11 ..< mitteY + 11)
            let rot = bild[.rot] ?? 0, blau = bild[.blau] ?? 0
            let art: Flamme? = rot >= 45 && rot > 4 * blau ? .sieg : blau >= 45 && blau > 4 * rot ? .niederlage : (bild[.weiss] ?? 0) >= 35 && rot + blau < 12 ? .keine : nil
            guard let art else { continue }
            let feld = CGRect(x: links + Double(x + 20) * k, y: unten - Double(1080 - mitteY + 12) * k, width: 27 * k, height: 24 * k)
            return FlammenOrt(flamme: art, zahl: CGRect(x: feld.minX / Double(breite), y: feld.minY / Double(hoehe), width: feld.width / Double(breite), height: feld.height / Double(hoehe)))
        }
        return nil
    }

    static func finde(_ bild: CGImage, teil: CGRect = CGRect(x: 0, y: 0, width: 1, height: 1)) -> FlammenOrt? {
        let y0 = Int(Double(bild.height) * max(0, (0.79 - teil.minY) / teil.height)), h = bild.height - y0
        guard h > 0, let unten = bild.cropping(to: CGRect(x: 0, y: y0, width: bild.width, height: h)),
              let ctx = CGContext(data: nil, width: bild.width, height: h, bitsPerComponent: 8, bytesPerRow: bild.width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
        ctx.draw(unten, in: CGRect(x: 0, y: 0, width: bild.width, height: h))
        guard let daten = ctx.data?.assumingMemoryBound(to: UInt8.self) else { return nil }
        let zeile = ctx.bytesPerRow
        return finde(breite: bild.width, hoehe: bild.height, teil: teil) { x, y in
            guard y >= y0 else { return (0, 0, 0) }
            let p = (y - y0) * zeile + x * 4
            return (Int(daten[p]), Int(daten[p + 1]), Int(daten[p + 2]))
        }
    }

    static func lies(_ bild: CGImage, teil: CGRect = CGRect(x: 0, y: 0, width: 1, height: 1)) -> Serie? {
        guard let ort = finde(bild, teil: teil), let n = zahl(bild, ort.zahl) else { return nil }
        return serie(ort.flamme, n)
    }

    static func serie(_ flamme: Flamme, _ zahl: Int) -> Serie? {
        (flamme == .keine) == (zahl == 0) ? Serie(flamme: flamme, zahl: zahl) : nil
    }

    private static func zahl(_ bild: CGImage, _ feld: CGRect) -> Int? {
        let r = CGRect(x: feld.minX * Double(bild.width), y: feld.minY * Double(bild.height), width: feld.width * Double(bild.width), height: feld.height * Double(bild.height)).integral
        guard let teil = bild.cropping(to: r) else { return nil }
        let h = 72, w = teil.width * h / teil.height, schritt = 210 + w
        guard let ctx = CGContext(data: nil, width: 2 * schritt, height: h + 40, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
        ctx.interpolationQuality = .high
        ctx.setFillColor(CGColor(red: 0.07, green: 0.08, blue: 0.1, alpha: 1))
        ctx.fill(CGRect(x: 0, y: 0, width: ctx.width, height: ctx.height))
        let wort = CTLineCreateWithAttributedString(NSAttributedString(string: "Lvl", attributes: [.font: NSFont.systemFont(ofSize: 60, weight: .semibold), .foregroundColor: NSColor.white]))
        for i in 0..<2 {
            ctx.textPosition = CGPoint(x: i * schritt + 24, y: 34)
            CTLineDraw(wort, ctx)
            ctx.draw(teil, in: CGRect(x: i * schritt + 150, y: 20, width: w, height: h))
        }
        guard let gross = ctx.makeImage() else { return nil }
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .fast
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: gross).perform([req])
        return zahl(aus: (req.results ?? []).compactMap { $0.topCandidates(1).first?.string }.joined(separator: " "))
    }

    static func zahl(aus text: String) -> Int? {
        let ersatz: [Character: Character] = ["S": "5", "s": "5", "I": "1", "l": "1", "|": "1", "i": "1", "O": "0", "o": "0"]
        let werte = text.split(separator: " ").filter { $0.count <= 2 }.compactMap { Int(String($0.map { ersatz[$0] ?? $0 })) }
        guard let erste = werte.first, erste <= 40, Set(werte).count == 1 else { return nil }
        return erste
    }
}

struct SerieMarke: View {
    let serie: Serie
    let sprache: Sprache
    let f: CGFloat

    var body: some View {
        if serie.flamme != .keine {
            HStack(spacing: 3 * f) {
                Image(systemName: "flame.fill").font(.system(size: 12 * f, weight: .bold))
                Text("\(serie.zahl)").font(.system(size: 12.5 * f, weight: .bold).monospacedDigit())
            }
            .foregroundStyle(serie.flamme == .sieg ? Color(red: 0.78, green: 0.16, blue: 0.06) : Color(red: 0.05, green: 0.36, blue: 0.72))
            .padding(.horizontal, 7 * f).padding(.vertical, 3 * f)
            .background(.white, in: Capsule())
            .fixedSize()
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(serie.text(sprache))
        }
    }
}
