import CoreGraphics
import CoreML
import Foundation
import Vision

final class FigurenNetz: @unchecked Sendable {
    struct Tafel: Codable { let klassen: [String]; let sicher, sicherRot: Double; let nichts: Double }

    static let seite = 128
    let tafel: Tafel
    private let figuren: MLModel
    private let sterne: MLModel

    init?(_ ordner: URL) {
        let k = MLModelConfiguration()
        k.computeUnits = .all
        let klein = MLModelConfiguration()
        klein.computeUnits = .cpuOnly
        guard let roh = try? Data(contentsOf: ordner.appending(path: "figuren.json")), let t = try? JSONDecoder().decode(Tafel.self, from: roh),
              let f = try? MLModel(contentsOf: ordner.appending(path: "figuren.mlmodelc"), configuration: k),
              let s = try? MLModel(contentsOf: ordner.appending(path: "sterne.mlmodelc"), configuration: klein) else { return nil }
        (tafel, figuren, sterne) = (t, f, s)
    }

    static func ausschnitt(_ px: ItemLeser.Pixel, _ f: GegnerFigur, _ ziel: UnsafeMutablePointer<Float>) {
        let weite = 152.0, schritt = weite / Double(seite), radius = schritt
        let gewichte = (0..<seite).map { i -> (von: Int, w: [Float]) in
            let m = (Double(i) + 0.5) * schritt, von = Int((m - radius + 0.5).rounded(.down)), bis = Int((m + radius + 0.5).rounded(.down))
            var w = (von..<bis).map { Float(max(0, 1 - abs((Double($0) + 0.5 - m) / schritt))) }
            for (n, p) in (von..<bis).enumerated() where p < 0 || p >= Int(weite) { w[n] = 0 }
            let s = w.reduce(0, +)
            return (von, w.map { $0 / s })
        }
        let x0 = f.x - 46, y0 = f.y - 8, n = Int(weite)
        var mitte = [Float](repeating: 0, count: seite * n * 3)
        px.roh.withUnsafeBufferPointer { roh in
            for y in 0..<n where (0..<px.h).contains(y0 + y) {
                for i in 0..<seite {
                    let (von, w) = gewichte[i]
                    var r: Float = 0, g: Float = 0, b: Float = 0
                    for (k, a) in w.enumerated() where a > 0 && (0..<px.b).contains(x0 + von + k) {
                        let o = ((y0 + y) * px.b + x0 + von + k) * 4
                        r += a * Float(roh[o]); g += a * Float(roh[o + 1]); b += a * Float(roh[o + 2])
                    }
                    let o = (y * seite + i) * 3
                    (mitte[o], mitte[o + 1], mitte[o + 2]) = (r, g, b)
                }
            }
        }
        let flaeche = seite * seite
        for j in 0..<seite {
            let (von, w) = gewichte[j]
            for i in 0..<seite {
                for c in 0..<3 {
                    var s: Float = 0
                    for (k, a) in w.enumerated() where a > 0 { s += a * mitte[((von + k) * seite + i) * 3 + c] }
                    ziel[c * flaeche + j * seite + i] = s / 255
                }
            }
        }
    }

    private static func laufe(_ netz: MLModel, _ form: [Int], _ fuelle: (Int, UnsafeMutablePointer<Float>) -> Void, anzahl: Int) -> [[Float]]? {
        guard anzahl > 0 else { return [] }
        let groesse = form.reduce(1, *)
        let stapel = (0..<anzahl).compactMap { n -> MLFeatureProvider? in
            guard let a = try? MLMultiArray(shape: ([1] + form).map { NSNumber(value: $0) }, dataType: .float32) else { return nil }
            a.withUnsafeMutableBufferPointer(ofType: Float.self) { p, _ in if p.count >= groesse, let b = p.baseAddress { fuelle(n, b) } }
            return try? MLDictionaryFeatureProvider(dictionary: ["bild": a])
        }
        guard stapel.count == anzahl, let aus = try? netz.predictions(fromBatch: MLArrayBatchProvider(array: stapel)) else { return nil }
        let l = (0..<aus.count).compactMap { n -> [Float]? in
            guard let a = aus.features(at: n).featureValue(for: "klassen")?.multiArrayValue else { return nil }
            return (0..<a.count).map { a[$0].floatValue }
        }
        return l.count == anzahl ? l : nil
    }

    func wer(_ px: ItemLeser.Pixel, _ f: [GegnerFigur]) -> [[Float]]? {
        Self.laufe(figuren, [3, Self.seite, Self.seite], { Self.ausschnitt(px, f[$0], $1) }, anzahl: f.count)
    }

    func sterne(_ px: ItemLeser.Pixel, _ f: [GegnerFigur]) -> [Int]? {
        Self.laufe(sterne, [3, 22, 36], { n, z in
            for j in 0..<22 {
                for i in 0..<36 {
                    let x = f[n].x - 37 + i, y = f[n].y - 9 + j, drin = (0..<px.b).contains(x) && (0..<px.h).contains(y), o = (y * px.b + x) * 4
                    for c in 0..<3 { z[(c * 22 + j) * 36 + i] = (drin ? Float(px.roh[o + c]) / 255 : 0) - 0.5 }
                }
            }
        }, anzahl: f.count)?.map { p in p.indices.max { p[$0] < p[$1] } ?? 0 }
    }
}

final class GegnerSeher: GegnerLeserArt, @unchecked Sendable {
    private let netz: FigurenNetz
    private let unitnamen: Set<String>

    init?(_ ordner: URL = Daten.ordner.appending(path: "stellung"), unitnamen: [String] = []) {
        guard let n = FigurenNetz(ordner) else { return nil }
        netz = n
        self.unitnamen = Set((unitnamen + n.tafel.klassen).map { Namensabgleich.kurz($0) })
    }

    private static func pixel(_ bild: CGImage, _ inhalt: CGRect) -> (CGImage, ItemLeser.Pixel)? {
        let ganz = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height)).integral
        guard let teil = bild.cropping(to: ganz), let px = ItemLeser.Pixel(teil, breite: 1920, hoehe: 1080), let k = px.bild() else { return nil }
        return (k, px)
    }

    private static func blick(_ px: ItemLeser.Pixel, _ figuren: [GegnerFigur]) -> GegnerBlick {
        let rest = ListenLeser.restzeit(px), lage = ListenLeser.lage(px)
        guard rest != nil || lage != nil else { return GegnerBlick(phase: .unklar, roteBalken: 0, imSpiel: false) }
        let rote = figuren.filter { $0.rot && $0.abstand < 20 }.count
        let reihen = lage.map { l in (0..<8).map { ListenLeser.reihe(px, l.mitte($0)) } } ?? []
        let marken = reihen.filter(\.marke).count, punkte = reihen.filter(\.punkte).count
        if rote >= 3 || punkte >= 2 {
            return GegnerBlick(phase: .kampf, roteBalken: rote, start: GegnerLeser.aufStart(figuren), rote: figuren.filter(\.rot).map { BildPunkt(x: $0.x, y: $0.y) },
                               sieg: lage.flatMap { ZahlenLeser.zeichen(px, $0.mitte($0.eigen), eigen: true).sieg })
        }
        let fenster = lage == nil && rest != nil && rote == 0 && TafelLeser.finde(px) != nil
        guard marken > 0 || lage != nil || fenster else { return GegnerBlick(phase: .unklar, roteBalken: rote) }
        return GegnerBlick(phase: (marken > 0 || fenster) && (rest ?? 1) < 0.17 ? .planungEnde : .planung, roteBalken: rote)
    }

    func tafel(_ bild: CGImage, inhalt: CGRect) -> TafelFigur? {
        Self.pixel(bild, inhalt).flatMap { TafelLeser.lies($0.0, $0.1, Self.units) }
    }

    private static let units = StrategieBasis.basis.units.map { (key: $0.key, name: $0.value.name) }

    func blick(_ bild: CGImage, inhalt: CGRect) -> GegnerBlick {
        guard let (_, px) = Self.pixel(bild, inhalt) else { return GegnerBlick(phase: .unklar, roteBalken: 0, imSpiel: false) }
        return Self.blick(px, GegnerLeser.figuren(px))
    }

    func lies(_ bild: CGImage, inhalt: CGRect, eigene: Bool, gegner: Bool) -> GegnerBild? {
        guard let (klar, px) = Self.pixel(bild, inhalt) else { return nil }
        let alle = GegnerLeser.figuren(px), stand = Self.blick(px, alle)
        guard stand.imSpiel, let erkannt = figuren(px, alle.filter { $0.rot ? gegner && stand.phase != .planung : eigene }) else { return nil }
        var aus = GegnerBild(phase: stand.phase, eigene: erkannt.filter { !$0.rot }.map(\.figur), startbild: GegnerLeser.aufStart(alle))
        aus.ruhig = GegnerLeser.ruhig(alle)
        if eigene && stand.phase != .kampf { (aus.frei, aus.bank) = (FreiLeser.frei(px), liesBank(px)) }
        guard gegner else { return aus }
        aus.gegner = erkannt.filter(\.rot).map(\.figur)
        aus.liste = liste(klar, px)
        if stand.phase == .kampf { aus.gegnername = Self.name(klar, aus.liste) }
        return aus
    }

    private func liste(_ klar: CGImage, _ px: ItemLeser.Pixel) -> [ListenZeile] {
        ListenLeser.lies(klar, px).map { z in
            var n = z
            if unitnamen.contains(Namensabgleich.kurz(z.name)) { n.name = "" }
            return n
        }
    }

    func liste(_ bild: CGImage, inhalt: CGRect) -> [ListenZeile] {
        Self.pixel(bild, inhalt).map { liste($0.0, $0.1) } ?? []
    }

    func name(_ bild: CGImage, inhalt: CGRect, liste: [ListenZeile]) -> String? {
        Self.pixel(bild, inhalt).flatMap { Self.name($0.0, liste) }
    }

    private func moeglich(_ p: [Float]) -> [UnitWert] {
        (0..<p.count - 1).filter { p[$0] >= 0.004 }.sorted { (p[$1], $0) < (p[$0], $1) }.prefix(8).map { UnitWert(unit: netz.tafel.klassen[$0], wert: Double(p[$0])) }
    }

    private func liesBank(_ px: ItemLeser.Pixel) -> [BankFigur] {
        let sitze = GegnerLeser.bankfiguren(px)
        let figuren = sitze.map(\.figur)
        guard !sitze.isEmpty, let wer = netz.wer(px, figuren), let sterne = netz.sterne(px, figuren) else { return [] }
        return sitze.indices.compactMap { n in
            let p = wer[n], nichts = p.count - 1
            guard Double(p[nichts]) < netz.tafel.nichts, let b = (0..<nichts).max(by: { p[$0] < p[$1] }) else { return nil }
            return BankFigur(unit: Double(p[b]) >= netz.tafel.sicher ? netz.tafel.klassen[b] : nil, sterne: sterne[n],
                             items: ItemLeser.ausruestung(px, x: figuren[n].x, y: figuren[n].y, rot: false).items, platz: sitze[n].platz, sicher: Double(p[b]), moeglich: moeglich(p))
        }
    }

    private func figuren(_ px: ItemLeser.Pixel, _ alle: [GegnerFigur]) -> [(rot: Bool, figur: LeserFigur)]? {
        var felder: [String: GegnerFigur] = [:]
        for f in alle {
            let k = "\(f.rot)\(f.feld.row)\(f.feld.col)"
            if felder[k].map({ $0.abstand > f.abstand }) ?? true { felder[k] = f }
        }
        let l = felder.values.sorted { ($0.y, $0.x) < ($1.y, $1.x) }
        guard let wer = netz.wer(px, l), let sterne = netz.sterne(px, l) else { return nil }
        return zip(l.indices, l).compactMap { n, f in
            let p = wer[n], nichts = p.count - 1
            guard Double(p[nichts]) < netz.tafel.nichts, let b = (0..<nichts).max(by: { p[$0] < p[$1] }) else { return nil }
            let a = ItemLeser.ausruestung(px, x: f.x, y: f.y, rot: f.rot)
            return (f.rot, LeserFigur(unit: Double(p[b]) >= (f.rot ? netz.tafel.sicherRot : netz.tafel.sicher) ? netz.tafel.klassen[b] : nil, sterne: sterne[n], items: a.items, row: f.feld.row, col: f.feld.col, sicher: Double(p[b]), moeglich: f.rot ? [] : moeglich(p)))
        }
    }

    private static func name(_ bild: CGImage, _ liste: [ListenZeile]) -> String? {
        let namen = liste.filter { !$0.eigen && $0.hp != 0 && Namensabgleich.kurz($0.name).count >= 3 }.map(\.name)
        guard !namen.isEmpty, let teil = bild.cropping(to: CGRect(x: 200, y: 0, width: 1360, height: 620)) else { return nil }
        let req = VNRecognizeTextRequest()
        req.recognitionLevel = .accurate
        req.usesLanguageCorrection = false
        req.recognitionLanguages = ["en-US"]
        try? VNImageRequestHandler(cgImage: teil).perform([req])
        let texte = (req.results ?? []).compactMap { $0.topCandidates(1).first?.string }
        let paare = texte.flatMap { t in namen.map { (text: t, wert: Namensabgleich.aehnlich(t, $0)) } }
        return paare.filter { $0.wert >= 0.7 }.max { $0.wert < $1.wert }?.text
    }
}
