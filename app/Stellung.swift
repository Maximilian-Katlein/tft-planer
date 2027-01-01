import Foundation
import CoreGraphics

enum GegnerPhase: Hashable { case unklar, planung, planungEnde, kampf }

struct BildPunkt: Hashable { let x, y: Int }

struct GegnerBlick: Hashable {
    var phase: GegnerPhase
    var roteBalken: Int
    var imSpiel = true
    var start = false
    var rote: [BildPunkt] = []
    var sieg: Bool? = nil
}

struct LeserFigur: Hashable {
    var unit: String?
    var sterne = 0
    var items: [String] = []
    var row: Int
    var col: Int
    var sicher = 1.0
    var moeglich: [UnitWert] = []
}

struct UnitWert: Hashable {
    let unit: String
    let wert: Double
}

struct ListenZeile: Hashable {
    var name: String
    var hp: Int?
    var marke = false
    var eigen = false
    var level: Int? = nil
    var sieg: Bool? = nil
}

struct GegnerBild: Hashable {
    var phase: GegnerPhase
    var eigene: [LeserFigur] = []
    var gegner: [LeserFigur] = []
    var liste: [ListenZeile] = []
    var gegnername: String? = nil
    var gegnerLevel: Int? = nil
    var startbild = true
    var bank: [BankFigur] = []
    var ruhig = true
    var frei: Bool? = nil
}

protocol GegnerLeserArt: AnyObject, Sendable {
    func blick(_ bild: CGImage, inhalt: CGRect) -> GegnerBlick
    func lies(_ bild: CGImage, inhalt: CGRect, eigene: Bool, gegner: Bool) -> GegnerBild?
    func name(_ bild: CGImage, inhalt: CGRect, liste: [ListenZeile]) -> String?
    func liste(_ bild: CGImage, inhalt: CGRect) -> [ListenZeile]
    func tafel(_ bild: CGImage, inhalt: CGRect) -> TafelFigur?
}

extension GegnerLeserArt {
    func liste(_ bild: CGImage, inhalt: CGRect) -> [ListenZeile] { [] }
    func tafel(_ bild: CGImage, inhalt: CGRect) -> TafelFigur? { nil }
}

struct StellungUnit: Codable, Hashable {
    var unit: String
    var sterne: Int
    var items: [String]
    var row: Int
    var col: Int
    var fest = false
}

struct StellungIch: Codable, Hashable {
    var level: Int
    var hp: Int
    var gold: Int
    var augments: [String]
    var units: [StellungUnit]
}

struct StellungGegner: Codable, Hashable {
    var name: String
    var gewicht: Double
    var alter: Int
    var bekannt: Bool
    var level: Int
    var units: [StellungUnit]
}

struct StellungAnfrage: Codable, Hashable {
    var nr: Int
    var stage: Int
    var round: Int
    var budgetMs: Int
    var samen: Int
    var maxZuege: Int
    var ich: StellungIch
    var gegner: [StellungGegner]

    var json: String {
        let e = JSONEncoder()
        e.outputFormatting = .sortedKeys
        return (try? e.encode(self)).map { String(decoding: $0, as: UTF8.self) } ?? "{}"
    }
}

struct StellungQuote: Codable, Hashable {
    var quote: Double
    var n: Double? = nil
    var je: [String: Double]? = nil
}

struct StellungZug: Codable, Hashable {
    var unit: Int
    var von: [Int]?
    var nach: [Int]?
    var tausch: Int? = nil
}

struct StellungAntwort: Codable, Hashable {
    static let zwischen = "zwischen", fertig = "fertig", fehler = "fehler"

    var art: String
    var nr: Int? = nil
    var ms: Double? = nil
    var kaempfe: Double? = nil
    var vorher: StellungQuote? = nil
    var nachher: StellungQuote? = nil
    var zuege: [StellungZug]? = nil
    var sicher: Bool? = nil

    static func lesen(_ text: String) -> StellungAntwort? {
        try? JSONDecoder().decode(StellungAntwort.self, from: Data(text.utf8))
    }
}

struct GegnerBrett: Hashable {
    let name: String
    let units: [StellungUnit]
    let level: Int
    let runde: Runde
}

enum StellungRegeln {
    static let reihen = 4, spalten = 7, budgetMs = 1800, samen = 1, maxZuege = 3, bilderJeKampf = 3, mindestBalken = 3, feldAlter = 3
    static let unbekannt = "?"

    static func kampfrunde(_ r: Runde) -> Bool { r.stage >= 2 && r.round != 4 && r.round != 7 }

    static func abstand(_ von: Runde, _ bis: Runde) -> Int { max(0, (bis.stage - von.stage) * 7 + bis.round - von.round) }

    static func kerne(_ prozessoren: Int) -> Int { min(max(prozessoren - 2, 1), 4) }

    static func aufDemBrett(_ row: Int, _ col: Int) -> Bool { (0..<reihen).contains(row) && (0..<spalten).contains(col) }
}

private func gereiht<T>(_ l: [T], _ davor: (T, T) -> Bool) -> [T] {
    l.enumerated().sorted { davor($0.element, $1.element) || !davor($1.element, $0.element) && $0.offset < $1.offset }.map(\.element)
}

private func gruppiert<T, K: Hashable>(_ l: [T], _ schluessel: (T) -> K) -> [(K, [T])] {
    var reihe: [K] = [], je: [K: [T]] = [:]
    for e in l {
        let k = schluessel(e)
        if je[k] == nil { reihe.append(k) }
        je[k, default: []].append(e)
    }
    return reihe.map { ($0, je[$0]!) }
}

enum Namensabgleich {
    static func kurz(_ name: String?) -> String { (name ?? "").lowercased().filter { $0.isLetter || $0.isWholeNumber } }

    static func aehnlich(_ a: String?, _ b: String?) -> Double {
        let x = Array(kurz(a)), y = Array(kurz(b))
        if x.isEmpty || y.isEmpty { return 0 }
        if x == y { return 1 }
        if min(x.count, y.count) < 3 { return 0 }
        var zeile = Array(0...y.count)
        for i in 1...x.count {
            var schraeg = zeile[0]
            zeile[0] = i
            for j in 1...y.count {
                let oben = zeile[j]
                zeile[j] = min(zeile[j] + 1, zeile[j - 1] + 1, schraeg + (x[i - 1] == y[j - 1] ? 0 : 1))
                schraeg = oben
            }
        }
        return 1 - Double(zeile[y.count]) / Double(max(x.count, y.count))
    }

    static func bester(_ gelesen: String?, _ namen: [String], _ mindest: Double) -> String? {
        let rang = gereiht(gruppiert(namen) { $0 }.map { (name: $0.0, wert: aehnlich(gelesen, $0.0)) }.filter { $0.wert >= mindest }) { $0.wert > $1.wert }
        guard let erster = rang.first, rang.count == 1 || erster.wert > rang[1].wert else { return nil }
        return erster.name
    }

    static func gegner(_ gelesen: [String?], _ zeilen: [ListenZeile]) -> String? {
        let fremde = zeilen.filter { !$0.eigen && $0.hp != 0 && !kurz($0.name).isEmpty }
        let markiert = fremde.filter(\.marke).map(\.name)
        let lesbar = gelesen.filter { kurz($0).count >= 2 }
        for (namen, mindest) in [(markiert, 0.6), (fremde.map(\.name), markiert.isEmpty ? 0.7 : 0.8)] {
            let treffer = gruppiert(lesbar.compactMap { bester($0, namen, mindest) }) { $0 }
            if let erster = gereiht(treffer, { $0.1.count > $1.1.count }).first { return erster.0 }
        }
        return markiert.count == 1 ? markiert[0] : nil
    }
}

struct Gegnergedaechtnis {
    private var eintraege: [(kurz: String, brett: GegnerBrett)] = []
    private(set) var stand = 0

    var bretter: [GegnerBrett] { eintraege.map(\.brett) }

    static func mische(_ bilder: [[LeserFigur]]) -> [StellungUnit] {
        let gueltig = bilder.map { $0.filter { $0.unit != nil && StellungRegeln.aufDemBrett($0.row, $0.col) } }
        var hoechstens: [String: Int] = [:]
        for b in gueltig { for (u, l) in gruppiert(b, { $0.unit! }) { hoechstens[u] = max(hoechstens[u] ?? 0, l.count) } }
        let alle = gueltig.enumerated().flatMap { i, b in b.map { (figur: $0, bild: i) } }
        let felder: [(unit: StellungUnit, zuerst: Int, sicher: Double)] = gruppiert(alle) { $0.figur.row * StellungRegeln.spalten + $0.figur.col }.map { _, g in
            let beste = gereiht(g) { $0.figur.sicher != $1.figur.sicher ? $0.figur.sicher > $1.figur.sicher : $0.bild < $1.bild }[0].figur
            let gleiche = g.filter { $0.figur.unit == beste.unit }
            let items = gereiht(gleiche.map(\.figur.items)) { $0.count > $1.count }[0]
            let sterne = beste.sterne > 0 ? beste.sterne : gleiche.map(\.figur.sterne).max()!
            return (unit: StellungUnit(unit: beste.unit!, sterne: min(max(sterne, 1), 3), items: Array(items.prefix(3)), row: beste.row, col: beste.col),
                    zuerst: gleiche.map(\.bild).min()!, sicher: beste.sicher)
        }
        let erkannt = gruppiert(felder) { $0.unit.unit }
            .flatMap { u, l in gereiht(l) { $0.zuerst != $1.zuerst ? $0.zuerst < $1.zuerst : $0.sicher > $1.sicher }.prefix(hoechstens[u] ?? 0) }
            .map(\.unit)
        let offen = (bilder.first ?? []).filter { f in f.unit == nil && StellungRegeln.aufDemBrett(f.row, f.col) && !erkannt.contains { $0.row == f.row && $0.col == f.col } }
            .map { StellungUnit(unit: StellungRegeln.unbekannt, sterne: min(max($0.sterne, 1), 3), items: Array($0.items.prefix(3)), row: $0.row, col: $0.col) }
        return (erkannt + offen).sorted { ($0.row, $0.col) < ($1.row, $1.col) }
    }

    @discardableResult mutating func merke(_ bilder: [GegnerBild], marken: [ListenZeile], runde: Runde) -> GegnerBrett? {
        guard !bilder.isEmpty else { return nil }
        let zeilen = !marken.isEmpty ? marken : bilder.map(\.liste).first { !$0.isEmpty } ?? []
        guard let name = Namensabgleich.gegner(bilder.map(\.gegnername), zeilen) else { return nil }
        let units = Self.mische(bilder.map(\.gegner))
        guard units.contains(where: { $0.unit != StellungRegeln.unbekannt }) else { return nil }
        let level = bilder.compactMap(\.gegnerLevel).first { $0 > 0 } ?? units.count
        let brett = GegnerBrett(name: name, units: units, level: min(max(level, units.count, 1), 10), runde: runde)
        if let alt = schluessel(name) { eintraege.removeAll { $0.kurz == alt } }
        eintraege.append((Namensabgleich.kurz(name), brett))
        stand += 1
        return brett
    }

    private func schluessel(_ name: String) -> String? {
        let kurz = Namensabgleich.kurz(name)
        return eintraege.contains { $0.kurz == kurz } ? kurz : Namensabgleich.bester(kurz, eintraege.map(\.kurz), 0.8)
    }

    func finde(_ name: String) -> GegnerBrett? {
        guard let k = schluessel(name) else { return nil }
        return eintraege.first { $0.kurz == k }?.brett
    }

    mutating func leere() {
        guard !eintraege.isEmpty else { return }
        eintraege = []
        stand += 1
    }

    static func moegliche(_ liste: [ListenZeile]) -> [ListenZeile] {
        let lebend = liste.filter { !$0.eigen && $0.hp != 0 && !Namensabgleich.kurz($0.name).isEmpty }
        let markiert = lebend.filter(\.marke)
        return markiert.isEmpty ? lebend : markiert
    }
}

enum StellungFeld {
    static let anzahl = 4

    private static func deckel(_ r: Runde, _ kosten: Int) -> Int { r.stage <= 2 ? (kosten <= 2 ? 2 : 1) : r.stage == 3 || r.stage == 4 && kosten >= 4 ? 2 : 3 }

    static func aus(_ plan: Plan, _ runde: Runde, _ rang: Rang) -> [StellungGegner] {
        let starke = gereiht(plan.comps.map { (comp: $0, wert: Double($0.schnitt(fuer: rang)) ?? 0) }.filter { $0.wert > 0 }) { $0.wert < $1.wert }
        return starke.prefix(anzahl).enumerated().compactMap { i, t -> StellungGegner? in
            let c = t.comp, phase = c.index(fuer: runde)
            let halter = (c.phasen.indices.contains(phase) ? c.phasen[phase].halter : nil) ?? c.items
            let units = c.aktuelleAufstellung(phaseIndex: phase).map { h in
                StellungUnit(unit: h.bild, sterne: min(max(h.sterne ?? 2, 1), deckel(runde, h.kosten)),
                             items: halter.first { $0.unit.bild == h.bild }?.items.prefix(3).map(\.bild) ?? [], row: h.row, col: h.col)
            }
            return units.isEmpty ? nil : StellungGegner(name: "f\(i + 1)", gewicht: 1, alter: StellungRegeln.feldAlter, bekannt: true, level: min(units.count, 10), units: units)
        }
    }
}

struct StellungUmfeld: Hashable {
    var runde: Runde
    var level: Int?
    var hp: Int?
    var gold: Int?
    var augments: [String] = []
    var merken = true
    var feld: [StellungGegner] = []
    var rechnen = true
}

struct StellungPfeil: Hashable {
    let nr: Int
    let unit: String
    let row, col, zielRow, zielCol: Int
    let tausch: Bool
}

struct StellungRivale: Hashable {
    let name: String
    var units: [StellungUnit] = []
    var staerkste: [StellungUnit] = []
    var traeger: StellungUnit?
    var aus: Runde?

    var bekannt: Bool { !units.isEmpty }

    static func platz(_ u: StellungUnit) -> (x: Double, y: Int) { (Double(6 - u.col) + (u.row % 2 == 0 ? 0.5 : 0), 3 - u.row) }
}

struct StellungKarte: Hashable {
    let rivalen: [StellungRivale]
}

struct StellungRat: Hashable {
    var pfeile: [StellungPfeil]
    var gegenFeld: Bool

    var passt: Bool { pfeile.isEmpty }
}

enum StellungZuege {
    static func ergaenzt(_ jetzt: [LeserFigur], _ vorher: [LeserFigur]) -> [LeserFigur] {
        jetzt.map { f in
            guard f.unit == nil, let v = vorher.first(where: { $0.row == f.row && $0.col == f.col && $0.unit != nil }), f.sterne <= 0 || v.sterne <= 0 || f.sterne == v.sterne else { return f }
            var n = f
            n.unit = v.unit
            if n.sterne <= 0 { n.sterne = v.sterne }
            if n.items.count < v.items.count { n.items = v.items }
            return n
        }
    }

    private static func gleich(_ f: LeserFigur, _ u: StellungUnit) -> Bool { f.unit == u.unit && (f.sterne <= 0 || min(max(f.sterne, 1), 3) == u.sterne) }

    static func gueltig(_ z: StellungZug, _ units: Int) -> Bool {
        guard z.unit >= 0, z.unit < units, let n = z.nach, n.count == 2, StellungRegeln.aufDemBrett(n[0], n[1]) else { return false }
        return z.von?.count == 2
    }

    private static func brauchbar(_ zuege: [StellungZug], _ units: Int) -> [StellungZug] {
        Array(zuege.filter { gueltig($0, units) }.prefix(StellungRegeln.maxZuege))
    }

    static func offen(_ zuege: [StellungZug], _ gefragt: [StellungUnit], _ jetzt: [LeserFigur]) -> [StellungPfeil] {
        let gueltige = brauchbar(zuege, gefragt.count)
        let ziele = Set(gueltige.map { $0.nach![0] * StellungRegeln.spalten + $0.nach![1] })
        var vergeben = Set<Int>(), pfeile: [StellungPfeil] = []
        for (i, z) in gueltige.enumerated() {
            if gueltige.prefix(i).contains(where: { $0.tausch == z.unit && $0.von == z.nach }) { continue }
            let u = gefragt[z.unit], zr = z.nach![0], zc = z.nach![1]
            let dort = jetzt.first { $0.row == zr && $0.col == zc }
            if let dort, dort.unit == nil || gleich(dort, u) { continue }
            func frei(_ f: LeserFigur) -> Bool { !vergeben.contains(f.row * StellungRegeln.spalten + f.col) }
            guard let hier = jetzt.first(where: { gleich($0, u) && $0.row == z.von![0] && $0.col == z.von![1] && frei($0) })
                    ?? jetzt.first(where: { gleich($0, u) && !ziele.contains($0.row * StellungRegeln.spalten + $0.col) && frei($0) }) else { continue }
            vergeben.insert(hier.row * StellungRegeln.spalten + hier.col)
            pfeile.append(StellungPfeil(nr: i + 1, unit: u.unit, row: hier.row, col: hier.col, zielRow: zr, zielCol: zc, tausch: dort != nil))
        }
        return pfeile
    }

    static func getan(_ zuege: [StellungZug], _ gefragt: [StellungUnit], _ jetzt: [LeserFigur]) -> Bool {
        let gueltige = brauchbar(zuege, gefragt.count)
        return !gueltige.isEmpty && gueltige.allSatisfy { z in jetzt.contains { $0.row == z.nach![0] && $0.col == z.nach![1] && gleich($0, gefragt[z.unit]) } }
    }

    static func ziel(_ jetzt: [LeserFigur], _ pfeile: [StellungPfeil]) -> [LeserFigur] {
        var felder = Dictionary(jetzt.map { ($0.row * StellungRegeln.spalten + $0.col, $0) }) { a, _ in a }
        for p in pfeile {
            let von = p.row * StellungRegeln.spalten + p.col, nach = p.zielRow * StellungRegeln.spalten + p.zielCol
            guard var hier = felder.removeValue(forKey: von) else { continue }
            if var dort = felder.removeValue(forKey: nach) {
                (dort.row, dort.col) = (p.row, p.col)
                felder[von] = dort
            }
            (hier.row, hier.col) = (p.zielRow, p.zielCol)
            felder[nach] = hier
        }
        return felder.values.sorted { ($0.row, $0.col) < ($1.row, $1.col) }
    }
}

final class StellungStand {
    private let kosten: (String) -> Int
    private var kampfbilder: [GegnerBild] = []
    private var liste: [ListenZeile] = []
    private var eigene: [LeserFigur] = []
    private var runde: Runde?
    private var gelesen: String?
    private var gerechnet: String?
    private var nr = 0
    private var anfrage: StellungAnfrage?
    private var beantwortet: StellungAnfrage?
    private var antwort: StellungAntwort?
    private var gegenFeld = false
    private var offenGegenFeld = false
    private var inPlanung = false
    private var geraten = false

    private(set) var gedaechtnis = Gegnergedaechtnis()
    private(set) var kampfGelesen = false
    private(set) var paarung: Paarung?
    private var namenlos: [GegnerBild] = []

    var nameFehlt: Bool { !namenlos.isEmpty }

    var namenliste: [ListenZeile] {
        let l = !liste.isEmpty ? liste : namenlos.map(\.liste).first { !$0.isEmpty } ?? []
        return Gegnergedaechtnis.moegliche(l)
    }

    init(kosten: @escaping (String) -> Int = { Daten.unitOderStart($0)?.kosten ?? 1 }) {
        self.kosten = kosten
    }

    var rat: StellungRat? {
        guard let antwort, let beantwortet else { return nil }
        guard antwort.sicher == true, let zuege = antwort.zuege, !zuege.isEmpty else { return StellungRat(pfeile: [], gegenFeld: gegenFeld) }
        let p = pfeile
        if Stellung.stoertGargoyle(p, eigene) { return StellungRat(pfeile: [], gegenFeld: gegenFeld) }
        if p.isEmpty, !StellungZuege.getan(zuege, beantwortet.ich.units, eigene) { return nil }
        return StellungRat(pfeile: p, gegenFeld: gegenFeld)
    }

    var karte: StellungKarte? {
        guard inPlanung else { return nil }
        let naechste = Gegnergedaechtnis.moegliche(liste).filter(\.marke).map { rivale($0.name, gedaechtnis.finde($0.name)) }
        return naechste.contains(where: \.bekannt) ? StellungKarte(rivalen: naechste) : nil
    }

    private func rivale(_ name: String, _ brett: GegnerBrett?) -> StellungRivale {
        guard let brett else { return StellungRivale(name: name) }
        func wert(_ u: StellungUnit) -> Int { max(1, kosten(u.unit)) * (u.sterne >= 3 ? 9 : u.sterne == 2 ? 3 : 1) * (1 + u.items.count) }
        let reihe = gereiht(brett.units.filter { $0.unit != StellungRegeln.unbekannt }) { wert($0) > wert($1) }
        return StellungRivale(name: name, units: brett.units, staerkste: Array(reihe.prefix(3)), traeger: reihe.first { $0.row >= 2 && !$0.items.isEmpty }, aus: brett.runde)
    }

    private var pfeile: [StellungPfeil] {
        guard let antwort, antwort.sicher == true, let zuege = antwort.zuege, let beantwortet else { return [] }
        return StellungZuege.offen(zuege, beantwortet.ich.units, eigene)
    }

    var vorrang: [LeserFigur]? { geraten && antwort != nil ? StellungZuege.ziel(eigene, pfeile) : nil }

    func neueRunde(_ r: Runde) {
        guard r != runde else { return }
        abschliessen()
        runde = r
        kampfGelesen = false
        kampfbilder = []
        namenlos = []
        liste = []
        paarung = nil
        gelesen = nil
        gerechnet = nil
        verwerfe()
    }

    func verwerfe() {
        anfrage = nil
        beantwortet = nil
        antwort = nil
        geraten = false
        inPlanung = false
    }

    func neuRechnen() {
        gerechnet = nil
        anfrage = nil
    }

    func vergiss() {
        runde = nil
        kampfGelesen = false
        kampfbilder = []
        namenlos = []
        liste = []
        paarung = nil
        eigene = []
        gelesen = nil
        gerechnet = nil
        gedaechtnis.leere()
        verwerfe()
    }

    func planung(_ bild: GegnerBild, _ umfeld: StellungUmfeld) -> StellungAnfrage? {
        neueRunde(umfeld.runde)
        abschliessen()
        inPlanung = true
        if umfeld.merken && !bild.liste.isEmpty { liste = bild.liste }
        if !umfeld.merken { liste = [] }
        guard umfeld.rechnen else { return nil }
        eigene = StellungZuege.ergaenzt(bild.eigene.filter { StellungRegeln.aufDemBrett($0.row, $0.col) }, eigene)
        let units = gereiht(eigene) { ($0.row, $0.col) < ($1.row, $1.col) }
            .map { StellungUnit(unit: $0.unit ?? StellungRegeln.unbekannt, sterne: min(max($0.sterne, 1), 3), items: Array($0.items.prefix(3)), row: $0.row, col: $0.col) }
        guard eigene.contains(where: { $0.unit != nil }), StellungRegeln.kampfrunde(umfeld.runde) else { return nil }
        let neu = signatur(units, umfeld)
        let gleich = neu == gelesen
        gelesen = neu
        guard gleich, neu != gerechnet else { return nil }
        let (gegner, feld) = gegner(umfeld)
        guard gegner.contains(where: { !$0.units.isEmpty }) else { return nil }
        gerechnet = neu
        offenGegenFeld = feld
        let ich = StellungIch(level: min(max(umfeld.level ?? units.count, 1), 10), hp: umfeld.hp ?? 100, gold: umfeld.gold ?? 0, augments: umfeld.augments, units: units)
        nr += 1
        anfrage = StellungAnfrage(nr: nr, stage: umfeld.runde.stage, round: umfeld.runde.round, budgetMs: StellungRegeln.budgetMs, samen: StellungRegeln.samen, maxZuege: StellungRegeln.maxZuege, ich: ich, gegner: gegner)
        return anfrage
    }

    private func signatur(_ units: [StellungUnit], _ umfeld: StellungUmfeld) -> String {
        let eigen = units.map { "\($0.unit),\($0.sterne),\($0.row),\($0.col),\($0.items.sorted().joined(separator: "+"))" }.joined(separator: ";")
        let marken = Gegnergedaechtnis.moegliche(liste).filter(\.marke).map { Namensabgleich.kurz($0.name) }.sorted().joined(separator: ";")
        return [umfeld.runde.text, umfeld.level.map { String($0) } ?? "", String(umfeld.merken), String(gedaechtnis.stand), eigen, marken, umfeld.augments.joined(separator: ";")].joined(separator: "|")
    }

    private func gegner(_ umfeld: StellungUmfeld) -> ([StellungGegner], Bool) {
        guard umfeld.merken else { return (umfeld.feld, true) }
        var moeglich: [(name: String, brett: GegnerBrett?)] = Gegnergedaechtnis.moegliche(liste).map { (name: $0.name, brett: gedaechtnis.finde($0.name)) }
        if liste.isEmpty { moeglich = gedaechtnis.bretter.map { (name: $0.name, brett: $0) } }
        guard moeglich.contains(where: { $0.brett != nil }) else { return (umfeld.feld, true) }
        let geschaetzt = moeglich.map { $0.brett?.level ?? 0 }.max() ?? 0
        let gegner = moeglich.enumerated().map { i, m -> StellungGegner in
            if let b = m.brett { return StellungGegner(name: "g\(i + 1)", gewicht: 1, alter: StellungRegeln.abstand(b.runde, umfeld.runde), bekannt: true, level: b.level, units: b.units) }
            return StellungGegner(name: "g\(i + 1)", gewicht: 1, alter: 0, bekannt: false, level: geschaetzt, units: [])
        }
        return (gegner, false)
    }

    func kampf(_ bild: GegnerBild, _ r: Runde, merken: Bool) {
        neueRunde(r)
        guard merken, !kampfGelesen, StellungRegeln.kampfrunde(r), bild.startbild, bild.gegner.count >= StellungRegeln.mindestBalken else { return }
        kampfbilder.append(bild)
        if kampfbilder.count >= StellungRegeln.bilderJeKampf { abschliessen() }
    }

    func abschliessen() {
        guard !kampfGelesen, !kampfbilder.isEmpty, let runde else { return }
        namenlos = gedaechtnis.merke(kampfbilder, marken: liste, runde: runde) == nil ? kampfbilder : []
        merkePaarung(kampfbilder, liste, runde)
        kampfGelesen = true
        kampfbilder = []
    }

    func benenne(_ gelesen: String) {
        guard !namenlos.isEmpty, let runde else { return }
        let bilder = namenlos.map { b in
            var n = b
            n.gegnername = gelesen
            return n
        }
        merkePaarung(bilder, namenliste, runde)
        if gedaechtnis.merke(bilder, marken: namenliste, runde: runde) != nil { namenlos = [] }
    }

    private func merkePaarung(_ bilder: [GegnerBild], _ zeilen: [ListenZeile], _ runde: Runde) {
        guard let name = Namensabgleich.gegner(bilder.map(\.gegnername), zeilen) else { return }
        paarung = Paarung(runde: runde, name: name, eigen: Gegnergedaechtnis.mische(bilder.map(\.eigene)), gegner: Gegnergedaechtnis.mische(bilder.map(\.gegner)))
    }

    @discardableResult func antwort(_ a: StellungAntwort) -> Bool {
        guard let anfrage, a.nr == anfrage.nr else { return false }
        if a.art == StellungAntwort.fehler {
            antwort = nil
            beantwortet = nil
            return true
        }
        if a.art == StellungAntwort.zwischen && !(a.sicher == true && !(a.zuege ?? []).isEmpty) { return false }
        guard a.vorher != nil else { return false }
        antwort = a
        beantwortet = anfrage
        gegenFeld = offenGegenFeld
        geraten = geraten || !pfeile.isEmpty
        return true
    }
}

enum TaktSchritt: Hashable { case nichts, planung, halten, auswerten }

struct StellungTakt {
    static let schnell = 0.7, planung = 1.0, ruhe = 1.5, halten = 0.06, wachsam = 0.2, geduld = 20.0, laengstens = 5.0, anlauf = 4.0, mindestens = 0.2

    private var runde: Runde?
    private var gehalten: [BildPunkt]?
    private var haltSeit: Date?
    private var haltBis: Date?
    private var verpasst = 0
    private var kampfSeit: Date?
    private(set) var fertig = false
    private(set) var frisch = false

    mutating func abschluss() { fertig = true }

    static func bewegt(_ vorher: [BildPunkt], _ jetzt: [BildPunkt]) -> Bool {
        vorher.filter { v in !jetzt.contains { abs($0.x - v.x) <= 8 && abs($0.y - v.y) <= 8 } }.count >= 2
    }

    mutating func weiter(_ r: Runde, _ blick: GegnerBlick, merken: Bool, jetzt: Date) -> (schritt: TaktSchritt, pause: Double) {
        if r != runde {
            runde = r
            gehalten = nil
            fertig = false
            kampfSeit = nil
        }
        guard blick.imSpiel else { return (.nichts, Self.ruhe) }
        let sammelbar = merken && !fertig && StellungRegeln.kampfrunde(r)
        let balken = blick.roteBalken >= StellungRegeln.mindestBalken
        switch blick.phase {
        case .planung:
            kampfSeit = nil
            return (.planung, Self.planung)
        case .planungEnde:
            return sammelbar && (balken || gehalten != nil) ? sammle(blick, jetzt) : (.planung, Self.schnell)
        case .kampf:
            guard sammelbar else { return (.nichts, Self.ruhe) }
            if kampfSeit == nil { kampfSeit = jetzt }
            if balken || gehalten != nil { return sammle(blick, jetzt) }
            return warte(jetzt)
        case .unklar:
            return (.nichts, Self.planung)
        }
    }

    private mutating func sammle(_ blick: GegnerBlick, _ jetzt: Date) -> (schritt: TaktSchritt, pause: Double) {
        frisch = false
        if let vorher = gehalten, let seit = haltSeit, let bis = haltBis {
            let ruhig = blick.start && !Self.bewegt(vorher, blick.rote)
            if !ruhig, verpasst == 0 {
                verpasst = 1
                return (.nichts, Self.halten)
            }
            if !ruhig || jetzt.timeIntervalSince(seit) > Self.laengstens {
                gehalten = nil
                if bis.timeIntervalSince(seit) >= Self.mindestens {
                    fertig = true
                    return (.auswerten, Self.schnell)
                }
            }
        }
        guard blick.start else { return warte(jetzt) }
        frisch = gehalten == nil
        if frisch { haltSeit = jetzt }
        gehalten = blick.rote
        haltBis = jetzt
        verpasst = 0
        return (.halten, Self.halten)
    }

    private mutating func warte(_ jetzt: Date) -> (schritt: TaktSchritt, pause: Double) {
        let seit = jetzt.timeIntervalSince(kampfSeit ?? jetzt)
        if seit > Self.geduld { fertig = true }
        return (.nichts, seit < Self.anlauf ? Self.wachsam : Self.schnell)
    }
}

enum RechnerAus: Hashable, CaseIterable { case daten, absturz }

enum StellungTexte {
    static func titel(_ karte: StellungKarte, _ s: Sprache) -> String {
        karte.rivalen.count == 1 ? L("Nächster Gegner", "Next opponent", s) : L("Mögliche nächste Gegner", "Possible next opponents", s)
    }

    static func alter(_ r: StellungRivale, _ s: Sprache) -> String {
        r.aus.map { L("gesehen in \($0.text)", "seen in \($0.text)", s) } ?? L("noch nicht gesehen", "not seen yet", s)
    }

    static func zuege(_ s: Sprache) -> String { L("Simulierte Züge, Experiment", "Simulated moves, experiment", s) }

    static func feld(_ s: Sprache) -> String { L("Gegen starke Comps", "Against strong comps", s) }

    static func merken(_ s: Sprache) -> String { L("Gegnerbretter merken", "Remember opponent boards", s) }

    static func merkenHinweis(_ s: Sprache) -> String {
        L("Riot erlaubt Apps laut Entwicklerseite nicht, gegnerische Champions zu verfolgen.",
          "According to Riot's developer site, apps may not track opponents' champions.", s)
    }

    static func tafel(_ s: Sprache) -> String { L("Rechtsklick liest den Champion", "Right-click reads the champion", s) }

    static func tafelHinweis(_ s: Sprache) -> String {
        L("Nur mit dem Coach Engine: Rechtsklick auf einen eigenen Champion, die App liest Name, Sterne und Items aus dem Infofenster rechts und merkt sie sich.",
          "Engine coach only: right-click one of your champions, the app reads name, stars and items from the info window on the right and remembers them.", s)
    }

    static func schalter(_ s: Sprache) -> String { L("Simulierte Züge (Experiment)", "Simulated moves (experiment)", s) }

    static func schalterHinweis(_ s: Sprache) -> String {
        L("In 396 echten Kämpfen war kein Vorteil nachweisbar.",
          "In 396 real fights no advantage could be shown.", s)
    }

    static func aus(_ grund: RechnerAus, _ s: Sprache) -> String {
        switch grund {
        case .daten: L("Simulierte Züge sind aus: Die Rechnerdaten fehlen. Bitte die App neu installieren.", "Simulated moves are off: the calculator data is missing. Please reinstall the app.", s)
        case .absturz: L("Simulierte Züge sind aus: Der Rechner ist abgestürzt. Nach einem Neustart der App läuft er wieder.", "Simulated moves are off: the calculator crashed. It works again after restarting the app.", s)
        }
    }
}
