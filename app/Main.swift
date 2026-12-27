import SwiftUI
import AppKit
import Carbon.HIToolbox
import ScreenCaptureKit
import Vision

func erkenne(_ bild: CGImage) -> Runde? {
    let r = VNRecognizeTextRequest()
    r.recognitionLevel = .accurate
    r.usesLanguageCorrection = false
    r.recognitionLanguages = ["en-US"]
    try? VNImageRequestHandler(cgImage: bild).perform([r])
    for o in r.results ?? [] {
        for k in o.topCandidates(3) {
            if CommandLine.arguments.contains("--texte") { print("   ", k.string) }
            if let runde = Runde.lesen(k.string) { return runde }
        }
    }
    return nil
}

final class Panel: NSPanel {
    var direktZiehbar = false

    init(_ rect: NSRect, stil: NSWindow.StyleMask = []) {
        super.init(contentRect: rect, styleMask: stil.union([.borderless, .nonactivatingPanel]), backing: .buffered, defer: false)
        level = .screenSaver
        isOpaque = false
        backgroundColor = .clear
        hasShadow = false
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
    }

    override func sendEvent(_ event: NSEvent) {
        if direktZiehbar && event.type == .leftMouseDown {
            let p = event.locationInWindow
            let sz = frame.size
            let rand: CGFloat = 9
            let amRand = p.x < rand || p.x > sz.width - rand || p.y < rand || p.y > sz.height - rand
            let amGriff = p.x > sz.width - 24 && p.y < 24
            if !amRand && !amGriff {
                performDrag(with: event)
                return
            }
        }
        super.sendEvent(event)
    }
}

final class LeisteDelegate: NSObject, NSWindowDelegate {
    func windowDidMove(_ notification: Notification) {
        guard let w = notification.object as? NSWindow else { return }
        MainActor.assumeIsolated { Zustand.shared.speichereLeisteLage(w.frame) }
    }

    func windowWillResize(_ sender: NSWindow, to frameSize: NSSize) -> NSSize {
        NSSize(
            width: min(max(round(frameSize.width), 280), 1200),
            height: min(max(round(frameSize.height), 95), 760)
        )
    }

    func windowDidResize(_ notification: Notification) {
        guard let w = notification.object as? NSWindow else { return }
        MainActor.assumeIsolated { Zustand.shared.uebernehmeFensterGroesse(w.frame) }
    }
}

@MainActor final class Zustand: ObservableObject {
    static let shared = Zustand()
    private let d = UserDefaults.standard
    private let coach = ClaudeCoach()
    private let metaAgent = MetaResearchAgent()
    private let leisteDelegate = LeisteDelegate()

    @Published var compIndex = 0
    @Published var phase = 0
    @Published var runde: Runde?
    @Published var vonHand = false
    @Published var schmal = false { didSet { aktualisiereLeisteGroesse() } }
    @Published var laeuft = false
    @Published var einrichten = false
    @Published var kopiert = false
    @Published var status = "Bereit"
    @Published var skala: Double { didSet { d.set(skala, forKey: "skala") } }
    @Published var gesperrt: Bool { didSet { d.set(gesperrt, forKey: "gesperrt"); aktualisiereInteraktion() } }

    @Published var liveAktiv: Bool { didSet { d.set(liveAktiv, forKey: "liveAktiv") } }
    @Published var autoBeiRunde: Bool { didSet { d.set(autoBeiRunde, forKey: "autoBeiRunde") } }
    @Published var anbieter: AboAnbieter { didSet { d.set(anbieter.rawValue, forKey: "aboAnbieter") } }
    @Published var modell: CoachModell { didSet { d.set(modell.rawValue, forKey: "coachModell") } }
    @Published var sprache: Sprache { didSet { d.set(sprache.rawValue, forKey: "sprache"); if !laeuft { status = L("Bereit", "Ready", sprache) } } }
    @Published var apiKey: String { didSet { d.set(apiKey, forKey: "customApiKey") } }
    @Published var shopTreffer: [UnitInfo] = []
    @Published var ocrStand: HudStand?
    @Published var rat: LiveRat?
    @Published var coachLaedt = false
    @Published var coachFehler: String?

    // Meta-Research Agent
    @Published var zeigeKontoSheet = false
    @Published var metaLaedt = false
    @Published var metaStatus = ""
    @Published var planRevision = 0

    // 4x7 Hex Board Overlay
    @Published var boardAktiv: Bool { didSet { d.set(boardAktiv, forKey: "boardAktiv"); aktualisiereBoardSichtbarkeit() } }
    @Published var boardKalibrieren = false
    @Published var boardTrapez: BoardTrapez { didSet { speichereBoardTrapez() } }

    var comp: Comp { Daten.plan.comps[min(compIndex, max(0, Daten.plan.comps.count - 1))] }
    var overlayBasisGroesse: NSSize {
        if schmal {
            return NSSize(width: 500, height: liveAktiv ? 81 : 40)
        }
        return NSSize(width: 680, height: liveAktiv ? 239 : 126)
    }

    var aktuelleBoardPlaetze: [HexPlatz] {
        if let r = rat, !r.aufstellung.isEmpty { return r.aufstellung }
        return comp.aktuelleAufstellung(phaseIndex: phase)
    }

    private var vorPivot: Int?
    private var leiste: Panel?
    private var rahmen: Panel?
    private var boardPanel: Panel?
    private var schleife: Task<Void, Never>?
    private var coachTask: Task<Void, Never>?
    private var verlauf: [String] = []
    private var passeGroesseAn = false

    init() {
        let s = UserDefaults.standard.double(forKey: "skala")
        skala = s == 0 ? 0.9 : min(max(s, 0.45), 1.6)
        gesperrt = UserDefaults.standard.bool(forKey: "gesperrt")
        compIndex = min(max(0, UserDefaults.standard.integer(forKey: "comp")), max(0, Daten.plan.comps.count - 1))
        liveAktiv = UserDefaults.standard.object(forKey: "liveAktiv") as? Bool ?? true
        autoBeiRunde = UserDefaults.standard.object(forKey: "autoBeiRunde") as? Bool ?? true
        anbieter = AboAnbieter(rawValue: UserDefaults.standard.string(forKey: "aboAnbieter") ?? "") ?? .claude
        modell = CoachModell(rawValue: UserDefaults.standard.string(forKey: "coachModell") ?? "") ?? .sonnet
        sprache = Sprache(rawValue: UserDefaults.standard.string(forKey: "sprache") ?? "") ?? .de
        apiKey = UserDefaults.standard.string(forKey: "customApiKey") ?? ""
        boardAktiv = UserDefaults.standard.object(forKey: "boardAktiv") as? Bool ?? false
        if let raw = UserDefaults.standard.data(forKey: "boardTrapez"),
           let t = try? JSONDecoder().decode(BoardTrapez.self, from: raw) {
            boardTrapez = t
        } else {
            boardTrapez = .standard
        }
    }

    func anbieterBereit(_ a: AboAnbieter) -> Bool {
        switch a {
        case .claude: CliSuche.finde("claude") != nil
        case .codex: CliSuche.finde("codex") != nil
        case .gemini: CliSuche.finde("gemini") != nil
        case .api: !apiKey.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        }
    }

    func waehle(_ i: Int) {
        vorPivot = nil
        compIndex = min(max(0, i), max(0, Daten.plan.comps.count - 1))
        d.set(compIndex, forKey: "comp")
        kopiert = false
        phase = runde.map { comp.index(fuer: $0) } ?? 0
        vonHand = false
        rat = nil
        coachFehler = nil
        if let h = ocrStand {
            shopTreffer = ShopAbgleich.treffer(im: h, fuer: comp, phaseIndex: phase)
        }
    }

    func pivotUmschalten() {
        let ab = Runde.lesen(comp.phasen[phase].ab) ?? Runde(stage: 2, round: 1)
        let stand = vonHand ? ab : (runde ?? ab)
        if let alt = vorPivot {
            compIndex = min(alt, Daten.plan.comps.count - 1)
            vorPivot = nil
        } else {
            vorPivot = compIndex
            let ziel: Int
            if let r = rat, r.pivot.empfohlen, let idx = r.pivotCompIndex,
               Daten.plan.comps.indices.contains(idx), idx != compIndex {
                ziel = idx
            } else {
                ziel = min(comp.pivotZu, Daten.plan.comps.count - 1)
            }
            compIndex = ziel
        }
        kopiert = false
        phase = comp.index(fuer: stand)
        rat = nil
        coachFehler = nil
        if let h = ocrStand {
            shopTreffer = ShopAbgleich.treffer(im: h, fuer: comp, phaseIndex: phase)
        }
    }

    func kopiere() {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(comp.code, forType: .string)
        kopiert = true
    }

    private var schirm: NSScreen { NSScreen.screens.first ?? NSScreen.main! }

    private func gespeichert(_ k: String, _ standard: NSRect) -> NSRect {
        guard let s = d.string(forKey: k) else { return standard }
        let r = NSRectFromString(s)
        return NSScreen.screens.contains { $0.frame.intersects(r) } ? r : standard
    }

    private func fenster() {
        let f = schirm.frame
        if rahmen == nil {
            let p = Panel(gespeichert("rahmen", NSRect(x: f.minX + f.width * 0.36, y: f.maxY - f.height * 0.08, width: f.width * 0.2, height: f.height * 0.08)), stil: .resizable)
            p.contentView = NSHostingView(rootView: Rahmen())
            p.isMovableByWindowBackground = true
            p.minSize = NSSize(width: 60, height: 20)
            rahmen = p
        }
        if leiste == nil {
            let xLinks = f.minX + 68
            let topOben = f.maxY - 62
            let standard = NSRect(x: xLinks, y: topOben - 260, width: 650, height: 260)
            var rect = gespeichert("leiste_v4", standard)
            rect.size.width = min(max(rect.size.width, 280), 1200)
            rect.size.height = min(max(rect.size.height, 95), 760)
            let p = Panel(rect, stil: .resizable)
            p.delegate = leisteDelegate
            p.minSize = NSSize(width: 280, height: 95)
            p.maxSize = NSSize(width: 1200, height: 760)
            p.contentView = NSHostingView(rootView: LeisteLive(z: self))
            leiste = p
            aktualisiereInteraktion()
        }
        if boardPanel == nil {
            let s = aktiveBildschirm()
            let p = Panel(s.frame)
            p.level = NSWindow.Level(rawValue: NSWindow.Level.screenSaver.rawValue - 1)
            p.contentView = NSHostingView(rootView: BoardOverlayView(z: self))
            p.ignoresMouseEvents = true
            boardPanel = p
        }
    }

    private func aktiveBildschirm() -> NSScreen {
        if let r = rahmen?.frame, let s = NSScreen.screens.first(where: { $0.frame.contains(NSPoint(x: r.midX, y: r.midY)) }) {
            return s
        }
        return schirm
    }

    func aktualisiereInteraktion() {
        let frei = einrichten || !gesperrt
        leiste?.ignoresMouseEvents = !frei
        leiste?.isMovableByWindowBackground = frei
        leiste?.direktZiehbar = frei
    }

    func aktualisiereLeisteGroesse() {
        guard let p = leiste, !passeGroesseAn else { return }
        if schmal {
            let alt = p.frame
            let neu = NSRect(x: alt.minX, y: alt.maxY - 104, width: min(alt.width, 520), height: 104)
            passeGroesseAn = true
            p.setFrame(neu, display: true)
            passeGroesseAn = false
        } else {
            let alt = p.frame
            if alt.height < 220 {
                let neu = NSRect(x: alt.minX, y: alt.maxY - 260, width: max(alt.width, 560), height: 260)
                passeGroesseAn = true
                p.setFrame(neu, display: true)
                passeGroesseAn = false
            }
        }
    }

    func setzeLeisteGroesse(breite: CGFloat, hoehe: CGFloat) {
        guard let p = leiste else { return }
        let w = min(max(round(breite), 280), 1200)
        let h = min(max(round(hoehe), 95), 760)
        let alt = p.frame
        let neu = NSRect(x: alt.minX, y: alt.maxY - h, width: w, height: h)
        passeGroesseAn = true
        p.setFrame(neu, display: true)
        passeGroesseAn = false
        d.set(NSStringFromRect(neu), forKey: "leiste_v4")
    }

    func uebernehmeFensterGroesse(_ frame: NSRect) {
        guard !passeGroesseAn else { return }
        d.set(NSStringFromRect(frame), forKey: "leiste_v4")
    }

    func speichereLeisteLage(_ frame: NSRect) {
        guard !passeGroesseAn else { return }
        d.set(NSStringFromRect(frame), forKey: "leiste_v4")
    }

    private func speichereBoardTrapez() {
        if let data = try? JSONEncoder().encode(boardTrapez) {
            d.set(data, forKey: "boardTrapez")
        }
    }

    func aktualisiereBoardSichtbarkeit() {
        fenster()
        let s = aktiveBildschirm()
        boardPanel?.setFrame(s.frame, display: true)
        boardPanel?.ignoresMouseEvents = !boardKalibrieren
        if (laeuft && boardAktiv) || boardKalibrieren {
            boardPanel?.orderFrontRegardless()
            leiste?.orderFrontRegardless()
        } else {
            boardPanel?.orderOut(nil)
        }
    }

    func boardKalibrierenUmschalten() {
        fenster()
        boardKalibrieren.toggle()
        if boardKalibrieren {
            boardAktiv = true
            status = "4 orange Ecken auf die Ecken deines 4×7 TFT-Boards ziehen oder Auto (Vision) klicken"
        } else {
            speichereBoardTrapez()
            status = "Board-Position gespeichert (⌃⌥B zum Ein-/Ausblenden)"
        }
        aktualisiereBoardSichtbarkeit()
    }

    func boardPerVisionErkennen() {
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            status = "Bildschirmaufnahme in den Systemeinstellungen erlauben."
            return
        }
        status = "Suche 4×7 TFT-Board per Apple Vision…"
        Task {
            do {
                let voll = try await ganzerSchirm()
                let erg = await Task.detached { BoardErkenner.erkenneBoard(voll) }.value
                boardTrapez = erg.trapez
                boardAktiv = true
                aktualisiereBoardSichtbarkeit()
                status = "Board erkannt: \(erg.konfidenz)"
            } catch {
                status = "Board-Erkennung fehlgeschlagen: \(error.localizedDescription)"
            }
        }
    }

    func aktualisiereMetaMitAgent() {
        guard !metaLaedt else { return }
        metaLaedt = true
        metaStatus = "Starte Meta-Research-Agent (\(anbieter.titel))…"
        let aktAnbieter = anbieter
        let aktModell = modell
        let aktKey = apiKey
        let aktSprache = sprache

        Task {
            do {
                let neuerPlan = try await metaAgent.aktualisiereMeta(anbieter: aktAnbieter, modell: aktModell, apiKey: aktKey, sprache: aktSprache) { msg in
                    Task { @MainActor in self.metaStatus = msg }
                }
                compIndex = min(compIndex, max(0, neuerPlan.comps.count - 1))
                phase = 0
                rat = nil
                planRevision += 1
                metaLaedt = false
                metaStatus = "Aktualisiert: Patch \(neuerPlan.patch) (\(neuerPlan.comps.count) Comps, Stand \(neuerPlan.stand))"
                status = "Meta aktualisiert (Patch \(neuerPlan.patch))"
            } catch {
                metaLaedt = false
                metaStatus = error.localizedDescription
                status = error.localizedDescription
            }
        }
    }

    func stelleStandardMetaWiederHer() {
        try? FileManager.default.removeItem(at: Daten.benutzerCompsPfad)
        Daten.neuLaden()
        compIndex = 0
        phase = 0
        rat = nil
        planRevision += 1
        metaStatus = "Standard-Meta wiederhergestellt (Patch \(Daten.plan.patch))"
        status = metaStatus
    }

    func start() {
        fenster()
        runde = nil
        vonHand = false
        phase = 0
        rat = nil
        shopTreffer = []
        ocrStand = nil
        coachFehler = nil
        verlauf = []
        laeuft = true
        leiste?.orderFrontRegardless()
        aktualisiereBoardSichtbarkeit()
        if CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() {
            status = liveAktiv ? "Suche Runde & Shop (Live-Coach aktiv)" : "Suche die Rundenanzeige"
            schleife = Task { await lesen() }
        } else {
            status = "Bildschirmaufnahme in den Systemeinstellungen erlauben, dann App neu starten. Tasten gehen auch so."
        }
    }

    func stopp() {
        if einrichten { einrichtenUmschalten() }
        if boardKalibrieren { boardKalibrierenUmschalten() }
        schleife?.cancel()
        schleife = nil
        coachTask?.cancel()
        coachTask = nil
        Task { await coach.abbrechen() }
        coachLaedt = false
        leiste?.orderOut(nil)
        boardPanel?.orderOut(nil)
        laeuft = false
        status = "Bereit"
    }

    func einrichtenUmschalten() {
        fenster()
        einrichten.toggle()
        aktualisiereInteraktion()
        if einrichten {
            leiste?.orderFrontRegardless()
            rahmen?.orderFrontRegardless()
            status = "Orangen Rahmen um die Rundenanzeige ziehen, dann Fertig"
        } else {
            rahmen?.orderOut(nil)
            if let r = rahmen { d.set(NSStringFromRect(r.frame), forKey: "rahmen") }
            if let l = leiste { d.set(NSStringFromRect(l.frame), forKey: "leiste_v4") }
            if !laeuft { leiste?.orderOut(nil) }
            status = laeuft ? "Suche die Rundenanzeige" : "Lage gespeichert"
        }
    }

    private func lesen() async {
        var b = Bestaetigung()
        while !Task.isCancelled {
            if !einrichten {
                do {
                    let bild = try await ausschnitt()
                    let gelesen = await Task.detached { erkenne(bild) }.value
                    if Task.isCancelled { return }
                    if let r = b.neu(gelesen), r != runde {
                        uebernehme(r)
                        if liveAktiv && autoBeiRunde {
                            liveAnalyse(grund: "Runde \(r.text)", verzoegerungSek: 0.7)
                        }
                    }

                    if liveAktiv {
                        let shopBild = try await shopStreifen()
                        let hud = await Task.detached { HudScanner.leseShopUndHud(shopBild) }.value
                        if Task.isCancelled { return }
                        ocrStand = hud
                        shopTreffer = ShopAbgleich.treffer(im: hud, fuer: comp, phaseIndex: phase)
                    }
                } catch {
                    if Task.isCancelled { return }
                    status = "Kein Zugriff auf den Bildschirm. Weiterschalten geht per Taste."
                }
            }
            try? await Task.sleep(for: .seconds(1.5))
        }
    }

    func uebernehme(_ r: Runde) {
        runde = r
        let neu = comp.index(fuer: r)
        if !vonHand { phase = neu }
        status = "Runde \(r.text) erkannt"
    }

    func liveAnalyse(grund: String, verzoegerungSek: Double = 0) {
        guard liveAktiv else { return }
        if !laeuft {
            fenster()
            leiste?.orderFrontRegardless()
        }
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            coachFehler = "Bildschirmaufnahme in Systemeinstellungen erlauben."
            status = coachFehler!
            return
        }

        coachTask?.cancel()
        coachFehler = nil
        coachLaedt = true
        status = "Live-Coach (\(anbieter.kurz)) prüft (\(grund))…"

        let zielComp = compIndex
        let zielPhase = phase
        let aktRunde = runde
        let aktHud = ocrStand
        let aktVerlauf = verlauf
        let gewaehlterAnbieter = anbieter
        let gewaehltesModell = modell
        let aktApiKey = apiKey
        let aktSprache = sprache

        coachTask = Task {
            if verzoegerungSek > 0 {
                try? await Task.sleep(for: .seconds(verzoegerungSek))
            }
            if Task.isCancelled { return }
            do {
                let voll = try await ganzerSchirm()
                if Task.isCancelled { return }
                let anfrage = CoachAnfrage(
                    bild: voll,
                    aktiveCompIndex: zielComp,
                    aktivePhaseIndex: zielPhase,
                    erkannteRunde: aktRunde,
                    hudHinweis: aktHud,
                    verlauf: aktVerlauf,
                    anbieter: gewaehlterAnbieter,
                    modell: gewaehltesModell,
                    apiKey: aktApiKey,
                    sprache: aktSprache
                )
                let ergebnis = try await coach.analysiere(anfrage)
                if Task.isCancelled { return }
                guard compIndex == zielComp else {
                    coachLaedt = false
                    return
                }
                rat = ergebnis
                coachFehler = nil
                coachLaedt = false

                if runde == nil, let rText = ergebnis.runde, let rParsed = Runde.lesen(rText) {
                    uebernehme(rParsed)
                }

                let kurz = "\(ergebnis.runde ?? aktRunde?.text ?? "?") (\(ergebnis.standKurz ?? "-")) -> \(ergebnis.aktion.titel)"
                verlauf.append(kurz)
                if verlauf.count > 3 { verlauf.removeFirst(verlauf.count - 3) }

                let zeit = ergebnis.dauerMs.map { String(format: " in %.1fs", Double($0) / 1000) } ?? ""
                status = "Live-Coach: \(ergebnis.aktion.titel)\(zeit)"
            } catch is CancellationError {
                coachLaedt = false
            } catch {
                if Task.isCancelled { return }
                coachLaedt = false
                coachFehler = error.localizedDescription
                status = error.localizedDescription
            }
        }
    }

    private func aktivesDisplay() async throws -> (NSScreen, SCDisplay, SCContentFilter) {
        let s = aktiveBildschirm()
        let id = s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as! CGDirectDisplayID
        let inhalt = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
        guard let display = inhalt.displays.first(where: { $0.displayID == id }) else { throw CocoaError(.featureUnsupported) }
        let eigene = inhalt.applications.filter { $0.processID == getpid() }
        let filter = SCContentFilter(display: display, excludingApplications: eigene, exceptingWindows: [])
        return (s, display, filter)
    }

    private func ausschnitt() async throws -> CGImage {
        let r = rahmen!.frame
        let (s, _, filter) = try await aktivesDisplay()
        let k = SCStreamConfiguration()
        k.sourceRect = CGRect(x: r.minX - s.frame.minX, y: s.frame.maxY - r.maxY, width: r.width, height: r.height)
            .intersection(CGRect(origin: .zero, size: s.frame.size))
        k.width = Int(k.sourceRect.width * 3)
        k.height = Int(k.sourceRect.height * 3)
        k.showsCursor = false
        return try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: k)
    }

    private func shopStreifen() async throws -> CGImage {
        let (s, _, filter) = try await aktivesDisplay()
        let k = SCStreamConfiguration()
        let h = s.frame.height * 0.26
        let w = s.frame.width * 0.84
        let x = s.frame.width * 0.08
        k.sourceRect = CGRect(x: x, y: s.frame.height - h, width: w, height: h)
        k.width = Int(min(1800, w * 1.5))
        k.height = Int(min(600, h * 1.5))
        k.showsCursor = false
        return try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: k)
    }

    private func ganzerSchirm() async throws -> CGImage {
        let (s, _, filter) = try await aktivesDisplay()
        let k = SCStreamConfiguration()
        k.sourceRect = CGRect(origin: .zero, size: s.frame.size)
        let zielBreite = min(1440.0, s.frame.width * 1.5)
        let faktor = zielBreite / max(1, s.frame.width)
        k.width = Int(zielBreite)
        k.height = Int(s.frame.height * faktor)
        k.showsCursor = false
        return try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: k)
    }

    func taste(_ id: UInt32) {
        switch id {
        case 1: vonHand = true; phase = min(phase + 1, comp.phasen.count - 1)
        case 2: vonHand = true; phase = max(phase - 1, 0)
        case 3: vonHand = false; if let r = runde { phase = comp.index(fuer: r) }
        case 4: schmal.toggle()
        case 6: pivotUmschalten()
        case 7: liveAnalyse(grund: "Manuell")
        case 8: gesperrt.toggle(); status = gesperrt ? "Overlay gesperrt (klickdurchlässig)" : "Overlay frei verschieb- & skalierbar"
        case 9:
            boardAktiv.toggle()
            status = boardAktiv ? "4×7 Board-Hex-Overlay aktiv (⌃⌥B)" : "4×7 Board-Hex-Overlay ausgeblendet"
        default:
            guard laeuft, let l = leiste else { return }
            l.isVisible ? l.orderOut(nil) : l.orderFrontRegardless()
        }
    }
}

func tastenRegistrieren() {
    var typ = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
    InstallEventHandler(GetApplicationEventTarget(), { _, e, _ in
        var h = EventHotKeyID()
        GetEventParameter(e, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil, MemoryLayout<EventHotKeyID>.size, nil, &h)
        let id = h.id
        Task { @MainActor in Zustand.shared.taste(id) }
        return noErr
    }, 1, &typ, nil, nil)
    let tasten = [kVK_RightArrow, kVK_LeftArrow, kVK_UpArrow, kVK_DownArrow, kVK_ANSI_H, kVK_ANSI_P, kVK_ANSI_F, kVK_ANSI_L, kVK_ANSI_B]
    for (i, t) in tasten.enumerated() {
        var ref: EventHotKeyRef?
        RegisterEventHotKey(UInt32(t), UInt32(controlKey | optionKey), EventHotKeyID(signature: 0x54465450, id: UInt32(i + 1)), GetApplicationEventTarget(), 0, &ref)
    }
}

@MainActor func speichere<V: View>(_ v: V, _ pfad: String) {
    let r = ImageRenderer(content: v)
    r.scale = 1
    let png = NSBitmapImageRep(cgImage: r.cgImage!).representation(using: .png, properties: [:])!
    try! png.write(to: URL(filePath: pfad))
}

@MainActor func pruefen(_ ordner: String) {
    var fehler = 0
    func soll(_ ok: Bool, _ name: String) { if !ok { fehler += 1 }; print(ok ? "ok    " : "FEHLER", name) }
    for (t, e) in [("3-2", "3-2"), ("Stage 4-1", "4-1"), ("2 - 5", "2-5"), ("13-2", nil), ("3-25", nil), ("0:25", nil), ("4-8", nil)] as [(String, String?)] {
        soll(Runde.lesen(t)?.text == e, "Text \(t)")
    }
    var b = Bestaetigung()
    let r = Runde(stage: 3, round: 2)
    soll(b.neu(r) == nil && b.neu(Runde(stage: 8, round: 2)) == nil && b.neu(r) == nil && b.neu(r) == r, "Zweimal gleich gelesen")
    let q = Daten.plan.comps[1]
    for (s, n, i) in [(1, 2, 0), (2, 4, 0), (2, 5, 1), (3, 1, 1), (3, 2, 2), (4, 1, 2), (4, 2, 3), (5, 1, 4), (7, 3, 4)] {
        soll(q.index(fuer: Runde(stage: s, round: n)) == i, "Phase bei \(s)-\(n)")
    }
    for t in ["1-3", "2-1", "2-5", "3-2", "4-1", "4-5", "5-1", "6-7"] {
        let v = HStack(spacing: 14) { Text(t); Circle().frame(width: 14); Rectangle().frame(width: 12, height: 12); Text("24") }
            .font(.system(size: 17, weight: .semibold)).foregroundStyle(Color(white: 0.9))
            .frame(width: 290, height: 45).background(LinearGradient(colors: [.teal, Color(white: 0.15)], startPoint: .leading, endPoint: .trailing))
        let i = ImageRenderer(content: v); i.scale = 3
        soll(erkenne(i.cgImage!)?.text == t, "Bild \(t)")
    }

    // Perspektiv-Trapez 4x7 Hex-Geometrie
    let tr = BoardTrapez.standard
    let sz = CGSize(width: 1440, height: 900)
    let frontL = tr.hexMitte(row: 0, col: 0, in: sz)
    let frontR = tr.hexMitte(row: 0, col: 6, in: sz)
    let backL = tr.hexMitte(row: 3, col: 0, in: sz)
    let backR = tr.hexMitte(row: 3, col: 6, in: sz)
    let row1c0 = tr.hexMitte(row: 1, col: 0, in: sz)
    soll((backR.x - backL.x) > (frontR.x - frontL.x) && backL.y > frontL.y && row1c0.x > frontL.x, "4×7 Perspektiv-Trapez & Row-Offset")

    // Live-Coach JSON + Aufstellungs-Override
    let jsonRoh = """
    ```json
    {"aktion":"ROLLEN","runde":"3-2","level":6,"gold":54,"hp":78,"kaufen":["Qiyana","Gragas"],"empfehlung":"Über 50g slow-rollen bis Qiyana 3★, nicht unter 50g fallen.","items":"Hand of Justice auf Qiyana bauen, Tear halten","board":"K'Sante in Front Mitte, 50g-Grenze halten","aufstellung":[{"unit":"Qiyana","row":1,"col":0,"rolle":"carry","warnung":true},{"unit":"Gragas","row":0,"col":2,"rolle":"tank","warnung":false}],"pivot":{"empfohlen":false,"comp":null,"grund":"Items und Board passen sauber."}}
    ```
    """
    let rat1 = LiveRat.parsen(aus: jsonRoh, comps: Daten.plan.comps, dauerMs: 3100)
    soll(rat1?.aktion == .rollen && rat1?.gold == 54 && rat1?.aufstellung.count == 2 && rat1?.aufstellung.first?.warnung == true, "LiveRat JSON + Hex-Aufstellung")

    let streamZeile = #"{"type":"result","result":"{\"aktion\":\"PIVOT\",\"runde\":\"3-5\",\"level\":6,\"gold\":32,\"hp\":48,\"kaufen\":[\"Draven\",\"Braum\"],\"empfehlung\":\"Qiyana umkämpft, viele AD-Items: auf Draven und Kai'Sa wechseln.\",\"pivot\":{\"empfohlen\":true,\"comp\":\"Draven und Kai'Sa\",\"grund\":\"Zu viele Bögen & Qiyana kaum getroffen\"}}"}"#
    let extra = ClaudeCoach.extrahiereStreamAntwort(streamZeile)
    let rat2 = LiveRat.parsen(aus: extra, comps: Daten.plan.comps, dauerMs: 3600)
    soll(rat2?.aktion == .pivot && rat2?.pivot.empfohlen == true && rat2?.pivotCompIndex == 0, "Stream-JSON & Pivot-Zuordnung")

    let hud = ShopAbgleich.erkenneHud(aus: ["Lvl. 6", "54", "Qiyana", "2", "Olaf", "1", "Ekko 3", "Ziggs", "1", "Gragas", "2"])
    let treffer = ShopAbgleich.treffer(im: hud, fuer: q, phaseIndex: 2)
    soll(hud.level == 6 && hud.gold == 54 && treffer.map(\.name) == ["Qiyana", "Ekko", "Gragas"], "Shop- & HUD-Abgleich")

    let z = Zustand()
    z.compIndex = 1
    z.uebernehme(r)
    z.pivotUmschalten()
    soll(z.comp.name == "Juggernaut Vayne" && z.phase == 2, "Pivot hin")
    z.pivotUmschalten()
    soll(z.comp.name == "Renegade Qiyana" && z.phase == 2, "Pivot zurück")
    z.rat = rat2
    z.pivotUmschalten()
    soll(z.comp.name == "Draven und Kai'Sa", "Coach-Pivot übernimmt Empfehlung")
    z.pivotUmschalten()
    soll(z.comp.name == "Renegade Qiyana", "Coach-Pivot zurück")

    soll(ClaudeCoach.findeClaudePfad() != nil, "Claude CLI vorhanden")

    for c in Daten.plan.comps {
        soll(c.code.count == 40 && c.code.hasSuffix("TFTSet19"), "Code \(c.name)")
        soll((c.aufstellung?.count ?? 0) >= 6, "Hex-Aufstellung \(c.name)")
        for u in c.phasen.flatMap(\.board) + c.board { if Daten.bild(u.bild).size.width == 0 { soll(false, "Bild fehlt \(u.name)") } }
    }

    let alle = HStack(alignment: .top, spacing: 18) {
        VStack(spacing: 14) {
            VStack(spacing: 5) {
                Leiste(comp: q, index: 2, runde: "3-2", schmal: false, sprache: .de, fontSkala: 1.0, verfuegbareBreite: 650)
                LiveFeedbackZeile(comp: q, rat: rat1, shopTreffer: treffer, ocrStand: hud, laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: .de, fontSkala: 1.0, verfuegbareBreite: 650)
            }.frame(width: 650, height: 295)
            VStack(spacing: 5) {
                Leiste(comp: q, index: 2, runde: "3-5", schmal: false, sprache: .de, fontSkala: 1.0, verfuegbareBreite: 650)
                LiveFeedbackZeile(comp: q, rat: rat2, shopTreffer: [], ocrStand: HudStand(level: 6, gold: 32, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: .de, fontSkala: 1.0, verfuegbareBreite: 650)
            }.frame(width: 650, height: 260)
        }
        VStack(spacing: 5) {
            Leiste(comp: q, index: 2, runde: "3-2", schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: 340)
            LiveFeedbackZeile(comp: q, rat: rat1, shopTreffer: treffer, ocrStand: hud, laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: 340)
        }.frame(width: 340, height: 569)
    }.padding(20).background(Color(red: 0.25, green: 0.36, blue: 0.38))
    speichere(alle, ordner + "/leisten.png")

    // Render 4x7 Hex Board Overlay preview
    let demoBoard = Zustand()
    demoBoard.compIndex = 2
    demoBoard.phase = 5
    demoBoard.boardAktiv = true
    demoBoard.boardTrapez = .standard
    let boardPreview = ZStack {
        LinearGradient(colors: [Color(red: 0.10, green: 0.14, blue: 0.18), Color(red: 0.16, green: 0.24, blue: 0.28), Color(red: 0.08, green: 0.12, blue: 0.16)], startPoint: .top, endPoint: .bottom)
        BoardOverlayView(z: demoBoard)
    }.frame(width: 1280, height: 720)
    speichere(boardPreview, ordner + "/board-overlay.png")

    print(fehler == 0 ? "ALLES OK" : "\(fehler) FEHLER")
    exit(fehler == 0 ? 0 : 1)
}

@MainActor func coachTest(_ bildPfad: String, modellName: String) {
    guard let nsBild = NSImage(contentsOfFile: bildPfad),
          let cgBild = nsBild.cgImage(forProposedRect: nil, context: nil, hints: nil) else {
        print("FEHLER: Bild nicht ladbar:", bildPfad)
        exit(1)
    }
    let modell = CoachModell(rawValue: modellName) ?? .sonnet
    let coach = ClaudeCoach()
    let sem = DispatchSemaphore(value: 0)
    var code: Int32 = 0
    Task.detached {
        do {
            let anfrage = CoachAnfrage(
                bild: cgBild,
                aktiveCompIndex: 1,
                aktivePhaseIndex: 2,
                erkannteRunde: Runde(stage: 3, round: 2),
                hudHinweis: HudStand(level: 6, gold: 54, shopNamen: ["Qiyana", "Gragas"]),
                verlauf: ["2-5 (Lv 5 · 34g) -> Leveln"],
                anbieter: .claude,
                modell: modell,
                apiKey: "",
                sprache: .de
            )
            let rat = try await coach.analysiere(anfrage)
            print("OK (\(modell.rawValue), \(rat.dauerMs ?? 0)ms):")
            print("  aktion:     \(rat.aktion.rawValue)")
            print("  stand:      \(rat.standKurz ?? "-") (runde: \(rat.runde ?? "-"))")
            print("  kaufen:     \(rat.kaufen)")
            print("  empfehlung: \(rat.empfehlung)")
            print("  aufstell.:  \(rat.aufstellung.count) hexes")
            print("  pivot:      \(rat.pivot.empfohlen) -> \(rat.pivot.comp ?? "-") (\(rat.pivot.grund))")
        } catch {
            print("FEHLER:", error.localizedDescription)
            code = 1
        }
        sem.signal()
    }
    sem.wait()
    exit(code)
}

final class Delegate: NSObject, NSApplicationDelegate {
    var fenster: NSWindow!
    @MainActor func applicationDidFinishLaunching(_ n: Notification) {
        let menue = NSMenu(), eintrag = NSMenuItem(), sub = NSMenu()
        sub.addItem(withTitle: "TFT-Planer beenden", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        eintrag.submenu = sub
        menue.addItem(eintrag)
        NSApp.mainMenu = menue
        fenster = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1060, height: 800), styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        fenster.title = "TFT-Planer"
        fenster.isReleasedWhenClosed = false
        fenster.contentView = NSHostingView(rootView: Hauptfenster(z: .shared))
        fenster.center()
        fenster.makeKeyAndOrderFront(nil)
        tastenRegistrieren()
        NSApp.activate(ignoringOtherApps: true)
        if CommandLine.arguments.contains("--leiste") { Zustand.shared.start() }
    }
    func applicationShouldHandleReopen(_ a: NSApplication, hasVisibleWindows: Bool) -> Bool { fenster.makeKeyAndOrderFront(nil); return true }
}

@main struct Start {
    @MainActor static func main() {
        let a = CommandLine.arguments
        if let i = a.firstIndex(of: "--pruefen") { pruefen(a[i + 1]) }
        if let i = a.firstIndex(of: "--coach-test"), i + 1 < a.count {
            let m = (i + 2 < a.count) ? a[i + 2] : "sonnet"
            coachTest(a[i + 1], modellName: m)
        }
        let app = NSApplication.shared
        let d = Delegate()
        app.delegate = d
        app.setActivationPolicy(.regular)
        withExtendedLifetime(d) { app.run() }
    }
}
