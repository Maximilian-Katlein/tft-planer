import AppKit
import CoreText
import Vision

enum SpielFeld {
    static let rundeMitte = 22.0 / 1080
    static let vollbild = CGRect(x: 0, y: 0, width: 1, height: 1)

    static func oberkante(rundeY: Double) -> Double? {
        let oben = (rundeY - rundeMitte) / (1 - rundeMitte)
        guard (-0.02...0.12).contains(oben) else { return nil }
        return oben < 0.012 ? 0 : oben
    }

    static func oberkante(_ bild: CGImage) -> Double? {
        let hoehe = Double(bild.height), breite = Double(bild.width)
        let kopf = CGRect(x: breite * 0.28, y: 0, width: breite * 0.44, height: (hoehe * 0.2).rounded())
        guard let teil = bild.cropping(to: kopf) else { return nil }
        let r = VNRecognizeTextRequest()
        r.recognitionLevel = .accurate
        r.usesLanguageCorrection = false
        r.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: teil).perform([r])
        for o in r.results ?? [] where o.topCandidates(3).contains(where: { Runde.lesen($0.string) != nil }) {
            return oberkante(rundeY: (1 - Double(o.boundingBox.midY)) * 0.2)
        }
        return nil
    }

    static func inhalt(breite: Double, hoehe: Double, oben: Double) -> CGRect {
        let h = 1 - oben
        let seiten = breite / max(1, hoehe * h)
        let k = seiten > 16.0 / 9 * 1.01 ? (16.0 / 9) / seiten : 1
        return CGRect(x: (1 - k) / 2, y: oben, width: k, height: h)
    }

    static func auf(_ teil: CGRect, in ganz: CGRect) -> CGRect {
        CGRect(x: ganz.minX + teil.minX * ganz.width, y: ganz.minY + teil.minY * ganz.height, width: teil.width * ganz.width, height: teil.height * ganz.height)
    }
}

extension BoardTrapez {
    private func jeEcke(_ f: (NormPunkt) -> NormPunkt) -> BoardTrapez {
        BoardTrapez(topLeft: f(topLeft), topRight: f(topRight), bottomLeft: f(bottomLeft), bottomRight: f(bottomRight))
    }

    func gelegt(auf r: CGRect) -> BoardTrapez {
        jeEcke { NormPunkt(x: r.minX + $0.x * r.width, y: r.minY + $0.y * r.height) }
    }

    func umgezogen(von a: CGRect, nach b: CGRect) -> BoardTrapez {
        guard a.width > 0, a.height > 0 else { return self }
        return jeEcke { NormPunkt(x: b.minX + ($0.x - a.minX) / a.width * b.width, y: b.minY + ($0.y - a.minY) / a.height * b.height) }
    }

    func abstand(zu t: BoardTrapez) -> Double {
        zip([topLeft, topRight, bottomLeft, bottomRight], [t.topLeft, t.topRight, t.bottomLeft, t.bottomRight])
            .map { max(abs($0.x - $1.x), abs($0.y - $1.y)) }.max() ?? 1
    }
}

struct Verkauf: Hashable {
    let platz: Int
    let unit: String
    let grund: String
}

struct BankPlatz: Hashable {
    let unit: String
    let sicher: Int
    var fremd: Bool { champKey(unit) == "fremd" }

    init(_ text: String) {
        if let m = text.firstMatch(of: /^(.*?)[\s:]+([0-9]{1,3})%?$/), let s = Int(m.2) {
            unit = String(m.1)
            sicher = s
        } else {
            unit = text
            sicher = 0
        }
    }
}

struct Einkauf {
    private(set) var kopien: [String: Int] = [:]
    var gekauft: Set<String> { Set(kopien.keys) }
    private(set) var gesehen: Set<String> = []
    private(set) var gesehenZahl: [String: Int] = [:]
    private var shop: [String] = []
    private var zuletzt: [String] = []

    private static func ohne(_ a: [String], _ b: [String]) -> [String] {
        var rest = a
        for n in b { if let i = rest.firstIndex(of: n) { rest.remove(at: i) } }
        return rest
    }

    mutating func neu(_ jetzt: [String]) {
        guard !jetzt.isEmpty, jetzt != shop else { return }
        gesehen.formUnion(jetzt)
        let weg = Self.ohne(shop, jetzt), dazu = Self.ohne(jetzt, shop)
        shop = jetzt
        if dazu.isEmpty {
            zuletzt = weg
            for n in weg { kopien[n, default: 0] += 1 }
        } else {
            let zurueck = weg.isEmpty && Self.ohne(dazu, zuletzt).isEmpty
            if !zurueck { for n in weg.isEmpty ? dazu : jetzt { gesehenZahl[n, default: 0] += 1 } }
            if zurueck {
                for n in dazu { kopien[n] = kopien[n].flatMap { $0 > 1 ? $0 - 1 : nil } }
            }
            zuletzt = []
        }
    }
}

struct BankStand {
    let balken: [Bool]
    let signatur: [[Double]]
    var balkenSichtbar: Bool { balken.contains(true) }
    var belegt: [Int]? { balkenSichtbar ? balken.indices.filter { balken[$0] }.map { $0 + 1 } : nil }
}

struct BankBild {
    let streifen: CGImage
    let stand: BankStand
}

enum Bank {
    static let anzahl = 9
    static let maxAbstand = 0.2
    static let minFremd = 70
    private static let feld = CGRect(x: 0.18, y: 0.625, width: 0.57, height: 0.14)
    private static let ausschnitt = CGRect(x: 0.17, y: 0.615, width: 0.59, height: 0.158)

    static func u(_ platz: Int) -> Double { -0.004 + 0.1159 * Double(platz - 1) }

    static func punkt(_ platz: Int, v: Double = 1.229) -> CGPoint {
        BoardTrapez.standard.punkt(u: u(platz), v: v, in: CGSize(width: 1, height: 1))
    }

    private static func schnitt(_ bild: CGImage, _ inhalt: CGRect, _ teil: CGRect) -> CGImage? {
        let r = SpielFeld.auf(teil, in: SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height)))
        return bild.cropping(to: r.integral)
    }

    static func lesen(_ bild: CGImage, inhalt: CGRect) -> BankStand? {
        let b = Int(feld.width * 1920), h = Int(feld.height * 1080)
        guard let teil = schnitt(bild, inhalt, feld) else { return nil }
        var px = [UInt8](repeating: 0, count: b * h * 4)
        let ok = px.withUnsafeMutableBytes { p -> Bool in
            guard let c = CGContext(data: p.baseAddress, width: b, height: h, bitsPerComponent: 8, bytesPerRow: b * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return false }
            c.interpolationQuality = .medium
            c.draw(teil, in: CGRect(x: 0, y: 0, width: b, height: h))
            return true
        }
        guard ok else { return nil }

        var balken: [Bool] = [], signatur: [[Double]] = []
        for platz in 1...anzahl {
            let p = punkt(platz)
            let mx = Int((p.x - feld.minX) * 1920), my = Int((p.y - feld.minY) * 1080)
            var laengste = 0
            for y in max(0, my - 92)..<max(1, my - 27) {
                var lauf = 0
                for x in max(0, mx - 50)..<min(b, mx + 55) {
                    let i = (y * b + x) * 4
                    let r = Double(px[i]), g = Double(px[i + 1]), bl = Double(px[i + 2])
                    lauf = g > 110 && g > r * 1.5 && g > bl * 1.5 ? lauf + 1 : 0
                    laengste = max(laengste, lauf)
                }
            }
            balken.append(laengste >= 30)
            var topf = [Double](repeating: 0, count: 64), n = 0.0
            for y in max(0, my - 29)..<min(h, my + 41) {
                for x in max(0, mx - 42)..<min(b, mx + 42) {
                    let i = (y * b + x) * 4
                    topf[Int(px[i] >> 6) * 16 + Int(px[i + 1] >> 6) * 4 + Int(px[i + 2] >> 6)] += 1
                    n += 1
                }
            }
            signatur.append(topf.map { $0 / max(1, n) })
        }
        return BankStand(balken: balken, signatur: signatur)
    }

    static func abstand(_ a: [Double], _ b: [Double]) -> Double {
        zip(a, b).reduce(0) { $0 + abs($1.0 - $1.1) } / 2
    }

    static func unveraendert(_ platz: Int, vorher: BankStand, jetzt: BankStand) -> Bool {
        let i = platz - 1
        guard vorher.signatur.indices.contains(i), jetzt.signatur.indices.contains(i) else { return false }
        if vorher.balken.indices.contains(i), jetzt.balken.indices.contains(i), vorher.balken[i], jetzt.balkenSichtbar, !jetzt.balken[i] { return false }
        return abstand(vorher.signatur[i], jetzt.signatur[i]) < maxAbstand
    }

    static func streifen(_ bild: CGImage, inhalt: CGRect) -> CGImage? {
        let halb = Double(punkt(2).x - punkt(1).x) / 2, b = 1400, band = 46
        let breite = halb * 2 * 5
        let reihen = [Array(1...5), Array(6...anzahl)]
        let teile = reihen.map { r in
            schnitt(bild, inhalt, CGRect(x: punkt(r[0]).x - halb, y: ausschnitt.minY, width: halb * 2 * Double(r.count), height: ausschnitt.height))
        }
        guard let erste = teile[0], let zweite = teile[1] else { return nil }
        let h = Int(Double(b) * Double(erste.height) / Double(max(1, erste.width)))
        guard let c = CGContext(data: nil, width: b, height: 2 * (h + band), bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.setFillColor(CGColor(gray: 1, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: b, height: 2 * (h + band)))
        c.interpolationQuality = .high
        let schrift = CTFontCreateWithName("Helvetica-Bold" as CFString, 40, nil)
        for (nr, teil) in [erste, zweite].enumerated() {
            let unten = nr == 0 ? h + band : 0
            c.draw(teil, in: CGRect(x: 0, y: unten + band, width: b * reihen[nr].count / 5, height: h))
            for platz in reihen[nr] {
                let text = NSAttributedString(string: "\(platz)", attributes: [.font: schrift, .foregroundColor: CGColor(red: 0.75, green: 0, blue: 0.1, alpha: 1)])
                let mitte = Double(punkt(platz).x - punkt(reihen[nr][0]).x) + halb
                c.textPosition = CGPoint(x: mitte / breite * Double(b) - 11, y: Double(unten) + 9)
                CTLineDraw(CTLineCreateWithAttributedString(text), c)
            }
        }
        return c.makeImage()
    }

    static func aufnahme(_ bild: CGImage, inhalt: CGRect) -> BankBild? {
        guard let stand = lesen(bild, inhalt: inhalt), let s = streifen(bild, inhalt: inhalt) else { return nil }
        return BankBild(streifen: s, stand: stand)
    }

    static func bogen(_ streifen: CGImage, behalten: [String]) -> CGImage? {
        guard !behalten.isEmpty else { return streifen }
        let b = streifen.width, spalten = 14, zelle = b / spalten, zeile = zelle + 24
        let h = streifen.height + (behalten.count + spalten - 1) / spalten * zeile
        guard let c = CGContext(data: nil, width: b, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.setFillColor(CGColor(gray: 1, alpha: 1))
        c.fill(CGRect(x: 0, y: 0, width: b, height: h))
        c.interpolationQuality = .high
        c.draw(streifen, in: CGRect(x: 0, y: h - streifen.height, width: b, height: streifen.height))
        let schrift = CTFontCreateWithName("Helvetica-Bold" as CFString, 17, nil)
        for (i, k) in behalten.enumerated() {
            let x = i % spalten * zelle, y = h - streifen.height - (i / spalten + 1) * zeile
            if let bild = Daten.bild(k).cgImage(forProposedRect: nil, context: nil, hints: nil) {
                c.draw(bild, in: CGRect(x: x + 3, y: y + 24, width: zelle - 6, height: zelle - 6))
            }
            c.textPosition = CGPoint(x: x + 4, y: y + 7)
            CTLineDraw(CTLineCreateWithAttributedString(NSAttributedString(string: Daten.unitName(k), attributes: [.font: schrift])), c)
        }
        return c.makeImage()
    }

    static func angehaengt(_ streifen: CGImage, an bild: CGImage) -> CGImage? {
        let b = 1440, h = Int(1440 * Double(bild.height) / Double(bild.width)), hs = Int(1440 * Double(streifen.height) / Double(streifen.width))
        guard let c = CGContext(data: nil, width: b, height: h + hs, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.interpolationQuality = .high
        c.draw(bild, in: CGRect(x: 0, y: hs, width: b, height: h))
        c.draw(streifen, in: CGRect(x: 0, y: 0, width: b, height: hs))
        return c.makeImage()
    }

    static func hinweis(_ stand: BankStand?, geschuetzt: [String], gekauft: Set<String> = []) -> String {
        var z = ["Das Bankbild zeigt deine Bank vergrößert, oben die Plätze 1 bis 5, darunter 6 bis 9. Die Zahl steht jeweils unter ihrem Platz."]
        if let b = stand?.belegt { z.append("Belegt sind genau die Plätze \(b.map(String.init).joined(separator: ", ")).") }
        if !gekauft.isEmpty { z.append("In dieser Partie gekauft, also am wahrscheinlichsten auf der Bank: \(gekauft.sorted().joined(separator: ", ")).") }
        z.append("Unter der Bank stehen die Portraits der Units, die noch gebraucht werden: \(geschuetzt.joined(separator: ", ")). Nie verkaufen.")
        return z.joined(separator: "\n")
    }

    static func pruefe(_ roh: [Verkauf], bank: [BankPlatz?], gekauft: Set<String> = [], geschuetzt: Set<String>, stand: BankStand, bekannt: (String) -> String? = championKey) -> [Verkauf] {
        var gesehen = Set<Int>()
        return Array(roh.filter { v in
            guard (1...anzahl).contains(v.platz), bank.indices.contains(v.platz - 1), let b = bank[v.platz - 1] else { return false }
            let k = bekannt(v.unit)
            if let k, geschuetzt.contains(k) { return false }
            if b.fremd {
                guard b.sicher >= minFremd else { return false }
            } else {
                guard let k, bekannt(b.unit) == k, b.sicher >= (gekauft.contains(k) ? 40 : 75) else { return false }
            }
            if stand.balkenSichtbar, stand.balken.indices.contains(v.platz - 1), !stand.balken[v.platz - 1] { return false }
            return gesehen.insert(v.platz).inserted
        }.prefix(3)).map { v in
            bekannt(v.unit) == nil || bank[v.platz - 1]?.fremd == true ? Verkauf(platz: v.platz, unit: "", grund: v.grund) : v
        }
    }

    private static let champions = Set(Daten.ladeChampionIds().keys).union(["akali"])

    static func championKey(_ name: String) -> String? {
        let k = champKey(name)
        return champions.contains(k) ? k : nil
    }
}
