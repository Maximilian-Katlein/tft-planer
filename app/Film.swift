import AVFoundation
import AVKit
import ScreenCaptureKit
import SwiftUI

struct FilmTeil: Codable, Hashable {
    let datei: String
    let beginn: Date
}

final class FilmAufnahme: NSObject, SCStreamOutput, SCStreamDelegate, @unchecked Sendable {
    let url: URL
    private let reihe = DispatchQueue(label: "film", qos: .userInitiated)
    private let schreiber: AVAssetWriter
    private let bildSpur: AVAssetWriterInput
    private let tonSpur: AVAssetWriterInput
    private var stream: SCStream?
    private var begonnen: Date?
    private var letzte = CMTime.invalid
    private var geschlossen = false
    private var warten: CheckedContinuation<Date?, Never>?
    private(set) var bilder = 0
    var abgebrochen: (@Sendable () -> Void)?

    static func masse(_ g: CGSize, faktor: Double) -> (Int, Int) {
        let b = min(1920, g.width * faktor), h = b * g.height / g.width
        return (Int(b / 2) * 2, Int(h / 2) * 2)
    }

    init(url: URL, breite: Int, hoehe: Int) throws {
        self.url = url
        schreiber = try AVAssetWriter(outputURL: url, fileType: .mov)
        schreiber.movieFragmentInterval = CMTime(seconds: 10, preferredTimescale: 600)
        bildSpur = AVAssetWriterInput(mediaType: .video, outputSettings: [
            AVVideoCodecKey: AVVideoCodecType.hevc, AVVideoWidthKey: breite, AVVideoHeightKey: hoehe,
            AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: 5_000_000, AVVideoMaxKeyFrameIntervalDurationKey: 2, AVVideoExpectedSourceFrameRateKey: 30]
        ])
        tonSpur = AVAssetWriterInput(mediaType: .audio, outputSettings: [AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: 48000, AVNumberOfChannelsKey: 2, AVEncoderBitRateKey: 128_000])
        super.init()
        for s in [bildSpur, tonSpur] {
            s.expectsMediaDataInRealTime = true
            schreiber.add(s)
        }
    }

    static func starte(_ fenster: SCWindow, url: URL, abgebrochen: (@Sendable () -> Void)? = nil, eigenerTon: Bool = false) async throws -> (aufnahme: FilmAufnahme, beginn: Date) {
        let filter = SCContentFilter(desktopIndependentWindow: fenster)
        let (b, h) = masse(filter.contentRect.size, faktor: Double(filter.pointPixelScale))
        let a = try FilmAufnahme(url: url, breite: b, hoehe: h)
        a.abgebrochen = abgebrochen
        let k = SCStreamConfiguration()
        k.width = b
        k.height = h
        k.minimumFrameInterval = CMTime(value: 1, timescale: 30)
        k.pixelFormat = kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange
        k.queueDepth = 6
        k.ignoreShadowsSingleWindow = true
        k.capturesAudio = true
        k.excludesCurrentProcessAudio = !eigenerTon
        k.sampleRate = 48000
        k.channelCount = 2
        let s = SCStream(filter: filter, configuration: k, delegate: a)
        try s.addStreamOutput(a, type: .screen, sampleHandlerQueue: a.reihe)
        try s.addStreamOutput(a, type: .audio, sampleHandlerQueue: a.reihe)
        guard a.schreiber.startWriting() else { throw a.schreiber.error ?? CocoaError(.fileWriteUnknown) }
        a.reihe.sync { a.stream = s }
        do {
            try await s.startCapture()
            if let beginn = await a.ersterBeginn() { return (a, beginn) }
            throw CocoaError(.fileWriteUnknown)
        } catch {
            await a.beende()
            try? FileManager.default.removeItem(at: url)
            throw error
        }
    }

    private func ersterBeginn() async -> Date? {
        await withCheckedContinuation { c in
            reihe.async {
                if self.begonnen != nil || self.geschlossen { return c.resume(returning: self.begonnen) }
                self.warten = c
                self.reihe.asyncAfter(deadline: .now() + 5) { self.melde(nil) }
            }
        }
    }

    private func melde(_ d: Date?) {
        warten?.resume(returning: d)
        warten = nil
    }

    func stream(_ stream: SCStream, didOutputSampleBuffer b: CMSampleBuffer, of art: SCStreamOutputType) {
        guard !geschlossen, b.isValid, schreiber.status == .writing else { return }
        if art == .audio {
            if begonnen != nil, tonSpur.isReadyForMoreMediaData { tonSpur.append(b) }
            return
        }
        guard art == .screen,
              let info = (CMSampleBufferGetSampleAttachmentsArray(b, createIfNecessary: false) as? [[SCStreamFrameInfo: Any]])?.first,
              let roh = info[.status] as? Int, SCFrameStatus(rawValue: roh) == .complete else { return }
        if begonnen == nil {
            schreiber.startSession(atSourceTime: b.presentationTimeStamp)
            begonnen = Date()
            melde(begonnen)
        }
        guard bildSpur.isReadyForMoreMediaData, bildSpur.append(b) else { return }
        letzte = b.presentationTimeStamp
        bilder += 1
    }

    func stream(_ stream: SCStream, didStopWithError error: Error) {
        schliesse {}
        abgebrochen?()
    }

    private func schliesse(_ fertig: @escaping @Sendable () -> Void) {
        reihe.async {
            guard !self.geschlossen else { return fertig() }
            self.geschlossen = true
            self.melde(nil)
            guard self.schreiber.status == .writing, self.begonnen != nil else {
                self.schreiber.cancelWriting()
                return fertig()
            }
            self.bildSpur.markAsFinished()
            self.tonSpur.markAsFinished()
            self.schreiber.finishWriting(completionHandler: fertig)
        }
    }

    func beende() async {
        let s = reihe.sync { stream }
        try? await s?.stopCapture()
        await withCheckedContinuation { c in schliesse { c.resume() } }
    }

    func beendeSofort() {
        let s = DispatchSemaphore(value: 0)
        schliesse { s.signal() }
        _ = s.wait(timeout: .now() + 3)
    }
}

@MainActor final class FilmRekorder: ObservableObject {
    static let mindestFrei: Int64 = 10_000_000_000
    @Published private(set) var laeuft = false
    @Published private(set) var fehler: String?
    let ordner: URL
    private var aufnahme: FilmAufnahme?
    private var startet = false
    private var auftrag = 0
    private var fensterId: CGWindowID?
    private var gesperrtBis = Date.distantPast

    init(ordner: URL) { self.ordner = ordner.appending(path: "videos", directoryHint: .isDirectory) }

    func url(_ t: FilmTeil) -> URL { ordner.appending(path: (t.datei as NSString).lastPathComponent) }
    func gibt(_ t: FilmTeil) -> Bool { FileManager.default.fileExists(atPath: url(t).path) }

    private var frei: Int64 {
        (try? ordner.deletingLastPathComponent().resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey]))?.volumeAvailableCapacityForImportantUsage ?? .max
    }

    func pflege(_ fenster: SCWindow, sprache: Sprache, eigenerTon: Bool = false) async -> FilmTeil? {
        if aufnahme != nil, fensterId != fenster.windowID { beende() }
        guard aufnahme == nil, !startet, Date() > gesperrtBis else { return nil }
        guard frei > Self.mindestFrei else {
            fehler = L("Kein Video: weniger als 10 GB frei.", "No video: less than 10 GB free.", sprache)
            gesperrtBis = Date().addingTimeInterval(60)
            return nil
        }
        startet = true
        defer { startet = false }
        auftrag += 1
        let meiner = auftrag, name = UUID().uuidString + ".mov", ziel = ordner.appending(path: name)
        do {
            try FileManager.default.createDirectory(at: ordner, withIntermediateDirectories: true)
            let neu = try await FilmAufnahme.starte(fenster, url: ziel, abgebrochen: { Task { @MainActor [weak self] in self?.abgerissen(meiner) } }, eigenerTon: eigenerTon)
            guard meiner == auftrag else {
                await neu.aufnahme.beende()
                try? FileManager.default.removeItem(at: ziel)
                return nil
            }
            aufnahme = neu.aufnahme
            fensterId = fenster.windowID
            laeuft = true
            fehler = nil
            return FilmTeil(datei: name, beginn: neu.beginn)
        } catch {
            fehler = L("Video konnte nicht starten: \(error.localizedDescription)", "Video could not start: \(error.localizedDescription)", sprache)
            gesperrtBis = Date().addingTimeInterval(30)
            return nil
        }
    }

    private func abgerissen(_ a: Int) {
        guard a == auftrag else { return }
        aufnahme = nil
        laeuft = false
    }

    func beende() {
        auftrag += 1
        guard let a = aufnahme else { return }
        aufnahme = nil
        laeuft = false
        fertigstellung = Task { [vorher = fertigstellung] in
            await vorher?.value
            await a.beende()
        }
    }

    private(set) var fertigstellung: Task<Void, Never>?

    func beendeSofort() {
        aufnahme?.beendeSofort()
        aufnahme = nil
    }

    func belegt() -> Int64 {
        let alle = (try? FileManager.default.contentsOfDirectory(at: ordner, includingPropertiesForKeys: [.fileSizeKey])) ?? []
        return alle.reduce(0) { $0 + Int64((try? $1.resourceValues(forKeys: [.fileSizeKey]))?.fileSize ?? 0) }
    }
}

struct AnalyseBilder {
    let jpegs: [Data]
    let text: String
}

struct Szene: Hashable {
    let runde: String
    let vorher: Date
    let kampf: Date
}

enum FilmBilder {
    static let jeBogen = 3
    static let maxRunden = 36

    static func szenen(_ m: Mitschnitt) -> [Szene] {
        let alle = m.runden.enumerated().compactMap { i, r -> Szene? in
            guard r.stage >= 2, r.round != 4 else { return nil }
            let ende = m.runden.indices.contains(i + 1) ? m.runden[i + 1].zeit : r.kampfBis
            if let ab = r.kampfAb {
                let bis = max(ab, min(r.kampfBis ?? ab, ende ?? .distantFuture))
                return Szene(runde: r.id, vorher: max(r.zeit, ab.addingTimeInterval(-5)), kampf: ab.addingTimeInterval(bis.timeIntervalSince(ab) * 0.7))
            }
            guard let ende, ende.timeIntervalSince(r.zeit) > 20 else { return nil }
            return Szene(runde: r.id, vorher: r.zeit.addingTimeInterval(min(25, ende.timeIntervalSince(r.zeit) * 0.5)), kampf: ende.addingTimeInterval(-6))
        }
        return Array(alle.suffix(maxRunden))
    }

    static func stelle(_ d: Date, in filme: [FilmTeil]) -> (teil: FilmTeil, sekunde: Double)? {
        filme.filter { $0.beginn <= d }.max { $0.beginn < $1.beginn }.map { ($0, d.timeIntervalSince($0.beginn)) }
    }

    static func foto(_ url: URL) -> CGImage? {
        CGImageSourceCreateWithURL(url as CFURL, nil).flatMap { CGImageSourceCreateImageAtIndex($0, 0, nil) }.flatMap { Bildpruefung.schwarz($0) ? nil : $0 }
    }

    static func boegen(_ m: Mitschnitt, ordner: URL, bilder: URL? = nil) async -> AnalyseBilder? {
        guard !m.filme.isEmpty else { return nil }
        var quellen: [FilmTeil: AVAssetImageGenerator] = [:], ausVideo = false
        func bild(_ d: Date, _ ersatz: String?) async -> CGImage? {
            if let b = await ausFilm(d), !Bildpruefung.schwarz(b) { ausVideo = true; return b }
            return bilder.flatMap { o in ersatz.flatMap { foto(o.appending(path: $0)) } }
        }
        func ausFilm(_ d: Date) async -> CGImage? {
            guard let (teil, sekunde) = stelle(d, in: m.filme) else { return nil }
            let g: AVAssetImageGenerator
            if let da = quellen[teil] { g = da } else {
                g = AVAssetImageGenerator(asset: AVURLAsset(url: ordner.appending(path: (teil.datei as NSString).lastPathComponent)))
                g.maximumSize = CGSize(width: 1080, height: 1080)
                g.requestedTimeToleranceBefore = CMTime(seconds: 1, preferredTimescale: 600)
                g.requestedTimeToleranceAfter = CMTime(seconds: 1, preferredTimescale: 600)
                quellen[teil] = g
            }
            return try? await g.image(at: CMTime(seconds: sekunde, preferredTimescale: 600)).image
        }
        var zeilen: [(String, CGImage?, CGImage?)] = []
        for s in szenen(m) {
            let notiz = m.runden.last { $0.id == s.runde }
            let a = await bild(s.vorher, notiz?.bild), b = await bild(s.kampf, notiz?.kampfBild)
            if a != nil || b != nil { zeilen.append((s.runde, a, b)) }
        }
        let bogen = stride(from: 0, to: zeilen.count, by: jeBogen).compactMap { i -> (Data, String)? in
            let teil = Array(zeilen[i..<min(i + jeBogen, zeilen.count)])
            return Bildraster.jpeg(teil.flatMap { [$0.1, $0.2] }, spalten: 2, breite: 1080, hoehe: 608).map { ($0, teil.map(\.0).joined(separator: ", ")) }
        }
        guard !bogen.isEmpty else { return nil }
        let liste = bogen.enumerated().map { "Bild \($0 + 1) = \($1.1)" }.joined(separator: "; ")
        let luecken = zeilen.contains { $0.1 == nil || $0.2 == nil } ? " Graue Felder mit der Aufschrift KEIN BILD sind Lücken der Aufnahme. Werte sie nicht und erwähne sie nicht." : ""
        return AnalyseBilder(jpegs: bogen.map(\.0), text: "\(ausVideo ? "Die Bilder stammen aus dem Video der Partie." : "Die Bilder wurden während der Partie gespeichert.") Jede Zeile ist eine Runde: links das eigene Board kurz vor dem Kampf, rechts der laufende Kampf mit Gegner. Runden von oben nach unten: \(liste).\(luecken)")
    }
}

enum Bildraster {
    static let lueckentext = "KEIN BILD"

    private static func luecke(_ ctx: CGContext, _ feld: CGRect) {
        let text = NSAttributedString(string: lueckentext, attributes: [.font: NSFont.boldSystemFont(ofSize: feld.height / 12), .foregroundColor: NSColor.white])
        let zeile = CTLineCreateWithAttributedString(text)
        ctx.textPosition = CGPoint(x: feld.midX - text.size().width / 2, y: feld.midY)
        CTLineDraw(zeile, ctx)
    }

    static func jpeg(_ bilder: [CGImage?], spalten: Int, breite b: Int, hoehe h: Int) -> Data? {
        let zeilen = (bilder.count + spalten - 1) / spalten
        guard zeilen > 0, let ctx = CGContext(data: nil, width: b * spalten, height: h * zeilen, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        ctx.interpolationQuality = .high
        ctx.setFillColor(CGColor(gray: 0.5, alpha: 1))
        ctx.fill(CGRect(x: 0, y: 0, width: b * spalten, height: h * zeilen))
        for (i, teil) in bilder.enumerated() {
            guard let bild = teil else {
                luecke(ctx, CGRect(x: i % spalten * b, y: (zeilen - 1 - i / spalten) * h, width: b, height: h))
                continue
            }
            let f = min(Double(b) / Double(bild.width), Double(h) / Double(bild.height)), w = Double(bild.width) * f, ho = Double(bild.height) * f
            ctx.draw(bild, in: CGRect(x: Double(i % spalten * b) + (Double(b) - w) / 2, y: Double((zeilen - 1 - i / spalten) * h) + (Double(h) - ho) / 2, width: w, height: ho))
        }
        return ctx.makeImage().flatMap { BildKompressor.zuJpegDaten($0, maxBreite: 2400, qualitaet: 0.72) }
    }
}

@MainActor final class FilmSpieler: ObservableObject {
    let player = AVPlayer()
    @Published private(set) var stelle: Date?
    private let filme: [FilmTeil]
    private let ordner: URL
    private(set) var teil: FilmTeil?
    private var beobachter: Any?
    private var ende: NSObjectProtocol?

    init(filme: [FilmTeil], ordner: URL) {
        self.filme = filme.filter { FileManager.default.fileExists(atPath: ordner.appending(path: $0.datei).path) }
        self.ordner = ordner
        beobachter = player.addPeriodicTimeObserver(forInterval: CMTime(value: 1, timescale: 2), queue: .main) { [weak self] t in
            MainActor.assumeIsolated {
                guard let self, let teil = self.teil, self.player.rate > 0 else { return }
                self.stelle = teil.beginn.addingTimeInterval(t.seconds)
            }
        }
        ende = NotificationCenter.default.addObserver(forName: .AVPlayerItemDidPlayToEndTime, object: nil, queue: .main) { [weak self] n in
            let item = n.object as? AVPlayerItem
            MainActor.assumeIsolated {
                guard let self, item === self.player.currentItem, let i = self.teil.flatMap(self.filme.firstIndex(of:)), i + 1 < self.filme.count else { return }
                self.lade(self.filme[i + 1])
                self.player.play()
            }
        }
    }

    var hatFilm: Bool { !filme.isEmpty }
    var datei: URL? { teil.map { ordner.appending(path: $0.datei) } }

    func hat(_ d: Date) -> Bool { FilmBilder.stelle(d, in: filme) != nil }

    private func lade(_ t: FilmTeil) {
        guard t != teil else { return }
        teil = t
        player.replaceCurrentItem(with: AVPlayerItem(url: ordner.appending(path: t.datei)))
    }

    func springe(_ d: Date) {
        guard let (t, s) = FilmBilder.stelle(d, in: filme) else { return }
        lade(t)
        player.seek(to: CMTime(seconds: s, preferredTimescale: 600), toleranceBefore: CMTime(value: 1, timescale: 4), toleranceAfter: CMTime(value: 1, timescale: 4))
    }

    func schliesse() {
        player.pause()
        player.replaceCurrentItem(with: nil)
        if let beobachter { player.removeTimeObserver(beobachter) }
        beobachter = nil
        if let ende { NotificationCenter.default.removeObserver(ende) }
        ende = nil
    }
}

struct FilmFenster: NSViewRepresentable {
    let player: AVPlayer

    func makeNSView(context: Context) -> AVPlayerView {
        let v = AVPlayerView()
        v.player = player
        v.controlsStyle = .inline
        v.showsFullScreenToggleButton = true
        v.videoGravity = .resizeAspect
        return v
    }

    func updateNSView(_ v: AVPlayerView, context: Context) {}
}
