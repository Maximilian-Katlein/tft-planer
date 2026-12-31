import AppKit
import ImageIO
import SwiftUI
import Vision

struct Aufnahme: Codable, Hashable {
    var comp: CompKopf
    var runde: String
    var datei: String
}

struct CompKopf: Codable, Hashable {
    let name: String
    let nameEn: String
    let carry: UnitInfo?

    init(_ c: Comp) {
        name = c.name
        nameEn = c.fuer(.en).name
        carry = c.items.first?.unit ?? c.board.first
    }

    func titel(_ s: Sprache) -> String { s == .en ? nameEn : name }
}

struct Partie: Codable, Identifiable, Hashable {
    let id: String
    let beginn: Date
    var ende: Date
    var patch: String
    var stage: Int
    var round: Int
    var comps: [CompKopf]
    var level: Int?
    var hp: Int?
    var platz: Int?
    var platzVonHand = false
    var aufnahmen: [Aufnahme] = []
    var endbild: String?
    var coaches: [String]?
    var prognose: [PrognosePunkt]?

    var runde: Runde { Runde(stage: stage, round: round) }
    var comp: CompKopf? { comps.last }
    var coach: CoachStil? { coaches?.count == 1 ? coaches?.first.flatMap(CoachStil.init) : nil }
    var zaehlt: Bool { runde >= Runde(stage: 2, round: 1) }
    var minuten: Int { max(1, Int(ende.timeIntervalSince(beginn) / 60)) }
}

struct PartienBilanz: Equatable {
    var spiele = 0, gewertet = 0, siege = 0, top4 = 0
    var schnitt: Double?

    init(_ partien: [Partie]) {
        spiele = partien.count
        let p = partien.compactMap(\.platz)
        gewertet = p.count
        siege = p.filter { $0 == 1 }.count
        top4 = p.filter { $0 <= 4 }.count
        schnitt = p.isEmpty ? nil : Double(p.reduce(0, +)) / Double(p.count)
    }
}

struct TextZeile {
    let text: String
    let hoehe: Double
}

enum PlatzLeser {
    static func platz(aus zeilen: [TextZeile]) -> Int? {
        for z in zeilen {
            let t = z.text.lowercased().trimmingCharacters(in: .whitespacesAndNewlines)
            let muster: [Regex<(Substring, Substring)>] = [
                /\b([1-8])\s?(?:st|nd|rd|th)\s+place\b/,
                /\bfinished\s+([1-8])\s?(?:st|nd|rd|th)\b/,
                /(?:^|[^0-9])([1-8])\.\s?platz\b/,
                /\bplatz\s+([1-8])(?:$|[^0-9])/
            ]
            for m in muster { if let g = t.firstMatch(of: m) { return Int(g.1) } }
            if z.hoehe >= 0.045, let g = t.wholeMatch(of: /([1-8])\s?(?:st|nd|rd|th)/) { return Int(g.1) }
        }
        return nil
    }

    static func lesen(_ bild: CGImage) -> Int? {
        let r = VNRecognizeTextRequest()
        r.recognitionLevel = .accurate
        r.usesLanguageCorrection = false
        r.recognitionLanguages = ["en-US", "de-DE"]
        r.minimumTextHeight = 0.018
        try? VNImageRequestHandler(cgImage: bild).perform([r])
        return platz(aus: (r.results ?? []).compactMap { o in
            o.topCandidates(1).first.map { TextZeile(text: $0.string, hoehe: o.boundingBox.height) }
        })
    }
}

@MainActor final class PartienSpeicher: ObservableObject {
    @Published private(set) var partien: [Partie] = []
    let ordner: URL
    private var entwurf: Partie?
    private var kandidat: Int?
    private var vorschau: [String: NSImage] = [:]

    init(ordner: URL) {
        self.ordner = ordner
        guard let data = try? Data(contentsOf: datei) else { return }
        do {
            partien = try JSONDecoder().decode([Partie].self, from: data)
        } catch {
            try? FileManager.default.moveItem(at: datei, to: ordner.appending(path: "partien-defekt-\(Int(Date().timeIntervalSince1970))-\(UUID().uuidString.prefix(6)).json"))
        }
    }

    static func standardOrdner() -> URL {
        Daten.nurMitgeliefert ? FileManager.default.temporaryDirectory.appending(path: "tft-partien-\(UUID().uuidString)") : Daten.benutzerOrdner
    }

    private var datei: URL { ordner.appending(path: "partien.json") }
    private var bildOrdner: URL { ordner.appending(path: "partien", directoryHint: .isDirectory) }
    func bildUrl(_ name: String) -> URL { bildOrdner.appending(path: name) }

    var aktive: Partie? { entwurf }
    var laeuft: Bool { entwurf != nil }
    var ohnePlatz: Int { partien.filter { $0.platz == nil && $0.id != entwurf?.id }.count }

    func neueRunde(_ r: Runde, comp: Comp, patch: String, level: Int?, hp: Int?, jetzt: Date = Date(), stil: CoachStil? = nil) {
        if var p = entwurf {
            let vonVorn = (r.stage == 1 && p.runde >= Runde(stage: 2, round: 1)) || (r.stage <= 2 && p.stage >= 4)
            if vonVorn {
                beenden()
                beginne(r, comp, patch, jetzt)
            } else if r > p.runde {
                p.stage = r.stage
                p.round = r.round
                entwurf = p
            } else { return }
        } else if let letzte = partien.first, r >= letzte.runde {
            let pause = jetzt.timeIntervalSince(letzte.ende)
            if letzte.platz == nil, pause < 15 * 60 {
                entwurf = letzte
                entwurf?.stage = r.stage
                entwurf?.round = r.round
            } else if letzte.platz != nil, pause < 40 * 60 {
                return
            } else {
                beginne(r, comp, patch, jetzt)
            }
        } else {
            beginne(r, comp, patch, jetzt)
        }
        entwurf?.ende = jetzt
        if let level { entwurf?.level = level }
        if let hp { entwurf?.hp = hp }
        if let stil, r.stage >= 2, entwurf?.coaches?.contains(stil.rawValue) != true { let bisher = entwurf?.coaches ?? []; entwurf?.coaches = bisher + [stil.rawValue] }
        merkeComp(comp)
        uebernehmen()
    }

    var platzErwartet: Bool { kandidat != nil }

    func merkePrognose(_ punkte: [PrognosePunkt]) {
        guard var p = entwurf, p.zaehlt else { return }
        var l = p.prognose ?? []
        for n in punkte where n.index <= Rundenfolge.index(p.runde) + 1 {
            if let i = l.firstIndex(where: { $0.runde == n.runde }) { l[i] = n.ergaenzt(l[i]) } else { l.append(n) }
        }
        l.sort { $0.index < $1.index }
        guard l != p.prognose ?? [] else { return }
        p.prognose = l
        entwurf = p
        uebernehmen()
    }

    func gesehen(jetzt: Date = Date()) {
        entwurf?.ende = jetzt
    }

    func bildFaellig(_ comp: Comp) -> Bool {
        guard let p = entwurf, p.zaehlt else { return false }
        let alt = p.aufnahmen.first { $0.comp.name == comp.name }
        guard let alt else { return true }
        return alt.runde != p.runde.text && p.round != 4
    }

    func merkeBild(_ jpg: Data, comp: Comp) {
        guard var p = entwurf, p.zaehlt else { return }
        let name = "\(p.id)-\(p.aufnahmen.firstIndex { $0.comp.name == comp.name } ?? p.aufnahmen.count).jpg"
        guard schreibe(jpg, name) else { return }
        let neu = Aufnahme(comp: CompKopf(comp), runde: p.runde.text, datei: name)
        if let i = p.aufnahmen.firstIndex(where: { $0.comp.name == comp.name }) { p.aufnahmen[i] = neu } else { p.aufnahmen.append(neu) }
        entwurf = p
        merkeComp(comp)
        uebernehmen()
    }

    func gelesen(platz: Int?, jpg: () -> Data?, jetzt: Date = Date()) {
        defer { kandidat = platz }
        guard let platz, platz == kandidat, var p = entwurf, p.zaehlt else { return }
        p.platz = platz
        p.ende = jetzt
        let name = "\(p.id)-ende.jpg"
        if let d = jpg(), schreibe(d, name) { p.endbild = name }
        entwurf = p
        beenden()
    }

    func beenden() {
        uebernehmen()
        entwurf = nil
        kandidat = nil
    }

    func setzePlatz(_ platz: Int?, fuer id: String) {
        guard let i = partien.firstIndex(where: { $0.id == id }) else { return }
        partien[i].platz = platz
        partien[i].platzVonHand = platz != nil
        if entwurf?.id == id { entwurf = nil }
        sichern()
    }

    func loesche(_ id: String) {
        guard let p = partien.first(where: { $0.id == id }) else { return }
        for name in p.aufnahmen.map(\.datei) + [p.endbild].compactMap({ $0 }) {
            try? FileManager.default.trashItem(at: bildUrl(name), resultingItemURL: nil)
        }
        if entwurf?.id == id { entwurf = nil }
        partien.removeAll { $0.id == id }
        sichern()
    }

    func bild(_ name: String, breite: Int) -> NSImage? {
        let runde = partien.lazy.flatMap(\.aufnahmen).first { $0.datei == name }?.runde ?? ""
        let k = "\(name)|\(runde)|\(breite)"
        if let b = vorschau[k] { return b }
        guard let q = CGImageSourceCreateWithURL(bildUrl(name) as CFURL, nil),
              let c = CGImageSourceCreateThumbnailAtIndex(q, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceThumbnailMaxPixelSize: breite] as CFDictionary) else { return nil }
        let b = NSImage(cgImage: c, size: .zero)
        if vorschau.count > 80 { vorschau.removeAll() }
        vorschau[k] = b
        return b
    }

    nonisolated static func jpg(_ bild: CGImage) -> Data? {
        NSBitmapImageRep(cgImage: bild).representation(using: .jpeg, properties: [.compressionFactor: 0.8])
    }

    private func beginne(_ r: Runde, _ comp: Comp, _ patch: String, _ jetzt: Date) {
        entwurf = Partie(id: UUID().uuidString, beginn: jetzt, ende: jetzt, patch: patch, stage: r.stage, round: r.round, comps: [CompKopf(comp)])
    }

    private func merkeComp(_ comp: Comp) {
        guard var p = entwurf else { return }
        let k = CompKopf(comp)
        if !partien.contains(where: { $0.id == p.id }) { p.comps = [k] } else if p.comps.last?.name != k.name { p.comps.append(k) }
        entwurf = p
    }

    private func uebernehmen() {
        guard let p = entwurf, p.zaehlt else { return }
        if let i = partien.firstIndex(where: { $0.id == p.id }) { partien[i] = p } else { partien.insert(p, at: 0) }
        sichern()
    }

    private func schreibe(_ data: Data, _ name: String) -> Bool {
        try? FileManager.default.createDirectory(at: bildOrdner, withIntermediateDirectories: true)
        return (try? data.write(to: bildUrl(name), options: .atomic)) != nil
    }

    private func sichern() {
        try? FileManager.default.createDirectory(at: ordner, withIntermediateDirectories: true)
        guard let data = try? JSONEncoder().encode(partien) else { return }
        try? data.write(to: datei, options: .atomic)
    }
}
