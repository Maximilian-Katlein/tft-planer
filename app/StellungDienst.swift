import Foundation
import CoreGraphics

struct StellungSpiel: Hashable {
    var runde: Runde? = nil
    var level: Int? = nil
    var gold: Int? = nil
    var hp: Int? = nil
    var augments: [String] = []
    var rang = Rang.ohne
}

@MainActor final class StellungDienst {
    var vonSelbst = true { didSet { takten() } }
    var an = true {
        didSet {
            guard an != oldValue else { return }
            generation += 1
            if !an { rechner?.gibFrei() }
            stand.verwerfe()
            stand.neuRechnen()
            naechsteLesung = .distantPast
            takten()
            zeige()
        }
    }
    var live = true { didSet { if live != oldValue { if !live { ruhe() }; takten(); zeige() } } }
    var merken = true {
        didSet {
            guard merken != oldValue else { return }
            generation += 1
            rechner?.stopp()
            stand.vergiss()
            abtakt = StellungTakt()
            naechsteLesung = .distantPast
            takten()
            zeige()
        }
    }
    var chancen = false {
        didSet {
            guard chancen != oldValue else { return }
            generation += 1
            prognoseNr += 1
            prognose.vergiss()
            naechsteLesung = .distantPast
            takten()
            zeige()
        }
    }
    var leser: GegnerLeserArt? { didSet { takten() } }
    var aufnahme: (() async -> (CGImage, CGRect)?)? { didSet { takten() } }
    var spiel: () -> StellungSpiel = { StellungSpiel() }
    var plan: () -> Plan = { Daten.plan(fuer: .engine) }
    var baue: () -> StellungRechnerArt? = { StellungRechner.mitgeliefert() }
    var beiAenderung: (() -> Void)?
    var beiAusfall: ((RechnerAus) -> Void)?
    var beiPrognose: (([PrognosePunkt]) -> Void)?
    var beiGegner: (([LeserFigur], Runde) -> Void)?

    let stand = StellungStand()
    let prognose = PrognoseStand()
    private(set) var chance: Prognose?
    private var prognoseLauf: Task<Void, Never>?
    private var prognoseNr = 0
    private var gemeldet: [PrognosePunkt] = []
    static let listenHoechstens = 3
    private(set) var rat: StellungRat?
    private(set) var karte: StellungKarte?
    private(set) var vorrang: [LeserFigur]?
    private(set) var ausgefallen: RechnerAus?
    private(set) var aktiv = false
    private(set) var rechner: StellungRechnerArt?
    private var abtakt = StellungTakt()
    private var standbilder: [(bild: CGImage, inhalt: CGRect)] = []
    private var lauf: Task<Void, Never>?
    private var generation = 0
    private var naechsteLesung = Date.distantPast
    private static let listenpause = 2.5
    private static let namenspause = 1.0
    private var naechsterBestand = Date.distantPast
    private static let bestandspause = 1.5

    var bestand = false {
        didSet {
            guard bestand != oldValue else { return }
            naechsterBestand = .distantPast
            takten()
        }
    }
    var merkeBestand: ((GegnerBild, Runde) -> Bool)?
    var berichtige: ((GegnerBild, Runde) -> GegnerBild)?
    private(set) var inPlanung = false
    private(set) var imKampf = false
    private var kampfrunde: Runde?

    func bestandFaellig() { naechsterBestand = .distantPast }

    var liest: Bool { lauf != nil }
    private var erlaubt: Bool { aktiv && live && (an || merken || chancen || bestand) }

    func partie(_ laeuft: Bool) {
        aktiv = laeuft
        takten()
        zeige()
    }

    func runde(_ r: Runde) {
        stand.neueRunde(r)
        if chancen {
            if r != prognose.runde { prognoseNr += 1 }
            prognose.neueRunde(r)
        }
        zeige()
    }

    func ende() {
        aktiv = false
        takten()
        ruhe()
    }

    func neuePartie() {
        aktiv = false
        takten()
        vergiss()
    }

    private func ruhe() {
        generation += 1
        rechner?.gibFrei()
        stand.verwerfe()
        stand.neuRechnen()
        zeige()
    }

    private func vergiss() {
        generation += 1
        rechner?.gibFrei()
        stand.vergiss()
        prognoseNr += 1
        prognose.vergiss()
        gemeldet = []
        abtakt = StellungTakt()
        zeige()
    }

    private func takten() {
        let soll = vonSelbst && erlaubt && (merken || chancen || bestand || ausgefallen == nil) && leser != nil && aufnahme != nil
        guard soll != (lauf != nil) else { return }
        guard soll else {
            lauf?.cancel()
            lauf = nil
            return
        }
        lauf = Task { [weak self] in
            while !Task.isCancelled {
                guard let pause = await self?.schritt() else { return }
                try? await Task.sleep(for: .seconds(pause))
            }
        }
    }

    @discardableResult func schritt(jetzt: Date = Date()) async -> Double {
        guard let leser, let aufnahme, erlaubt, let r = spiel().runde else { return StellungTakt.ruhe }
        let g = generation, merkt = merken, rechnet = an && ausgefallen == nil, sagt = chancen
        let haelt = bestand
        guard merkt || rechnet || sagt || haelt else { return StellungTakt.ruhe }
        guard let (bild, inhalt) = await aufnahme(), g == generation else { return StellungTakt.ruhe }
        let blick = await Task.detached(priority: .userInitiated) { leser.blick(bild, inhalt: inhalt) }.value
        guard g == generation, spiel().runde == r else { return StellungTakt.ruhe }
        inPlanung = blick.imSpiel && (blick.phase == .planung || blick.phase == .planungEnde)
        let kaempft = blick.imSpiel && blick.phase == .kampf || !inPlanung && imKampf && kampfrunde == r
        if kaempft { kampfrunde = r }
        if kaempft != imKampf {
            imKampf = kaempft
            beiAenderung?()
        }
        if sagt {
            if r != prognose.runde { prognoseNr += 1 }
            prognose.neueRunde(r)
            if blick.imSpiel && blick.phase == .kampf { prognose.kampf(r, zeichen: blick.sieg) }
        }
        let (schritt, pause) = abtakt.weiter(r, blick, merken: merkt, jetzt: jetzt)
        if schritt == .halten {
            standbilder = (abtakt.frisch ? [] : standbilder.prefix(1)) + [(bild, inhalt)]
            rechner?.stopp()
            stand.neueRunde(r)
            stand.verwerfe()
            zeige()
            return pause
        }
        let start = schritt == .auswerten ? [standbilder.last, standbilder.count > 1 ? standbilder.first : nil].compactMap { $0 } : []
        if schritt != .nichts || abtakt.fertig { standbilder = [] }
        var gelesen: GegnerBild?
        var kampfbilder: [GegnerBild] = []
        let eigene = rechnet || haelt && jetzt >= naechsterBestand
        if schritt == .auswerten {
            kampfbilder = await Task.detached(priority: .userInitiated) { start.compactMap { leser.lies($0.bild, inhalt: $0.inhalt, eigene: sagt && merkt, gegner: merkt) } }.value
            guard g == generation, spiel().runde == r, erlaubt else { return pause }
        } else if schritt == .planung, eigene || merkt && (jetzt >= naechsteLesung || !StellungRegeln.kampfrunde(r) || stand.karte == nil) {
            gelesen = await Task.detached(priority: .userInitiated) { leser.lies(bild, inhalt: inhalt, eigene: eigene, gegner: merkt) }.value
            guard g == generation, spiel().runde == r, erlaubt else { return pause }
            naechsteLesung = jetzt.addingTimeInterval(Self.listenpause)
            if eigene && haelt, let roh = gelesen { gelesen = berichtige?(roh, r) ?? roh }
            if eigene && haelt, let gelesen { naechsterBestand = jetzt.addingTimeInterval(merkeBestand?(gelesen, r) == true ? Self.bestandspause : Self.listenpause) }
            if !rechnet {
                gelesen?.eigene = []
                gelesen?.bank = []
            }
        }
        if rechnet, blick.imSpiel && (blick.phase == .planung || blick.phase == .planungEnde) {
            bereiteRechner()?.vorbereite()
            guard g == generation else { return StellungTakt.ruhe }
        }
        let planung = blick.imSpiel && (blick.phase == .planung || blick.phase == .planungEnde)
        if sagt, planung, let liste = gelesen?.liste, !liste.isEmpty { prognose.lies(liste, r) }
        if sagt, !merkt, planung, !prognose.planungVorbei, prognose.lesungen < Self.listenHoechstens, jetzt >= prognose.naechsteLesung {
            let liste = await Task.detached(priority: .utility) { leser.liste(bild, inhalt: inhalt) }.value
            guard g == generation, spiel().runde == r, erlaubt else { return pause }
            prognose.naechsteLesung = jetzt.addingTimeInterval(Self.listenpause)
            if !liste.isEmpty {
                prognose.lies(liste, r)
                prognose.lesungen += 1
            }
        }
        stand.neueRunde(r)
        for b in kampfbilder {
            stand.kampf(b, r, merken: merkt)
            beiGegner?(b.gegner, r)
        }
        if stand.kampfGelesen { abtakt.abschluss() }
        if abtakt.fertig { stand.abschliessen() }
        if stand.nameFehlt, blick.phase == .kampf {
            let liste = stand.namenliste
            let name = await Task.detached(priority: .userInitiated) { leser.name(bild, inhalt: inhalt, liste: liste) }.value
            guard g == generation, spiel().runde == r, erlaubt else { return pause }
            if let name { stand.benenne(name) }
        }
        if sagt {
            if let p = stand.paarung { prognose.merke(p) }
            else if !kampfbilder.isEmpty, let name = Namensabgleich.gegner(kampfbilder.map(\.gegnername), stand.namenliste) { prognose.gegner(name) }
            rechnePrognose()
        }
        if blick.phase == .kampf {
            rechner?.stopp()
            stand.verwerfe()
        } else if let gelesen, schritt == .planung {
            let s = spiel()
            let umfeld = StellungUmfeld(runde: r, level: s.level, hp: s.hp, gold: s.gold, augments: s.augments, merken: merkt, feld: rechnet ? StellungFeld.aus(plan(), r, s.rang) : [], rechnen: rechnet)
            if let anfrage = stand.planung(gelesen, umfeld) { bereiteRechner()?.rechne(anfrage) }
        }
        zeige()
        if stand.nameFehlt, blick.phase == .kampf { return min(pause, Self.namenspause) }
        return schritt == .planung && rat?.passt == false ? StellungTakt.schnell : pause
    }

    private func bereiteRechner() -> StellungRechnerArt? {
        if rechner == nil {
            rechner = baue()
            rechner?.beiAntwort = { [weak self] a in self?.antwort(a) }
            rechner?.beiAusfall = { [weak self] g in self?.ausfall(g) }
        }
        if rechner == nil { ausfall(.daten) }
        return rechner
    }

    private func antwort(_ a: StellungAntwort) {
        guard erlaubt, an else { return }
        if stand.antwort(a) { zeige() }
    }

    private func ausfall(_ grund: RechnerAus) {
        guard ausgefallen == nil else { return }
        ausgefallen = grund
        generation += 1
        stand.verwerfe()
        rechner?.gibFrei()
        takten()
        zeige()
        beiAusfall?(grund)
    }

    private func rechnePrognose() {
        guard let auftrag = prognose.auftrag() else { return }
        prognoseNr += 1
        let nr = prognoseNr
        prognoseLauf = Task { [weak self] in
            let ergebnis = await Task.detached(priority: .utility) { PrognoseModell.mitgeliefert?.rechne(auftrag.0, vorher: auftrag.1) }.value
            guard let self, let ergebnis, nr == prognoseNr else { return }
            prognose.uebernimm(ergebnis)
            zeige()
        }
    }

    func prognoseFertig() async { await prognoseLauf?.value }

    private func zeige() {
        if chancen, prognose.verlauf != gemeldet {
            gemeldet = prognose.verlauf
            beiPrognose?(gemeldet)
        }
        let neueChance = erlaubt && chancen ? prognose.ergebnis : nil
        let neu = erlaubt && an ? stand.rat : nil
        let felder = neu == nil ? nil : stand.vorrang
        let gegner = erlaubt && merken ? stand.karte : nil
        guard neu != rat || felder != vorrang || gegner != karte || neueChance != chance else { return }
        chance = neueChance
        rat = neu
        karte = gegner
        vorrang = felder
        beiAenderung?()
    }
}
