import CoreGraphics
import Foundation
import Vision

enum ListenLeser {
    struct Lage: Hashable {
        let basis: Int
        let eigen: Int

        func mitte(_ k: Int) -> Int { basis + 80 * k + (k == eigen ? 6 : k > eigen ? 12 : 0) }
    }

    struct Reihe: Hashable {
        var marke = false
        var punkte = false
        var fahne = false
    }

    static func lage(_ px: ItemLeser.Pixel) -> Lage? {
        func gold(_ x: Int, _ y: Int) -> Bool {
            let i = (y * px.b + x) * 4
            let r = Int(px.roh[i]), g = Int(px.roh[i + 1]), b = Int(px.roh[i + 2])
            return r > 85 && r - b > 35 && r >= g && g - b > 10
        }
        func rahmen(_ y: Int) -> Double {
            let xs = 1826..<1846
            func kante(_ m: Int) -> Int { (m - 2...m + 2).map { z in xs.filter { gold($0, z) }.count }.max()! }
            return Double(min(kante(y - 11), kante(y + 10))) / Double(xs.count)
        }
        var beste: (wert: Double, lage: Lage)?
        for basis in 196...208 {
            for eigen in 0..<8 {
                let l = Lage(basis: basis, eigen: eigen)
                let w = (0..<8).filter { $0 != eigen }.map { rahmen(l.mitte($0)) }
                let s = w.reduce(0, +) / 7
                if s > (beste?.wert ?? 0) { beste = (s, l) }
            }
        }
        return beste.flatMap { $0.wert > 0.55 ? $0.lage : nil }
    }

    static func reihe(_ px: ItemLeser.Pixel, _ y: Int) -> Reihe {
        func werte(_ dy: Int) -> (weiss: Int, dunkel: Int, zeilen: Int) {
            var weiss = 0, dunkel = 0, zeilen = 0
            for z in y + 19 + dy - 7...y + 19 + dy + 7 {
                var hier = 0
                for x in 1831..<1850 {
                    let i = (z * px.b + x) * 4
                    let r = Int(px.roh[i]), g = Int(px.roh[i + 1]), b = Int(px.roh[i + 2])
                    let hoch = max(r, g, b), tief = min(r, g, b)
                    if tief > 140, hoch - tief < 50 { hier += 1 }
                    if hoch < 60 { dunkel += 1 }
                }
                weiss += hier
                if hier > 0 { zeilen += 1 }
            }
            return (weiss, dunkel, zeilen)
        }
        let w = (-1...2).map(werte).max { $0.weiss < $1.weiss }!
        let marke = (28...110).contains(w.weiss) && w.zeilen >= 8 && w.dunkel > 90
        return Reihe(marke: marke, punkte: !marke && (3...27).contains(w.weiss) && w.zeilen <= 5 && w.dunkel > 170, fahne: w.dunkel > 170)
    }

    static func restzeit(_ px: ItemLeser.Pixel) -> Double? {
        var hell = 0, rahmen = 0
        for x in 742..<1176 {
            var t = 0, d = 0
            for y in 43..<54 {
                let i = (y * px.b + x) * 4
                let r = Int(px.roh[i]), g = Int(px.roh[i + 1]), b = Int(px.roh[i + 2])
                if g > 170, b > 160, r < 150 { t += 1 } else if max(r, g, b) < 45 { d += 1 }
            }
            if t >= 4 { hell += 1 } else if d >= 4 { rahmen += 1 }
        }
        return Double(hell + rahmen) / 434 > 0.85 ? Double(hell) / 434 : nil
    }

    static func lies(_ bild: CGImage, _ px: ItemLeser.Pixel) -> [ListenZeile] {
        guard let l = lage(px) else { return [] }
        let feld = CGRect(x: 1560, y: 160, width: 300, height: 660)
        guard let teil = bild.cropping(to: feld) else { return [] }
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: teil).perform([req])
        let worte = (req.results ?? []).compactMap { o -> (text: String, links: Double, rechts: Double, y: Double)? in
            let k = o.boundingBox
            return o.topCandidates(1).first.map { ($0.string, feld.minX + k.minX * feld.width, feld.minX + k.maxX * feld.width, feld.minY + (1 - k.midY) * feld.height) }
        }
        let zahlen = ZahlenLeser.mitgeliefert
        return (0..<8).map { k in
            let y = Double(l.mitte(k)), hier = worte.filter { abs($0.y - y) < 13 }.sorted { $0.links < $1.links }
            var name = hier.filter { $0.links < 1812 && $0.text.contains(where: \.isLetter) }.map(\.text).joined(separator: " ")
            let ende = hier.filter { $0.rechts > 1822 }.compactMap { $0.text.split(separator: " ").last.flatMap { Int($0.filter(\.isNumber)) } }.last
            if let m = name.firstMatch(of: /\s+[0-9]{1,3}$/) { name.removeSubrange(m.range) }
            let eigen = k == l.eigen, mitte = l.mitte(k)
            let hp = zahlen?.hp(px, mitte, eigen: eigen).map { max(0, $0) } ?? ende.flatMap { $0 <= 100 ? $0 : nil }
            let level = zahlen?.level(px, mitte, eigen: eigen).map { abs($0) }.flatMap { (1...10).contains($0) ? $0 : nil }
            return ListenZeile(name: name.trimmingCharacters(in: .whitespaces), hp: hp, marke: !eigen && reihe(px, mitte).marke, eigen: eigen,
                               level: level, sieg: ZahlenLeser.zeichen(px, mitte, eigen: eigen).sieg)
        }
    }
}
