import AppKit
import ScreenCaptureKit

struct Abdruck {
    private let felder: [[UInt8]]

    init(_ bild: CGImage, _ stellen: [CGRect]) {
        let ganz = CGRect(x: 0, y: 0, width: bild.width, height: bild.height)
        felder = stellen.map { s in
            let r = CGRect(x: s.minX * ganz.width, y: s.minY * ganz.height, width: s.width * ganz.width, height: s.height * ganz.height).integral.intersection(ganz)
            guard r.width >= 1, r.height >= 1, let teil = bild.cropping(to: r) else { return [] }
            var grau = [UInt8](repeating: 0, count: teil.width * teil.height)
            grau.withUnsafeMutableBytes { p in
                guard let c = CGContext(data: p.baseAddress, width: teil.width, height: teil.height, bitsPerComponent: 8, bytesPerRow: teil.width, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return }
                c.interpolationQuality = .none
                c.draw(teil, in: CGRect(x: 0, y: 0, width: teil.width, height: teil.height))
            }
            return grau
        }
    }

    func gleicht(_ b: Abdruck) -> Bool {
        felder.count == b.felder.count && zip(felder, b.felder).allSatisfy { x, y in
            guard !x.isEmpty, x.count == y.count else { return false }
            var anders = 0
            for i in x.indices where abs(Int(x[i]) - Int(y[i])) > 40 {
                anders += 1
                if anders >= 6 { return false }
            }
            return true
        }
    }
}

struct Lesung<Wert> {
    let wert: Wert
    var stellen: [CGRect] = [CGRect(x: 0, y: 0, width: 1, height: 1)]
    var sicher = false
}

actor Lesespeicher<Wert> {
    private var letzte: (lesung: Lesung<Wert>, abdruck: Abdruck, breite: Int, hoehe: Int, zeit: Date)?
    private(set) var gelesen = 0

    func lies(_ bild: CGImage, jetzt: Date = Date(), _ lese: (CGImage) -> Lesung<Wert>) -> Wert {
        if let l = letzte, l.breite == bild.width, l.hoehe == bild.height, jetzt.timeIntervalSince(l.zeit) < (l.lesung.sicher ? 6 : 3),
           Abdruck(bild, l.lesung.stellen).gleicht(l.abdruck) { return l.lesung.wert }
        let neu = lese(bild)
        gelesen += 1
        letzte = (neu, Abdruck(bild, neu.stellen), bild.width, bild.height, jetzt)
        return neu.wert
    }
}

struct PlatzTakt {
    private var runden = 0

    mutating func faellig(imSpiel: Bool?, erwartet: Bool) -> Bool {
        guard imSpiel == true, !erwartet else { runden = 0; return true }
        runden += 1
        return runden % 4 == 0
    }
}

enum Bildpruefung {
    static func schwarz(_ bild: CGImage) -> Bool {
        let b = 48, h = 27
        var px = [UInt8](repeating: 0, count: b * h)
        let ok = px.withUnsafeMutableBytes { p -> Bool in
            guard let c = CGContext(data: p.baseAddress, width: b, height: h, bitsPerComponent: 8, bytesPerRow: b, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return false }
            c.draw(bild, in: CGRect(x: 0, y: 0, width: b, height: h))
            return true
        }
        return ok && px.filter { $0 > 12 }.count * 50 < px.count
    }
}

@MainActor final class FensterQuelle {
    private var letzter: (inhalt: SCShareableContent, spiel: SCWindow?, zeit: Date)?

    func hole() async throws -> (inhalt: SCShareableContent, spiel: SCWindow?) {
        if let l = letzter, Date().timeIntervalSince(l.zeit) < (l.spiel == nil ? 3 : 10), l.spiel.map(Self.steht) ?? true { return (l.inhalt, l.spiel) }
        let inhalt = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        let spiel = SpielFenster.finde(in: inhalt)
        letzter = (inhalt, spiel, Date())
        return (inhalt, spiel)
    }

    func vergiss() { letzter = nil }

    private static func steht(_ w: SCWindow) -> Bool {
        guard let info = (CGWindowListCopyWindowInfo([.optionIncludingWindow], w.windowID) as? [[String: Any]])?.first,
              info[kCGWindowIsOnscreen as String] as? Bool == true,
              let masse = info[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: masse) else { return false }
        return max(abs(r.minX - w.frame.minX), abs(r.minY - w.frame.minY), abs(r.width - w.frame.width), abs(r.height - w.frame.height)) < 1
    }
}
