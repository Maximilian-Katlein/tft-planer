import SwiftUI
import AppKit
import Carbon.HIToolbox
import ScreenCaptureKit
import Vision

func erkenne(_ bild: CGImage) -> Runde? { leseRunde(bild).wert }

func leseRunde(_ bild: CGImage) -> Lesung<Runde?> {
    let r = VNRecognizeTextRequest()
    r.recognitionLevel = .accurate
    r.usesLanguageCorrection = false
    r.recognitionLanguages = ["en-US"]
    try? VNImageRequestHandler(cgImage: bild).perform([r])
    for o in r.results ?? [] {
        for k in o.topCandidates(3) {
            if CommandLine.arguments.contains("--texte") { print("   ", k.string) }
            if let runde = Runde.lesen(k.string) { return Lesung(wert: runde, stellen: [HudScanner.stelle(o.boundingBox)], sicher: true) }
        }
    }
    return Lesung(wert: nil)
}

final class Panel: NSPanel {
    var direktZiehbar = false
    var teil: OverlayTeil?
    var klickFlaechen: [CGRect] = []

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
            if !amRand && !amGriff && !klickFlaechen.contains(where: { $0.contains(CGPoint(x: p.x, y: sz.height - p.y)) }) {
                performDrag(with: event)
                return
            }
        }
        super.sendEvent(event)
    }
}

final class LeisteDelegate: NSObject, NSWindowDelegate {
    weak var zustand: Zustand?

    func windowDidMove(_ notification: Notification) { sichere(notification) }

    func windowDidResize(_ notification: Notification) { sichere(notification) }

    func windowWillResize(_ sender: NSWindow, to frameSize: NSSize) -> NSSize { Fensterlage.groesse(NSSize(width: frameSize.width, height: sender.frame.height)) }

    private func sichere(_ notification: Notification) {
        guard let p = notification.object as? Panel else { return }
        MainActor.assumeIsolated { zustand?.sichereLage(p) }
    }
}

@MainActor final class Zustand: ObservableObject {
    static let shared: Zustand = {
        Planwahl.engineAlsStandard(.standard)
        return Zustand()
    }()
    private let d: UserDefaults
    private let schluesselbund: Schluesselbund?
    private let coach = ClaudeCoach()
    private let metaAgent = MetaResearchAgent()
    private let leisteDelegate = LeisteDelegate()

    let partien: PartienSpeicher
    @Published var seite = Seite.comps
    @Published var compIndex = 0
    @Published var phase = 0
    @Published var runde: Runde?
    @Published var vonHand = false
    @Published var schmal = false { didSet { if schmal != oldValue { aktualisiereLeisteGroesse() } } }
    @Published var laeuft = false
    @Published var einrichten = false
    @Published var kopiert = false
    @Published var status = "Bereit"
    @Published var skala: Double { didSet { d.set(skala, forKey: "skala"); if schmal, skala != oldValue { aktualisiereLeisteGroesse() } } }
    @Published var deckkraft: Double { didSet { d.set(deckkraft, forKey: "deckkraft") } }
    @Published var gesperrt: Bool { didSet { d.set(gesperrt, forKey: "gesperrt"); aktualisiereInteraktion() } }

    @Published var liveAktiv: Bool { didSet { d.set(liveAktiv, forKey: "liveAktiv"); if leisteSichtbar { zeigeLeisten() }; if liveAktiv { waermeCoachVor(); engineAnstossen() } else { Task { await coach.kaltstellen() } }; stellung.live = liveAktiv } }
    @Published var autoBeiRunde: Bool { didSet { d.set(autoBeiRunde, forKey: "autoBeiRunde") } }
    static func menueSprache(_ s: Sprache) {
        NSApplication.shared.mainMenu?.items.first?.submenu?.items.first?.title = L("TFT-Planer beenden", "Quit TFT-Planer", s)
    }

    @Published var anbieter: AboAnbieter { didSet { d.set(anbieter.rawValue, forKey: "aboAnbieter") } }
    @Published var modell: CoachModell { didSet { d.set(modell.rawValue, forKey: "coachModell") } }
    @Published var sprache: Sprache { didSet { d.set(sprache.rawValue, forKey: "sprache"); Self.menueSprache(sprache); zeigeEngineRat(); if !laeuft { status = L("Bereit", "Ready", sprache) } else if let r = runde { status = L("Runde \(r.text) erkannt", "Round \(r.text) detected", sprache) } } }
    @Published var apiKey: String { didSet { if apiKey != oldValue { speichereApiKey() } } }
    @Published var shopTreffer: [UnitInfo] = []
    private var ratShop = Set<String>()
    private var ratShopOffen = false
    @Published var ocrStand: HudStand?
    @Published private(set) var serie: Serie?
    private var serieGeprueft = Date.distantPast
    private var serieGedaechtnis = SerieGedaechtnis()
    @Published var rat: LiveRat?
    @Published var teilRat: LiveRat?
    @Published var sofortTipp: String?
    @Published var coachLaedt = false
    @Published var coachFehler: String?

    // Meta-Research Agent
    @Published var zeigeKontoSheet = false
    @Published var metaLaedt = false
    @Published var metaStatus = ""
    @Published var planRevision = 0

    // 4x7 Hex Board Overlay
    @Published var boardAktiv: Bool { didSet { d.set(boardAktiv, forKey: "boardAktiv"); aktualisiereBoardSichtbarkeit() } }
    @Published var zugmarken: Bool { didSet { d.set(!zugmarken, forKey: "zugmarkenAus"); aktualisiereBoardSichtbarkeit() } }
    var brettmarken: Bool {
        get { mitEngine ? zugmarken : boardAktiv }
        set { if mitEngine { zugmarken = newValue } else { boardAktiv = newValue } }
    }
    @Published var boardKalibrieren = false
    @Published var boardTrapez: BoardTrapez { didSet { speichereBoardTrapez() } }
    @Published var boardManuell: Bool { didSet { d.set(boardManuell, forKey: "boardManuell") } }
    @Published private(set) var spielFlaeche: CGRect?
    @Published private(set) var verkauf: [Verkauf] = []
    @Published private(set) var verkaufSichtbar: Set<Int> = []
    @Published private(set) var itemLage: ItemLage?
    @Published var rang: Rang { didSet { d.set(rang.rawValue, forKey: "rang"); if rang != oldValue { waermeCoachVor() } } }
    @Published var coachStil: CoachStil { didSet { d.set(coachStil.rawValue, forKey: "coachStil"); if coachStil != oldValue { if (coachStil == .engine) != (oldValue == .engine) { schaltePlan() }; stellung.bestand = mitEngine; sofortTipp = nil; waermeCoachVor(); if laeuft { aktualisiereBoardSichtbarkeit() } } } }
    var mitEngine: Bool { coachStil == .engine }
    let rekorder: Rekorder
    let analysen: AnalyseSpeicher
    let film: FilmRekorder
    let update = Updater()
    private var updateGesucht: Date?
    @Published var festeComps: [String] { didSet { d.set(festeComps, forKey: "festeComps") } }
    @Published var autoUpdate: Bool { didSet { d.set(autoUpdate, forKey: "autoUpdate") } }
    @Published var teilenWahl: Bool? { didSet { d.set(teilenWahl, forKey: "teilen") } }
    @Published var teilenAb: Date? { didSet { d.set(teilenAb, forKey: "teilenAb") } }
    @Published var installation: String? { didSet { d.set(installation, forKey: "installation") } }
    @Published var teilenMeldung: String?
    @Published var loeschtDaten = false
    var sendung: Task<Sendung, Never>?
    lazy var versand = DatenVersand(ordner: partien.ordner, adresse: Daten.nurMitgeliefert ? "" : Spieldaten.adresse)
    @Published var compSuche: Bool { didSet { d.set(compSuche, forKey: "compSuche"); pruefeStart(); zeigeEngineRat(); engineAnstossen() } }
    @Published private(set) var startLage: StartLage?
    @Published private(set) var sichtungen: [Sichtung] = []
    @Published var stellungAn: Bool { didSet { d.set(stellungAn, forKey: "stellungAn"); stellung.an = stellungAn } }
    @Published var tafelAktiv: Bool { didSet { d.set(tafelAktiv, forKey: "tafelAktiv") } }
    @Published var gegnerMerken: Bool { didSet { d.set(gegnerMerken, forKey: "gegnerMerken"); stellung.merken = gegnerMerken } }
    @Published var chancenAn: Bool { didSet { d.set(chancenAn, forKey: "chancen"); stellung.chancen = chancenAn; if !chancenAn, seite == .chancen { seite = .comps } } }
    var prognose: Prognose? { stellung.chance }
    let stellung = StellungDienst()
    var gegnerLeser: GegnerLeserArt? {
        get { stellung.leser }
        set { stellung.leser = newValue }
    }
    private var compFest = false
    private var engineHud = EngineHud()
    private var xpGedaechtnis = XpGedaechtnis()
    private var hpGedaechtnis = HpGedaechtnis()
    private var hpTakt = HpTakt()
    private var hpTask: Task<Void, Never>?
    private var engineStand = EngineStand()
    private var bestand = Bestand()
    private var kader = Kader()
    @Published private(set) var gelesen: GeleseneFigur?
    private var rechtsSchleife: Task<Void, Never>?
    private var klicknummer = 0
    private var letzteTafel: TafelFigur?
    private var letzteTafelVon = 0
    private var zugMerker: (frage: ZugFrage, plan: Zugplan)?
    private static let mitRuhe = Duration.milliseconds(1200)
    private var mitCoach = ClaudeCoach()
    private var mitZug: MitZug?
    private var mitSchluessel: String?
    private var mitTask: Task<Void, Never>?
    private var mitNr = 0
    private var mitFragen: (runde: Runde?, zahl: Int) = (nil, 0)
    private var engineStart: String?
    private var engineUebernommen: String?
    private var engineWechselVonFrueher = false
    private var rivalenMalus = RivalenMalus()
    private var engineKern: Engine?
    private var engineTexte: EngineTexte?
    private var engineRechner: EngineRechner?
    private var engineGeladen = false
    private var engineNr = 0
    private var engineNotiert: String?
    private(set) var engineLage: EngineLage?
    private(set) var engineBonus: [String: Double] = [:]
    private var vonHandGewechselt = false
    private var kopienRundenStart: [String: Int] = [:]
    private var startStimme: Int?
    private var planStimmen = PlanStimmen()
    @Published private(set) var augments = AugmentGedaechtnis()
    private var augmentFlaeche: CGRect? { didSet { if augmentFlaeche != oldValue { achteAufKlick() } } }
    private var klickSchleife: Task<Void, Never>?
    private var spaeher = ClaudeCoach()
    private var gespaeht: (runde: Runde, zahl: Int, zeit: Date)?
    @Published var videoAktiv: Bool { didSet { d.set(videoAktiv, forKey: "videoAktiv"); if !videoAktiv { film.beende() } } }
    @Published var videosFuer: Int { didSet { d.set(videosFuer, forKey: "videosFuer"); rekorder.raeumeAuf(partien.partien, videosFuer: videosFuer) } }
    private let analyseAgent = AnalyseAgent()
    @Published var analyseAktiv: Bool {
        didSet {
            d.set(analyseAktiv, forKey: "analyseAktiv")
            if analyseAktiv, !oldValue { d.set(Date(), forKey: "analyseAb") }
        }
    }
    var analyseAb: Date { d.object(forKey: "analyseAb") as? Date ?? .distantPast }
    @Published var metaModell: CoachModell { didSet { d.set(metaModell.rawValue, forKey: "metaModell") } }

    var comp: Comp { Daten.plan.comps[min(compIndex, max(0, Daten.plan.comps.count - 1))] }
    var itemRat: ItemRat? {
        guard !vonHand, startLage?.festgelegt != false, let itemLage else { return nil }
        return ItemPlaner.rat(comp: comp, phaseIndex: phase, lage: itemLage)
    }
    var werkzeuge: [WerkzeugTipp] {
        guard let itemLage, let itemRat else { return [] }
        return ItemPlaner.werkzeuge(itemLage, rat: itemRat, comp: comp, gekauft: einkauf.gekauft, sprache)
    }
    var freischaltungen: [FreischaltTipp] {
        guard startLage == nil else { return [] }
        let r = teilRat ?? rat
        let traeger = (itemLage?.traeger ?? []).filter(\.sicher).compactMap(\.unit) + (r?.bank ?? []).compactMap { $0.flatMap { Daten.unit(fuer: $0.unit)?.bild } }
        return Freischalt.offen(comp, phaseIndex: phase, level: ocrStand?.level ?? r?.level, runde: runde, da: einkauf.gesehen.union(traeger), gekauft: einkauf.gekauft)
    }
    var fehlt: [UnitInfo] {
        guard let r = teilRat ?? rat, pivotZiel(r) == nil else { return [] }
        return comp.fehlend(r.fehlt, level: ocrStand?.level ?? r.level, phaseIndex: phase, gekauft: einkauf.gekauft.subtracting(r.gekauftVorher))
    }
    var einkaufsliste: Einkaufsliste {
        let r = teilRat ?? rat
        let ziel = r.flatMap { r in startLage == nil ? pivotZiel(r) : r.start?.comp }.flatMap { Daten.plan.comps.indices.contains($0) ? Daten.plan.comps[$0] : nil }
        let treffer: [UnitInfo] = if let ziel, let h = ocrStand {
            ShopAbgleich.treffer(im: h, fuer: ziel, phaseIndex: runde.map { ziel.index(fuer: $0) } ?? 0)
        } else { startLage?.kaeufe ?? shopTreffer }
        let b = ziel == nil && startLage == nil ? brettLage : nil
        return Einkaufsliste.bilde(r, shop: ocrStand?.shopAlle ?? [], treffer: treffer + (b?.kaeufe ?? []), comp: ziel ?? (startLage == nil ? comp : nil), dazu: b?.erlaubt ?? [])
    }
    private func merkeRatShop(_ shop: [String]) {
        guard ratShopOffen, !shop.isEmpty else { return }
        ratShopOffen = false
        ratShop.formUnion(shop)
        if coachLaedt { teilRat?.shopVorher = ratShop } else { rat?.shopVorher = ratShop }
    }
    var stellungPfeile: [StellungPfeil] { augments.angebot.isEmpty ? stellung.rat?.pfeile ?? [] : [] }
    private var stellungFelder: [HexPlatz]? {
        guard augments.angebot.isEmpty, stellung.rat != nil, let felder = stellung.vorrang, !felder.isEmpty else { return nil }
        let bisher = rat.flatMap { $0.aufstellung.isEmpty ? nil : $0.aufstellung } ?? comp.aktuelleAufstellung(phaseIndex: phase)
        let rollen = Dictionary(bisher.map { ($0.bild, $0.rolle) }) { a, _ in a }
        return felder.compactMap { f in
            guard let u = f.unit, let info = Daten.unitOderStart(u) else { return nil }
            return HexPlatz(name: info.name, bild: info.bild, kosten: info.kosten, row: f.row, col: f.col, rolle: rollen[info.bild] ?? "support", sterne: f.sterne <= 0 ? 2 : f.sterne)
        }
    }
    var aktuelleBoardPlaetze: [HexPlatz] {
        if let felder = stellungFelder { return felder }
        if let r = rat, !r.aufstellung.isEmpty { return r.aufstellung }
        return comp.aktuelleAufstellung(phaseIndex: phase)
    }

    @Published private(set) var wechsel: Wechsel? {
        didSet {
            guard wechsel != oldValue else { return }
            Planwahl.merkeWechsel(d, engine: mitEngine, wechsel)
        }
    }
    private var verlassen: Set<Int> = []
    private var leisten: [OverlayTeil: Panel] = [:]
    private var leisteSichtbar: Bool { leisten.values.contains { $0.isVisible } }
    private var rahmen: Panel?
    private var boardPanel: Panel?
    private var schleife: Task<Void, Never>?
    private var partienSchleife: Task<Void, Never>?
    private var coachTask: Task<Void, Never>?
    private var verlauf: [String] = []
    private var coachLauf = 0
    private var letzteHp: Int?
    private var passeGroesseAn = false
    private var inhaltHoehe: [OverlayTeil: CGFloat] = [:]
    private var bankTask: Task<Void, Never>?
    private var bankVorlage: BankStand?
    private var einkauf = Einkauf()
    private var brettGedaechtnis = BrettGedaechtnis() { didSet { if brettGedaechtnis.kenntnis != brettKenntnis { brettKenntnis = brettGedaechtnis.kenntnis } } }
    @Published private(set) var brettKenntnis: BrettKenntnis?
    private var figuren: FigurenStand?
    private var figurenNeu: [Int] = []
    private let quelle = FensterQuelle()
    private let rundenLeser = Lesespeicher<Runde?>()
    private let shopLeser = Lesespeicher<HudStand>()
    private var hudAlteRunde: HudStand?
    private var platzTakt = PlatzTakt()
    private var gedaechtnis = ItemGedaechtnis() { didSet { if gedaechtnis.bekannt != itemLage { itemLage = gedaechtnis.bekannt } } }
    private var fensterRahmen: CGRect?
    private var oben: Double?
    private var obenVersuche = 0
    private var obenAnteil = 0.0
    private var boardBezug: CGRect? { didSet { d.set(boardBezug.map { NSStringFromRect($0) }, forKey: "boardBezug") } }

    var bankTrapez: BoardTrapez { spielFlaeche.map { BoardTrapez.standard.gelegt(auf: $0) } ?? boardTrapez }

    init(d: UserDefaults = .standard, schluesselbund: Schluesselbund? = Schluesselbund(), partien: PartienSpeicher? = nil) {
        self.d = d
        let speicher = partien ?? PartienSpeicher(ordner: PartienSpeicher.standardOrdner())
        self.partien = speicher
        rekorder = Rekorder(ordner: speicher.ordner)
        analysen = AnalyseSpeicher(ordner: speicher.ordner)
        film = FilmRekorder(ordner: speicher.ordner)
        compSuche = d.object(forKey: "compSuche") as? Bool ?? true
        stellungAn = d.object(forKey: "stellungAn") as? Bool ?? false
        tafelAktiv = d.object(forKey: "tafelAktiv") as? Bool ?? true
        gegnerMerken = d.object(forKey: "gegnerMerken") as? Bool ?? true
        chancenAn = d.object(forKey: "chancen") as? Bool ?? true
        autoUpdate = d.object(forKey: "autoUpdate") as? Bool ?? true
        teilenWahl = d.object(forKey: "teilen") as? Bool
        teilenAb = d.object(forKey: "teilenAb") as? Date
        installation = d.string(forKey: "installation")
        festeComps = d.stringArray(forKey: "festeComps") ?? Akademie.standard
        videoAktiv = d.object(forKey: "videoAktiv") as? Bool ?? true
        videosFuer = max(1, d.object(forKey: "videosFuer") as? Int ?? 5)
        analyseAktiv = d.object(forKey: "analyseAktiv") as? Bool ?? true
        self.schluesselbund = schluesselbund
        let s = d.double(forKey: "skala")
        let schrift = d.bool(forKey: "schriftNeu") ? min(max(s, schriftBereich.lowerBound), schriftBereich.upperBound) : max(1.1, min(s, schriftBereich.upperBound))
        skala = schrift
        d.set(true, forKey: "schriftNeu")
        d.set(schrift, forKey: "skala")
        deckkraft = min(max(d.object(forKey: "deckkraft") as? Double ?? 0.95, 0), 1)
        gesperrt = d.bool(forKey: "gesperrt")
        let stil = CoachStil(rawValue: d.string(forKey: "coachStil") ?? "") ?? .normal
        Daten.waehle(stil)
        let gewaehlt = Planwahl.lade(d, Daten.plan, engine: stil == .engine)
        compIndex = gewaehlt.index
        liveAktiv = d.object(forKey: "liveAktiv") as? Bool ?? true
        autoBeiRunde = d.object(forKey: "autoBeiRunde") as? Bool ?? true
        anbieter = AboAnbieter(rawValue: d.string(forKey: "aboAnbieter") ?? "") ?? .claude
        modell = CoachModell.live.first { $0.rawValue == d.string(forKey: "coachModell") } ?? .sonnet
        metaModell = CoachModell.meta.first { $0.rawValue == d.string(forKey: "metaModell") } ?? .opus
        rang = Rang(rawValue: d.string(forKey: "rang") ?? "") ?? .ohne
        coachStil = stil
        sprache = Sprache(rawValue: d.string(forKey: "sprache") ?? "") ?? .de
        apiKey = Self.ladeApiKey(d, schluesselbund)
        boardAktiv = d.object(forKey: "boardAktiv") as? Bool ?? false
        zugmarken = !d.bool(forKey: "zugmarkenAus")
        if let raw = d.data(forKey: "boardTrapez"),
           let t = try? JSONDecoder().decode(BoardTrapez.self, from: raw), t != .alterStandard {
            boardTrapez = t
            boardManuell = d.object(forKey: "boardManuell") as? Bool ?? true
        } else {
            boardTrapez = .standard
            boardManuell = false
        }
        boardBezug = d.string(forKey: "boardBezug").map(NSRectFromString)
        rekorder.beiSchluss = { [film] in film.beende() }
        verbindeStellung()
        engineStart = mitEngine ? Planwahl.anfang(d, Daten.plan, uebernommen: nil) : nil
        engineWechselVonFrueher = mitEngine && gewaehlt.wechsel != nil
        status = Daten.plan.comps.isEmpty || !Daten.planErneuert ? L("Bereit", "Ready", sprache) : L("Neue geprüfte Comps geladen, dein alter Meta-Check ist gesichert", "New checked comps loaded, your old meta check is backed up", sprache)
        if let w = gewaehlt.wechsel {
            wechsel = w
            verlassen = [w.anfang, w.von]
        }
    }

    static func ladeApiKey(_ d: UserDefaults, _ bund: Schluesselbund?) -> String {
        guard let alt = d.string(forKey: "customApiKey") else { return bund?.lesen() ?? "" }
        guard let bund else { return alt }
        if alt.isEmpty {
            d.removeObject(forKey: "customApiKey")
            return bund.lesen() ?? ""
        }
        if bund.schreiben(alt) { d.removeObject(forKey: "customApiKey") }
        return alt
    }

    private func speichereApiKey() {
        guard let schluesselbund else { return }
        if schluesselbund.schreiben(apiKey) {
            d.removeObject(forKey: "customApiKey")
        } else {
            status = L("API-Key konnte nicht im Schlüsselbund gespeichert werden.", "The API key could not be saved to the keychain.", sprache)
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
        compFest = runde != nil
        wechsel = nil
        verlassen = []
        compIndex = min(max(0, i), max(0, Daten.plan.comps.count - 1))
        merkeIndex()
        if mitEngine { engineStart = comp.quelle }
        kopiert = false
        phase = runde.map { comp.index(fuer: $0) } ?? 0
        vonHand = false
        if !mitEngine { rat = nil }
        loescheVerkauf()
        coachFehler = nil
        if let h = ocrStand {
            shopTreffer = ShopAbgleich.treffer(im: h, fuer: comp, phaseIndex: phase)
        }
        pruefeStart()
        engineAnstossen()
    }

    var augmentWahl: [AugmentUrteil] { bewerte(augments.angebot) }

    var augmentDieserRunde: GewaehltesAugment? { augments.genommen.last.flatMap { $0.runde == runde?.text ? $0 : nil } }

    private func bewerte(_ karten: [AugmentKarte]) -> [AugmentUrteil] {
        AugmentPlaner.bewerte(karten, runde: runde, comps: Daten.plan.comps, passung: startLage?.passung ?? [], aktuell: compIndex, fest: compFest || !compSuche)
    }

    func merkeAugments(_ r: Runde, _ karten: [AugmentKarte]) {
        var g = augments
        let vorher = g.genommen.count
        let geaendert = g.neu(r, karten) { self.bewerte($0).first?.karte.info }
        if g != augments { augments = g }
        if geaendert { augmentsGeaendert(gewaehlt: g.genommen.count > vorher) }
    }

    private func saeubere(_ r: LiveRat) -> LiveRat {
        let ohne = AugmentPlaner.ohneWiderspruch(Freischalt.saeubere(ItemSperre.saeubere(r, comp, itemLage, sprache), freischaltungen), augments.genommen, Daten.plan.comps, aktuell: compIndex, runde: runde, sprache)
        return Bauart.ohneWiderspruch(ohne, gebaut, Daten.plan.comps, aktuell: compIndex, sprache)
    }

    private var gebaut: [String] { Bauart.gebaut((itemLage?.lager ?? []) + (itemLage?.traeger.flatMap(\.items) ?? []), eigenerStand) }

    private var bauartGesperrt: [Int] { Bauart.gesperrt(gebaut, Daten.plan.comps, aktuell: compIndex) }

    var brettLage: BrettLage? {
        guard let runde, let level = ocrStand?.level ?? rat?.level else { return nil }
        return BrettPlaner.lage(BrettFrage(comp: comp, phaseIndex: phase, runde: runde, level: level, gold: ocrStand?.gold, bestand: BrettPlaner.bestand(itemLage, kopien: einkauf.kopien, brett: brettGedaechtnis.sicher(runde)), figuren: figuren.flatMap { BrettPlaner.frisch($0, runde) } ?? [],
                                           shop: ocrStand?.shopAlle ?? [], gesehen: einkauf.gesehen, items: itemLage, serie: serie))
    }

    var bindung: [StartPassung] {
        StartPlaner.passung(Daten.plan.comps, gekauft: einkauf.gekauft, shop: [], komponenten: StartPlaner.komponenten(itemLage), augments: augments.genommen)
    }

    func pruefePlan(_ r: LiveRat, zaehle: Bool) -> LiveRat {
        guard startLage == nil, let runde else { return r }
        let ziel = pivotZiel(r)
        let bisher = planStimmen
        if zaehle { planStimmen.merke(ziel, runde.text) }
        guard let ziel else { return r }
        let b = bindung
        let noetig = Planbindung.noetig(ziel, jetzt: compIndex, b, festgelegt: compFest, rivale: rivalenWarnung?.rat == .wechseln)
        return bisher.mit(ziel, runde.text) >= noetig ? r : Planbindung.halte(r, jetzt: compIndex, ziel: ziel, b, Daten.plan.comps, sprache, dazu: brettLage?.erlaubt ?? [])
    }

    func klickeAugment(x: Double, y: Double) { augments.klick(x: x, y: y) }

    func augmentWeiter() {
        if augments.weiter() { augmentsGeaendert(gewaehlt: true) }
    }

    private func augmentsGeaendert(gewaehlt: Bool) {
        pruefeStart()
        engineAnstossen()
        guard gewaehlt else { return }
        if wechsel == nil, let l = startLage, !l.festgelegt, let ziel = AugmentPlaner.folge(augments.genommen, Daten.plan.comps, l.passung, aktuell: compIndex),
           !Planbindung.gebunden(compIndex, bindung) || Planbindung.klarBesser(ziel, als: compIndex, bindung) {
            stelleUm(auf: ziel)
            merkeIndex()
        }
        if laeuft, liveAktiv { liveAnalyse(grund: "Augment") }
    }

    private var tafelBereit: Bool {
        tafelAktiv && mitEngine && laeuft && liveAktiv && !einrichten && !boardKalibrieren && stellung.liest && !stellung.imKampf && stellung.leser != nil && fensterRahmen != nil
    }

    private func achteAufRechtsklick() {
        rechtsSchleife?.cancel()
        rechtsSchleife = Task { [weak self] in
            var taste = Klicktaste()
            while !Task.isCancelled {
                guard let self else { return }
                let bereit = tafelBereit
                let klick = taste.neu(unten: CGEventSource.buttonState(.combinedSessionState, button: .right), zahl: CGEventSource.counterForEventType(.combinedSessionState, eventType: .rightMouseDown))
                if klick, bereit, let p = CGEvent(source: nil)?.location { Task { await self.liesTafel(p) } }
                try? await Task.sleep(for: .milliseconds(bereit ? 15 : 100))
            }
        }
    }

    private static let leseversuche = 14, alteTafelAb = 5

    private func liesTafel(_ klick: CGPoint) async {
        guard tafelBereit, let leser = stellung.leser, let r = runde, let f = fensterRahmen, f.width > 0, f.height > 0 else { return }
        let inhalt = SpielFeld.auf(SpielFeld.inhalt(breite: f.width, hoehe: f.height, oben: obenAnteil), in: f)
        let plaetze = GegnerLeser.plaetze(x: (klick.x - inhalt.minX) / inhalt.width * 1920, y: (klick.y - inhalt.minY) / inhalt.height * 1080)
        guard !plaetze.isEmpty else { return }
        klicknummer += 1
        let nummer = klicknummer
        var brett: GegnerBild?
        let brettLauf = Task { [weak self] in
            guard let self, let aufnahme = try? await spielBild(maxBreite: 1920) else { return }
            let feld = bildInhalt(aufnahme)
            brett = await Task.detached(priority: .userInitiated) { leser.lies(aufnahme, inhalt: feld, eigene: true, gegner: false) }.value
        }
        var vorher: TafelFigur?, tafel: TafelFigur?, neu = false
        for versuch in 0..<Self.leseversuche where tafel == nil {
            try? await Task.sleep(for: .milliseconds(versuch == 0 ? 60 : 90))
            guard r == runde, tafelBereit else { return }
            let alte = letzteTafel
            if nummer != klicknummer {
                if let vorher, vorher != alte { (tafel, neu) = (vorher, true) }
                break
            }
            var gelesen: TafelFigur?
            if let aufnahme = try? await spielBild(maxBreite: 1920) {
                let feld = bildInhalt(aufnahme)
                gelesen = await Task.detached(priority: .userInitiated) { leser.tafel(aufnahme, inhalt: feld) }.value
            }
            if let gelesen, gelesen == vorher, versuch >= Self.alteTafelAb || gelesen != alte { (tafel, neu) = (gelesen, gelesen != alte) }
            vorher = gelesen ?? vorher
            if versuch == 1, tafel == nil, nummer == klicknummer, let brett, let ring = Bestand.getroffen(brett, plaetze) {
                gelesenSetzen(ring)
            }
        }
        await brettLauf.value
        guard var bild = brett, bild.phase == .planung || bild.phase == .planungEnde, r == runde else { return }
        var getroffen = Bestand.getroffen(bild, plaetze)
        getroffen?.art = .nichts
        getroffen?.nummer = nummer
        guard let tafel else {
            if nummer == klicknummer, let getroffen { await zeigeGelesen(getroffen) }
            return
        }
        guard getroffen != nil || neu else { return }
        if nummer >= letzteTafelVon { (letzteTafel, letzteTafelVon) = (tafel, nummer) }
        bild = Bestand.ergaenzt(bild, tafel, plaetze)
        let gedacht = bestand.stand
        guard let ort = bestand.bestaetige(bild, tafel, plaetze, r, gekauft: einkauf.gekauft) else {
            if nummer == klicknummer, let getroffen { await zeigeGelesen(getroffen) }
            return
        }
        let war = if let sitz = ort.bank { gedacht?.bank.first { $0.platz == sitz }?.unit } else { gedacht?.brett.first { $0.row == ort.row && $0.col == ort.col }?.unit }
        rekorder.korrektur(r, war: war, ist: tafel.unit, sterne: tafel.sterne, bank: ort.bank != nil)
        _ = merkeBestand(mitKader(bild, r), r)
        await zeigeGelesen(GeleseneFigur(name: Daten.unitOderStart(tafel.unit)?.name ?? tafel.unit, sterne: tafel.sterne, row: ort.row, col: ort.col, bank: ort.bank, nummer: nummer))
    }

    private func gelesenSetzen(_ figur: GeleseneFigur) {
        gelesen = figur
        aktualisiereBoardSichtbarkeit()
    }

    private func zeigeGelesen(_ figur: GeleseneFigur) async {
        gelesenSetzen(figur)
        try? await Task.sleep(for: .seconds(2.5))
        guard gelesen == figur else { return }
        gelesen = nil
        if laeuft { aktualisiereBoardSichtbarkeit() }
    }

    private func achteAufKlick() {
        klickSchleife?.cancel()
        klickSchleife = nil
        guard let f = augmentFlaeche else { return }
        klickSchleife = Task.detached(priority: .userInitiated) { [weak self] in
            while !Task.isCancelled {
                if CGEventSource.buttonState(.combinedSessionState, button: .left), let p = CGEvent(source: nil)?.location {
                    await self?.klickeAugment(x: (p.x - f.minX) / f.width, y: (p.y - f.minY) / f.height)
                }
                try? await Task.sleep(for: .milliseconds(30))
            }
        }
    }

    func pruefeStart() {
        let neu = !mitEngine && StartPlaner.frueh(runde, festgelegt: compFest || !compSuche) && wechsel == nil
            ? StartPlaner.lage(Daten.plan.comps, starter: Wissen.basis.passend(zu: Daten.plan.patch).starter ?? [], gekauft: einkauf.gekauft, shop: ocrStand?.shopAlle ?? [], items: itemLage, festgelegt: compFest || !compSuche ? compIndex : nil, augments: augments.genommen)
            : nil
        if neu != startLage { startLage = neu }
    }

    @discardableResult func uebernimmStart(_ r: LiveRat) -> Bool {
        guard let l = startLage, !l.festgelegt, let ziel = r.start?.comp, Daten.plan.comps.indices.contains(ziel), !AugmentPlaner.gesperrt(augments.genommen, Daten.plan.comps, aktuell: compIndex).contains(ziel), !bauartGesperrt.contains(ziel) else { return false }
        let sicher = StartPlaner.traegt(ziel, l) || startStimme == ziel
        startStimme = ziel
        guard sicher, ziel != compIndex else { return false }
        if Planbindung.gebunden(compIndex, bindung), !Planbindung.klarBesser(ziel, als: compIndex, bindung) { return false }
        stelleUm(auf: ziel)
        merkeIndex()
        return true
    }

    var rivalenWarnung: RivalenWarnung? {
        guard startLage == nil || compFest, var w = Rivalen.warnung(sichtungen, comp: comp, runde: runde, gold: ocrStand?.gold, gewechselt: wechsel != nil) else { return nil }
        w.ziel = AugmentPlaner.ausweg(augments.genommen, Daten.plan.comps, aktuell: compIndex, dazu: bauartGesperrt)
        return w
    }

    func gesichtet(_ s: Sichtung) {
        sichtungen = Rivalen.merke(s, in: sichtungen)
        engineAnstossen()
    }

    private func spaehe() {
        guard liveAktiv, let runde, Rivalen.faellig(runde, comp), anbieterBereit(anbieter) else { return }
        let bisher = gespaeht.flatMap { $0.runde == runde ? $0 : nil }
        guard (bisher?.zahl ?? 0) < 2, bisher.map({ Date().timeIntervalSince($0.zeit) > 15 }) ?? true else { return }
        gespaeht = (runde, (bisher?.zahl ?? 0) + 1, Date())
        let c = comp, a = anbieter, m = modell, k = apiKey, ki = spaeher
        Task {
            guard let bild = try? await spielBild(maxBreite: 2880), let jpeg = await Task.detached(priority: .utility, operation: { Rivalen.bogen(bild, c).flatMap { BildKompressor.zuJpegDaten($0, maxBreite: 1920, qualitaet: 0.8) } }).value,
                  let antwort = try? await ki.sieh(anbieter: a, modell: m, apiKey: k, auftrag: Rivalen.auftrag, text: "Runde \(runde.text). Gesucht: \(Rivalen.kern(c).map(\.name).joined(separator: ", ")).", jpeg: jpeg),
                  let s = Rivalen.lies(antwort, runde: runde, comp: c), c.name == comp.name, let jetzt = self.runde, runde <= jetzt else { return }
            gesichtet(s)
        }
    }

    private func verbindeStellung() {
        stellung.an = stellungAn
        stellung.merken = gegnerMerken
        stellung.chancen = chancenAn
        stellung.live = liveAktiv
        stellung.bestand = mitEngine
        stellung.merkeBestand = { [weak self] bild, r in self?.merkeBestand(bild, r) ?? false }
        stellung.berichtige = { [weak self] bild, r in
            guard let self, mitEngine else { return bild }
            return mitKader(bild, r)
        }
        stellung.beiPrognose = { [weak self] punkte in self?.partien.merkePrognose(punkte) }
        stellung.beiGegner = { [weak self] gegner, r in self?.rekorder.gegner(r, gegner) }
        stellung.spiel = { [weak self] in self?.stellungSpiel ?? StellungSpiel() }
        stellung.aufnahme = { [weak self] in
            guard let self, fensterRahmen != nil, let bild = try? await spielBild(maxBreite: 1920) else { return nil }
            return (bild, bildInhalt(bild))
        }
        stellung.beiAenderung = { [weak self] in
            guard let self else { return }
            objectWillChange.send()
            if laeuft { aktualisiereBoardSichtbarkeit() }
        }
        stellung.beiAusfall = { [weak self] grund in
            guard let self else { return }
            status = StellungTexte.aus(grund, sprache)
        }
    }

    var stellungSpiel: StellungSpiel {
        StellungSpiel(runde: runde, level: ocrStand?.level ?? rat?.level, gold: ocrStand?.gold, hp: hpJetzt, augments: augments.genommen.map(\.info.key), rang: rang)
    }

    private func vergissPartie() {
        compFest = false
        startStimme = nil
        planStimmen = PlanStimmen()
        startLage = nil
        sichtungen = []
        gespaeht = nil
        augments = AugmentGedaechtnis()
        augmentFlaeche = nil
        vergissEngine()
        stellung.neuePartie()
    }

    func pivotUmschalten() {
        guard !mitEngine else { return schalteEnginePivot() }
        if let ziel = rat.flatMap(pivotZiel) {
            wechsle(zu: ziel)
        } else if let w = wechsel {
            verlassen.insert(compIndex)
            verlassen.remove(w.von)
            stelleUm(auf: w.von)
            wechsel = w.von == w.anfang ? nil : Wechsel(anfang: w.anfang, von: w.anfang, zu: w.von, runde: w.runde, zeit: w.zeit)
        } else {
            wechsle(zu: AugmentPlaner.ausweg(augments.genommen, Daten.plan.comps, aktuell: compIndex, dazu: bauartGesperrt))
        }
        rat = nil
        loescheVerkauf()
        coachFehler = nil
    }

    private func pivotZiel(_ r: LiveRat) -> Int? {
        guard r.pivot.empfohlen, let i = r.pivotCompIndex, Daten.plan.comps.indices.contains(i), i != compIndex else { return nil }
        return i
    }

    private func stelleUm(auf ziel: Int) {
        planStimmen = PlanStimmen()
        let ab = Runde.ausPhase(comp.phasen[min(phase, comp.phasen.count - 1)].ab) ?? Runde(stage: 2, round: 1)
        let stand = vonHand ? ab : (runde ?? ab)
        compIndex = ziel
        kopiert = false
        phase = comp.index(fuer: stand)
        if let h = ocrStand {
            shopTreffer = ShopAbgleich.treffer(im: h, fuer: comp, phaseIndex: phase)
        }
    }

    private func wechsle(zu ziel: Int) {
        let von = compIndex
        guard ziel != von else { return }
        verlassen.insert(von)
        stelleUm(auf: ziel)
        let ab = runde?.text ?? comp.phasen[min(phase, comp.phasen.count - 1)].ab
        wechsel = Wechsel(anfang: wechsel?.anfang ?? von, von: von, zu: ziel, runde: ab, zeit: Date())
    }

    @discardableResult func uebernimmPivot(_ r: LiveRat) -> Bool {
        guard let ziel = pivotZiel(r), !verlassen.contains(ziel), let runde else { return false }
        if let w = wechsel, w.stage == runde.stage { return false }
        wechsle(zu: ziel)
        return true
    }

    func merkeSerie(_ neu: Serie?) {
        guard let neu, serieGedaechtnis.gilt(neu, runde) else { return }
        if neu != serie { serie = neu }
        rekorder.serie(neu)
    }

    private func neuePartie() {
        if let w = wechsel, Daten.plan.comps.indices.contains(w.anfang) { compIndex = w.anfang }
        wechsel = nil
        verlassen = []
        verlauf = []
        letzteHp = nil
        einkauf = Einkauf()
        serieGedaechtnis = SerieGedaechtnis()
        brettGedaechtnis = BrettGedaechtnis()
        figuren = nil
        figurenNeu = []
        serie = nil
        gedaechtnis = ItemGedaechtnis()
        rat = nil
        vergissPartie()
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
        if leisten.isEmpty {
            leisteDelegate.zustand = self
            let coach = Fensterlage.coach(auf: f)
            let lageCoach = Fensterlage.obenFest(gespeichert(OverlayTeil.coach.schluessel, coach), gespeichert(OverlayTeil.coach.schluessel, coach).size)
            let raum = NSScreen.screens.first { $0.frame.intersects(lageCoach) }?.frame ?? f
            let plan = gespeichert(OverlayTeil.plan.schluessel, Fensterlage.plan(neben: lageCoach, auf: raum, skala: skala))
            for (teil, lage) in [(OverlayTeil.coach, lageCoach), (.plan, Fensterlage.obenFest(plan, plan.size))] {
                let p = Panel(lage, stil: .resizable)
                p.teil = teil
                p.minSize = NSSize(width: Fensterlage.breiten.lowerBound, height: Fensterlage.hoehen.lowerBound)
                p.maxSize = NSSize(width: Fensterlage.breiten.upperBound, height: Fensterlage.hoehen.upperBound)
                p.contentView = NSHostingView(rootView: OverlayFenster(z: self, teil: teil))
                p.delegate = leisteDelegate
                leisten[teil] = p
                d.set(NSStringFromRect(lage), forKey: teil.schluessel)
            }
            aktualisiereLeisteGroesse()
            aktualisiereInteraktion()
        }
        if boardPanel == nil {
            let s = boardSchirm()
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

    private func oberkanteGlobal(_ s: NSScreen) -> CGRect {
        CGRect(x: s.frame.minX, y: schirm.frame.maxY - s.frame.maxY, width: s.frame.width, height: s.frame.height)
    }

    private func boardSchirm() -> NSScreen {
        if let r = fensterRahmen, let s = NSScreen.screens.first(where: { oberkanteGlobal($0).contains(CGPoint(x: r.midX, y: r.midY)) }) { return s }
        return aktiveBildschirm()
    }

    private func merkeFenster(_ r: CGRect?) {
        guard let r else { return }
        if let alt = fensterRahmen, max(abs(alt.minX - r.minX), abs(alt.minY - r.minY), abs(alt.width - r.width), abs(alt.height - r.height)) < 2 { return }
        if fensterRahmen == nil { objectWillChange.send() }
        fensterRahmen = r
        oben = nil
        obenVersuche = 0
        platziereBoard()
        if boardPanel?.isVisible == true { aktualisiereBoardSichtbarkeit() }
    }

    private func platziereBoard() {
        guard let r = fensterRahmen else { return }
        let s = oberkanteGlobal(boardSchirm())
        let randlos = r.height >= s.height - 1
        let anteil = oben ?? (randlos ? 0 : min(0.1, 28 / max(1, r.height)))
        obenAnteil = anteil
        let fenster = CGRect(x: (r.minX - s.minX) / s.width, y: (r.minY - s.minY) / s.height, width: r.width / s.width, height: r.height / s.height)
        lege(SpielFeld.auf(SpielFeld.inhalt(breite: r.width, hoehe: r.height, oben: anteil), in: fenster), sicher: oben != nil)
    }

    func lege(_ flaeche: CGRect, sicher: Bool) {
        spielFlaeche = flaeche
        guard !boardKalibrieren else { return }
        let automatisch = BoardTrapez.standard.gelegt(auf: flaeche)
        if boardManuell {
            guard sicher else { return }
            if boardTrapez.abstand(zu: automatisch) < 0.02 {
                boardManuell = false
            } else {
                if let alt = boardBezug, alt != flaeche { boardTrapez = boardTrapez.umgezogen(von: alt, nach: flaeche) }
                boardBezug = flaeche
                return
            }
        }
        if boardTrapez != automatisch { boardTrapez = automatisch }
        boardBezug = nil
    }

    private func sucheOberkante() async {
        guard fensterRahmen != nil, oben == nil else { return }
        obenVersuche += 1
        guard obenVersuche < 4 || obenVersuche % 4 == 0 else { return }
        let r = fensterRahmen
        guard let bild = try? await spielBild(), let y = await Task.detached(priority: .utility, operation: { SpielFeld.oberkante(bild) }).value, r == fensterRahmen else { return }
        oben = y
        platziereBoard()
    }

    func boardVonHand() {
        boardManuell = true
        boardBezug = spielFlaeche
    }

    func boardZuruecksetzen() {
        boardManuell = false
        boardBezug = nil
        boardTrapez = BoardTrapez.standard.gelegt(auf: spielFlaeche ?? SpielFeld.vollbild)
    }

    private func loescheVerkauf() {
        bankTask?.cancel()
        bankTask = nil
        bankVorlage = nil
        verkauf = []
        verkaufSichtbar = []
        if boardPanel?.isVisible == true { aktualisiereBoardSichtbarkeit() }
    }

    func setzeVerkauf(_ v: [Verkauf], vorlage: BankStand?) {
        loescheVerkauf()
        guard !v.isEmpty else { return }
        verkauf = v
        guard laeuft, let vorlage else { return }
        bankVorlage = vorlage
        bankTask = Task { await bewacheBank() }
    }

    func zeigeVerkauf(_ stand: BankStand) {
        guard let vorlage = bankVorlage else { return }
        let neu = Set(verkauf.map(\.platz).filter { Bank.unveraendert($0, vorher: vorlage, jetzt: stand) })
        guard neu != verkaufSichtbar else { return }
        verkaufSichtbar = neu
        aktualisiereBoardSichtbarkeit()
    }

    private func bewacheBank() async {
        while !Task.isCancelled, !verkauf.isEmpty {
            var stand: BankStand?
            if let bild = try? await spielBild() {
                let inhalt = bildInhalt(bild)
                stand = await Task.detached(priority: .utility) { Bank.lesen(bild, inhalt: inhalt) }.value
            }
            if Task.isCancelled { return }
            if let stand { zeigeVerkauf(stand) } else if !verkaufSichtbar.isEmpty { verkaufSichtbar = []; aktualisiereBoardSichtbarkeit() }
            try? await Task.sleep(for: .seconds(0.8))
        }
    }

    private func bildInhalt(_ bild: CGImage) -> CGRect {
        SpielFeld.inhalt(breite: Double(bild.width), hoehe: Double(bild.height), oben: obenAnteil)
    }

    func aktualisiereInteraktion() {
        let frei = einrichten || !gesperrt
        for p in leisten.values {
            p.ignoresMouseEvents = !frei
            p.isMovableByWindowBackground = frei
            p.direktZiehbar = frei
        }
    }

    private func zeigeLeisten() {
        leisten[.plan]?.orderFrontRegardless()
        if liveAktiv { leisten[.coach]?.orderFrontRegardless() } else { leisten[.coach]?.orderOut(nil) }
    }

    private func versteckeLeisten() { leisten.values.forEach { $0.orderOut(nil) } }

    private func schirmFuer(_ r: NSRect) -> NSRect {
        (NSScreen.screens.first { $0.frame.contains(NSPoint(x: r.midX, y: r.maxY - 1)) } ?? NSScreen.screens.first { $0.frame.intersects(r) } ?? schirm).frame
    }

    func merkeKlickFlaechen(_ teil: OverlayTeil, _ flaechen: [CGRect]) {
        leisten[teil]?.klickFlaechen = flaechen
    }

    func hoechstens(_ teil: OverlayTeil) -> CGFloat {
        guard let p = leisten[teil] else { return 900 }
        return schirmFuer(gespeichert(teil.schluessel, p.frame)).height
    }

    func passeHoeheAn(_ teil: OverlayTeil, _ hoehe: CGFloat) {
        guard hoehe >= 1, inhaltHoehe[teil] != hoehe else { return }
        inhaltHoehe[teil] = hoehe
        DispatchQueue.main.async { self.richteAus(teil) }
    }

    func aktualisiereLeisteGroesse() { OverlayTeil.allCases.forEach(richteAus) }

    private func richteAus(_ teil: OverlayTeil) {
        guard let p = leisten[teil] else { return }
        let anker = gespeichert(teil.schluessel, p.frame)
        defer { if teil == .coach { richteAus(.plan) } }
        let ziel = Fensterlage.wachsend(anker, breite: schmal ? min(anker.width, 520 * max(1, skala)) : anker.width, hoehe: inhaltHoehe[teil] ?? p.frame.height, auf: schirmFuer(anker))
        let coach = teil == .plan ? leisten[.coach].flatMap { $0.isVisible ? $0.frame : nil } : nil
        let neu = coach.map { Fensterlage.ausweichen(ziel, $0, auf: schirmFuer(anker)) } ?? ziel
        guard neu != p.frame, neu == ziel || NSEvent.pressedMouseButtons == 0 else { return }
        passeGroesseAn = true
        p.setFrame(neu, display: true)
        passeGroesseAn = false
    }

    func pruefeFenster(_ soll: (Bool, String) -> Void) {
        fenster()
        guard let coach = leisten[.coach], let plan = leisten[.plan] else { return soll(false, "Zwei Overlay-Fenster") }
        func setze() {
            for _ in 0..<3 {
                for p in [coach, plan] { p.contentView?.layoutSubtreeIfNeeded() }
                RunLoop.main.run(until: Date().addingTimeInterval(0.1))
            }
        }
        for p in [coach, plan] {
            p.alphaValue = 0
            p.orderFrontRegardless()
        }
        defer { versteckeLeisten() }
        skala = 1.1
        setze()
        let (c, p) = (coach.frame, plan.frame)
        plan.setFrameOrigin(NSPoint(x: p.minX + 90, y: p.minY - 30))
        soll(coach.frame == c && plan.frame.minX == p.minX + 90, "Plan lässt sich allein verschieben")
        skala = 1.6
        setze()
        soll(coach.frame.height > c.height * 1.2 && coach.frame.maxY == c.maxY && coach.frame.width == c.width, "Coach wächst mit der Schrift: \(Int(c.height)) auf \(Int(coach.frame.height))")
        skala = 1.1
        setze()
        soll(coach.frame == c, "Coach schrumpft wieder auf den Inhalt")
        let voll = rat
        rat = LiveRat.parsen(aus: #"{"aktion":"HALTEN","level":8,"gold":46,"hp":38,"kaufen":[],"schritt":"Hold","empfehlung":"Hold your gold.","pivot":{"empfohlen":false,"comp":null,"grund":""}}"#, comps: Daten.plan.comps, dauerMs: 1)
        setze()
        soll(coach.frame.height < c.height && coach.frame.maxY == c.maxY, "Kurze Anweisung, kleines Fenster: \(Int(coach.frame.height))")
        rat = voll
        setzeBreite(coach, 300)
        setze()
        soll(coach.frame.width == 300 && coach.frame.height > c.height && plan.frame.width == p.width, "Breite allein verstellbar, Höhe folgt: \(Int(coach.frame.width)) × \(Int(coach.frame.height))")
        setzeBreite(coach, c.width)
        setze()
        let schirmUnten = schirmFuer(c).minY
        coach.setFrameOrigin(NSPoint(x: c.minX, y: schirmUnten + 10))
        skala = 1.6
        setze()
        soll(coach.frame.minY == schirmUnten && !plan.frame.intersects(coach.frame), "Am unteren Rand weicht das Fenster nach oben aus")
        skala = 1.1
        setze()
        soll(coach.frame.minY == schirmUnten + 10, "Danach steht es wieder an seinem Platz")
        let vorher = [coach.frame, plan.frame]
        schmal = true
        setze()
        soll(coach.frame.height < 90 && plan.frame.height < 90, "Schmaler Modus für beide Fenster")
        schmal = false
        setze()
        soll([coach.frame, plan.frame] == vorher, "Nach dem schmalen Modus wie vorher")
        gesperrt = true
        soll(coach.ignoresMouseEvents && plan.ignoresMouseEvents, "Sperre gilt für beide Fenster")
        gesperrt = false
    }

    func setzeBreite(_ p: Panel, _ breite: CGFloat) {
        p.setFrame(Fensterlage.obenFest(p.frame, NSSize(width: breite, height: p.frame.height)), display: true)
    }

    func sichereLage(_ p: Panel) {
        guard let teil = p.teil, !passeGroesseAn else { return }
        let breite = schmal ? gespeichert(teil.schluessel, p.frame).width : p.frame.width
        let lage = Fensterlage.obenFest(p.frame, NSSize(width: breite, height: p.frame.height))
        d.set(NSStringFromRect(lage), forKey: teil.schluessel)
    }

    private func speichereBoardTrapez() {
        if let data = try? JSONEncoder().encode(boardTrapez) {
            d.set(data, forKey: "boardTrapez")
        }
    }

    func aktualisiereBoardSichtbarkeit() {
        fenster()
        let s = boardSchirm()
        if boardPanel?.frame != s.frame { boardPanel?.setFrame(s.frame, display: true) }
        boardPanel?.ignoresMouseEvents = !boardKalibrieren
        if (laeuft && (brettmarken || !mitEngine && !verkaufSichtbar.isEmpty || !stellungPfeile.isEmpty || gelesen != nil)) || boardKalibrieren {
            boardPanel?.orderFrontRegardless()
            if leisteSichtbar { zeigeLeisten() }
        } else {
            boardPanel?.orderOut(nil)
        }
    }

    func boardKalibrierenUmschalten() {
        fenster()
        boardKalibrieren.toggle()
        if boardKalibrieren {
            boardAktiv = true
            status = L("4 orange Ecken auf die Ecken deines 4×7 TFT-Boards ziehen oder Auto (Vision) klicken", "Drag the 4 orange corners onto the corners of your 4×7 TFT board or click Auto (Vision)", sprache)
        } else {
            speichereBoardTrapez()
            status = L("Board-Position gespeichert (⌃⌥B zum Ein-/Ausblenden)", "Board position saved (⌃⌥B to show/hide)", sprache)
        }
        aktualisiereBoardSichtbarkeit()
    }

    func boardPerVisionErkennen() {
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            status = L("Bildschirmaufnahme in den Systemeinstellungen erlauben.", "Allow screen recording in System Settings.", sprache)
            return
        }
        status = L("Suche 4×7 TFT-Board per Apple Vision…", "Looking for the 4×7 TFT board with Apple Vision…", sprache)
        Task {
            do {
                let inhalt = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
                merkeFenster(SpielFenster.finde(in: inhalt)?.frame)
                let bild = try await spielBild()
                guard fensterRahmen != nil, let y = await Task.detached(operation: { SpielFeld.oberkante(bild) }).value else {
                    status = L("Kein TFT-Board gefunden, deine Kalibrierung bleibt. Im Spiel erneut versuchen.", "No TFT board found, your calibration stays. Try again in game.", sprache)
                    return
                }
                oben = y
                boardManuell = false
                boardKalibrieren = false
                boardAktiv = true
                platziereBoard()
                aktualisiereBoardSichtbarkeit()
                status = L("Board liegt automatisch auf dem Spielfenster", "Board now follows the game window automatically", sprache)
            } catch {
                status = L("Board-Erkennung fehlgeschlagen: \(error.localizedDescription)", "Board detection failed: \(error.localizedDescription)", sprache)
            }
        }
    }

    func aktualisiereMetaMitAgent() {
        guard !metaLaedt else { return }
        metaLaedt = true
        metaStatus = L("Starte Meta-Research-Agent (\(anbieter.titel))…", "Starting meta research agent (\(anbieter.titel))…", sprache)
        let aktAnbieter = anbieter
        let aktModell = metaModell
        let aktRang = rang
        let aktKey = apiKey
        let aktSprache = sprache
        let aktFest = festeComps

        Task {
            defer { metaLaedt = false }
            do {
                let neuerPlan = try await metaAgent.aktualisiereMeta(anbieter: aktAnbieter, modell: aktModell, apiKey: aktKey, sprache: aktSprache, rang: aktRang, fest: aktFest) { msg in
                    Task { @MainActor in if self.metaLaedt { self.metaStatus = msg } }
                }
                let vorher = comp.name, alt = Daten.alterPlan
                try Daten.speichereBenutzerPlan(neuerPlan)
                uebernimmNeuenPlan(vorher: vorher, alt: alt)
                metaStatus = L("Aktualisiert von \(neuerPlan.quelle ?? ""): Patch \(neuerPlan.patch) (\(neuerPlan.comps.count) Comps, Stand \(neuerPlan.stand))", "Updated from \(neuerPlan.quelle ?? ""): patch \(neuerPlan.patch) (\(neuerPlan.comps.count) comps, as of \(neuerPlan.stand))", sprache)
                status = L("Meta aktualisiert (Patch \(neuerPlan.patch))", "Meta updated (patch \(neuerPlan.patch))", sprache)
            } catch {
                metaStatus = fehlerText(error, sprache)
                status = metaStatus
            }
        }
    }

    func schalteFest(_ c: Comp) {
        guard let q = c.quelle else { return }
        if let i = festeComps.firstIndex(of: q) { festeComps.remove(at: i) } else { festeComps.append(q) }
    }

    func beendePartie() {
        stellung.neuePartie()
        partien.beenden()
        rekorder.schliesse()
        rekorder.raeumeAuf(partien.partien, videosFuer: videosFuer)
    }

    func loeschePartie(_ id: String) {
        partien.loesche(id)
        rekorder.loesche(id)
        analysen.loesche(id)
    }

    func bewacheUpdates() async {
        while !Task.isCancelled {
            try? await Task.sleep(for: .seconds(updateGesucht == nil ? 10 : 60))
            guard autoUpdate, !laeuft, !partien.laeuft, !analysen.beschaeftigt, updateGesucht.map({ Date().timeIntervalSince($0) > 30 * 60 }) ?? true else { continue }
            updateGesucht = Date()
            update.suche(vonHand: false)
        }
    }

    func installiereUpdate() {
        do {
            try update.einspielen(neustart: true)
            NSApp.terminate(nil)
        } catch { status = (error as? UpdateFehler)?.text(sprache) ?? fehlerText(error, sprache) }
    }

    func bewacheAnalysen() async {
        while !Task.isCancelled {
            if analyseAktiv, !partien.laeuft, !analysen.beschaeftigt, anbieterBereit(anbieter), let p = analysen.faellig(partien, rekorder, ab: analyseAb) {
                await analysiere(p)
            }
            try? await Task.sleep(for: .seconds(15))
        }
    }

    func analysiere(_ p: Partie) async {
        guard !analysen.beschaeftigt, let m = rekorder.lade(p.id) else { return }
        analysen.laufend = p.id
        defer { analysen.laufend = nil }
        do {
            await film.fertigstellung?.value
            let bilder = await FilmBilder.boegen(m, ordner: film.ordner, bilder: rekorder.bildOrdner) ?? rekorder.bildBogen(m)
            analysen.merke(try await analyseAgent.analysiere(p, m, bilder: bilder, plan: Daten.plan(fuer: p.coach ?? .normal), anbieter: anbieter, apiKey: apiKey, rang: rang))
        } catch {
            analysen.gescheitert(p.id, fehlerText(error, sprache))
        }
    }

    func stelleStandardMetaWiederHer() {
        let vorher = comp.name, alt = Daten.alterPlan
        try? FileManager.default.removeItem(at: Daten.benutzerCompsPfad)
        Daten.neuLaden()
        uebernimmNeuenPlan(vorher: vorher, alt: alt)
        metaStatus = L("Standard-Meta wiederhergestellt (Patch \(Daten.alterPlan.patch))", "Default meta restored (patch \(Daten.alterPlan.patch))", sprache)
        status = metaStatus
    }

    func uebernimmNeuenPlan(vorher: String, alt: Plan) {
        guard mitEngine else { return planGewechselt(vorher: vorher) }
        Planwahl.nachUpdate(d, vorher: alt, neu: Daten.alterPlan)
        planRevision += 1
    }

    private func merkeIndex() {
        engineUebernommen = nil
        Planwahl.merke(d, Daten.plan, engine: mitEngine, index: compIndex)
    }

    private func schaltePlan() {
        let bisher = comp
        let liefCoach = coachLaedt
        brecheCoachAb()
        loescheVerkauf()
        Daten.waehle(coachStil)
        let behalten = (engineHud, xpGedaechtnis, hpGedaechtnis), warFest = compFest
        vergissEngine()
        (engineHud, xpGedaechtnis, hpGedaechtnis) = behalten
        compIndex = Planwahl.umschalten(d, bisher: bisher, neu: Daten.plan, engine: mitEngine)
        engineUebernommen = mitEngine && comp.quelle == bisher.quelle ? bisher.quelle : nil
        engineStart = mitEngine ? Planwahl.anfang(d, Daten.plan, uebernommen: engineUebernommen) : nil
        wechsel = nil
        verlassen = []
        planStimmen = PlanStimmen()
        startLage = nil
        startStimme = nil
        compFest = warFest && comp.quelle == bisher.quelle
        sichtungen = []
        rat = nil
        coachFehler = nil
        vonHand = false
        phase = runde.map { comp.index(fuer: $0) } ?? 0
        kopiert = false
        shopTreffer = ocrStand.map { ShopAbgleich.treffer(im: $0, fuer: comp, phaseIndex: phase) } ?? []
        planRevision += 1
        pruefeStart()
        engineAnstossen()
        if liefCoach && liveAktiv && laeuft { liveAnalyse(grund: "Coach") }
    }

    private func planGewechselt(vorher: String) {
        let liefCoach = coachLaedt
        brecheCoachAb()
        wechsel = nil
        verlassen = []
        compIndex = Daten.plan.comps.firstIndex { $0.name == vorher } ?? min(compIndex, max(0, Daten.plan.comps.count - 1))
        merkeIndex()
        vonHand = false
        phase = runde.map { comp.index(fuer: $0) } ?? 0
        rat = nil
        kopiert = false
        shopTreffer = ocrStand.map { ShopAbgleich.treffer(im: $0, fuer: comp, phaseIndex: phase) } ?? []
        planRevision += 1
        loescheVerkauf()
        if liefCoach && liveAktiv { liveAnalyse(grund: "Meta") } else { waermeCoachVor() }
    }

    private func brecheCoachAb() {
        coachLauf += 1
        coachTask?.cancel()
        coachTask = nil
        coachLaedt = false
        teilRat = nil
        sofortTipp = nil
    }

    private func waermeCoachVor() {
        guard laeuft, liveAktiv, anbieter == .claude else { return }
        let m = modell, p = Daten.plan, s = sprache, g = rang, t = coachStil
        if t == .engine {
            let system = mitSystem(), coach = mitCoach
            Task { await coach.waermeMitspieler(modell: m, system: system) }
            return
        }
        Task { await coach.vorwaermen(modell: m, plan: p, sprache: s, rang: g, stil: t) }
    }

    func start() {
        if let w = wechsel, !w.gilt(comps: Daten.plan.comps.count) { neuePartie() }
        if update.beschaeftigt { update.unterbrich(); updateGesucht = nil }
        fenster()
        runde = nil
        vonHand = false
        phase = 0
        rat = nil
        shopTreffer = []
        ocrStand = nil
        hudAlteRunde = nil
        coachFehler = nil
        verlauf = []
        letzteHp = nil
        einkauf = Einkauf()
        serieGedaechtnis = SerieGedaechtnis()
        brettGedaechtnis = BrettGedaechtnis()
        figuren = nil
        figurenNeu = []
        serie = nil
        gedaechtnis = ItemGedaechtnis()
        vergissPartie()
        engineStart = mitEngine ? Planwahl.anfang(d, Daten.plan, uebernommen: engineUebernommen) : nil
        loescheVerkauf()
        laeuft = true
        zeigeLeisten()
        aktualisiereBoardSichtbarkeit()
        if CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() {
            status = liveAktiv
                ? L("Suche Runde & Shop (Live-Coach aktiv)", "Looking for round & shop (live coach active)", sprache)
                : L("Suche die Rundenanzeige", "Looking for the round display", sprache)
            waermeCoachVor()
            schleife?.cancel()
            schleife = Task { await lesen() }
            partienSchleife?.cancel()
            partienSchleife = Task { await verfolgePartie() }
            achteAufRechtsklick()
        } else {
            status = L("Bildschirmaufnahme in den Systemeinstellungen erlauben, dann App neu starten. Tasten gehen auch so.", "Allow screen recording in System Settings, then restart the app. Hotkeys work either way.", sprache)
        }
    }

    func stopp() {
        if einrichten { einrichtenUmschalten() }
        if boardKalibrieren { boardKalibrierenUmschalten() }
        schleife?.cancel()
        schleife = nil
        stellung.neuePartie()
        augmentFlaeche = nil
        partienSchleife?.cancel()
        partienSchleife = nil
        rechtsSchleife?.cancel()
        rechtsSchleife = nil
        gelesen = nil
        beendePartie()
        brecheCoachAb()
        engineRechner?.vergiss()
        loescheVerkauf()
        Task {
            await coach.abbrechen()
            await coach.kaltstellen()
        }
        vergissMitspieler()
        versteckeLeisten()
        boardPanel?.orderOut(nil)
        laeuft = false
        status = L("Bereit", "Ready", sprache)
    }

    func einrichtenUmschalten() {
        fenster()
        einrichten.toggle()
        aktualisiereInteraktion()
        if einrichten {
            zeigeLeisten()
            rahmen?.orderFrontRegardless()
            status = L("Orangen Rahmen um die Rundenanzeige ziehen, dann Fertig", "Drag the orange frame around the round display, then Done", sprache)
        } else {
            rahmen?.orderOut(nil)
            if let r = rahmen { d.set(NSStringFromRect(r.frame), forKey: "rahmen") }
            if !laeuft { versteckeLeisten() }
            status = laeuft ? L("Suche die Rundenanzeige", "Looking for the round display", sprache) : L("Lage gespeichert", "Position saved", sprache)
        }
    }

    private func lesen() async {
        var b = Bestaetigung()
        while !Task.isCancelled {
            var pause = 1.5
            if !einrichten {
                do {
                    let bild = try await ausschnitt()
                    let gelesen = await rundenLeser.lies(bild, leseRunde)
                    if Task.isCancelled { return }
                    let sicher = b.neu(gelesen), wechselt = sicher != nil && sicher != runde
                    pause = b.pause(nach: runde, bestaetigt: wechselt)
                    if let r = sicher, wechselt {
                        uebernehme(r)
                        if liveAktiv && autoBeiRunde {
                            liveAnalyse(grund: L("Runde \(r.text)", "Round \(r.text)", sprache), verzoegerungSek: 1.0)
                        }
                    }

                    if liveAktiv, let ar = runde, AugmentLeser.istRunde(ar) || !augments.angebot.isEmpty {
                        let (feld, flaeche) = try await ausschnitt(AugmentLeser.feld, maxBreite: 1800, maxHoehe: 900)
                        let karten = await Task.detached(priority: .userInitiated) { AugmentLeser.lies(HudScanner.zeilen(feld)) }.value
                        if Task.isCancelled { return }
                        merkeAugments(ar, karten)
                        augmentFlaeche = augments.angebot.isEmpty ? nil : flaeche
                        if !karten.isEmpty { pause = 0.5 }
                    }

                    if liveAktiv {
                        let shopBild = try await shopStreifen()
                        let hud = await shopLeser.lies(shopBild, HudScanner.lese)
                        let neueSerie = (hud.level == nil && hud.gold == nil) || Date().timeIntervalSince(serieGeprueft) < 5 ? nil : await Task.detached(priority: .utility) { SerieLeser.lies(shopBild, teil: SerieLeser.streifen) }.value
                        if Task.isCancelled { return }
                        if let neueSerie { merkeSerie(neueSerie); serieGeprueft = Date() }
                        einkauf.neu(hud.shopAlle)
                        rekorder.hud(hud)
                        merkeRatShop(hud.shopAlle)
                        if ocrStand != hud { ocrStand = hud }
                        liesEngineHud(hud)
                        if gelesen == runde { hudAlteRunde = hud }
                        let treffer = ShopAbgleich.treffer(im: hud, fuer: comp, phaseIndex: phase)
                        if shopTreffer != treffer { shopTreffer = treffer }
                        pruefeStart()
                    } else if brettmarken {
                        merkeFenster(try await quelle.hole().spiel?.frame)
                    }
                    await sucheOberkante()
                } catch {
                    if Task.isCancelled { return }
                    quelle.vergiss()
                    status = L("Kein Zugriff auf den Bildschirm. Weiterschalten geht per Taste.", "No access to the screen. You can still switch phases by hotkey.", sprache)
                }
            }
            try? await Task.sleep(for: .seconds(pause))
        }
    }

    private func verfolgePartie() async {
        var letzte: Runde?
        var fehltSeit: Date?
        while !Task.isCancelled {
            try? await Task.sleep(for: .seconds(4))
            if Task.isCancelled { return }
            if let r = runde, r != letzte {
                letzte = r
                partien.neueRunde(r, comp: comp, patch: Daten.plan.patch, level: ocrStand?.level, hp: hpJetzt, stil: coachStil)
            }
            rekorder.verbinde(partien.aktive)
            guard partien.laeuft else { continue }
            guard let bild = try? await spielBild(maxBreite: 1920), !Bildpruefung.schwarz(bild) else {
                if Task.isCancelled { return }
                if fehltSeit == nil { fehltSeit = Date() }
                if let f = fehltSeit, Date().timeIntervalSince(f) > 180 { beendePartie(); fehltSeit = nil }
                continue
            }
            if Task.isCancelled { return }
            fehltSeit = nil
            partien.gesehen()
            let rundeImBild = runde
            if videoAktiv, rekorder.id != nil, let spiel = try? await quelle.hole().spiel {
                Task { if let t = await film.pflege(spiel, sprache: sprache) { rekorder.film(t) } }
            }
            let items = await liesItems(bild)
            if let items { rekorder.kampf(items.kampf, runde: rundeImBild) }
            if items?.kampf == true, rundeImBild == runde { spaehe() }
            let imSpiel = items?.imSpiel
            if Task.isCancelled { return }
            if let items, items.imSpiel, rundeImBild == runde { rekorder.bild(bild, runde: rundeImBild, kampf: items.kampf) }
            let gezeigt = comp
            let suchePlatz = (partien.aktive?.stage ?? 0) >= 3 && platzTakt.faellig(imSpiel: imSpiel, erwartet: partien.platzErwartet)
            let platz = suchePlatz ? await Task.detached(priority: .utility) { PlatzLeser.lesen(bild) }.value : nil
            if Task.isCancelled { return }
            if platz == nil, partien.bildFaellig(gezeigt), let jpg = await Task.detached(priority: .utility, operation: { PartienSpeicher.jpg(bild) }).value {
                if Task.isCancelled { return }
                partien.merkeBild(jpg, comp: gezeigt)
            }
            partien.gelesen(platz: platz) { PartienSpeicher.jpg(bild) }
            if !partien.laeuft { stellung.ende(); rekorder.schliesse(); rekorder.raeumeAuf(partien.partien, videosFuer: videosFuer) }
        }
    }

    @discardableResult private func liesItems(_ bild: CGImage, _ vorrang: TaskPriority = .utility) async -> ItemStand? {
        guard fensterRahmen != nil else { return nil }
        let inhalt = bildInhalt(bild)
        let gelesenIn = runde
        async let tafel = Task.detached(priority: vorrang, operation: { gelesenIn == nil ? nil : TraitLeser.lies(bild, inhalt: inhalt) }).value
        let s = await Task.detached(priority: vorrang, operation: { ItemLeser.lesen(bild, inhalt: inhalt) }).value
        let traits = await tafel
        if let s { merkeItems(s); rekorder.items(itemLage) }
        if let s, let traits, let gelesenIn, gelesenIn == runde { merkeBrett(traits, eigen: s.imSpiel && !s.kampf) }
        return s
    }

    func merkeBrett(_ lesung: TraitLesung, eigen: Bool, zeit: Double = Date().timeIntervalSinceReferenceDate) {
        guard let runde, let level = ocrStand?.level ?? rat?.level else { return }
        let embleme = BrettLoeser.embleme((itemLage?.traeger ?? []).filter { $0.bankplatz == nil }.map(\.items), TraitLeser.embleme)
        let wissen = BrettWissen(kopien: einkauf.kopien, traeger: (itemLage?.traeger ?? []).filter(\.sicher).compactMap(\.unit), gesehen: einkauf.gesehen, embleme: embleme)
        let zahl = figuren.flatMap { $0.runde == runde ? min($0.sterne.count, level + 1) : nil }.flatMap { $0 >= level - 2 ? $0 : nil }
        brettGedaechtnis.neu(lesung, level: level, runde: runde, zeit: zeit, eigen: eigen, wissen: wissen, buch: Traits.buch, kosten: StrategieBasis.basis.units.mapValues(\.kosten), figuren: zahl)
        engineAnstossen()
    }

    func merkeItems(_ s: ItemStand) {
        gedaechtnis.neu(s, comp: comp, phaseIndex: phase)
        merkeFiguren(s)
        engineAnstossen()
    }

    private func merkeFiguren(_ s: ItemStand, sofort: Bool = false) {
        guard let runde, s.imSpiel, !s.kampf, s.brett.count >= 3 else { return }
        let sterne = s.brett.map(\.sterne).sorted()
        if sofort || sterne == figurenNeu, figuren != FigurenStand(sterne: sterne, runde: runde) {
            objectWillChange.send()
            figuren = FigurenStand(sterne: sterne, runde: runde)
        }
        figurenNeu = sterne
    }

    func uebernehme(_ r: Runde) {
        if r != runde { loescheVerkauf() }
        let vorher = max(runde?.stage ?? 0, wechsel?.stage ?? 0)
        if (r.stage == 1 && vorher > 1) || (r.stage == 2 && vorher >= 4) { neuePartie() }
        if r != runde {
            engineHud.neueRunde()
            hpTakt.neueRunde()
            engineStand.neueRunde()
            kopienRundenStart = einkauf.kopien
            if mitEngine { vonHand = false }
        }
        runde = r
        stellung.runde(r)
        if laeuft { stellung.partie(true) }
        rekorder.neueRunde(r, comp: comp)
        let neu = comp.index(fuer: r)
        if !vonHand { phase = neu }
        pruefeStart()
        status = L("Runde \(r.text) erkannt", "Round \(r.text) detected", sprache)
    }

    func liveAnalyse(grund: String, verzoegerungSek: Double = 0) {
        guard liveAktiv else { return }
        if !laeuft {
            fenster()
            zeigeLeisten()
        }
        guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
            coachFehler = L("Bildschirmaufnahme in Systemeinstellungen erlauben.", "Allow screen recording in System Settings.", sprache)
            status = coachFehler!
            return
        }

        brecheCoachAb()
        guard !mitEngine else { return frageEngineKi(grund, verzoegerungSek) }
        let lauf = coachLauf
        coachFehler = nil
        coachLaedt = true
        status = L("Live-Coach (\(anbieter.kurz)) prüft (\(grund))…", "Live coach (\(anbieter.kurz)) is checking (\(grund))…", sprache)
        zeigeSofortTipp()

        let zielComp = compIndex
        coachTask = Task {
            if verzoegerungSek > 0 {
                await warteAufShop(hoechstens: verzoegerungSek)
            }
            guard lauf == coachLauf else { return }
            defer {
                if lauf == coachLauf {
                    coachLaedt = false
                    teilRat = nil
                    sofortTipp = nil
                    waermeCoachVor()
                }
            }
            do {
                let bild = try await spielBild(maxBreite: 3840)
                let inhalt = bildInhalt(bild)
                let bank = fensterRahmen == nil ? nil : await Task.detached(priority: .userInitiated) { Bank.aufnahme(bild, inhalt: inhalt) }.value
                async let serieGelesen = Task.detached(priority: .userInitiated) { SerieLeser.lies(bild) }.value
                let gelesen = await liesItems(bild, .userInitiated)
                guard lauf == coachLauf, compIndex == zielComp else { return }
                let gefragt = gedaechtnis.fraglich
                let neueSerie = await serieGelesen
                guard lauf == coachLauf, compIndex == zielComp else { return }
                if ocrStand != nil { merkeSerie(neueSerie) }
                if let gelesen { merkeFiguren(gelesen, sofort: true) }
                ratShop = Set(ocrStand?.shopAlle ?? [])
                ratShopOffen = true
                let anfrage = CoachAnfrage(
                    bild: bild,
                    aktiveCompIndex: zielComp,
                    aktivePhaseIndex: phase,
                    erkannteRunde: runde,
                    hudHinweis: ocrStand,
                    verlauf: verlauf,
                    anbieter: anbieter,
                    modell: modell,
                    apiKey: apiKey,
                    sprache: sprache,
                    hp: letzteHp,
                    letzterRat: rat,
                    rang: rang,
                    bank: bank,
                    gekauft: einkauf.gekauft,
                    fehlt: fehlt,
                    gesperrt: freischaltungen,
                    serie: serie,
                    wechsel: wechsel,
                    itemLage: itemLage,
                    gefragt: gefragt,
                    traegerBogen: ItemLeser.bogen(bild, inhalt: inhalt, fuer: gefragt),
                    start: startLage,
                    rivalen: rivalenWarnung,
                    augments: augments.genommen,
                    augmentWahl: augmentWahl,
                    bindung: bindung,
                    stil: coachStil,
                    brett: brettLage
                )
                var ergebnis = try await coach.analysiere(anfrage) { teil in
                    Task { @MainActor in
                        guard lauf == self.coachLauf, self.coachLaedt, self.compIndex == zielComp else { return }
                        var teil = self.pruefePlan(self.saeubere(teil), zaehle: false)
                        teil.shopVorher = self.ratShop
                        self.teilRat = teil
                    }
                }
                guard lauf == coachLauf, compIndex == zielComp else { return }
                ergebnis = pruefePlan(saeubere(ergebnis), zaehle: true)
                ergebnis.gekauftVorher = anfrage.gekauft
                ergebnis.shopVorher = ratShop
                sofortTipp = nil
                rat = ergebnis
                teilRat = nil
                if !ergebnis.traeger.isEmpty { gedaechtnis.benannt(gefragt, ergebnis.traeger) }
                coachFehler = nil
                if let bank {
                    let schutz = ClaudeCoach.schutz(comp: comp, phase: anfrage.aktivePhaseIndex, rat: ergebnis, comps: Daten.plan.comps).union(anfrage.start.map { StartPlaner.schutz($0, comps: Daten.plan.comps) } ?? []).union(Freischalt.schutz(anfrage.gesperrt)).union(anfrage.brett?.schutz ?? [])
                    setzeVerkauf(Bank.pruefe(ergebnis.verkaufen, bank: ergebnis.bank, gekauft: anfrage.gekauft, geschuetzt: schutz, stand: bank.stand), vorlage: bank.stand)
                }
                letzteHp = ergebnis.hp ?? letzteHp

                if runde == nil, let rText = ergebnis.runde, let rParsed = Runde.lesen(rText) {
                    uebernehme(rParsed)
                }

                let gewechselt = startLage == nil ? uebernimmPivot(ergebnis) : uebernimmStart(ergebnis)
                rekorder.rat(ergebnis, runde: anfrage.erkannteRunde, comp: comp)
                let kurz = "\(ergebnis.runde ?? anfrage.erkannteRunde?.text ?? "?") (\(ergebnis.standKurz ?? "-")) -> \(ergebnis.aktion.titel)\(gewechselt ? " auf \(comp.name)" : "")"
                verlauf.append(kurz)
                if verlauf.count > 3 { verlauf.removeFirst(verlauf.count - 3) }

                let zeit = ergebnis.dauerMs.map { String(format: " in %.1fs", Double($0) / 1000) } ?? ""
                status = L("Live-Coach: ", "Live coach: ", sprache) + ergebnis.aktion.titel(fuer: sprache) + zeit
            } catch is CancellationError {
                return
            } catch {
                guard lauf == coachLauf else { return }
                coachFehler = fehlerText(error, sprache)
                status = coachFehler!
            }
        }
    }

    private func warteAufShop(hoechstens sek: Double) async {
        let ende = Date().addingTimeInterval(sek), alt = hudAlteRunde
        var vorher = ocrStand
        while true {
            let rest = ende.timeIntervalSinceNow
            guard rest > 0.02 else { return }
            try? await Task.sleep(for: .seconds(min(0.2, rest)))
            guard !Task.isCancelled else { return }
            guard alt != nil, ende.timeIntervalSinceNow > 0.1, let bild = try? await shopStreifen() else { continue }
            let hud = await shopLeser.lies(bild, HudScanner.lese)
            if hud.steht(vorher: vorher, alteRunde: alt) {
                if !Task.isCancelled, ocrStand != hud { ocrStand = hud }
                return
            }
            vorher = hud
        }
    }

    private func zeigeSofortTipp() {
        if let alt = rat?.runde, alt == runde?.text { return }
        guard let runde else { return }
        let lage = SpielLage(runde: runde, level: ocrStand?.level, gold: ocrStand?.gold, hp: letzteHp, comp: comp, rang: rang, serie: serie)
        sofortTipp = Wissen.sofortRegel(lage, aus: Wissen.basis(fuer: coachStil).passend(zu: Daten.plan.patch))?.text(sprache)
    }

    private func spielBild(maxBreite: Double = 1440) async throws -> CGImage {
        let (inhalt, spiel) = try await quelle.hole()
        if let spiel {
            merkeFenster(spiel.frame)
            do { return try await SpielFenster.bild(von: spiel, maxBreite: maxBreite) } catch { quelle.vergiss(); throw error }
        }
        if let r = rahmen?.frame {
            let punkt = CGPoint(x: r.midX, y: schirm.frame.maxY - r.midY)
            if let kandidat = SpielFenster.vorderstes(unter: punkt, in: inhalt) {
                let bild = try await SpielFenster.bild(von: kandidat, maxBreite: maxBreite)
                if await Task.detached(operation: { SpielFenster.zeigtRunde(bild) }).value {
                    merkeFenster(kandidat.frame)
                    return bild
                }
            }
        }
        throw CoachFehler.spielNichtGefunden
    }

    private func aktivesDisplay() async throws -> (NSScreen, SCWindow?, SCContentFilter) {
        let s = aktiveBildschirm()
        let id = s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as! CGDirectDisplayID
        let (inhalt, spiel) = try await quelle.hole()
        guard let display = inhalt.displays.first(where: { $0.displayID == id }) else { throw CocoaError(.featureUnsupported) }
        let eigene = inhalt.applications.filter { $0.processID == getpid() }
        let filter = SCContentFilter(display: display, excludingApplications: eigene, exceptingWindows: [])
        return (s, spiel, filter)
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
        try await ausschnitt(SerieLeser.streifen, maxBreite: 1800, maxHoehe: 600).0
    }

    private func ausschnitt(_ teil: CGRect, maxBreite: Double, maxHoehe: Double) async throws -> (CGImage, CGRect) {
        let (s, spielfenster, filter) = try await aktivesDisplay()
        let k = SCStreamConfiguration()
        let voll = CGRect(origin: .zero, size: s.frame.size)
        let versatz = CGPoint(x: s.frame.minX, y: schirm.frame.maxY - s.frame.maxY)
        merkeFenster(spielfenster?.frame)
        let spiel = spielfenster?.frame.offsetBy(dx: -versatz.x, dy: -versatz.y).intersection(voll)
        let flaeche = spiel.flatMap { $0.width >= 500 && $0.height >= 300 ? $0 : nil } ?? voll
        let w = flaeche.width * teil.width, h = flaeche.height * teil.height
        k.sourceRect = CGRect(x: flaeche.minX + flaeche.width * teil.minX, y: flaeche.minY + flaeche.height * teil.minY, width: w, height: h)
        k.width = Int(min(maxBreite, w * 1.5))
        k.height = Int(min(maxHoehe, h * 1.5))
        k.showsCursor = false
        return (try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: k), flaeche.offsetBy(dx: versatz.x, dy: versatz.y))
    }

    func taste(_ id: UInt32) {
        switch id {
        case 1: vonHand = true; phase = min(phase + 1, comp.phasen.count - 1)
        case 2: vonHand = true; phase = max(phase - 1, 0)
        case 3: vonHand = false; if let r = runde { phase = comp.index(fuer: r) }
        case 4: schmal.toggle()
        case 6: pivotUmschalten()
        case 7: liveAnalyse(grund: L("Manuell", "Manual", sprache))
        case 8: gesperrt.toggle(); status = gesperrt ? L("Overlay gesperrt (klickdurchlässig)", "Overlay locked (click-through)", sprache) : L("Overlay frei verschieb- & skalierbar", "Overlay can be moved & resized", sprache)
        case 10: augmentWeiter()
        case 9:
            brettmarken.toggle()
            status = mitEngine
                ? brettmarken ? L("Marken im Spiel an (⌃⌥B)", "Marks in the game on (⌃⌥B)", sprache) : L("Marken im Spiel aus (⌃⌥B)", "Marks in the game off (⌃⌥B)", sprache)
                : brettmarken ? L("4×7 Board-Hex-Overlay aktiv (⌃⌥B)", "4×7 board hex overlay on (⌃⌥B)", sprache) : L("4×7 Board-Hex-Overlay ausgeblendet", "4×7 board hex overlay hidden", sprache)
        default:
            guard laeuft else { return }
            leisteSichtbar ? versteckeLeisten() : zeigeLeisten()
        }
    }
}

extension Zustand {
    var engineKiFehler: String? { mitEngine ? engineStand.fehler : nil }
    var engineFehlt: Bool { mitEngine && engineGeladen && engineRechner == nil }
    var hpJetzt: Int? { mitEngine ? hpGedaechtnis.wert ?? letzteHp : letzteHp }
    private var engineFest: Bool { compFest || !compSuche }

    private func ladeRechner() -> EngineRechner? {
        if engineGeladen { return engineRechner }
        engineGeladen = true
        engineKern = Engine(ordner: Daten.ordner)
        engineTexte = engineKern.flatMap { EngineTexte(ordner: Daten.ordner, buch: $0.buch) }
        if let engineKern, engineTexte != nil { engineRechner = EngineRechner(engineKern) }
        return engineRechner
    }

    var eigenerStand: EigenerStand? { mitEngine ? bestand.gueltig(runde) : nil }

    var zugplan: Zugplan? {
        guard let frage = zugfrage() else { return nil }
        if let m = zugMerker, m.frage == frage { return m.plan }
        let plan = ZugPlaner.baue(frage)
        zugMerker = (frage, plan)
        return plan
    }

    private func zugfrage() -> ZugFrage? {
        guard mitEngine, liveAktiv, !vonHand, let rat = engineStand.rechnung, let lage = engineStand.lage, let runde, lage.runde == runde else { return nil }
        let itemStand = itemRat, zu = freischaltungen
        return ZugFrage(rat: rat, level: lage.level, gold: lage.gold, runde: runde, shop: lage.shop, stueck: lage.stueck, comp: comp.fuer(sprache), compIndex: compIndex,
                        phaseIndex: phase, stand: eigenerStand, brettSicher: brettKenntnis?.sicher ?? [], lager: itemLage?.lager ?? [], naechstes: itemStand?.schritte.first,
                        hinweis: zughinweis, hp: lage.hp, mitItemRat: itemStand != nil, schutz: verkaufsschutz(rat, runde, zu), gesperrt: Set(zu.map(\.unit.bild)), mit: aktuellerMitZug)
    }

    private func verkaufsschutz(_ rat: VerlaufRat, _ r: Runde, _ zu: [FreischaltTipp]) -> Set<String> {
        var schutz = Freischalt.schutz(zu).union(gekauftRunde)
        if rat.offen, r.stage <= 3 {
            for k in rat.kompass {
                if let c = Daten.plan.comps.first(where: { $0.quelle == k.comp }), !c.phasen.isEmpty { schutz.formUnion(c.phasen[c.index(fuer: r)].board.map(\.bild)) }
            }
        }
        return schutz
    }

    private func notiereZug() {
        guard mitEngine, let runde, let plan = zugplan, plan.warten == nil, plan.runde == runde, let rat = engineStand.rechnung, let lage = engineStand.lage else { return }
        rekorder.zug(runde, plan, anteil: rat.anteil, lage, lager: itemLage?.lager ?? [], augments: augments.genommen.map(\.info.key))
    }

    private var aktuellerMitZug: MitZug? {
        guard let m = mitZug, let runde, (0...1).contains(Engine.zeit(runde) - Engine.zeit(m.runde)) else { return nil }
        return m
    }

    private func mitSystem() -> String { Mitspieler.system(sprache) }

    private func vergissMitspieler() {
        mitNr += 1
        mitTask?.cancel()
        mitTask = nil
        (mitZug, mitSchluessel) = (nil, nil)
        let alt = mitCoach
        mitCoach = ClaudeCoach()
        Task {
            await alt.abbrechen()
            await alt.kaltstellen()
        }
    }

    private func frageMitspieler() {
        guard mitEngine, laeuft, liveAktiv, !vonHand, mitTask == nil, anbieterBereit(anbieter), let kern = engineKern,
              let erste = zugfrage(), let vorab = erste.stand, Bestand.verlaesslich(vorab), Mitspieler.schluessel(erste) != mitSchluessel,
              mitFragen.runde != erste.runde || mitFragen.zahl < Mitspieler.jeRunde else { return }
        mitNr += 1
        let nr = mitNr, dienst = anbieter, m = modell, schluessel = apiKey, system = mitSystem(), coach = mitCoach
        mitTask = Task {
            var weiter = false
            do {
                try await Task.sleep(for: Self.mitRuhe)
                if nr == mitNr, let frage = zugfrage(), let stand = frage.stand, Bestand.verlaesslich(stand), let lage = engineStand.lage {
                    mitSchluessel = Mitspieler.schluessel(frage)
                    mitFragen = (frage.runde, mitFragen.runde == frage.runde ? mitFragen.zahl + 1 : 1)
                    status = L("KI spielt mit…", "AI is playing along…", sprache)
                    var ohne = frage
                    ohne.mit = nil
                    let text = Mitspieler.lage(frage, lage, ZugPlaner.baue(ohne), kern, zusatz: mitZusatz(), letzter: mitZug)
                    let antwort = try await coach.frageMitspieler(anbieter: dienst, modell: m, apiKey: schluessel, system: system, lage: text)
                    weiter = true
                    if nr == mitNr, let zug = Mitspieler.lies(antwort, frage.runde, frage.lager) {
                        mitZug = zug
                        rekorder.mitspieler(frage.runde, zug)
                        notiereZug()
                        status = L("KI hat den nächsten Zug geplant", "AI planned the next move", sprache)
                        objectWillChange.send()
                        if laeuft { aktualisiereBoardSichtbarkeit() }
                    }
                }
            } catch is CancellationError {
            } catch {
                if nr == mitNr { engineStand.gescheitert(fehlerText(error, sprache)) }
            }
            if nr == mitNr {
                mitTask = nil
                if weiter { frageMitspieler() }
            }
        }
    }

    private func mitZusatz() -> [String] {
        var aus: [String] = []
        if !augments.genommen.isEmpty { aus.append("AUGMENTS: " + augments.genommen.map(\.info.name).joined(separator: ", ")) }
        if partien.laeuft, let top4 = prognose?.top4 { aus.append("CHANCE AUF TOP 4: \(Int((100 * top4).rounded(.toNearestOrEven)))%") }
        if let rivalen = rivalenWarnung { aus.append("RIVALEN: " + rivalen.titel(.de)) }
        for tipp in freischaltungen.prefix(2) { aus.append("NOCH GESPERRT: \(tipp.unit.name), \(tipp.text(.de))") }
        return aus
    }

    private var vorDemSpiel: Bool { runde == nil && !vonHand && fensterRahmen == nil }

    var brettansicht: Zugplan? {
        if mitEngine {
            guard zugmarken, var plan = zuganzeige else { return nil }
            if plan.warten != nil && vorDemSpiel { plan.stellen = ZugPlaner.zielfelder(comp.fuer(sprache).aktuelleAufstellung(phaseIndex: comp.phasen.count - 1)) }
            return plan
        }
        let felder = boardAktiv ? ZugPlaner.zielfelder(aktuelleBoardPlaetze) : []
        let marken = verkauf.filter { verkaufSichtbar.contains($0.platz) }
        return felder.isEmpty && marken.isEmpty ? nil : ZugPlaner.zielbild(felder, marken)
    }

    var zuganzeige: Zugplan? {
        guard mitEngine else { return nil }
        if let plan = zugplan { return plan }
        let c = comp.fuer(sprache)
        let aktuell = c.phasen[min(max(phase, 0), c.phasen.count - 1)]
        let stand = eigenerStand
        let jetzt = (vonHand ? Runde.lesen(aktuell.ab) : nil) ?? runde ?? Runde(stage: 2, round: 1)
        let warten = engineFehlt ? ZugWarten(titel: "Engine", text: L("Daten fehlen, bitte neu installieren", "Data missing, please reinstall", sprache))
            : vonHand ? ZugWarten(titel: aktuell.ab, text: uebersetzeAktion(aktuell.aktion, sprache))
            : runde == nil || !liveAktiv ? ZugWarten(titel: "Engine", text: L("wartet auf dein Spiel", "waiting for your game", sprache))
            : ZugWarten(titel: jetzt.text, text: L("liest Shop und Gold", "reading shop and gold", sprache))
        let offen = !vonHand && !engineFest && (engineStand.rechnung?.offen ?? (jetzt.stage <= 2))
        let hinweis = !vonHand && engineStand.rechnung != nil ? zughinweis : nil
        return ZugPlaner.warte(c, compIndex, phase, jetzt, stand, offen: offen, vorschau: vonHand, warten, hinweis)
    }

    private var zughinweis: String? {
        var aus: [String] = []
        let rivalen = rivalenWarnung
        if rat?.pivot.empfohlen == true { aus.append(L("Neuer Plan: \(comp.fuer(sprache).name)", "New plan: \(comp.fuer(sprache).name)", sprache)) }
        else if let rivalen, rivalen.rat == .wechseln { aus.append(rivalen.kurz(sprache)) }
        if let tipp = freischaltungen.first { aus.append(L("\(tipp.unit.name) freischalten: \(tipp.text(sprache))", "Unlock \(tipp.unit.name): \(tipp.text(sprache))", sprache)) }
        if let rivalen, rivalen.rat != .wechseln { aus.append(rivalen.kurz(sprache)) }
        if let runde, let augment = augments.genommen.last, !augment.sicher, Runde.lesen(augment.runde)?.stage == runde.stage {
            aus.append(L("Augment \(augment.info.name)? ⌃⌥A zum Ändern", "Augment \(augment.info.name)? ⌃⌥A to change", sprache))
        }
        if let werkzeug = werkzeuge.first { aus.append(werkzeug.text) }
        return aus.isEmpty ? nil : aus.prefix(2).joined(separator: "\n")
    }

    private func mitKader(_ bild: GegnerBild, _ r: Runde) -> GegnerBild {
        let brett = brettGedaechtnis.kenntnis
        let wissen = KaderWissen(kopien: einkauf.kopien, gesehen: einkauf.gesehen, brett: brett?.units ?? [:], brettGanz: brett?.ganz == true,
                                 kosten: { Daten.unitOderStart($0)?.kosten ?? 0 }, level: ocrStand?.level ?? rat?.level)
        return kader.lies(bestand.zugesagt(bild, r, gekauft: einkauf.gekauft), r, wissen)
    }

    private func merkeBestand(_ bild: GegnerBild, _ r: Runde) -> Bool {
        guard mitEngine, bestand.merke(bild, r, level: ocrStand?.level, gekauft: einkauf.gekauft) else { return mitEngine && bestand.unsicher }
        if let eigen = eigenerStand { rekorder.bestand(r, eigen) }
        objectWillChange.send()
        engineAnstossen()
        if laeuft { aktualisiereBoardSichtbarkeit() }
        return true
    }

    func liesEngineHud(_ hud: HudStand) {
        let alt = engineHud.stand
        engineHud.lies(hud)
        if let neu = engineHud.stand, alt?.gold != neu.gold || alt?.level != neu.level || alt?.shopAlle != neu.shopAlle { stellung.bestandFaellig() }
        liesEngineHp()
        engineAnstossen()
    }

    func engineAnstossen() {
        guard mitEngine, liveAktiv, let rechner = ladeRechner(), let kern = engineKern, engineHud.frisch() else { return }
        let comp = comp, hp = hpJetzt
        let eingabe = EngineEingabe(runde: runde, hud: engineHud.stand, hp: hp, serie: serie?.wert, brett: brettKenntnis, kopien: einkauf.kopien,
                                    gesehen: einkauf.gesehenZahl, items: itemLage, figuren: figuren, stand: eigenerStand, fertig: bestand.fertig)
        guard let lage = EngineLagebau.baue(eingabe, kern, merker: &xpGedaechtnis, schluessel: { EngineLagebau.schluessel($0, kern, comp) }) else { return }
        var bonus = EngineLagebau.bonus(augments.genommen, Daten.plan.comps)
        rivalenMalus.wende(&bonus, rivalenWarnung, comp.quelle)
        Bauart.wende(&bonus, gebaut, Daten.plan.comps, comp.quelle, lage.runde)
        (engineLage, engineBonus) = (lage, bonus)
        rechner.rechne(EngineAnfrage(lage: lage, bonus: bonus, fest: engineFest ? comp.quelle : nil, hp: hp, start: engineStart)) { [weak self] e in
            self?.uebernimmEngine(e)
        }
    }

    func engineRuhe() async { await engineRechner?.ruhe() }

    func engineKi(_ bild: CGImage) async throws -> LiveRat {
        let inhalt = bildInhalt(bild), vorgabe = rat?.rechnung == nil ? nil : rat, bank = Bank.aufnahme(bild, inhalt: inhalt)
        if let gelesen = ItemLeser.lesen(bild, inhalt: inhalt) { gedaechtnis.neu(gelesen, comp: comp, phaseIndex: phase) }
        let gefragt = gedaechtnis.fraglich, gekauft = gekauftRunde, schutz = engineSchutz()
        let anfrage = CoachAnfrage(
            bild: bild, aktiveCompIndex: compIndex, aktivePhaseIndex: phase, erkannteRunde: runde, hudHinweis: ocrStand, verlauf: [],
            anbieter: .claude, modell: .sonnet, apiKey: "", sprache: sprache, hp: hpJetzt, letzterRat: vorgabe, rang: rang, bank: bank,
            gekauft: gekauft, fehlt: fehlt, gesperrt: freischaltungen, serie: serie, wechsel: wechsel, itemLage: itemLage, gefragt: gefragt,
            traegerBogen: ItemLeser.bogen(bild, inhalt: inhalt, fuer: gefragt), augments: augments.genommen, stil: coachStil, brett: brettLage)
        let ergebnis = try await coach.analysiereEngine(anfrage, vorgabe: vorgabe, schutz: schutz)
        uebernimmKi(ergebnis, runde: runde?.text, comp: comp.name, gefragt: gefragt, stand: bank?.stand, gekauft: gekauft, schutz: schutz)
        return ergebnis
    }

    func engineAusBild(_ bild: CGImage, sekunde: Double, _ b: inout Bestaetigung) async {
        let inhalt = bildInhalt(bild), ganz = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height))
        func teil(_ r: CGRect) -> CGImage? { bild.cropping(to: SpielFeld.auf(r, in: ganz).integral) }
        let gelesen = teil(CGRect(x: 0.35, y: 0, width: 0.2, height: 0.055)).flatMap { leseRunde($0).wert }
        let sicher = gelesen.flatMap { g in runde.map { $0.folgt(g) } ?? false ? g : b.neu(g) }
        let wechselt = sicher != nil && sicher != runde
        if let sicher, wechselt { uebernehme(sicher) }
        guard let streifen = teil(SerieLeser.streifen) else { return }
        let hud = HudScanner.lese(streifen).wert
        if hud.level != nil, let neu = SerieLeser.lies(streifen, teil: SerieLeser.streifen) { merkeSerie(neu) }
        einkauf.neu(hud.shopAlle)
        if ocrStand != hud { ocrStand = hud }
        for _ in 0..<2 { liesEngineHud(hud) }
        if let items = ItemLeser.lesen(bild, inhalt: inhalt) {
            for _ in 0..<2 { merkeItems(items) }
            if let runde, gelesen == runde, let traits = TraitLeser.lies(bild, inhalt: inhalt) {
                for n in 0..<2 { merkeBrett(traits, eigen: items.imSpiel && !items.kampf, zeit: sekunde + Double(n) * 4) }
            }
        }
        merkeHp(HpLeser.lies(bild, inhalt: inhalt))
        if wechselt { try? await Task.sleep(for: .seconds(2.6)) }
        engineAnstossen()
        await engineRuhe()
    }

    var engineRechnung: VerlaufRat? { engineStand.rechnung }

    func uebernimmEngine(_ e: EngineErgebnis) {
        guard mitEngine, engineRechner?.aktuell(e.stand) == true, e.anfrage.fest == (engineFest ? comp.quelle : nil) else { return }
        let gewechselt = engineStand.setze(e, fest: e.anfrage.fest != nil)
        let ziel = Daten.plan.comps.firstIndex { $0.quelle == e.rat.comp }
        if let ziel, ziel != compIndex {
            loescheVerkauf()
            if !gewechselt || engineWechselVonFrueher {
                wechsel = nil
                verlassen = []
            }
            engineWechselVonFrueher = false
            if gewechselt { wechsle(zu: ziel) } else { stelleUm(auf: ziel) }
        }
        if ziel != nil && d.string(forKey: "engineComp") != e.rat.comp { merkeIndex() }
        zeigeEngineRat()
        notiereZug()
        frageMitspieler()
        objectWillChange.send()
        if laeuft { aktualisiereBoardSichtbarkeit() }
        if let rat, rat.rechnung != nil, let runde, engineNotiert != "\(runde.text) \(rat.schritt ?? "")" {
            engineNotiert = "\(runde.text) \(rat.schritt ?? "")"
            rekorder.rat(rat, runde: runde, comp: comp)
        }
    }

    func zeigeEngineRat() {
        guard mitEngine, let texte = engineTexte,
              let neu = engineStand.rat(EngineKontext(comps: Daten.plan.comps, texte: texte, sprache: sprache, compIndex: compIndex, fest: engineFest, suche: compSuche)) else { return }
        if rat != neu { rat = neu }
        entferneVerkaufteKaeufe()
    }

    private func entferneVerkaufteKaeufe() {
        let bleibt = EngineRat.ohneKaeufe(verkauf, rat?.rechnung)
        guard bleibt.count != verkauf.count else { return }
        verkauf = bleibt
        verkaufSichtbar.formIntersection(bleibt.map(\.platz))
        if boardPanel?.isVisible == true { aktualisiereBoardSichtbarkeit() }
    }

    func vergissEngine() {
        engineHud = EngineHud()
        xpGedaechtnis = XpGedaechtnis()
        hpGedaechtnis = HpGedaechtnis()
        hpTakt = HpTakt()
        engineStand = EngineStand()
        bestand.vergiss()
        kader.vergiss()
        zugMerker = nil
        engineStart = nil
        rivalenMalus = RivalenMalus()
        engineRechner?.vergiss()
        engineNotiert = nil
        vonHandGewechselt = false
        kopienRundenStart = [:]
        engineNr += 1
        vergissMitspieler()
    }

    private func liesEngineHp() {
        guard mitEngine, hpTask == nil, let r = fensterRahmen, hpTakt.faellig() else { return }
        let teil = SpielFeld.auf(HpLeser.feld, in: SpielFeld.inhalt(breite: r.width, hoehe: r.height, oben: obenAnteil))
        let nr = engineNr
        hpTask = Task {
            defer { hpTask = nil }
            guard let bild = try? await ausschnitt(teil, maxBreite: 600, maxHoehe: 1800).0 else { return }
            let hp = await Task.detached(priority: .utility) { HpLeser.liesFeld(bild) }.value
            guard nr == engineNr else { return }
            merkeHp(hp)
        }
    }

    func merkeHp(_ hp: Int?) {
        let alt = hpGedaechtnis.wert
        hpGedaechtnis.neu(hp)
        if hpGedaechtnis.wert != alt { engineAnstossen() }
    }

    private func schalteEnginePivot() {
        engineStand.quittiere()
        if vonHandGewechselt {
            vonHandGewechselt = false
            compFest = false
            wechsel = nil
            verlassen = []
        } else {
            if let w = wechsel {
                verlassen.insert(compIndex)
                verlassen.remove(w.von)
                stelleUm(auf: w.von)
                wechsel = w.von == w.anfang ? nil : Wechsel(anfang: w.anfang, von: w.anfang, zu: w.von, runde: w.runde, zeit: w.zeit)
            } else {
                wechsle(zu: AugmentPlaner.ausweg(augments.genommen, Daten.plan.comps, aktuell: compIndex, dazu: bauartGesperrt))
            }
            compFest = true
            vonHandGewechselt = true
        }
        merkeIndex()
        loescheVerkauf()
        zeigeEngineRat()
        engineAnstossen()
    }

    func waehleRichtung(_ index: Int) {
        guard mitEngine, Daten.plan.comps.indices.contains(index) else { return }
        engineStand.quittiere()
        if compFest && index == compIndex {
            compFest = false
        } else {
            compFest = true
            wechsel = nil
            verlassen = []
            if index != compIndex { stelleUm(auf: index) }
            merkeIndex()
            loescheVerkauf()
        }
        vonHandGewechselt = false
        zeigeEngineRat()
        engineAnstossen()
    }

    func engineSchutz() -> Set<String> {
        EngineKi.schutz(rat, phase: phase, runde: runde, comps: Daten.plan.comps, compIndex: compIndex, gekauftRunde: gekauftRunde, gesperrt: freischaltungen, brett: brettLage)
    }

    private var gekauftRunde: Set<String> { Set(einkauf.kopien.filter { $0.value > kopienRundenStart[$0.key] ?? 0 }.keys) }

    func uebernimmKi(_ ergebnis: LiveRat, runde damals: String?, comp name: String, gefragt: [Traeger], stand: BankStand?, gekauft: Set<String>, schutz: Set<String>) {
        letzteHp = ergebnis.hp ?? letzteHp
        if let runde, runde.text == damals, comp.name == name, let quelle = comp.quelle {
            let sauber = Freischalt.saeubere(ItemSperre.saeubere(ergebnis, comp, itemLage, sprache), freischaltungen)
            engineStand.details(sauber, runde: runde, comp: quelle)
            if !sauber.traeger.isEmpty { gedaechtnis.benannt(gefragt, sauber.traeger) }
            if let stand {
                setzeVerkauf(Bank.pruefe(ergebnis.verkaufen, bank: ergebnis.bank, gekauft: gekauft, geschuetzt: schutz, stand: stand), vorlage: stand)
            }
            zeigeEngineRat()
        }
        engineAnstossen()
    }

    func meldeKiFehler(_ text: String) {
        engineStand.gescheitert(text)
        status = L("KI-Details fehlen: ", "AI details missing: ", sprache) + text
        zeigeEngineRat()
    }

    private func frageEngineKi(_ grund: String, _ verzoegerungSek: Double) {
        let lauf = coachLauf
        coachFehler = nil
        engineAnstossen()
        guard let rechner = ladeRechner() else { return }
        guard anbieterBereit(anbieter) else {
            status = L("Keine KI eingerichtet, die Engine rechnet allein", "No AI set up, the engine works on its own", sprache)
            return
        }
        coachLaedt = true
        status = L("KI ergänzt Details (\(grund))…", "AI adding details (\(grund))…", sprache)
        coachTask = Task {
            if verzoegerungSek > 0 {
                await warteAufShop(hoechstens: verzoegerungSek)
                if lauf == coachLauf, let h = ocrStand { engineHud.lies(h) }
            }
            guard lauf == coachLauf else { return }
            defer {
                if lauf == coachLauf {
                    coachLaedt = false
                    waermeCoachVor()
                }
            }
            do {
                let bild = try await spielBild(maxBreite: 3840)
                let inhalt = bildInhalt(bild)
                let bank = fensterRahmen == nil ? nil : await Task.detached(priority: .userInitiated) { Bank.aufnahme(bild, inhalt: inhalt) }.value
                async let serieGelesen = Task.detached(priority: .userInitiated) { SerieLeser.lies(bild) }.value
                let gelesen = await liesItems(bild, .userInitiated)
                let neueSerie = await serieGelesen
                guard lauf == coachLauf else { return }
                if ocrStand != nil { merkeSerie(neueSerie) }
                if let gelesen { merkeFiguren(gelesen, sofort: true) }
                for _ in 0..<30 where !engineHud.frisch() { try await Task.sleep(for: .milliseconds(100)) }
                engineAnstossen()
                await rechner.ruhe()
                guard lauf == coachLauf, mitEngine else { return }
                if let stand = eigenerStand, Bestand.verlaesslich(stand) {
                    frageMitspieler()
                    if mitTask == nil { status = L("KI spielt mit", "AI is playing along", sprache) }
                    return
                }
                let gefragt = gelesen == nil ? [] : gedaechtnis.fraglich
                let gekauft = gekauftRunde
                let vorgabe = rat?.rechnung == nil ? nil : rat
                let anfrage = CoachAnfrage(
                    bild: bild, aktiveCompIndex: compIndex, aktivePhaseIndex: phase, erkannteRunde: runde, hudHinweis: ocrStand, verlauf: [],
                    anbieter: anbieter, modell: modell, apiKey: apiKey, sprache: sprache, hp: hpJetzt, letzterRat: vorgabe, rang: rang, bank: bank,
                    gekauft: gekauft, fehlt: fehlt, gesperrt: freischaltungen, serie: serie, wechsel: wechsel, itemLage: itemLage, gefragt: gefragt,
                    traegerBogen: ItemLeser.bogen(bild, inhalt: inhalt, fuer: gefragt), augments: augments.genommen, stil: coachStil, brett: brettLage)
                let schutz = engineSchutz()
                let damals = runde?.text, name = comp.name
                let ergebnis = try await coach.analysiereEngine(anfrage, vorgabe: vorgabe, schutz: schutz)
                guard lauf == coachLauf, mitEngine else { return }
                uebernimmKi(ergebnis, runde: damals, comp: name, gefragt: gefragt, stand: bank?.stand, gekauft: gekauft, schutz: schutz)
                let zeit = ergebnis.dauerMs.map { String(format: " in %.1fs", Double($0) / 1000) } ?? ""
                status = L("KI-Details", "AI details", sprache) + zeit
            } catch is CancellationError {
                return
            } catch {
                guard lauf == coachLauf else { return }
                meldeKiFehler(fehlerText(error, sprache))
            }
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
    let tasten = [kVK_RightArrow, kVK_LeftArrow, kVK_UpArrow, kVK_DownArrow, kVK_ANSI_H, kVK_ANSI_P, kVK_ANSI_F, kVK_ANSI_L, kVK_ANSI_B, kVK_ANSI_A]
    for (i, t) in tasten.enumerated() {
        var ref: EventHotKeyRef?
        RegisterEventHotKey(UInt32(t), UInt32(controlKey | optionKey), EventHotKeyID(signature: 0x54465450, id: UInt32(i + 1)), GetApplicationEventTarget(), 0, &ref)
    }
}

@MainActor func speichere<V: View>(_ v: V, _ pfad: String, skala: CGFloat = 1) {
    let r = ImageRenderer(content: v)
    r.scale = skala
    let png = NSBitmapImageRep(cgImage: r.cgImage!).representation(using: .png, properties: [:])!
    try! png.write(to: URL(filePath: pfad))
}

@MainActor private func updatePruefen(_ soll: (Bool, String) -> Void) {
    let fm = FileManager.default, platz = fm.temporaryDirectory.appending(path: "tft-tausch-\(UUID().uuidString)")
    defer { try? fm.removeItem(at: platz) }
    func app(_ ort: String, _ v: String) -> URL {
        let u = platz.appending(path: ort)
        try? fm.createDirectory(at: u.appending(path: "Contents/MacOS"), withIntermediateDirectories: true)
        try? PropertyListSerialization.data(fromPropertyList: ["CFBundleShortVersionString": v], format: .xml, options: 0).write(to: u.appending(path: "Contents/Info.plist"))
        fm.createFile(atPath: u.appending(path: "Contents/MacOS/TFTPlaner").path, contents: Data(v.utf8), attributes: [.posixPermissions: 0o755])
        return u
    }
    let alt = app("Apps/TFT-Planer.app", "0.6.0"), neu = app("neu/TFT-Planer.app", "0.6.1"), leer = platz.appending(path: "leer.app")
    try? fm.createDirectory(at: leer, withIntermediateDirectories: true)
    soll((try? Updater.tausche(leer, alt)) == nil && Updater.fassung(alt)?.text == "0.6.0", "Update: unvollständige App ersetzt nichts")
    soll((try? Updater.tausche(neu, alt)) != nil && Updater.fassung(alt)?.text == "0.6.1" && (try? fm.contentsOfDirectory(atPath: alt.deletingLastPathComponent().path)) == ["TFT-Planer.app"], "Update: App getauscht, keine Reste")
    let cache = platz.appending(path: "cache/update"), notiz = platz.appending(path: "cache/update-fehler.txt")
    try? fm.createDirectory(at: cache, withIntermediateDirectories: true)
    try? "0.6.1".write(to: notiz, atomically: true, encoding: .utf8)
    soll(Updater(eigene: Fassung("0.6.0"), ziel: alt, ablage: cache).stand == .gescheitert("0.6.1"), "Update: gescheiterter Patch wird beim nächsten Start gemeldet")
    soll(Updater(eigene: Fassung("0.6.1"), ziel: alt, ablage: cache).stand == .ruhe && !fm.fileExists(atPath: notiz.path), "Update: Meldung verschwindet mit dem Patch")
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
    func antwort(_ tag: String, _ rest: String = "") -> Data { Data(#"{"tag_name":"\#(tag)"\#(rest)}"#.utf8) }
    let eigene = Fassung("0.6.0")!
    soll(Updater.lies(antwort("v0.6.1"), eigene: eigene)?.text == "0.6.1" && Updater.lies(antwort("v0.10.0"), eigene: eigene) != nil, "Update: neuer Patch erkannt")
    soll(["v0.6.0", "v0.5.9", "0.7", "v1.x.0", "v1..0"].allSatisfy { Updater.lies(antwort($0), eigene: eigene) == nil } && Updater.lies(antwort("v0.7.0", #","draft":true"#), eigene: eigene) == nil && Updater.lies(Data("x".utf8), eigene: eigene) == nil, "Update: gleiche, ältere und kaputte Angaben zählen nicht")
    updatePruefen(soll)
    var fk = Bestaetigung()
    _ = fk.neu(Runde(stage: 3, round: 3))
    soll(fk.pause(nach: r, bestaetigt: false) == 0.3 && fk.pause(nach: Runde(stage: 4, round: 6), bestaetigt: false) == 1.5 && fk.pause(nach: nil, bestaetigt: false) == 1.5 && fk.pause(nach: r, bestaetigt: true) == 0.6, "Nächste Runde wird sofort noch einmal gelesen")
    soll(Runde(stage: 1, round: 4).folgt(Runde(stage: 2, round: 1)) && Runde(stage: 2, round: 7).folgt(Runde(stage: 3, round: 1)) && !r.folgt(r) && !r.folgt(Runde(stage: 8, round: 2)), "Rundenfolge")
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
    {"aktion":"ROLLEN","runde":"3-2","level":6,"gold":54,"hp":78,"kaufen":["Qiyana","Gragas"],"empfehlung":"Slow roll above 50 gold until Qiyana is 3★. Do not drop below 50.","items":"Build Hand of Justice on Qiyana, hold the Tear","board":"K'Sante front and centre, Qiyana behind","aufstellung":[{"unit":"Qiyana","row":1,"col":0,"rolle":"carry","warnung":true},{"unit":"Gragas","row":0,"col":2,"rolle":"tank","warnung":false}],"pivot":{"empfohlen":false,"comp":null,"grund":"Items and board fit."}}
    ```
    """
    let rat1 = LiveRat.parsen(aus: jsonRoh, comps: Daten.plan.comps, dauerMs: 3100)
    soll(rat1?.aktion == .rollen && rat1?.gold == 54 && rat1?.aufstellung.count == 2 && rat1?.aufstellung.first?.warnung == true, "LiveRat JSON + Hex-Aufstellung")

    let streamZeile = #"{"type":"result","result":"{\"aktion\":\"PIVOT\",\"runde\":\"3-5\",\"level\":6,\"gold\":32,\"hp\":48,\"kaufen\":[\"Draven\",\"Braum\"],\"empfehlung\":\"Qiyana is contested and you hold AD items: switch to Draven and Kai'Sa.\",\"pivot\":{\"empfohlen\":true,\"comp\":\"Draven und Kai'Sa\",\"grund\":\"Too many bows, few Qiyana copies\"}}"}"#
    let extra = ClaudeCoach.extrahiereStreamAntwort(streamZeile)
    let rat2 = LiveRat.parsen(aus: extra, comps: Daten.plan.comps, dauerMs: 3600)
    soll(rat2?.aktion == .pivot && rat2?.pivot.empfohlen == true && rat2?.pivotCompIndex == 0, "Stream-JSON & Pivot-Zuordnung")

    let hud = ShopAbgleich.erkenneHud(aus: ["Lvl. 6", "54", "Qiyana", "2", "Olaf", "1", "Ekko 3", "Ziggs", "1", "Gragas", "2"])
    let treffer = ShopAbgleich.treffer(im: hud, fuer: q, phaseIndex: 2)
    soll(hud.level == 6 && hud.gold == 54 && treffer.map(\.name) == ["Qiyana", "Ekko", "Gragas"], "Shop- & HUD-Abgleich")

    let suite = URL(filePath: ordner).standardizedFileURL.appending(path: "pruefung-einstellungen").path
    let probe = UserDefaults(suiteName: suite)!
    probe.removePersistentDomain(forName: suite)
    pruefeRobustheit(soll, probe)
    let z = Zustand(d: probe, schluesselbund: nil)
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
    pruefePivot(soll, probe, rat2!)

    soll(ClaudeCoach.findeClaudePfad() != nil, "Claude CLI vorhanden")

    for c in Daten.plan.comps {
        soll(c.code.count == 40 && c.code.hasSuffix("TFTSet19"), "Code \(c.name)")
        soll((c.aufstellung?.count ?? 0) >= 6, "Hex-Aufstellung \(c.name)")
        for u in c.phasen.flatMap(\.board) + c.board { if Daten.bild(u.bild).size.width == 0 { soll(false, "Bild fehlt \(u.name)") } }
    }

    let deutsch = try! NSRegularExpression(pattern: "[äöüÄÖÜß]|\\b(und|oder|auf|dazu|bis|sammeln|rollen|freischalten|Sterne|umkämpft|wechsle|Frühe|raus|hält|aktiv)\\b")
    for c in Daten.plan.comps {
        let e = c.fuer(.en)
        let texte = [e.name, e.stil, e.start, e.pivot, e.pivotKurz] + e.phasen.flatMap { [$0.kurz, $0.ziel, uebersetzeAktion($0.aktion, .en)] }
        soll(c.en != nil && c.phasen.allSatisfy { $0.en?.kurz != nil && $0.en?.ziel != nil } && texte.allSatisfy { deutsch.firstMatch(in: $0, range: NSRange($0.startIndex..., in: $0)) == nil }, "Englisch vollständig: \(e.name)")
        soll(c.fuer(.de) == c, "Deutsch unverändert: \(c.name)")
    }

    var falsch = 0
    for n in 2...9 {
        for schritt in 0...125 {
            let k = 0.75 + CGFloat(schritt) * 0.01
            for start in [12, 94, 82 * k + 12] as [CGFloat] {
                let g = Array(repeating: CGSize(width: 49 * k, height: 50 * k), count: n)
                let f = FlowLayout(spacing: 6, lineSpacing: 4)
                let mass = f.lage(g, breite: .infinity).groesse
                let feld = CGRect(x: start, y: 0, width: mass.width, height: mass.height)
                if f.lage(g, breite: feld.maxX - feld.minX).groesse.height != mass.height { falsch += 1 }
            }
        }
    }
    soll(falsch == 0, "Units bleiben bei jeder Schriftgröße in ihrer Zeile")

    let alle = HStack(alignment: .top, spacing: 18) {
        VStack(spacing: 14) {
            VStack(spacing: 5) {
                LiveFeedbackZeile(comp: q.fuer(.en), rat: rat1, shopTreffer: treffer, ocrStand: hud, laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: 650, verkauf: [Verkauf(platz: 2, unit: "Kennen", grund: "reaches 30 gold")])
                Leiste(comp: q.fuer(.en), index: 2, runde: "3-2", schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: 650)
            }.frame(width: 650)
            VStack(spacing: 5) {
                LiveFeedbackZeile(comp: q.fuer(.en), rat: rat2, shopTreffer: [], ocrStand: HudStand(level: 6, gold: 32, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: 650)
                Leiste(comp: q.fuer(.en), index: 2, runde: "3-5", schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: 650)
            }.frame(width: 650)
        }
        VStack(spacing: 5) {
            LiveFeedbackZeile(comp: q.fuer(.en), rat: rat1, shopTreffer: treffer, ocrStand: hud, laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: 340)
            Leiste(comp: q.fuer(.en), index: 2, runde: "3-2", schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: 340)
        }.frame(width: 340)
    }.padding(20).background(Color(red: 0.25, green: 0.36, blue: 0.38))
    speichere(alle, ordner + "/leisten.png")
    pruefeAnweisung(ordner)
    pruefeFensterlage(soll)
    pruefeZug(soll, ordner)
    let vayne = Daten.plan.comps[2]
    func mitItems(_ traeger: [(String, [String])], _ lager: [String], _ breite: CGFloat) -> some View {
        let lage = ItemLage(traeger: traeger.enumerated().map { Traeger(unit: $1.0, sicher: true, items: $1.1, unbekannt: 0, balken: CGPoint(x: 100 * $0, y: 400), bankplatz: nil) }, lager: lager)
        return Leiste(comp: vayne.fuer(.en), index: 4, runde: "4-5", schmal: false, sprache: .en, fontSkala: 1.0, verfuegbareBreite: breite, itemRat: ItemPlaner.rat(comp: vayne, phaseIndex: 4, lage: lage)).frame(width: breite)
    }
    speichere(HStack(alignment: .top, spacing: 18) {
        VStack(spacing: 14) {
            mitItems([("vayne", ["da_guinsoosrageblade", "da_lastwhisper"]), ("olaf", ["da_component_giantsbelt", "da_gargoylestoneplate"])], ["da_component_recurvebow", "da_component_negatroncloak", "da_component_tearofthegoddess"], 650)
            mitItems([("vayne", ["da_guinsoosrageblade", "da_lastwhisper"])], ["da_component_recurvebow"], 650)
            mitItems(vayne.phasen[4].halter?.map { ($0.unit.bild, $0.items.map(\.bild)) } ?? [], [], 650)
        }
        mitItems([("vayne", ["da_guinsoosrageblade", "da_lastwhisper"]), ("olaf", ["da_component_giantsbelt", "da_gargoylestoneplate"])], ["da_component_recurvebow", "da_component_negatroncloak", "da_component_tearofthegoddess"], 340)
    }.padding(20).background(Color(red: 0.25, green: 0.36, blue: 0.38)), ordner + "/items.png")

    let demoBoard = Zustand(d: probe, schluesselbund: nil)
    demoBoard.sprache = .en
    demoBoard.compIndex = 2
    demoBoard.phase = 5
    demoBoard.boardAktiv = true
    demoBoard.boardTrapez = .standard
    demoBoard.laeuft = true
    demoBoard.setzeVerkauf([Verkauf(platz: 2, unit: "Kennen", grund: ""), Verkauf(platz: 5, unit: "Lillia", grund: "")], vorlage: BankStand(balken: [], signatur: Array(repeating: [1, 0], count: 9)))
    demoBoard.zeigeVerkauf(BankStand(balken: [], signatur: Array(repeating: [1, 0], count: 9)))
    soll(demoBoard.verkaufSichtbar == [2, 5], "Verkaufsmarken sichtbar")
    demoBoard.gesperrt = true
    demoBoard.liveAktiv = true
    demoBoard.ocrStand = HudStand(level: 8, gold: 46, shopNamen: [])
    demoBoard.rat = LiveRat.parsen(aus: #"{"aktion":"ROLLEN","level":8,"gold":46,"hp":38,"kaufen":["Zac"],"schritt":"Roll down to 20 gold","empfehlung":"Yorick is the unit you lack. Then save back to 50 gold and go to level 9.","items":"Give Zac the Gargoyle Stoneplate.","board":"Zac in front of Vayne.","fehlt":["Yorick"],"pivot":{"empfohlen":false,"comp":null,"grund":"Vayne is ready."}}"#, comps: Daten.plan.comps, dauerMs: 2900)
    for (name, teil, b, h, skala, deck) in [("mk", OverlayTeil.coach, 427.0, 472.0, 1.1, 0.95), ("standard", .coach, 650, 385, 1.1, 0.5), ("klein", .coach, 427, 260, 1.1, 0.95), ("gross", .coach, 760, 800, 1.8, 0.95), ("plan-mk", .plan, 427, 237, 1.1, 0.95), ("plan-standard", .plan, 650, 182, 1.1, 0.5), ("plan-klein", .plan, 427, 90, 1.1, 0.95)] {
        demoBoard.skala = skala
        demoBoard.deckkraft = deck
        speichere(OverlayFenster(z: demoBoard, teil: teil).frame(width: b, height: h).background(Color(red: 0.25, green: 0.36, blue: 0.38)), ordner + "/fenster-leiste-\(name).png")
    }
    demoBoard.skala = 1.1
    demoBoard.deckkraft = 0.95
    demoBoard.gesperrt = false
    demoBoard.pruefeFenster(soll)
    demoBoard.rat = nil

    let boardPreview = ZStack {
        LinearGradient(colors: [Color(red: 0.10, green: 0.14, blue: 0.18), Color(red: 0.16, green: 0.24, blue: 0.28), Color(red: 0.08, green: 0.12, blue: 0.16)], startPoint: .top, endPoint: .bottom)
        BoardOverlayView(z: demoBoard)
    }.frame(width: 1280, height: 720)
    speichere(boardPreview, ordner + "/board-overlay.png")
    let vorschau = ImageRenderer(content: boardPreview).cgImage!

    demoBoard.zeigeVerkauf(BankStand(balken: [], signatur: Array(repeating: [0, 1], count: 9)))
    soll(demoBoard.verkaufSichtbar.isEmpty, "Marke verschwindet, wenn auf dem Platz etwas anderes steht")
    demoBoard.uebernehme(Runde(stage: 6, round: 1))
    soll(demoBoard.verkauf.isEmpty, "Neue Runde löscht die Marken")
    demoBoard.laeuft = false
    pruefePartien(soll, demoBoard.partien, vorschau)
    pruefeAnalyse(soll, probe, vorschau, ordner)
    pruefeHauptfenster(soll, vorschau, ordner)
    for i in 0...Daten.plan.comps.count {
        demoBoard.compIndex = i % Daten.plan.comps.count
        demoBoard.seite = i == Daten.plan.comps.count ? .partien : .comps
        let h = NSHostingView(rootView: Hauptfenster(z: demoBoard))
        h.frame = NSRect(origin: .zero, size: Hauptfenster.groesse)
        let w = NSWindow(contentRect: h.frame, styleMask: [.borderless], backing: .buffered, defer: false)
        w.isReleasedWhenClosed = false
        w.contentView = h
        h.layoutSubtreeIfNeeded()
        RunLoop.main.run(until: Date().addingTimeInterval(0.15))
        let rep = h.bitmapImageRepForCachingDisplay(in: h.bounds)!
        h.cacheDisplay(in: h.bounds, to: rep)
        try! rep.representation(using: .png, properties: [:])!.write(to: URL(filePath: ordner + "/fenster-\(i).png"))
    }

    try? FileManager.default.removeItem(at: demoBoard.partien.ordner)
    probe.removePersistentDomain(forName: suite)
    print(fehler == 0 ? "ALLES OK" : "\(fehler) FEHLER")
    exit(fehler == 0 ? 0 : 1)
}

func metaTest() {
    Task {
        let start = Date()
        do {
            let p = try await MetaResearchAgent().aktualisiereMeta(anbieter: .claude, modell: .opus, apiKey: "", sprache: .en) { print("  \($0)") }
            print("Meta \(p.patch), \(p.comps.count) Comps in \(Int(Date().timeIntervalSince(start)))s")
            for c in p.comps {
                print("\n\(c.name) (\(c.stil), \(c.schnitt)) -> \(p.comps[c.pivotZu].name) · \(c.itemplan?.reihenfolge.map(\.name).joined(separator: " > ") ?? "ohne Reihenfolge")")
                for f in c.phasen {
                    print("  \(f.ab) \(f.aktion) · \(f.en?.ziel ?? "-") · \(f.board.map(\.name).joined(separator: ", "))")
                    print("     \(f.halter?.map { "\($0.unit.name): \($0.items.map(\.name).joined(separator: "+"))" }.joined(separator: "; ") ?? "ohne Halter") · \(f.itemText?.en ?? "-")")
                }
            }
            exit(0)
        } catch { print("FEHLER: \(error)"); exit(1) }
    }
    RunLoop.main.run()
}

@MainActor func feldTest(_ pfad: String, _ ziel: String) {
    guard let bild = NSImage(contentsOfFile: pfad)?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { print("FEHLER: Bild"); exit(1) }
    let oben = SpielFeld.oberkante(bild)
    let inhalt = SpielFeld.inhalt(breite: Double(bild.width), hoehe: Double(bild.height), oben: oben ?? 0)
    let start = Date()
    let auf = Bank.aufnahme(bild, inhalt: inhalt)
    print("oben \(oben.map { String(format: "%.4f", $0) } ?? "-") Bank \(auf?.stand.belegt.map { "\($0)" } ?? "ohne Balken") in \(Int(Date().timeIntervalSince(start) * 1000))ms")
    let shopTeil = bild.cropping(to: CGRect(x: Double(bild.width) * 0.08, y: Double(bild.height) * 0.74, width: Double(bild.width) * 0.84, height: Double(bild.height) * 0.26))
    print("Shop:", shopTeil.map { HudScanner.leseShopUndHud($0).shopAlle } ?? [])
    let klein = BildKompressor.zuJpegDaten(bild, maxBreite: 1440).flatMap { NSImage(data: $0)?.cgImage(forProposedRect: nil, context: nil, hints: nil) }
    if let a = auf?.stand, let k = klein, let b = Bank.lesen(k, inhalt: inhalt) {
        print("Abstand 1440 px:", (0..<9).map { String(format: "%.2f", Bank.abstand(a.signatur[$0], b.signatur[$0])) }.joined(separator: " "), b.belegt ?? [])
    }
    if let i = CommandLine.arguments.firstIndex(of: "--spaeter"), CommandLine.arguments.indices.contains(i + 1), let a = auf?.stand,
       let c = NSImage(contentsOfFile: CommandLine.arguments[i + 1])?.cgImage(forProposedRect: nil, context: nil, hints: nil), let b = Bank.lesen(c, inhalt: inhalt) {
        print("später:", (1...9).map { "\(String(format: "%.2f", Bank.abstand(a.signatur[$0 - 1], b.signatur[$0 - 1])))\(Bank.unveraendert($0, vorher: a, jetzt: b) ? "=" : "x")" }.joined(separator: " "))
    }
    let probe = UserDefaults(suiteName: ziel)!
    let z = Zustand(d: probe, schluesselbund: nil)
    z.boardAktiv = true
    func zahlen(_ n: String) -> [Int]? {
        let a = CommandLine.arguments
        return a.firstIndex(of: n).flatMap { a.indices.contains($0 + 1) ? a[$0 + 1].split(separator: ",").compactMap { Int($0) } : nil }
    }
    z.compIndex = zahlen("--comp")?.first ?? 3
    z.phase = zahlen("--phase")?.first ?? 1
    z.sprache = CommandLine.arguments.contains("--en") ? .en : .de
    z.laeuft = true
    z.lege(inhalt, sicher: true)
    z.setzeVerkauf((zahlen("--verkauf") ?? [1, 5, 9]).map { Verkauf(platz: $0, unit: "", grund: "") }, vorlage: auf?.stand)
    if let s = auf?.stand { z.zeigeVerkauf(s) }
    let b = 1440.0, h = 1440 * Double(bild.height) / Double(bild.width)
    speichere(ZStack { Image(decorative: bild, scale: 1).resizable(); BoardOverlayView(z: z) }.frame(width: b, height: h), ziel + ".png", skala: 2)
    if let s = auf?.streifen { try? NSBitmapImageRep(cgImage: s).representation(using: .png, properties: [:])?.write(to: URL(filePath: ziel + "-bank.png")) }
    probe.removePersistentDomain(forName: ziel)
    exit(0)
}

final class ErsterZeitpunkt: @unchecked Sendable {
    private let sperre = NSLock()
    private var wert: Date?
    var zeit: Date? { sperre.withLock { wert } }
    func merke() { sperre.withLock { wert = wert ?? Date() } }
}

func itemTest(_ argumente: [String]) -> Never {
    let laut = argumente.contains("--laut")
    var kacheln: [(CGImage, String, Double, String)] = [], oben: Double?
    for pfad in argumente where pfad.hasSuffix(".jpg") {
        guard let bild = NSImage(contentsOfFile: pfad)?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { print("nicht ladbar: \(pfad)"); continue }
        oben = SpielFeld.oberkante(bild) ?? oben
        let inhalt = SpielFeld.inhalt(breite: Double(bild.width), hoehe: Double(bild.height), oben: oben ?? 0)
        let start = Date()
        guard let s = ItemLeser.lesen(bild, inhalt: inhalt, melde: laut ? { print($0) } : nil, zeige: { r, n, w in
            let ganz = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height)), k = ganz.width / 1920
            if let t = bild.cropping(to: CGRect(x: ganz.minX + r.minX * k, y: ganz.minY + r.minY * k, width: r.width * k, height: r.height * k)) { kacheln.append((t, n, w, URL(filePath: pfad).deletingPathExtension().lastPathComponent.suffix(3).description)) }
        }) else { print("unlesbar: \(pfad)"); continue }
        print("\(URL(filePath: pfad).lastPathComponent) \(s.kampf ? "KAMPF " : "")\(s.imSpiel ? "" : "KEINE BANK ")\(s.balken) Balken \(Int(Date().timeIntervalSince(start) * 1000))ms")
        for t in s.traeger { print("  \(t.bankplatz.map { "Bank \($0)" } ?? "Feld") \(Int(t.balken.x)),\(Int(t.balken.y)): \(t.items.map(ItemBuch.name).joined(separator: " + "))\(t.unbekannt > 0 ? " +\(t.unbekannt) unbekannt" : "")") }
        if argumente.contains("--sterne") {
            let ganz = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height)), k = ganz.width / 1920
            print("  Sterne: \(s.brett.map { "\($0.sterne)" }.joined(separator: " "))")
            for f in argumente.contains("--bogen") ? s.brett : [] { if let t = bild.cropping(to: CGRect(x: ganz.minX + (f.balken.x - 26) * k, y: ganz.minY + (f.balken.y - 14) * k, width: 34 * k, height: 34 * k).integral) { kacheln.append((t, "zoe", Double(f.sterne), "\(Int(f.balken.x)),\(Int(f.balken.y))")) } }
        }
        print("  Lager: \(s.lager.map(ItemBuch.name).joined(separator: ", "))")
    }
    if let i = argumente.firstIndex(of: "--bogen"), argumente.indices.contains(i + 1) {
        let spalten = 16, b = 118, h = 78, zeilen = (kacheln.count + spalten - 1) / spalten
        let bogen = NSImage(size: NSSize(width: spalten * b, height: zeilen * h), flipped: true) { r in
            NSColor.white.setFill(); r.fill()
            for (n, k) in kacheln.enumerated() {
                let x = n % spalten * b + 4, y = n / spalten * h + 4
                NSImage(cgImage: k.0, size: NSSize(width: 52, height: 52)).draw(in: NSRect(x: x, y: y, width: 52, height: 52), from: .zero, operation: .copy, fraction: 1, respectFlipped: true, hints: nil)
                Daten.bild(k.1).draw(in: NSRect(x: x + 55, y: y, width: 52, height: 52), from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
                NSString(string: "\(k.3)  \(String(format: "%.2f", k.2))").draw(at: NSPoint(x: x, y: y + 54), withAttributes: [.font: NSFont.systemFont(ofSize: 13)])
            }
            return true
        }
        if let t = bogen.tiffRepresentation, let p = NSBitmapImageRep(data: t)?.representation(using: .png, properties: [:]) { try? p.write(to: URL(filePath: argumente[i + 1])) }
    }
    exit(0)
}

func brettTest(_ argumente: [String]) -> Never {
    let kosten = StrategieBasis.basis.units.mapValues(\.kosten)
    var oben: Double?
    for pfad in argumente where pfad.hasSuffix(".jpg") {
        guard let bild = NSImage(contentsOfFile: pfad)?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { print("nicht ladbar: \(pfad)"); continue }
        oben = SpielFeld.oberkante(bild) ?? oben
        let inhalt = SpielFeld.inhalt(breite: Double(bild.width), hoehe: Double(bild.height), oben: oben ?? 0)
        let ganz = SpielFeld.auf(inhalt, in: CGRect(x: 0, y: 0, width: bild.width, height: bild.height))
        let hud = bild.cropping(to: SpielFeld.auf(SerieLeser.streifen, in: ganz).integral).map(HudScanner.leseShopUndHud)
        var start = Date()
        let lesung = TraitLeser.lies(bild, inhalt: inhalt, melde: argumente.contains("--laut") ? { print($0) } : nil)
        let lesen = Int(-start.timeIntervalSinceNow * 1000)
        let hp = HpLeser.lies(bild, inhalt: inhalt)
        print("\(URL(filePath: pfad).lastPathComponent) Level \(hud?.level.map(String.init) ?? "-") Gold \(hud?.gold.map(String.init) ?? "-") XP \(hud?.xp.map(String.init) ?? "-") HP \(hp.map(String.init) ?? "-") Lesen \(lesen)ms")
        guard let lesung else { print("  keine Lesung"); continue }
        print("  Traits\(lesung.mehr ? " +" : "")\(lesung.vollstaendig ? "" : " UNVOLLSTÄNDIG"): \(lesung.traits.map { "\($0.name) \($0.aktiv ? "an" : "aus") \($0.zahl.map(String.init) ?? "?")" }.joined(separator: ", "))")
        guard let level = hud?.level else { continue }
        start = Date()
        let l = BrettLoeser.loese(lesung.traits, level: level, mehr: lesung.mehr, vor: [:], buch: Traits.buch, kosten: kosten)
        let loesen = -start.timeIntervalSinceNow * 1000
        guard let l else { print("  keine Lösung (\(String(format: "%.1f", loesen))ms)"); continue }
        print("  \(l.units.joined(separator: " ")) p=\(String(format: "%.2f", l.anteil)) n=\(l.loesungen)\(l.ganz ? "" : " ABGESCHNITTEN")\(l.emblem.map { " Emblem " + $0 } ?? "") (\(String(format: "%.1f", loesen))ms)")
        print("  " + l.je.sorted { ($1.value, $0.key) < ($0.value, $1.key) }.prefix(12).map { "\($0.key) \(String(format: "%.2f", $0.value))" }.joined(separator: ", "))
    }
    exit(0)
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
            let lagen: [(Runde, HudStand, Int)] = [
                (Runde(stage: 3, round: 2), HudStand(level: 6, gold: 54, shopNamen: ["Qiyana", "Gragas"]), 74),
                (Runde(stage: 3, round: 7), HudStand(level: 6, gold: 18, shopNamen: ["Taric", "Zac"]), 41),
                (Runde(stage: 4, round: 5), HudStand(level: 7, gold: 11, shopNamen: ["Kennen", "Braum"]), 22),
                (Runde(stage: 5, round: 1), HudStand(level: 8, gold: 70, shopNamen: ["Draven", "Evelynn"]), 58)
            ]
            let testStil: CoachStil = CommandLine.arguments.contains("--sologesang") ? .sologesang : .normal
            let testSprache: Sprache = CommandLine.arguments.contains("--en") ? .en : .de
            if CommandLine.arguments.contains("--warm") {
                await coach.vorwaermen(modell: modell, plan: Daten.plan, sprache: testSprache, stil: testStil)
                try await Task.sleep(for: .seconds(4))
            }
            if CommandLine.arguments.contains("--abbruch") {
                let alt = Task { try await coach.analysiere(CoachAnfrage(bild: cgBild, aktiveCompIndex: 1, aktivePhaseIndex: 2, erkannteRunde: nil, hudHinweis: nil, verlauf: [], anbieter: .claude, modell: modell, apiKey: "", sprache: testSprache)) }
                try await Task.sleep(for: .seconds(1))
                alt.cancel()
                do { _ = try await alt.value; print("FEHLER: Abbruch wirkt nicht") } catch { print("abgebrochen: \(error is CancellationError)") }
            }
            let mitBank = CommandLine.arguments.contains("--bank")
            let inhalt = SpielFeld.inhalt(breite: Double(cgBild.width), hoehe: Double(cgBild.height), oben: SpielFeld.oberkante(cgBild) ?? 0)
            let argumente = CommandLine.arguments
            let gekauft = Set(argumente.firstIndex(of: "--gekauft").map { argumente[$0 + 1].split(separator: ",").map(String.init) } ?? [])
            let bank = mitBank ? Bank.aufnahme(cgBild, inhalt: inhalt) : nil
            func wert(_ n: String) -> String? { argumente.firstIndex(of: n).flatMap { argumente.indices.contains($0 + 1) ? argumente[$0 + 1] : nil } }
            let compNr = wert("--comp").flatMap(Int.init) ?? 1
            let eigene: [(Runde, HudStand, Int)]? = wert("--lage").flatMap { t in
                let z = t.split(separator: ",").map(String.init)
                guard z.count == 4, let r = Runde.lesen(z[0]), let hp = Int(z[3]) else { return nil }
                return [(r, HudStand(level: Int(z[1]), gold: Int(z[2]), shopNamen: []), hp)]
            }
            let gewechselt = wert("--von").flatMap(Int.init).map { Wechsel(anfang: $0, von: $0, zu: compNr, runde: "4-1", zeit: Date()) }
            func augments(_ n: String) -> [AugmentInfo] { (wert(n) ?? "").split(separator: ",").compactMap { k in StrategieBasis.basis.augments.first { $0.key == "DA_" + k } } }
            let genommen = augments("--augmente").enumerated().map { GewaehltesAugment(runde: ["2-1", "3-2", "4-2"][min($0, 2)], info: $1, sicher: true) }
            let karten = augments("--angebot").enumerated().map { AugmentKarte(info: $1, x: 0.27 + Double($0) * 0.23) }
            let shop = (wert("--shop") ?? "").split(separator: ",").map(String.init)
            for (runde, hud, hp) in argumente.contains("--zweimal") ? (eigene ?? lagen).flatMap({ [$0, $0] }) : eigene ?? lagen {
                let phase = eigene == nil ? 2 : Daten.plan.comps[compNr].index(fuer: runde)
                var gedaechtnis = ItemGedaechtnis()
                if argumente.contains("--items"), let s = ItemLeser.lesen(cgBild, inhalt: inhalt) { gedaechtnis.neu(s, comp: Daten.plan.comps[compNr], phaseIndex: phase) }
                let gefragt = Array((gedaechtnis.bekannt?.traeger ?? []).filter { $0.bankplatz == nil }.prefix(8))
                let figuren = ItemLeser.lesen(cgBild, inhalt: inhalt)?.brett ?? []
                let bestand = BrettPlaner.bestand(gedaechtnis.bekannt, kopien: Dictionary(gekauft.map { ($0, 1) }) { $1 }.merging(Dictionary(uniqueKeysWithValues: (wert("--kopien") ?? "").split(separator: ",").map { let p = BankPlatz(String($0)); return (p.unit, max(p.sicher, 1)) })) { $1 })
                let brett = BrettPlaner.lage(BrettFrage(comp: Daten.plan.comps[compNr], phaseIndex: phase, runde: runde, level: hud.level ?? 5, gold: hud.gold, bestand: bestand, figuren: figuren.map(\.sterne), shop: shop, gesehen: [], items: gedaechtnis.bekannt, serie: SerieLeser.lies(cgBild)))
                let anfrage = CoachAnfrage(
                    bild: cgBild, aktiveCompIndex: compNr, aktivePhaseIndex: phase, erkannteRunde: runde, hudHinweis: HudStand(level: hud.level, gold: hud.gold, shopNamen: hud.shopNamen, shopAlle: shop),
                    verlauf: eigene == nil ? ["2-5 (Lv 5 · 34g) -> Leveln"] : [], anbieter: .claude, modell: modell, apiKey: "", sprache: testSprache, hp: hp, bank: bank, gekauft: gekauft,
                    gesperrt: argumente.contains("--start") ? [] : Freischalt.offen(Daten.plan.comps[compNr], phaseIndex: phase, level: hud.level, runde: runde, da: Set((wert("--gesehen") ?? "").split(separator: ",").map(String.init)), gekauft: gekauft), serie: SerieLeser.lies(cgBild), wechsel: gewechselt,
                    itemLage: gedaechtnis.bekannt, gefragt: gefragt, traegerBogen: ItemLeser.bogen(cgBild, inhalt: inhalt, fuer: gefragt),
                    start: argumente.contains("--start") ? StartPlaner.lage(Daten.plan.comps, starter: Wissen.basis.starter ?? [], gekauft: gekauft, shop: Array((wert("--shop") ?? "").split(separator: ",").map(String.init)), items: gedaechtnis.bekannt, festgelegt: nil, augments: genommen) : nil,
                    augments: genommen, augmentWahl: AugmentPlaner.bewerte(karten, runde: runde, comps: Daten.plan.comps, passung: [], aktuell: compNr, fest: true),
                    bindung: StartPlaner.passung(Daten.plan.comps, gekauft: gekauft, shop: [], komponenten: StartPlaner.komponenten(gedaechtnis.bekannt), augments: genommen),
                    stil: testStil,
                    brett: brett
                )
                let start = Date()
                let ersterRat = ErsterZeitpunkt()
                let rat = try await coach.analysiere(anfrage) { _ in ersterRat.merke() }
                let bisRat = ersterRat.zeit.map { Int($0.timeIntervalSince(start) * 1000) }
                print("OK \(runde.text) (\(modell.rawValue)) Empfehlung \(bisRat.map(String.init) ?? "-")ms, mit Details \(Int(Date().timeIntervalSince(start) * 1000))ms")
                print("  [\(rat.schritt ?? "-")] \(rat.aktion.rawValue) · \(rat.standKurz ?? "-") · \(rat.kaufen) · \(rat.empfehlung)")
                print("  brett: \(figuren.map { "\($0.sterne)★" }.joined(separator: " ")) · ablauf \(rat.ablauf)")
                if let brett { print(BrettPlaner.zeilen(brett, comp: Daten.plan.comps[compNr], level: hud.level ?? 5, offen: argumente.contains("--start")).map { "    " + $0 }.joined(separator: "\n")) }
                if let s = rat.start { print("  start: \(s.tempo.rawValue) · \(s.comp.map { Daten.plan.comps[$0].name } ?? "-") · \(rat.schritt ?? "-")") }
                if let bank {
                    let rein = Bank.pruefe(rat.verkaufen, bank: rat.bank, gekauft: gekauft, geschuetzt: Daten.plan.comps[compNr].behalten(ab: phase), stand: bank.stand)
                    print("  balken: \(bank.stand.balken.map { $0 ? "x" : "." }.joined()) · oben \(inhalt.minY)")
                    print("  bank: \(rat.bank.map { $0.map { "\($0.unit) \($0.sicher)" } ?? "-" }.joined(separator: ", ")) · roh \(rat.verkaufen.map { "\($0.platz) \($0.unit)" }) · gezeigt \(rein.map { "\($0.platz) \($0.unit): \($0.grund)" })")
                }
                if gedaechtnis.bekannt != nil {
                    print("  vermutet: \(gefragt.map { "\($0.unit ?? "?")=\($0.items.map(ItemBuch.name).joined(separator: "+"))" }) · Coach: \(rat.traeger.map { $0.map { "\($0.unit) \($0.sicher)" } ?? "-" })")
                    gedaechtnis.benannt(gefragt, rat.traeger)
                    let r = ItemPlaner.rat(comp: Daten.plan.comps[compNr], phaseIndex: phase, lage: gedaechtnis.lage)
                    print("  Schritte: \(r.schritte.map { "\($0.item.name) auf \($0.unit.name) \($0.status)" }) · nächstes \(r.naechstes.map { "\($0.item.name) auf \($0.unit.name) \($0.status)" } ?? "-")")
                    if let b = ItemLeser.bogen(cgBild, inhalt: inhalt, fuer: gefragt), let p = NSBitmapImageRep(cgImage: b).representation(using: .png, properties: [:]) { try? p.write(to: URL(filePath: bildPfad + "-traeger.png")) }
                }
                print("  ablauf: \(rat.ablauf) offen: \(Bildsprache.offen(rat, level: nil).map { $0.text(.de) }) bilder: \(Bildsprache.items(rat.itemsTipp) != nil)\n  items: \(rat.itemsTipp ?? "-") · board: \(rat.boardTipp ?? "-") · \(rat.aufstellung.count) Felder · pivot \(rat.pivot.empfohlen) \(rat.pivot.comp ?? "-") [\(rat.pivotCompIndex.map(String.init) ?? "-")]: \(rat.pivot.grund)")
            }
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
        sub.addItem(withTitle: "", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        eintrag.submenu = sub
        menue.addItem(eintrag)
        NSApp.mainMenu = menue
        Zustand.menueSprache(Zustand.shared.sprache)
        fenster = Hauptfenster.fenster(.shared, platz: NSScreen.main?.visibleFrame.size ?? Hauptfenster.groesse)
        fenster.center()
        fenster.makeKeyAndOrderFront(nil)
        tastenRegistrieren()
        Task { await Zustand.shared.bewacheAnalysen() }
        Task { await Zustand.shared.bewacheUpdates() }
        Task { await Zustand.shared.bewacheVersand() }
        Task {
            let namen = (Daten.alleUnits + Daten.alteUnits).map(\.name)
            Zustand.shared.gegnerLeser = await Task.detached(priority: .utility) { GegnerSeher(unitnamen: namen) }.value
        }
        NSApp.activate(ignoringOtherApps: true)
        if CommandLine.arguments.contains("--leiste") { Zustand.shared.start() }
    }
    @MainActor func applicationWillTerminate(_ n: Notification) {
        Zustand.shared.film.beendeSofort()
        Zustand.shared.beendePartie()
        Zustand.shared.update.unterbrich()
        if Zustand.shared.autoUpdate { try? Zustand.shared.update.einspielen(neustart: false) }
    }
    func applicationShouldHandleReopen(_ a: NSApplication, hasVisibleWindows: Bool) -> Bool { fenster.makeKeyAndOrderFront(nil); return true }
}

@MainActor func updateTest(_ app: URL) {
    let ablage = FileManager.default.temporaryDirectory.appending(path: "tft-update-\(UUID().uuidString)")
    let u = Updater(eigene: Updater.fassung(app), ziel: app, ablage: ablage)
    Task {
        let start = Date()
        u.suche()
        while u.beschaeftigt { try? await Task.sleep(for: .seconds(0.2)) }
        print(u.stand, String(format: "%.0f s", Date().timeIntervalSince(start)))
        do { try u.einspielen(neustart: false) } catch { print(error.localizedDescription); exit(1) }
        print("Fassung danach:", Updater.fassung(app)?.text ?? "keine")
        exit(0)
    }
    RunLoop.main.run()
}

@main struct Start {
    @MainActor static func main() {
        let a = CommandLine.arguments
        if let i = a.firstIndex(of: "--pruefen") { pruefen(a[i + 1]) }
        if let i = a.firstIndex(of: "--fenster-pruefen") { fensterTest(a[i + 1]) }
        if let i = a.firstIndex(of: "--daten-pruefen") { datenPruefen(i + 1 < a.count ? a[i + 1] : nil) }
        if let i = a.firstIndex(of: "--stellung-pruefen"), i + 1 < a.count { stellungPruefen(a[i + 1]) }
        if let i = a.firstIndex(of: "--stellung-film"), i + 1 < a.count { stellungFilm(Array(a[(i + 1)...])) }
        if let i = a.firstIndex(of: "--prognose-pruefen"), i + 1 < a.count { prognosePruefen(a[i + 1]) }
        if let i = a.firstIndex(of: "--prognose-leser"), i + 1 < a.count { prognoseLeser(a[i + 1]) }
        if let i = a.firstIndex(of: "--prognose-film"), i + 2 < a.count { prognoseFilm(a[i + 1], a[i + 2], i + 3 < a.count && !a[i + 3].hasPrefix("--") ? a[i + 3] : nil, merken: !a.contains("--ohne-merken")) }
        if let i = a.firstIndex(of: "--tafel-vergleich"), i + 1 < a.count { tafelVergleich(a[i + 1]) }
        if let i = a.firstIndex(of: "--zug-vergleich"), i + 1 < a.count { zugVergleich(Array(a[(i + 1)...])) }
        if let i = a.firstIndex(of: "--zug-lesen"), i + 5 < a.count { zugLesen(Array(a[(i + 1)...])) }
        if let i = a.firstIndex(of: "--zug-pruefen"), i + 1 < a.count { zugPruefen(a[i + 1]) }
        if a.contains("--meta-test") { metaTest() }
        if let i = a.firstIndex(of: "--update-test"), i + 1 < a.count { updateTest(URL(filePath: a[i + 1])) }
        if let i = a.firstIndex(of: "--film-test") { filmTest(Double(a[i + 1]) ?? 12, abbruch: a.contains("--abbruch")) }
        if a.contains("--analyse-test") { analyseTest(a.filter { $0.hasSuffix(".jpg") }) }
        if let i = a.firstIndex(of: "--item-test"), i + 1 < a.count { itemTest(Array(a[(i + 1)...])) }
        if let i = a.firstIndex(of: "--brett-test"), i + 1 < a.count { brettTest(Array(a[(i + 1)...])) }
        if let i = a.firstIndex(of: "--engine-partie"), i + 1 < a.count { MainActor.assumeIsolated { engineTest(Array(a[(i + 1)...])) }; return }
        if let i = a.firstIndex(of: "--feld-test"), i + 2 < a.count { feldTest(a[i + 1], a[i + 2]) }
        if let i = a.firstIndex(of: "--spaeher-test"), i + 2 < a.count { spaeherTest(a[i + 1], Int(a[i + 2]) ?? 0) }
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
