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
    var leser: GegnerLeserArt? { didSet { takten() } }
    var aufnahme: (() async -> (CGImage, CGRect)?)? { didSet { takten() } }
    var spiel: () -> StellungSpiel = { StellungSpiel() }
    var plan: () -> Plan = { Daten.plan(fuer: .engine) }
    var baue: () -> StellungRechnerArt? = { StellungRechner.mitgeliefert() }
    var beiAenderung: (() -> Void)?
    var beiAusfall: ((RechnerAus) -> Void)?

    let stand = StellungStand()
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

    var liest: Bool { lauf != nil }
    private var erlaubt: Bool { aktiv && live && (an || merken) }

    func partie(_ laeuft: Bool) {
        aktiv = laeuft
        takten()
        zeige()
    }

    func runde(_ r: Runde) {
        stand.neueRunde(r)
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
        abtakt = StellungTakt()
        zeige()
    }

    private func takten() {
        let soll = vonSelbst && erlaubt && (merken || ausgefallen == nil) && leser != nil && aufnahme != nil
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
        let g = generation, merkt = merken, rechnet = an && ausgefallen == nil
        guard merkt || rechnet else { return StellungTakt.ruhe }
        guard let (bild, inhalt) = await aufnahme(), g == generation else { return StellungTakt.ruhe }
        let blick = await Task.detached(priority: .userInitiated) { leser.blick(bild, inhalt: inhalt) }.value
        guard g == generation, spiel().runde == r else { return StellungTakt.ruhe }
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
        if schritt == .auswerten {
            kampfbilder = await Task.detached(priority: .userInitiated) { start.compactMap { leser.lies($0.bild, inhalt: $0.inhalt, eigene: false, gegner: merkt) } }.value
            guard g == generation, spiel().runde == r, erlaubt else { return pause }
        } else if schritt == .planung, rechnet || jetzt >= naechsteLesung || !StellungRegeln.kampfrunde(r) || stand.karte == nil {
            gelesen = await Task.detached(priority: .userInitiated) { leser.lies(bild, inhalt: inhalt, eigene: rechnet, gegner: merkt) }.value
            guard g == generation, spiel().runde == r, erlaubt else { return pause }
            naechsteLesung = jetzt.addingTimeInterval(Self.listenpause)
        }
        if rechnet, blick.imSpiel && (blick.phase == .planung || blick.phase == .planungEnde) {
            bereiteRechner()?.vorbereite()
            guard g == generation else { return StellungTakt.ruhe }
        }
        stand.neueRunde(r)
        for b in kampfbilder { stand.kampf(b, r, merken: merkt) }
        if stand.kampfGelesen { abtakt.abschluss() }
        if abtakt.fertig { stand.abschliessen() }
        if stand.nameFehlt, blick.phase == .kampf {
            let liste = stand.namenliste
            let name = await Task.detached(priority: .userInitiated) { leser.name(bild, inhalt: inhalt, liste: liste) }.value
            guard g == generation, spiel().runde == r, erlaubt else { return pause }
            if let name { stand.benenne(name) }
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

    private func zeige() {
        let neu = erlaubt && an ? stand.rat : nil
        let felder = neu == nil ? nil : stand.vorrang
        let gegner = erlaubt && merken ? stand.karte : nil
        guard neu != rat || felder != vorrang || gegner != karte else { return }
        rat = neu
        karte = gegner
        vorrang = felder
        beiAenderung?()
    }
}
