import Foundation
import Vision

enum HpLeser {
    static let feld = CGRect(x: 0.885, y: 0.14, width: 0.115, height: 0.62)

    static func lies(_ bild: CGImage, inhalt: CGRect) -> Int? {
        let ganz = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height))
        return bild.cropping(to: SpielFeld.auf(feld, in: ganz).integral).flatMap(liesFeld)
    }

    static func liesFeld(_ teil: CGImage) -> Int? {
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: teil).perform([req])
        return deute((req.results ?? []).compactMap { o -> HudZeile? in
            let k = o.boundingBox
            let x = Double(feld.minX + k.midX * feld.width), y = Double(feld.minY + (1 - k.midY) * feld.height)
            return o.topCandidates(1).first.map { HudZeile(text: $0.string, x: x * 1000, y: y * 1000) }
        })
    }

    static func deute(_ zeilen: [HudZeile]) -> Int? {
        let eigene = zeilen.compactMap { z -> Int? in
            guard let x = z.x, let y = z.y, (930.0...946.0).contains(x), !z.text.contains(/[Oo][0-9]|[0-9][Oo]/),
                  let m = z.text.wholeMatch(of: /[^0-9%\/,.]?([0-9]{1,3})[^0-9%\/,.]?/), let n = Int(m.1), n <= 100 else { return nil }
            let reihe = (y - 184) / 75.6
            return abs(reihe - reihe.rounded()) <= 0.16 && (0...7).contains(Int(reihe.rounded())) ? n : nil
        }
        return eigene.count == 1 ? eigene[0] : nil
    }
}

struct HpGedaechtnis {
    private(set) var wert: Int?
    private var anwaerter: Int?
    private var mal = 0

    mutating func neu(_ gelesen: Int?) {
        guard let g = gelesen else { return }
        let gekappt = wert.map { $0 >= 10 && $0 != g && String($0).hasPrefix(String(g)) } ?? false
        let passt = !gekappt && g > 0 && (wert.map { g >= $0 - 45 && g <= $0 + 2 } ?? true)
        mal = anwaerter == g ? mal + 1 : 1
        if passt || mal >= (gekappt ? 4 : 2) {
            wert = g
            anwaerter = nil
        } else {
            anwaerter = g
        }
    }
}

struct HpTakt {
    private var ab = Date.distantPast

    mutating func neueRunde(_ jetzt: Date = Date()) { ab = jetzt.addingTimeInterval(1) }

    mutating func faellig(_ jetzt: Date = Date()) -> Bool {
        guard jetzt >= ab else { return false }
        ab = jetzt.addingTimeInterval(8)
        return true
    }
}
