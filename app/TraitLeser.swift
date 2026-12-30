import AppKit
import Vision

struct Textzeile: Hashable {
    let text: String
    let links: Double
    let mitte: Double
}

enum TraitLeser {
    static let zone = CGRect(x: 0.028, y: 0.235, width: 0.105, height: 0.49)
    private static let erste = 277.0, abstand = 53.0, reihen = 9
    private static let vorlagen: [(zahl: Int, werte: [Double])] = {
        struct V: Decodable { let zahl: Int; let werte: [Double] }
        let v = (try? JSONDecoder().decode([V].self, from: Data(contentsOf: Daten.ordner.appending(path: "trait_ziffern.json")))) ?? []
        return v.filter { $0.werte.count == 104 }.map { ($0.zahl, $0.werte) }
    }()
    static let embleme: [String: String] = (try? JSONDecoder().decode([String: String].self, from: Data(contentsOf: Daten.ordner.appending(path: "embleme.json")))) ?? [:]

    static func fleck(_ grau: [UInt8], breite: Int, hoehe: Int, x: Double, y: Double, w: Double, h: Double) -> [Double] {
        var aus = [Double](repeating: 0, count: 216)
        let sx = w / 12, sy = h / 18
        for j in 0..<18 {
            let y0 = y + Double(j) * sy, y1 = y0 + sy
            for i in 0..<12 {
                let x0 = x + Double(i) * sx, x1 = x0 + sx
                var summe = 0.0, flaeche = 0.0
                var py = Int(y0.rounded(.down))
                while Double(py) < y1 {
                    var px = Int(x0.rounded(.down))
                    let ay = min(y1, Double(py + 1)) - max(y0, Double(py))
                    while Double(px) < x1 {
                        let a = (min(x1, Double(px + 1)) - max(x0, Double(px))) * ay
                        if a > 0, px >= 0, py >= 0, px < breite, py < hoehe {
                            summe += a * Double(grau[py * breite + px])
                            flaeche += a
                        }
                        px += 1
                    }
                    py += 1
                }
                aus[j * 12 + i] = flaeche > 0 ? (summe / flaeche + 0.5).rounded(.down) : 0
            }
        }
        return aus
    }

    static func ziffer(_ f: [Double]) -> Int? {
        var m: [Double] = []
        for j in 0..<18 { m += f[j * 12..<j * 12 + 10] }
        let s = m.sorted(), b = (s[89] + s[90]) / 2, schwelle = max(130, b + 60)
        var hell = 0, y0 = 18, y1 = 0, x0 = 10
        for j in 0..<18 {
            for i in 0..<10 where m[j * 10 + i] > schwelle {
                hell += 1
                y0 = min(y0, j)
                y1 = max(y1, j)
                x0 = min(x0, i)
            }
        }
        guard hell >= 8 else { return nil }
        let a = max(0, y0 - 1), e = min(18, y1 + 2), links = max(0, x0 - 1)
        guard (8...13).contains(e - a) else { return nil }
        var v = [Double](repeating: 0, count: 104)
        for j in 0..<13 {
            for i in 0..<8 {
                v[j * 8 + i] = (j < e - a && links + i < 10 ? m[(a + j) * 10 + links + i] : 0) - b
            }
        }
        let n = v.reduce(0) { $0 + $1 * $1 }.squareRoot() + 1e-6
        var beste = (0.88, Int?.none)
        for t in vorlagen {
            var p = 0.0
            for i in 0..<104 { p += t.werte[i] * v[i] / n }
            if p > beste.0 { beste = (p, t.zahl) }
        }
        return beste.1
    }

    private static func schluessel(_ s: String) -> String { String(s.lowercased().filter { $0 == "&" || $0.isASCII && $0.isLetter }) }

    private static func aehnlich(_ a: String, _ b: String) -> Double {
        let x = Array(a.utf8), y = Array(b.utf8)
        guard !x.isEmpty, !y.isEmpty else { return 0 }
        var zeile = [Int](repeating: 0, count: y.count + 1)
        for c in x {
            var davor = 0
            for j in y.indices {
                let alt = zeile[j + 1]
                zeile[j + 1] = c == y[j] ? davor + 1 : max(alt, zeile[j])
                davor = alt
            }
        }
        return 2 * Double(zeile[y.count]) / Double(x.count + y.count)
    }

    private static func finde(_ name: String, _ buch: TraitBuch) -> (name: String?, naehe: Double) {
        let k = schluessel(name)
        var beste: (String?, Double) = (nil, 0)
        for t in Set(buch.traits.keys).union((buch.einzeln ?? [:]).keys).sorted() {
            let z = schluessel(t)
            if z == k { return (t, 1) }
            let n = aehnlich(k, z)
            if n > beste.1 { beste = (t, n) }
        }
        return (k.count > 2 && beste.1 >= 0.8 ? beste.0 : nil, beste.1)
    }

    private static func nurZahl(_ s: String) -> Bool { !s.isEmpty && s.allSatisfy { "0123456789IlVY/|>›»«<-·•. ".contains($0) } }

    private static func bruch(_ s: String) -> Int? {
        let k = s.filter { !$0.isWhitespace && $0 != "Y" }.replacing("I", with: "1").replacing("l", with: "1")
        if let m = k.prefixMatch(of: /([0-9])?\/[0-9]/) { return m.1.flatMap { Int($0) } ?? 1 }
        return k.wholeMatch(of: /17[234]/) != nil ? 1 : nil
    }

    static func deute(_ zeilen: [Textzeile], buch: TraitBuch, ziffer: (Double) -> Int?) -> TraitLesung {
        struct Name { let z: Textzeile; let reihe: Int; let trait: String?; let davor: Int? }
        var namen: [Name] = [], rest: [Textzeile] = []
        var mehr = false, voll = true
        for z in zeilen.sorted(by: { ($0.mitte, $0.links, $0.text) < ($1.mitte, $1.links, $1.text) }) {
            let text = z.text.trimmingCharacters(in: .whitespaces)
            if text.wholeMatch(of: /[0-9]{1,2} ?\+/) != nil {
                mehr = true
                continue
            }
            var kurz = text, davor: Int?
            if let m = text.wholeMatch(of: /([0-9]{1,2})\s+([^0-9].*)/) {
                davor = Int(m.1)
                kurz = String(m.2)
            }
            let reihe = Int(((z.mitte - erste) / abstand).rounded())
            guard (104...176).contains(z.links), (0..<reihen).contains(reihe), abs(z.mitte - erste - abstand * Double(reihe)) <= 13, !nurZahl(kurz) else {
                rest.append(z)
                continue
            }
            let t = finde(kurz, buch)
            guard t.name != nil || kurz.filter(\.isLetter).count >= 3 else {
                rest.append(z)
                continue
            }
            if t.name == nil, t.naehe >= 0.66 { voll = false }
            namen.append(Name(z: z, reihe: reihe, trait: t.name, davor: davor))
        }
        let belegt = Set(namen.map(\.reihe))
        if belegt.count != (belegt.max().map { $0 + 1 } ?? 0) || mehr && belegt.count < reihen { voll = false }
        for z in rest where (104...176).contains(z.links) && bruch(z.text) != nil && z.text.contains("/") {
            let reihe = Int(((z.mitte - 20 - erste) / abstand).rounded())
            if (0..<reihen).contains(reihe), !belegt.contains(reihe) { voll = false }
        }
        var traits: [String: TraitStand] = [:]
        for n in namen {
            if let t = n.trait, buch.einzeln?[t] != nil {
                let name = TraitBuch.stufennamen[t] ?? t
                traits[name] = TraitStand(name: name, aktiv: true, zahl: 1)
                continue
            }
            guard let t = n.trait, traits[t] == nil, let min = buch.traits[t] else { continue }
            let y = n.z.mitte
            let darunter = rest.filter { $0.links >= 104 && $0.mitte - y >= 12 && $0.mitte - y <= 27 }.sorted { $0.links < $1.links }.map(\.text).joined()
            let a = bruch(darunter)
            if n.davor != nil || n.z.links >= 125 || min <= 1 {
                let spalte = rest.filter { $0.links >= 104 && $0.links <= 132 && $0.mitte - y >= -4 && $0.mitte - y <= 15 }
                    .compactMap { $0.text.wholeMatch(of: /[^0-9]*([0-9]{1,2})[^0-9]*/).flatMap { Int($0.1) } }.first
                var zahl = ziffer(y) ?? n.davor ?? spalte ?? a.flatMap { $0 >= min ? $0 : nil }
                if let z = zahl, z < min { zahl = nil }
                traits[t] = TraitStand(name: t, aktiv: true, zahl: zahl)
            } else if let a, a >= min {
                traits[t] = TraitStand(name: t, aktiv: true, zahl: a)
            } else {
                traits[t] = TraitStand(name: t, aktiv: false, zahl: a.flatMap { $0 > 0 ? $0 : nil } ?? (min == 2 ? 1 : nil))
            }
        }
        return TraitLesung(traits: traits.values.sorted { $0.name < $1.name }, mehr: mehr, vollstaendig: voll && !traits.isEmpty)
    }

    static func lies(_ bild: CGImage, inhalt: CGRect, buch: TraitBuch = Traits.buch, melde: ((String) -> Void)? = nil) -> TraitLesung? {
        let ganz = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height))
        let feld = SpielFeld.auf(zone, in: ganz).integral.intersection(CGRect(x: 0, y: 0, width: bild.width, height: bild.height))
        let k = ganz.width / 1920
        guard k > 0.3, feld.width > 20, feld.height > 60, let teil = bild.cropping(to: feld) else { return nil }
        let b = teil.width, h = teil.height
        var grau = [UInt8](repeating: 0, count: b * h)
        guard let c = CGContext(data: nil, width: b, height: h, bitsPerComponent: 8, bytesPerRow: b * 4, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
        c.draw(teil, in: CGRect(x: 0, y: 0, width: b, height: h))
        guard let roh = c.data?.assumingMemoryBound(to: UInt8.self) else { return nil }
        for i in 0..<b * h { grau[i] = UInt8((Int(roh[i * 4]) * 77 + Int(roh[i * 4 + 1]) * 150 + Int(roh[i * 4 + 2]) * 29) >> 8) }
        let faktor = max(1, Int((2 / k).rounded()))
        guard let gross = CGContext(data: nil, width: b * faktor, height: h * faktor, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
        gross.interpolationQuality = .high
        gross.draw(teil, in: CGRect(x: 0, y: 0, width: b * faktor, height: h * faktor))
        guard let fertig = gross.makeImage() else { return nil }
        let r = VNRecognizeTextRequest()
        r.recognitionLevel = .accurate
        r.usesLanguageCorrection = false
        r.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: fertig).perform([r])
        let zeilen = (r.results ?? []).compactMap { o -> Textzeile? in
            guard let t = o.topCandidates(1).first?.string else { return nil }
            let box = o.boundingBox
            return Textzeile(text: t, links: (feld.minX - ganz.minX + box.minX * feld.width) / k, mitte: (feld.minY - ganz.minY + (1 - box.midY) * feld.height) / k)
        }
        if let melde { for z in zeilen { melde("    \(z.text) @\(Int(z.links)),\(Int(z.mitte))") } }
        return deute(zeilen, buch: buch) { y in
            ziffer(fleck(grau, breite: b, hoehe: h, x: ganz.minX - feld.minX + 113 * k, y: ganz.minY - feld.minY + (y - 5) * k, w: 16 * k, h: 24 * k))
        }
    }
}
