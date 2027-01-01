import SwiftUI
import WebKit

private typealias Soll = (Bool, String) -> Void

private func punkte(_ anzahl: Int, _ versatz: Int = 0) -> [BildPunkt] { (0..<anzahl).map { BildPunkt(x: 400 + $0 * 120 + versatz, y: 200) } }

private final class ProbeLeser: GegnerLeserArt, @unchecked Sendable {
    private let sperre = NSLock()
    private var szene = (blick: GegnerBlick(phase: .unklar, roteBalken: 0), bild: GegnerBild(phase: .unklar))
    private var blicke = 0
    private var gelesen: [Bool] = []
    private var mitEigenen: [Bool] = []

    var geblickt: Int { sperre.withLock { blicke } }
    var lesungen: [Bool] { sperre.withLock { gelesen } }
    var eigeneGelesen: [Bool] { sperre.withLock { mitEigenen } }

    func zeige(_ bild: GegnerBild, rot: Int = 0, versatz: Int = 0) {
        sperre.withLock { szene = (GegnerBlick(phase: bild.phase, roteBalken: rot, start: bild.startbild && rot >= 3, rote: punkte(rot, versatz)), bild) }
    }

    func blick(_ bild: CGImage, inhalt: CGRect) -> GegnerBlick {
        sperre.withLock {
            blicke += 1
            return szene.blick
        }
    }

    func name(_ bild: CGImage, inhalt: CGRect, liste: [ListenZeile]) -> String? { sperre.withLock { szene.bild.gegnername } }

    func lies(_ bild: CGImage, inhalt: CGRect, eigene: Bool, gegner: Bool) -> GegnerBild? {
        sperre.withLock {
            gelesen.append(gegner)
            mitEigenen.append(eigene)
            return szene.bild
        }
    }
}

@MainActor private final class ProbeRechner: StellungRechnerArt {
    var beiAntwort: ((StellungAntwort) -> Void)?
    var beiAusfall: ((RechnerAus) -> Void)?
    var aus = false
    var anfragen: [StellungAnfrage] = []
    var stopps = 0, frei = 0, vorbereitet = 0

    func vorbereite() { vorbereitet += 1 }

    func rechne(_ anfrage: StellungAnfrage) { anfragen.append(anfrage) }
    func stopp() { stopps += 1 }
    func gibFrei() { frei += 1 }

    func antworte(_ zuege: [StellungZug], sicher: Bool = true, art: String = StellungAntwort.fertig, nr: Int? = nil) {
        beiAntwort?(antwort(nr ?? anfragen.last?.nr ?? 0, sicher, zuege, art: art))
    }
}

private func antwort(_ nr: Int, _ sicher: Bool = true, _ zuege: [StellungZug] = [], art: String = StellungAntwort.fertig) -> StellungAntwort {
    StellungAntwort(art: art, nr: nr, ms: 800, kaempfe: 1400, vorher: StellungQuote(quote: 0.41, n: 300), nachher: StellungQuote(quote: 0.63, n: 300), zuege: zuege, sicher: sicher)
}

private func zug(_ unit: Int, _ von: [Int], _ nach: [Int], _ tausch: Int? = nil) -> StellungZug { StellungZug(unit: unit, von: von, nach: nach, tausch: tausch) }

private func f(_ unit: String?, _ row: Int, _ col: Int, _ sicher: Double = 0.9, _ sterne: Int = 2, _ items: [String] = []) -> LeserFigur {
    LeserFigur(unit: unit, sterne: sterne, items: items, row: row, col: col, sicher: sicher)
}

private func z(_ name: String, _ marke: Bool = false, _ hp: Int? = 60, _ eigen: Bool = false) -> ListenZeile { ListenZeile(name: name, hp: hp, marke: marke, eigen: eigen) }

private let r32 = Runde(stage: 3, round: 2), r33 = Runde(stage: 3, round: 3), r45 = Runde(stage: 4, round: 5)
private let liste = [z("Nordlicht", true), z("Kupfer", true), z("Wolke", true), z("Ahorn"), z("Basalt", false, 0), z("Ich", false, 60, true)]
private let meine = [f("qiyana", 0, 2), f("kennen", 0, 4), f("graves", 3, 5)]
private let fremde = [f("ahri", 3, 0, 0.9, 2, ["da_rabadonsdeathcap"]), f("gragas", 0, 3), f("ekko", 0, 2)]
private let probeFeld = [StellungGegner(name: "feld1", gewicht: 1, alter: 0, bekannt: true, level: 6, units: [StellungUnit(unit: "jax", sterne: 2, items: [], row: 0, col: 3)])]

private func kampfbild(_ name: String?, _ gegner: [LeserFigur] = fremde, start: Bool = true) -> GegnerBild {
    GegnerBild(phase: .kampf, gegner: gegner, liste: liste, gegnername: name, startbild: start)
}

private func planbild(_ eigene: [LeserFigur] = meine, _ zeilen: [ListenZeile] = liste) -> GegnerBild { GegnerBild(phase: .planung, eigene: eigene, liste: zeilen) }

private func umfeld(_ r: Runde, _ merken: Bool = true) -> StellungUmfeld {
    StellungUmfeld(runde: r, level: 6, hp: 70, gold: 32, augments: ["DA_DanceParty"], merken: merken, feld: probeFeld)
}

private func stand() -> StellungStand { StellungStand { ["ahri": 4, "gragas": 2, "ekko": 3][$0] ?? 1 } }

private func zweimal(_ soll: Soll, _ s: StellungStand, _ bild: GegnerBild, _ u: StellungUmfeld) -> StellungAnfrage? {
    let erste = s.planung(bild, u)
    soll(erste == nil, "Eine einzelne Lesung rechnet nicht")
    return s.planung(bild, u)
}

private func mitGegner(_ s: StellungStand, _ runde: Runde, _ name: String = "Nordlicht") {
    _ = s.planung(planbild(), umfeld(runde))
    for _ in 0..<3 { s.kampf(kampfbild(name), runde, merken: true) }
}

private func pruefeUnbekannte(_ soll: Soll) {
    let s = stand()
    _ = s.planung(planbild([f("ahri", 0, 1, 1, 2, ["da_deathblade"]), f(nil, 0, 4, 1, 1)]), umfeld(r32))
    let a = s.planung(planbild([f(nil, 0, 1, 1, 0), f(nil, 0, 4, 1, 1)]), umfeld(r32))
    soll(a?.ich.units.map { "\($0.unit)\($0.sterne)\($0.col)" } == ["ahri21", "?14"] && a?.ich.units.first?.items == ["da_deathblade"], "Kurz nicht erkannte Unit behält ihren Namen, eine unbekannte sperrt ihr Feld")
    soll(StellungZuege.ergaenzt([f(nil, 0, 1, 1, 1)], [f("ahri", 0, 1, 1, 2)])[0].unit == nil, "Andere Sterne übernehmen keinen Namen")
    soll(zweimal(soll, stand(), planbild([f(nil, 0, 1)]), umfeld(r32)) == nil, "Nur unbekannte Units rechnen nicht")
}

private func pruefeGedaechtnis(_ soll: Soll) {
    let misch = Gegnergedaechtnis.mische([
        [f("ahri", 3, 0, 0.6, 2, ["da_deathblade"]), f("gragas", 0, 3, 0.9), f(nil, 1, 1)],
        [f("lulu", 3, 0, 0.5), f("ekko", 0, 2, 0.8), f("gragas", 0, 3, 0.7, 3)],
        [f("ahri", 3, 0, 0.95), f("gragas", 1, 3, 0.99)]
    ])
    soll(misch.map(\.unit) == ["ekko", "gragas", "?", "ahri"] && misch.last?.items == ["da_deathblade"] && misch[1].row == 0 && misch[1].col == 3 && misch[2].row == 1, "Bilder je Feld nach Sicherheit gemischt, Unbekannte behalten ihr Feld")
    let zwei = Gegnergedaechtnis.mische([[f("jax", 0, 1), f("jax", 0, 5)], [f("jax", 1, 1, 0.99), f("jax", 0, 5)]])
    soll(zwei.map { [$0.row, $0.col] } == [[0, 1], [0, 5]], "Zwei gleiche Units bleiben zwei, eine losgelaufene zählt nicht doppelt")

    let namen: [(String?, String?)] = [("Nordlicht", "Nordlicht"), ("N0rdlicht", "Nordlicht"), ("nordllcht ", "Nordlicht"), ("Kupter", "Kupfer"), ("Ahorn", "Ahorn"), ("Ich", nil), ("Basalt", nil), ("xq", nil), (nil, nil)]
    let falsch = namen.filter { Namensabgleich.gegner([$0.0], liste) != $0.1 }
    soll(falsch.isEmpty, "Namen ungefähr zugeordnet, Tote und eigene Zeile nie (\(falsch))")
    soll(Namensabgleich.gegner([nil, ""], [z("Nordlicht"), z("Wolke", true)]) == "Wolke" && Namensabgleich.gegner([nil], liste) == nil && Namensabgleich.gegner([nil, "Kupfer", "Kupfe"], liste) == "Kupfer", "Unleserlicher Name nimmt die einzige Marke, sonst verworfen")

    var g = Gegnergedaechtnis()
    let erst = g.merke([kampfbild("Nordlicht")], marken: [], runde: r32)
    let dann = g.merke([kampfbild("N0rdlicht", [f("jax", 0, 0)])], marken: [], runde: r45)
    let brett = g.finde("Nordlicht")
    soll(erst != nil && dann != nil && brett?.runde == r45 && brett?.units.map(\.unit) == ["jax"] && brett?.level == 1 && g.bretter.count == 1, "Je Gegner nur das letzte Brett")
    let ohneName = g.merke([kampfbild(nil)], marken: [], runde: r45), ohneUnit = g.merke([kampfbild("Kupfer", [f(nil, 0, 0)])], marken: [], runde: r45)
    soll(ohneName == nil && ohneUnit == nil, "Ohne Zuordnung oder erkannte Unit wird nichts gemerkt")
    var halb = Gegnergedaechtnis()
    halb.merke([kampfbild("Nordlicht", [f("ahri", 3, 0), f(nil, 0, 1), f(nil, 0, 2)])], marken: [], runde: r32)
    soll(halb.finde("Nordlicht")?.level == 3, "Unerkannte Figuren zählen zum Level")
    g.leere()
    soll(g.bretter.isEmpty && g.finde("Nordlicht") == nil, "Neues Spiel leert das Gedächtnis")
    soll(Gegnergedaechtnis.moegliche(liste).map(\.name) == ["Nordlicht", "Kupfer", "Wolke"] && Gegnergedaechtnis.moegliche(liste.map { var y = $0; y.marke = false; return y }).map(\.name) == ["Nordlicht", "Kupfer", "Wolke", "Ahorn"], "Mögliche Gegner sind die markierten, sonst alle Lebenden")
}

private func pruefeStand(_ soll: Soll) {
    var s = stand()
    mitGegner(s, r32)
    let a = zweimal(soll, s, planbild(), umfeld(r45))
    soll(a?.gegner.map(\.name) == ["g1", "g2", "g3"] && a?.gegner.first.map { $0.bekannt && $0.alter == 10 && $0.units.count == 3 && $0.level == 3 } == true, "Gemerktes Brett mit Alter in der Anfrage")
    soll(a?.gegner.dropFirst().allSatisfy { !$0.bekannt && $0.alter == 0 && $0.units.isEmpty && $0.level == 3 && $0.gewicht == 1 } == true, "Unbekannte Markierte zählen als unbekannt")
    soll(a.map { $0.stage == 4 && $0.round == 5 && $0.budgetMs == 1800 && $0.samen == 1 && $0.maxZuege == 3 && $0.ich.level == 6 && $0.ich.hp == 70 && $0.ich.gold == 32 && $0.ich.augments == ["DA_DanceParty"] } == true, "Eigene Seite der Anfrage")
    let json = a.flatMap { try? JSONSerialization.jsonObject(with: Data($0.json.utf8)) } as? [String: Any]
    let ich = json?["ich"] as? [String: Any], unit = (ich?["units"] as? [[String: Any]])?.first, gegner = (json?["gegner"] as? [[String: Any]])?.first
    soll(Set(json?.keys.map { $0 } ?? []) == ["nr", "stage", "round", "budgetMs", "samen", "maxZuege", "ich", "gegner"] && Set(ich?.keys.map { $0 } ?? []) == ["level", "hp", "gold", "augments", "units"]
         && Set(unit?.keys.map { $0 } ?? []) == ["unit", "sterne", "items", "row", "col", "fest"] && Set(gegner?.keys.map { $0 } ?? []) == ["name", "gewicht", "alter", "bekannt", "level", "units"], "JSON hat die Felder der Schnittstelle")
    _ = s.antwort(antwort(a?.nr ?? 0))
    let karte = s.karte
    soll(s.rat?.gegenFeld == false && karte?.rivalen.map(\.name) == ["Nordlicht", "Kupfer", "Wolke"] && karte?.rivalen.map(\.bekannt) == [true, false, false], "Karte: alle markierten Gegner")
    soll(karte?.rivalen.first.map { $0.staerkste.map(\.unit) == ["ahri", "ekko", "gragas"] && $0.traeger?.unit == "ahri" && $0.units.count == 3 && $0.aus == r32 } == true, "Karte: Brett, stärkste Units, Träger hinten und Runde")
    soll(karte.map { StellungTexte.alter($0.rivalen[0], .de) == "gesehen in 3-2" && StellungTexte.alter($0.rivalen[1], .en) == "not seen yet" && StellungTexte.alter($0.rivalen[1], .de) == "noch nicht gesehen" } == true, "Alter in Deutsch und Englisch")
    let ecken = [(0, 0), (0, 6), (3, 0), (3, 6)].map { StellungRivale.platz(StellungUnit(unit: "x", sterne: 1, items: [], row: $0.0, col: $0.1)) }
    soll(ecken.map(\.x) == [6.5, 0.5, 6, 0] && ecken.map(\.y) == [3, 3, 0, 0], "Gegnerbrett so gezeichnet, wie man es auf dem Schirm sieht")
    s.verwerfe()
    soll(s.karte == nil, "Im Kampf keine Karte")

    s = stand()
    mitGegner(s, r32)
    var nurKarte = umfeld(r45)
    nurKarte.rechnen = false
    let ohneEigene = s.planung(planbild([]), nurKarte)
    soll(ohneEigene == nil && s.karte?.rivalen.first?.bekannt == true && s.rat == nil, "Karte steht nach einer Lesung, ohne Rechner und ohne eigene Units")
    _ = s.planung(planbild([], [z("Nordlicht"), z("Kupfer")]), nurKarte)
    soll(s.karte == nil, "Ohne Marken in der Liste keine Karte")
    _ = s.planung(planbild([], [z("Nordlicht"), z("Kupfer", true)]), nurKarte)
    soll(s.karte == nil, "Nächster Gegner noch nie gesehen: keine Karte")

    s = stand()
    let feld = zweimal(soll, s, planbild(), umfeld(r32))
    _ = s.antwort(antwort(feld?.nr ?? 0))
    soll(feld?.gegner.map(\.name) == ["feld1"] && s.rat?.gegenFeld == true && s.karte == nil, "Ohne bekannten Gegner nur das Feld")

    s = stand()
    _ = s.planung(planbild(), umfeld(r32, false))
    for _ in 0..<3 { s.kampf(kampfbild("Nordlicht"), r32, merken: false) }
    s.abschliessen()
    let leer = zweimal(soll, s, planbild(), umfeld(r33, false))
    _ = s.antwort(antwort(leer?.nr ?? 0))
    soll(s.gedaechtnis.bretter.isEmpty && leer?.gegner.map(\.name) == ["feld1"] && s.karte == nil, "Merken aus: nichts über Gegner")

    s = stand()
    let u = umfeld(r32)
    let n1 = s.planung(planbild(), u), n2 = s.planung(planbild(), u), n3 = s.planung(planbild(), u)
    var arm = u
    (arm.gold, arm.hp) = (2, 3)
    let n4 = s.planung(planbild(), arm)
    let bewegt = [f("qiyana", 1, 2), meine[1], meine[2]]
    let n5 = s.planung(planbild(bewegt), u), n6 = s.planung(planbild(bewegt), u)
    soll(n1 == nil && n2 != nil && n3 == nil && n4 == nil && n5 == nil && n6?.nr == 2, "Rechnen nur nach zwei gleichen Lesungen und bei Änderung, Gold und Leben allein nicht")
    var mitItem = bewegt
    mitItem[0].items = ["da_deathblade"]
    let marke = liste.map { var y = $0; if y.name == "Wolke" { y.marke = false }; return y }
    _ = s.planung(planbild(mitItem), u)
    let item = s.planung(planbild(mitItem), u)
    _ = s.planung(planbild(mitItem, marke), u)
    let marken = s.planung(planbild(mitItem, marke), u)
    _ = s.planung(planbild(mitItem, marke), umfeld(r33))
    let runde = s.planung(planbild(mitItem, marke), umfeld(r33))
    soll(item != nil && marken != nil && runde != nil, "Item, Marken und neue Runde rechnen neu")

    s = stand()
    _ = s.planung(planbild(), u)
    _ = s.planung(planbild(), u)
    let f1 = s.planung(planbild([meine[0]]), u), f2 = s.planung(planbild(), u), f3 = s.planung(planbild(), u)
    soll(f1 == nil && f2 == nil && f3 == nil, "Eine Fehllesung rechnet nicht neu")
    for r in [Runde(stage: 1, round: 3), Runde(stage: 3, round: 4), Runde(stage: 3, round: 7)] {
        let t = stand()
        _ = t.planung(planbild(), umfeld(r))
        let nichts = t.planung(planbild(), umfeld(r))
        soll(nichts == nil, "Ohne Kampf gegen Spieler kein Rechnen (\(r.text))")
    }

    s = stand()
    var p = zweimal(soll, s, planbild(), u)!
    let nahm = s.antwort(antwort(p.nr, true, [zug(0, [0, 2], [3, 0]), zug(2, [3, 5], [3, 6])]))
    soll(nahm && p.ich.units.first?.unit == "qiyana" && s.rat?.pfeile.map(\.nr) == [1, 2] && s.rat?.pfeile.map { [$0.row, $0.col, $0.zielRow, $0.zielCol] } == [[0, 2, 3, 0], [3, 5, 3, 6]], "Pfeile von Ist zu Ziel")
    soll(s.vorrang?.map { [$0.row, $0.col] } == [[0, 4], [3, 0], [3, 6]], "Vorrang: eigene Units mit den offenen Zügen")
    _ = s.planung(planbild([f("qiyana", 3, 0), meine[1], meine[2]]), u)
    soll(s.rat?.pfeile.map(\.nr) == [2], "Getaner Zug verschwindet sofort")
    _ = s.planung(planbild([f("qiyana", 3, 0), meine[1], f("graves", 3, 6)]), u)
    soll(s.rat?.passt == true && s.vorrang != nil, "Alle Züge getan: passt")

    s = stand()
    p = zweimal(soll, s, planbild(), u)!
    _ = s.antwort(antwort(p.nr, true, [zug(0, [0, 2], [3, 0])]))
    _ = s.planung(planbild([f("qiyana", 2, 2), meine[1], meine[2]]), u)
    soll(s.rat?.pfeile.first.map { [$0.row, $0.col] } == [2, 2], "Pfeil startet am jetzigen Feld")
    _ = s.planung(planbild([meine[1], meine[2]]), u)
    let weg = s.rat
    _ = s.planung(planbild([meine[0], f(nil, 3, 0), meine[2]]), u)
    soll(weg == nil && s.rat == nil, "Unit fehlt oder Ziel unklar: kein Rat statt falscher Pfeil")

    let zweiUnits = [StellungUnit(unit: "qiyana", sterne: 2, items: [], row: 0, col: 2), StellungUnit(unit: "kennen", sterne: 2, items: [], row: 0, col: 4)]
    let tausch = [zug(0, [0, 2], [0, 4], 1), zug(1, [0, 4], [0, 2])]
    let doppel = StellungZuege.offen(tausch, zweiUnits, [meine[0], meine[1]])
    soll(doppel.count == 1 && doppel.first?.tausch == true && StellungZuege.offen(tausch, zweiUnits, [f("qiyana", 0, 4), f("kennen", 0, 2)]).isEmpty, "Tausch ist ein Doppelpfeil und verschwindet getauscht")
    soll(StellungZuege.ziel([meine[0], meine[1]], doppel).map { "\($0.unit!) \($0.col)" } == ["kennen 2", "qiyana 4"], "Tausch im Zielbrett")
    let kaputt = [zug(5, [0, 2], [0, 4]), StellungZug(unit: 0, von: nil, nach: [0, 4]), zug(0, [0, 2], [4, 9]), zug(0, [0, 2], [0])]
    soll(StellungZuege.offen(kaputt, [zweiUnits[0]], [meine[0]]).isEmpty, "Kaputte Züge werden übergangen")

    s = stand()
    p = zweimal(soll, s, planbild(), u)!
    let z1 = s.antwort(antwort(p.nr, false, art: StellungAntwort.zwischen)), z2 = s.antwort(antwort(p.nr + 1))
    soll(!z1 && !z2 && s.rat == nil, "Ungesicherter Zwischenstand und fremde Nummer zeigen nichts")
    _ = s.antwort(antwort(p.nr, true, [zug(0, [0, 2], [3, 0])], art: StellungAntwort.zwischen))
    soll(s.rat?.pfeile.count == 1, "Gesicherter Zwischenstand zeigt schon Pfeile")
    let z3 = s.antwort(antwort(p.nr, false, [zug(0, [0, 2], [3, 0])]))
    soll(z3 && s.rat?.passt == true, "Kein gesicherter Vorteil: kein Zug")
    _ = s.antwort(StellungAntwort(art: StellungAntwort.fehler, nr: p.nr))
    soll(s.rat == nil, "Fehler räumt den Rat ab")

    s = stand()
    mitGegner(s, r32)
    p = zweimal(soll, s, planbild(), umfeld(r33))!
    _ = s.antwort(antwort(p.nr))
    let da = s.rat
    s.neueRunde(r45)
    let spaet = s.antwort(antwort(p.nr))
    soll(da != nil && s.rat == nil && !spaet, "Neue Runde räumt ab")
    s.vergiss()
    soll(s.gedaechtnis.bretter.isEmpty, "Neues Spiel vergisst")

    s = stand()
    _ = s.planung(planbild(), umfeld(r32))
    s.kampf(kampfbild("Kupfer"), r32, merken: true)
    let vorWechsel = s.gedaechtnis.bretter.isEmpty
    s.neueRunde(r33)
    soll(vorWechsel && s.gedaechtnis.finde("Kupfer")?.runde == r32, "Kurzer Kampf wird beim Rundenwechsel gemerkt")

    s = stand()
    _ = s.planung(planbild(), umfeld(r32))
    for _ in 0..<3 { s.kampf(kampfbild("Nordlicht", start: false), r32, merken: true) }
    s.kampf(kampfbild("Nordlicht", [fremde[0], fremde[1]]), r32, merken: true)
    s.abschliessen()
    soll(s.gedaechtnis.bretter.isEmpty && !s.kampfGelesen, "Nur Bilder vom Kampfbeginn mit drei Figuren zählen")

    s = stand()
    _ = s.planung(planbild(), umfeld(r32))
    for _ in 0..<3 { s.kampf(kampfbild(nil), r32, merken: true) }
    let wartet = s.kampfGelesen && s.nameFehlt && s.gedaechtnis.bretter.isEmpty
    s.benenne("Ahorn")
    let fremderName = s.nameFehlt && s.gedaechtnis.bretter.isEmpty
    s.benenne("Nordlicht")
    soll(wartet && fremderName && !s.nameFehlt && s.gedaechtnis.finde("Nordlicht")?.units.count == 3, "Name fehlt am Start: Brett wartet, nur ein möglicher Gegner zählt")
    s = stand()
    _ = s.planung(planbild(), umfeld(r32))
    for _ in 0..<3 { s.kampf(kampfbild(nil), r32, merken: true) }
    s.neueRunde(r33)
    s.benenne("Nordlicht")
    soll(!s.nameFehlt && s.gedaechtnis.bretter.isEmpty, "Ohne Namen bis zur nächsten Runde: Brett verworfen")
}

private func pruefeTakt(_ soll: Soll) {
    var t = StellungTakt()
    let jetzt = Date(timeIntervalSince1970: 1_800_000_000)
    func weiter(_ r: Runde, _ p: GegnerPhase, _ rot: Int, _ s: Double, _ merken: Bool = true, _ imSpiel: Bool = true, start: Bool = true, versatz: Int = 0) -> String {
        let e = t.weiter(r, GegnerBlick(phase: p, roteBalken: rot, imSpiel: imSpiel, start: start && rot >= 3, rote: punkte(rot, versatz)), merken: merken, jetzt: jetzt.addingTimeInterval(s))
        return "\(e.schritt) \(e.pause)"
    }
    soll(weiter(r32, .planung, 0, 0) == "planung 1.0" && weiter(r32, .planungEnde, 0, 1) == "planung 0.7", "Takt: Planung 1 s, Ende der Planung 0,7 s")
    soll(weiter(r32, .kampf, 2, 2) == "nichts 0.2" && weiter(r32, .kampf, 3, 2.5) == "halten 0.06" && weiter(r32, .kampf, 5, 3) == "halten 0.06" && weiter(r32, .kampf, 5, 3.5, versatz: 5) == "halten 0.06" && !t.fertig, "Takt: Solange alle stehen, das jeweils letzte Bild halten")
    soll(weiter(r32, .kampf, 5, 3.6, start: false) == "nichts 0.06" && weiter(r32, .kampf, 5, 3.7) == "halten 0.06" && !t.frisch, "Takt: Ein einzelnes gestörtes Bild unterbricht nicht")
    soll(weiter(r32, .kampf, 5, 4, versatz: 30) == "nichts 0.06" && weiter(r32, .kampf, 5, 4.1, versatz: 40) == "auswerten 0.7" && t.fertig, "Takt: Laufen die Figuren los, auswerten")
    soll(weiter(r32, .kampf, 8, 6) == "nichts 1.5" && weiter(r33, .kampf, 8, 7, false) == "nichts 1.5" && weiter(r33, .kampf, 8, 8, true, false) == "nichts 1.5", "Takt: danach Ruhe, ohne Merken und außerhalb des Spiels auch")
    t = StellungTakt()
    soll(weiter(r32, .kampf, 5, 0) == "halten 0.06" && weiter(r32, .kampf, 5, 5) == "halten 0.06" && weiter(r32, .kampf, 5, 5.5) == "auswerten 0.7", "Takt: nach fünf Sekunden Stillstand trotzdem auswerten")
    t = StellungTakt()
    soll(weiter(r32, .kampf, 5, 0, start: false) == "nichts 0.2" && weiter(r32, .kampf, 5, 6, start: false) == "nichts 0.7" && weiter(r32, .kampf, 5, 21, start: false) == "nichts 0.7" && t.fertig, "Takt: Mitten im Kampf wird nichts gehalten")
    t = StellungTakt()
    soll(weiter(r32, .kampf, 5, 0) == "halten 0.06" && weiter(r32, .kampf, 5, 0.3) == "halten 0.06" && weiter(r32, .kampf, 2, 0.4, start: false) == "nichts 0.06" && weiter(r32, .kampf, 2, 0.5, start: false) == "auswerten 0.7", "Takt: Verschwinden die Balken, zählt das letzte ruhige Bild")
    t = StellungTakt()
    soll(weiter(r32, .kampf, 5, 0) == "halten 0.06" && t.frisch && weiter(r32, .kampf, 5, 0.1, versatz: 30) == "nichts 0.06" && weiter(r32, .kampf, 5, 0.2, versatz: 60) == "halten 0.06" && t.frisch && !t.fertig, "Takt: Ohne kurzen Stillstand war es kein Kampfbeginn")
    t = StellungTakt()
    _ = weiter(r32, .kampf, 0, 0)
    soll(weiter(r32, .kampf, 0, 25) == "nichts 0.7" && t.fertig && weiter(r32, .kampf, 5, 26) == "nichts 1.5", "Takt: ohne rote Balken nach 20 s aufgeben")
    soll([1, 2, 4, 8, 32].map(StellungRegeln.kerne) == [1, 1, 2, 4, 4], "Höchstens vier Kerne")
}

private func pruefeFeldUndTexte(_ soll: Soll) {
    let plan = Daten.plan(fuer: .engine)
    let feld = StellungFeld.aus(plan, r45, .ohne)
    soll(feld.count == StellungFeld.anzahl && feld.allSatisfy { $0.bekannt && $0.alter == 3 && (5...10).contains($0.units.count) && Set($0.units.map { $0.row * 7 + $0.col }).count == $0.units.count && $0.units.allSatisfy { StellungRegeln.aufDemBrett($0.row, $0.col) && (1...3).contains($0.sterne) } }, "Feld: vier starke Comps zur Stufe (\(feld.map(\.units.count)))")
    soll(feld.flatMap(\.units).contains { !$0.items.isEmpty } && feld.flatMap(\.units).allSatisfy { Daten.unitOderStart($0.unit) != nil && $0.items.allSatisfy { ItemBuch.nach[$0] != nil } }, "Feld: bekannte Units und Items")
    let frueh = StellungFeld.aus(plan, Runde(stage: 2, round: 2), .gold)
    soll(!frueh.isEmpty && frueh.allSatisfy { $0.units.allSatisfy { $0.sterne <= ((Daten.unitOderStart($0.unit)?.kosten ?? 1) <= 2 ? 2 : 1) } }, "Feld: früh gedeckelte Sterne")
    soll(StellungAntwort.lesen(#"{"art":"fertig","nr":7,"ms":850,"kaempfe":1400,"vorher":{"quote":0.41,"n":300,"je":{"g1":0.3}},"nachher":{"quote":0.63,"n":300,"je":{"g1":0.55}},"zuege":[{"unit":0,"von":[3,6],"nach":[3,0],"tausch":4},{"unit":1,"von":[0,0],"nach":[1,1],"tausch":null}],"frei":{"zuege":[]},"sicher":true,"ohne":["x",{"unit":"y"}]}"#)
        .map { $0.nr == 7 && $0.vorher?.quote == 0.41 && $0.nachher?.je?["g1"] == 0.55 && $0.sicher == true && $0.zuege?.map(\.tausch) == [4, nil] && $0.zuege?.first?.nach == [3, 0] } == true, "Antwort aus der Spezifikation gelesen")
    soll(StellungAntwort.lesen("kaputt") == nil && StellungAntwort.lesen("") == nil && StellungAntwort.lesen("{}") == nil, "Kaputte Antworten")
    let texte = [Sprache.de, .en].flatMap { s in
        [StellungTexte.schalter(s), StellungTexte.schalterHinweis(s), StellungTexte.merken(s), StellungTexte.merkenHinweis(s), StellungTexte.feld(s), StellungTexte.zuege(s),
         StellungTexte.titel(StellungKarte(rivalen: [StellungRivale(name: "x")]), s), StellungTexte.titel(StellungKarte(rivalen: []), s)] + RechnerAus.allCases.map { StellungTexte.aus($0, s) }
    }
    soll(texte.allSatisfy { !$0.isEmpty && !$0.contains("—") && !$0.contains("–") } && !texte.contains { $0.contains("%") } && StellungTexte.merkenHinweis(.de) != StellungTexte.merkenHinweis(.en), "Texte zweisprachig, ohne Gedankenstrich und ohne Gewinnchance")
}

@MainActor private func warte(_ sek: Double = 8, _ bedingung: () -> Bool) {
    let ende = Date().addingTimeInterval(sek)
    while !bedingung() && Date() < ende { RunLoop.main.run(until: Date().addingTimeInterval(0.01)) }
}

@MainActor private func schritt(_ d: StellungDienst, _ jetzt: Date = Date()) {
    var durch = false
    Task {
        await d.schritt(jetzt: jetzt)
        durch = true
    }
    warte(3) { durch }
}

private func leeresBild() -> CGImage {
    CGContext(data: nil, width: 4, height: 4, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!.makeImage()!
}

@MainActor private func probe(_ d: StellungDienst, _ spiel: (() -> StellungSpiel)? = nil) -> (ProbeLeser, ProbeRechner) {
    let leser = ProbeLeser(), rechner = ProbeRechner(), bild = leeresBild()
    d.vonSelbst = false
    d.baue = { rechner }
    if let spiel { d.spiel = spiel }
    d.aufnahme = { (bild, CGRect(x: 0, y: 0, width: 1, height: 1)) }
    d.leser = leser
    return (leser, rechner)
}

@MainActor private func pruefeDienst(_ soll: Soll) {
    var spiel = StellungSpiel(runde: r32, level: 6, gold: 20, hp: 70)
    let d = StellungDienst()
    let (leser, rechner) = probe(d) { spiel }
    var aenderungen = 0
    d.beiAenderung = { aenderungen += 1 }

    leser.zeige(planbild())
    schritt(d)
    soll(leser.geblickt == 0, "Ohne laufende Partie wird nicht geschaut")
    d.partie(true)
    schritt(d)
    soll(rechner.vorbereitet == 1 && rechner.anfragen.isEmpty, "Der Rechner wärmt mit der ersten Planung vor")
    schritt(d)
    soll(rechner.anfragen.count == 1 && rechner.anfragen.first?.gegner.count == StellungFeld.anzahl && leser.lesungen == [true, true], "Zwei gleiche Lesungen rechnen, erst gegen das Feld")
    rechner.antworte([], sicher: false)
    soll(d.rat?.passt == true && d.rat?.gegenFeld == true && d.karte == nil && aenderungen == 1, "Rat erscheint, Änderung wird gemeldet")

    leser.zeige(kampfbild("Nordlicht"), rot: 2)
    schritt(d)
    soll(d.rat == nil && rechner.stopps >= 1 && leser.lesungen.count == 2, "Kampf: Rechner steht, unter drei Balken wird nicht gelesen")
    leser.zeige(kampfbild("N0rdlicht"), rot: 5)
    for n in 0..<3 { schritt(d, Date().addingTimeInterval(Double(n) * 0.2)) }
    soll(leser.lesungen.count == 2 && d.stand.gedaechtnis.bretter.isEmpty, "Solange alle stehen, wird nur gehalten")
    leser.zeige(kampfbild("N0rdlicht"), rot: 5, versatz: 40)
    schritt(d, Date().addingTimeInterval(0.6))
    schritt(d, Date().addingTimeInterval(0.8))
    soll(d.stand.gedaechtnis.finde("Nordlicht")?.units.count == 3 && leser.lesungen.count == 4, "Beim ersten Schritt zwei gehaltene Bilder gelesen, Brett gemerkt")
    schritt(d)
    schritt(d)
    soll(leser.lesungen.count == 4 && rechner.anfragen.count == 1, "Danach wird in der Runde weder gelesen noch gerechnet")

    spiel.runde = r33
    leser.zeige(planbild())
    schritt(d)
    schritt(d)
    soll(rechner.anfragen.count == 2 && rechner.anfragen.last?.gegner.map(\.bekannt) == [true, false, false] && rechner.anfragen.last?.gegner.first?.alter == 1 && d.karte?.rivalen.map(\.bekannt) == [true, false, false], "Gemerktes Brett geht in die nächste Planung und auf die Karte")
    let u = rechner.anfragen.last?.ich.units ?? []
    let i = u.firstIndex { $0.unit == "qiyana" } ?? 0
    rechner.antworte([zug(i, [0, 2], [3, 0])], nr: 1)
    soll(d.rat == nil, "Veraltete Antwort wird verworfen")
    rechner.antworte([zug(i, [0, 2], [3, 0])])
    soll(d.rat?.pfeile.count == 1 && d.vorrang != nil, "Fertige Antwort zeigt den Pfeil")
    leser.zeige(planbild([f("qiyana", 3, 0), meine[1], meine[2]]))
    schritt(d)
    soll(d.rat?.passt == true, "Zug getan: Pfeil nach einer Lesung weg")

    d.merken = false
    soll(d.stand.gedaechtnis.bretter.isEmpty && d.rat == nil && d.karte == nil, "Merken aus: Gedächtnis leer")
    leser.zeige(planbild())
    schritt(d)
    schritt(d)
    soll(leser.lesungen.last == false && rechner.anfragen.last?.gegner.map(\.name) == ["f1", "f2", "f3", "f4"], "Merken aus: nur Feld, der Leser soll Gegner nicht lesen")
    spiel.runde = r45
    leser.zeige(kampfbild("Nordlicht"), rot: 8)
    let vorher = leser.lesungen.count
    schritt(d)
    soll(leser.lesungen.count == vorher && d.stand.gedaechtnis.bretter.isEmpty, "Merken aus: Kampf wird nicht gelesen")
    d.merken = true

    let frei = rechner.frei
    d.live = false
    let geblickt = leser.geblickt
    schritt(d)
    soll(leser.geblickt == geblickt && rechner.frei > frei && d.rat == nil, "Live-Coach aus: nichts schauen, Rechner frei")
    d.live = true
    d.an = false
    d.merken = false
    schritt(d)
    soll(leser.geblickt == geblickt && d.rat == nil && d.karte == nil, "Beide Schalter aus: nichts schauen")
    d.an = true
    d.merken = true

    spiel.runde = Runde(stage: 5, round: 1)
    leser.zeige(planbild())
    d.vonSelbst = true
    soll(d.liest, "In der Partie läuft der Takt")
    let ab = leser.geblickt
    warte(2.4) { false }
    let je = leser.geblickt - ab
    soll((2...4).contains(je), "Takt in der Planung rund 1 s: \(je) Blicke in 2,4 s")
    d.ende()
    let ende = leser.geblickt
    warte(1.6) { false }
    soll(!d.liest && leser.geblickt == ende && d.rat == nil, "Partie zu Ende: kein Takt")
    d.neuePartie()
    soll(d.stand.gedaechtnis.bretter.isEmpty, "Neue Partie leert das Gedächtnis")
    d.leser = nil
    d.partie(true)
    soll(!d.liest, "Ohne Leser kein Takt")
    d.ende()

    for grund in RechnerAus.allCases {
        let s = StellungDienst()
        let (l, r) = probe(s) { StellungSpiel(runde: r32) }
        s.merken = false
        var meldungen: [RechnerAus] = []
        s.beiAusfall = { meldungen.append($0) }
        if grund == .daten { s.baue = { nil } }
        s.partie(true)
        l.zeige(planbild())
        schritt(s)
        schritt(s)
        if grund == .absturz {
            r.antworte([])
            r.beiAusfall?(.absturz)
            r.beiAusfall?(.absturz)
        }
        let n = l.geblickt
        schritt(s)
        soll(s.ausgefallen == grund && meldungen == [grund] && s.rat == nil && l.geblickt == n, "Rechner aus (\(grund)): eine Meldung, danach Ruhe")
    }

    let ohne = StellungDienst()
    let (blind, _) = probe(ohne) { StellungSpiel(runde: r32) }
    ohne.aufnahme = { nil }
    ohne.partie(true)
    schritt(ohne)
    soll(blind.geblickt == 0, "Ohne Spielbild passiert nichts")
    ohne.ende()
}

private let stummel = #"""
var stellung = (() => {
  let helfer = [], nr = 0, kerne = 0, stoppt = 0;
  const sende = o => window.webkit.messageHandlers.stellung.postMessage(JSON.stringify(o));
  const quelle = 'onmessage = e => { let x = 0; for (let i = 0; i < 100000; i++) x += i; postMessage(x) }';
  const holen = () => fetch('https://example.invalid/').then(() => 1, () => 0);
  const xhr = () => new Promise(ok => { try { const x = new XMLHttpRequest(); x.onload = () => ok(1); x.onerror = () => ok(0); x.open('GET', 'https://example.invalid/'); x.send(); } catch (e) { ok(0); } });
  const socket = () => new Promise(ok => { try { const s = new WebSocket('wss://example.invalid/'); s.onopen = () => ok(1); s.onerror = () => ok(0); } catch (e) { ok(0); } });
  const bild = () => new Promise(ok => { const i = new Image(); i.onload = () => ok(1); i.onerror = () => ok(0); i.src = 'https://example.invalid/x.png'; });
  return {
    async start(text, opt) {
      JSON.parse(text);
      kerne = opt.kerne;
      const url = URL.createObjectURL(new Blob([quelle], { type: 'text/javascript' }));
      helfer = Array.from({ length: kerne }, () => new Worker(url));
    },
    async rechne(a) {
      const meine = nr = a.nr;
      sende({ art: 'zwischen', nr: meine, ms: 1 });
      await new Promise(r => setTimeout(r, 150));
      const erg = await Promise.all(helfer.map(w => new Promise(ok => { w.onmessage = e => ok(e.data); w.postMessage(1); })));
      let offen = 0;
      if (a.samen === 99) offen = (await holen()) + (await xhr()) + (await socket()) + (await bild());
      if (meine !== nr) return;
      const u = a.ich.units;
      sende({ art: 'fertig', nr: meine, ms: 160, kaempfe: erg.length, vorher: { quote: 0.41, n: 300, je: { netz: offen, stopps: stoppt } }, nachher: { quote: 0.63, n: 300, je: {} },
        zuege: [{ unit: 0, von: [u[0].row, u[0].col], nach: [u[1].row, u[1].col], tausch: 1 }], frei: { quote: 0.7, zuege: [] }, sicher: true, ohne: [] });
    },
    stopp() { nr = -1; stoppt++; }
  };
})();
"""#

@MainActor private func pruefeWeb(_ soll: Soll, _ ordner: String) {
    let s = stand()
    _ = s.planung(planbild(), umfeld(r32))
    var basis = s.planung(planbild(), umfeld(r32))!
    func anfrage(_ nr: Int, samen: Int = 1) -> StellungAnfrage {
        basis.nr = nr
        basis.samen = samen
        return basis
    }
    let r = StellungRechner(skript: stummel, daten: #"{"set":19}"#)
    var antworten: [StellungAntwort] = []
    r.beiAntwort = { antworten.append($0) }
    func fertig() { warte(20) { antworten.contains { $0.art == "fertig" } } }
    soll(r.sicht == nil, "Web-Rechner startet erst bei Bedarf")
    r.vorbereite()
    warte(20) { r.bereit }
    soll(r.bereit && antworten.isEmpty, "Vorwärmen lädt ohne Anfrage")
    r.gibFrei()
    var start = Date()
    r.rechne(anfrage(1))
    fertig()
    let kalt = Int(-start.timeIntervalSinceNow * 1000)
    soll(antworten.map(\.art) == ["zwischen", "fertig"] && antworten.last?.kaempfe == Double(StellungRechner.kerne), "Stummel im WKWebView rechnet in \(StellungRechner.kerne) Workern, kalt \(kalt) ms")
    soll(StellungZuege.offen(antworten.last?.zuege ?? [], anfrage(1).ich.units, meine).first?.tausch == true, "Antwort aus dem WebView ergibt Pfeile")
    antworten = []
    r.rechne(anfrage(2, samen: 99))
    fertig()
    soll(antworten.last?.vorher?.je?["netz"] == 0, "Kein Netz: fetch, XHR, WebSocket und Bild blockiert")
    antworten = []
    start = Date()
    r.rechne(anfrage(3))
    fertig()
    soll(!antworten.isEmpty, "Warm: \(Int(-start.timeIntervalSinceNow * 1000)) ms inklusive 150 ms Wartezeit im Stummel")
    antworten = []
    r.rechne(anfrage(4))
    r.rechne(anfrage(5))
    fertig()
    warte(0.4) { false }
    soll(antworten.filter { $0.art == "fertig" }.map(\.nr) == [5], "Neue Anfrage bricht die alte ab")
    antworten = []
    r.rechne(anfrage(6))
    r.stopp()
    warte(0.8) { false }
    soll(!antworten.contains { $0.art == "fertig" }, "Stopp: keine Antwort mehr")
    r.gibFrei()
    soll(r.sicht == nil && !r.bereit, "Freigabe entfernt den WebView")
    antworten = []
    r.rechne(anfrage(7))
    fertig()
    soll(antworten.last?.nr == 7 && r.ausfaelle == 0, "Nach der Freigabe neu gestartet, kein Ausfall gezählt")

    var aus: [RechnerAus] = []
    r.beiAusfall = { aus.append($0) }
    antworten = []
    r.rechne(anfrage(8))
    if let w = r.sicht { r.webViewWebContentProcessDidTerminate(w) }
    fertig()
    soll(r.ausfaelle == 1 && !r.aus && antworten.last?.nr == 8, "Webprozess weg: Neustart und dieselbe Anfrage")
    if let w = r.sicht { r.webViewWebContentProcessDidTerminate(w) }
    warte(1) { false }
    antworten = []
    r.rechne(anfrage(9))
    fertig()
    soll(r.ausfaelle == 2 && !r.aus && antworten.last?.nr == 9, "Zweiter Neustart")
    if let w = r.sicht { r.webViewWebContentProcessDidTerminate(w) }
    soll(r.aus && aus == [.absturz] && r.sicht == nil, "Dritter Ausfall: aus, eine Meldung")
    r.rechne(anfrage(10))
    soll(r.sicht == nil, "Ausgeschaltet bleibt aus")

    for (name, skript) in [("Start wirft", "var stellung = { start() { throw new Error('x') }, rechne() {}, stopp() {} };"), ("Skript fehlerhaft", "var stellung = {"), ("Rechnung wirft", "var stellung = { start() {}, rechne() { throw new Error('x') }, stopp() {} };")] {
        let k = StellungRechner(skript: skript, daten: "{}")
        var m = 0
        k.beiAusfall = { _ in m += 1 }
        k.rechne(anfrage(1))
        warte(20) { k.aus }
        soll(k.aus && m == 1 && k.ausfaelle == 3, "\(name): nach zwei Neustarts aus")
        k.gibFrei()
    }
    let stumm = StellungRechner(skript: "var stellung = { start() {}, rechne() {}, stopp() {} };", daten: "{}", frist: .milliseconds(1500))
    start = Date()
    stumm.rechne(anfrage(1))
    warte(20) { stumm.aus }
    soll(stumm.aus && stumm.ausfaelle == 3, "Keine Antwort: Wächter beendet nach \(Int(-start.timeIntervalSinceNow)) s")
    soll(StellungRechner.mitgeliefert(URL(filePath: "/nicht/da")) == nil, "Fehlende Dateien: kein Rechner")

    for (name, pfad, daten) in [("Windows-Stummel", ordner + "/stellung-stub.js", "{}"), ("Echter Rechner", Daten.ordner.appending(path: "stellung/rechner.js").path, (try? String(contentsOf: Daten.ordner.appending(path: "stellung/spiel.json"), encoding: .utf8)) ?? "")] {
        guard let skript = try? String(contentsOfFile: pfad, encoding: .utf8), !daten.isEmpty else {
            print("      (\(name) nicht vorhanden, übersprungen)")
            continue
        }
        let k = StellungRechner(skript: skript, daten: daten)
        var alle: [StellungAntwort] = []
        k.beiAntwort = { alle.append($0) }
        let t = stand()
        var u = umfeld(r45)
        u.feld = StellungFeld.aus(Daten.plan(fuer: .engine), r45, .ohne)
        _ = t.planung(planbild(), u)
        let a = t.planung(planbild(), u)!
        k.vorbereite()
        warte(20) { k.bereit }
        warte(6) { false }
        var letzte: StellungAntwort?
        var nr = a.nr
        for versuch in 1...3 where letzte?.art != "fertig" && !k.aus {
            var frage = a
            nr = a.nr + versuch - 1
            frage.nr = nr
            alle = []
            start = Date()
            k.rechne(frage)
            warte(30) { alle.contains { $0.art != "zwischen" } || k.aus }
            letzte = alle.last
            var last = [0.0]
            getloadavg(&last, 1)
            print("      \(name), Versuch \(versuch): \(letzte?.art ?? "keine Antwort") nach \(Int(-start.timeIntervalSinceNow * 1000)) ms, \(Int(letzte?.kaempfe ?? 0)) Kämpfe, vorher \(letzte?.vorher?.quote ?? -1), nachher \(letzte?.nachher?.quote ?? -1), sicher \(letzte?.sicher ?? false), Züge \(letzte?.zuege?.count ?? 0), Systemlast \(Int(last[0]))")
        }
        var antwortet = letzte
        antwortet?.nr = a.nr
        let angenommen = antwortet.map { t.antwort($0) } ?? false
        soll(letzte?.art == "fertig" && letzte?.nr == nr && angenommen && !k.aus, "\(name) liefert eine fertige Antwort")
        k.gibFrei()
    }
}

@MainActor private func pruefeKarteAllein(_ soll: Soll) {
    var spiel = StellungSpiel(runde: r32, level: 6, gold: 20, hp: 70)
    let d = StellungDienst()
    let (leser, rechner) = probe(d) { spiel }
    d.an = false
    d.partie(true)
    let t = Date()
    leser.zeige(planbild())
    schritt(d, t)
    leser.zeige(kampfbild("Nordlicht"), rot: 5)
    for n in 1...3 { schritt(d, t.addingTimeInterval(Double(n) * 0.2)) }
    leser.zeige(kampfbild("Nordlicht"), rot: 5, versatz: 40)
    for n in 4...5 { schritt(d, t.addingTimeInterval(Double(n) * 0.2)) }
    soll(d.stand.gedaechtnis.finde("Nordlicht")?.units.count == 3 && d.karte == nil, "Nur Karte: Brett gemerkt, im Kampf keine Karte")
    spiel.runde = r33
    leser.zeige(planbild())
    let vorher = leser.lesungen.count
    schritt(d, t.addingTimeInterval(30))
    soll(d.karte?.rivalen.first.map { $0.name == "Nordlicht" && $0.traeger?.unit == "ahri" } == true && leser.lesungen.count == vorher + 1, "Nur Karte: mit der ersten Lesung der Planung da")
    schritt(d, t.addingTimeInterval(31))
    schritt(d, t.addingTimeInterval(32))
    soll(leser.lesungen.count == vorher + 1, "Nur Karte: danach selten lesen")
    schritt(d, t.addingTimeInterval(32.6))
    soll(leser.lesungen.count == vorher + 2 && !leser.eigeneGelesen.contains(true), "Nur Karte: Liste alle 2,5 s, eigene Units nie")
    soll(rechner.vorbereitet == 0 && rechner.anfragen.isEmpty && d.rechner == nil, "Nur Karte: der Rechner wird nie geladen")
    d.an = true
    schritt(d, t.addingTimeInterval(33))
    soll(d.karte != nil && leser.eigeneGelesen.last == true && rechner.vorbereitet == 1, "Schalter an: Karte bleibt, Rechner kommt dazu")
    rechner.beiAusfall?(.absturz)
    schritt(d, t.addingTimeInterval(34))
    soll(d.ausgefallen == .absturz && d.karte != nil, "Rechner abgestürzt: Karte bleibt")
    d.neuePartie()
    soll(d.karte == nil, "Neue Partie: Karte weg")
}

@MainActor private func pruefeZustand(_ soll: Soll, _ ordner: String) {
    let suite = URL(filePath: ordner).standardizedFileURL.appending(path: "pruefung-stellung").path
    let d = UserDefaults(suiteName: suite)!
    d.removePersistentDomain(forName: suite)
    defer { d.removePersistentDomain(forName: suite) }
    let z = Zustand(d: d, schluesselbund: nil)
    defer { try? FileManager.default.removeItem(at: z.partien.ordner) }
    soll(!z.stellungAn && z.gegnerMerken && z.gegnerLeser == nil && !z.stellung.liest && z.stellung.rat == nil && z.stellungPfeile.isEmpty, "Standard: Gegner merken an, simulierte Züge aus")
    z.stellungAn = true
    let ohne = z.aktuelleBoardPlaetze
    z.uebernehme(r45)
    soll(!z.stellung.liest, "Runde ohne laufende Partie startet nichts")
    let (leser, rechner) = probe(z.stellung)
    z.stellung.partie(true)
    leser.zeige(planbild())
    schritt(z.stellung)
    schritt(z.stellung)
    let u = rechner.anfragen.last?.ich.units ?? []
    let i = u.firstIndex { $0.unit == "qiyana" } ?? 0
    let comp = z.aktuelleBoardPlaetze
    soll(!ohne.isEmpty && comp == z.comp.aktuelleAufstellung(phaseIndex: z.phase), "Ohne Antwort bleibt die Aufstellung der Comp")
    rechner.antworte([], sicher: false)
    soll(z.aktuelleBoardPlaetze == comp && z.stellung.rat?.passt == true, "Aufstellung passt: keine eigenen Felder")
    rechner.antworte([zug(i, [0, 2], [3, 0])])
    soll(z.stellungPfeile.count == 1 && z.aktuelleBoardPlaetze.first { $0.bild == "qiyana" }.map { [$0.row, $0.col] } == [3, 0] && z.aktuelleBoardPlaetze.count == 3, "Mit Zügen haben die Felder des Rats Vorrang")
    z.rat = LiveRat.parsen(aus: #"{"aktion":"HALTEN","empfehlung":"x","aufstellung":[{"unit":"Qiyana","row":1,"col":2,"rolle":"carry"}]}"#, comps: Daten.plan.comps, dauerMs: 1)
    soll(z.aktuelleBoardPlaetze.first { $0.bild == "qiyana" }.map { [$0.row, $0.col, $0.rolle == "carry" ? 1 : 0] } == [3, 0, 1], "Auch vor der Aufstellung der KI, Rolle von ihr")
    z.stellungAn = false
    soll(z.stellung.rat == nil && z.aktuelleBoardPlaetze.map(\.col) == [2] && d.object(forKey: "stellungAn") as? Bool == false, "Schalter aus: wie bisher, gemerkt")
    z.stellungAn = true
    z.liveAktiv = false
    schritt(z.stellung)
    soll(z.stellung.rat == nil && !z.stellung.live, "Live-Coach aus: kein Rat")
    z.liveAktiv = true
    z.gegnerMerken = false
    soll(d.object(forKey: "gegnerMerken") as? Bool == false && Zustand(d: d, schluesselbund: nil).gegnerMerken == false, "Zweiter Schalter bleibt gespeichert")
    z.beendePartie()
}

private func beispielRat(_ art: Int) -> StellungRat {
    let pfeile = [StellungPfeil(nr: 1, unit: "qiyana", row: 0, col: 5, zielRow: 0, zielCol: 0, tausch: false),
                  StellungPfeil(nr: 2, unit: "aurora", row: 3, col: 3, zielRow: 3, zielCol: 6, tausch: false),
                  StellungPfeil(nr: 3, unit: "evelynn", row: 3, col: 1, zielRow: 0, zielCol: 3, tausch: true)]
    return StellungRat(pfeile: art == 1 ? [] : pfeile, gegenFeld: art == 2)
}

private func beispielKarte(_ art: Int) -> StellungKarte? {
    func u(_ unit: String, _ sterne: Int, _ row: Int, _ col: Int, _ items: [String] = []) -> StellungUnit { StellungUnit(unit: unit, sterne: sterne, items: items, row: row, col: col) }
    let ahri = u("ahri", 2, 3, 0, ["da_rabadonsdeathcap", "da_jeweledgauntlet", "da_handofjustice"]), sett = u("sett", 2, 0, 3, ["da_gargoylestoneplate", "da_warmogsarmor"])
    let vayne = u("vayne", 3, 3, 6, ["da_guinsoosrageblade", "da_deathblade"]), braum = u("braum", 2, 0, 2, ["da_warmogsarmor"])
    let a = StellungRivale(name: "Nordlicht", units: [ahri, sett, u("ekko", 2, 1, 4), u("gragas", 2, 0, 2), u("kennen", 2, 0, 5), u("aurora", 1, 3, 1), u("?", 1, 2, 3)], staerkste: [ahri, sett], traeger: ahri, aus: Runde(stage: 4, round: 1))
    let b = StellungRivale(name: "Kupferkessel", units: [vayne, braum, u("graves", 2, 3, 5), u("gragas", 1, 0, 4), u("qiyana", 2, 1, 1), u("evelynn", 2, 0, 0)], staerkste: [vayne, braum], traeger: vayne, aus: Runde(stage: 3, round: 5))
    switch art {
    case 1: return StellungKarte(rivalen: [a])
    case 2: return nil
    default: return StellungKarte(rivalen: [a, b, StellungRivale(name: "Wolke")])
    }
}

@MainActor private func bilder(_ ordner: String) {
    let suite = URL(filePath: ordner).standardizedFileURL.appending(path: "pruefung-stellung-bild").path
    let d = UserDefaults(suiteName: suite)!
    d.removePersistentDomain(forName: suite)
    defer { d.removePersistentDomain(forName: suite) }
    let hintergrund = NSImage(contentsOfFile: ordner + "/stellung-hintergrund.jpg")
    let groesse = CGSize(width: 1920, height: 1080)
    let mein = [f("qiyana", 0, 5, 0.9, 2, ["da_handofjustice"]), f("gragas", 0, 1), f("kennen", 0, 3, 0.9, 1), f("aurora", 3, 3, 0.9, 2, ["da_jeweledgauntlet"]), f("ekko", 1, 3), f("evelynn", 3, 1)]

    func szene() -> Zustand {
        let z = Zustand(d: d, schluesselbund: nil)
        z.sprache = .de
        z.boardTrapez = .standard
        let (leser, rechner) = probe(z.stellung)
        z.uebernehme(r45)
        z.stellung.partie(true)
        leser.zeige(planbild(mein))
        schritt(z.stellung)
        schritt(z.stellung)
        let u = rechner.anfragen.last?.ich.units ?? []
        func nr(_ n: String) -> Int { u.firstIndex { $0.unit == n } ?? 0 }
        rechner.antworte([zug(nr("qiyana"), [0, 5], [0, 0]), zug(nr("aurora"), [3, 3], [3, 6]), zug(nr("evelynn"), [3, 1], [0, 3], nr("kennen"))])
        return z
    }

    let z = szene()
    for (an, name) in [(false, "stellung-pfeile.png"), (true, "stellung-pfeile-hex.png")] {
        z.boardAktiv = an
        speichere(ZStack {
            if let hintergrund { Image(nsImage: hintergrund).resizable() } else {
                LinearGradient(colors: [Color(red: 0.10, green: 0.30, blue: 0.34), Color(red: 0.22, green: 0.42, blue: 0.36), Color(red: 0.13, green: 0.22, blue: 0.30)], startPoint: .top, endPoint: .bottom)
                Canvas { ctx, sz in
                    for r in 0..<4 { for c in 0..<7 {
                        var p = Path()
                        p.addLines(BoardTrapez.standard.hexPolygon(row: r, col: c, in: sz))
                        p.closeSubpath()
                        ctx.stroke(p, with: .color(.white.opacity(0.18)), lineWidth: 1.5)
                    } }
                }
            }
            BoardOverlayView(z: z)
        }.frame(width: groesse.width, height: groesse.height), ordner + "/" + name)
    }
    z.boardAktiv = false

    let comp = Daten.plan.comps[0]
    for (s, art, schmal, breite, name) in [(Sprache.de, 0, false, CGFloat(427), "stellung-karte-de.png"), (.en, 0, false, 427, "stellung-karte-en.png"), (.de, 1, false, 340, "stellung-karte-passt.png"), (.en, 2, false, 427, "stellung-karte-feld.png"), (.de, 0, true, 650, "stellung-zeile.png")] {
        speichere(LiveFeedbackZeile(comp: comp.fuer(s), rat: nil, shopTreffer: [], ocrStand: HudStand(level: 7, gold: 32, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: schmal, sprache: s, fontSkala: 1.0, verfuegbareBreite: breite, karte: beispielKarte(art), stellung: beispielRat(art))
            .frame(width: breite).environment(\.overlayStil, OverlayStil(deckkraft: 1)), ordner + "/" + name, skala: 2)
    }

    z.seite = .einstellungen
    let h = NSHostingView(rootView: Hauptfenster(z: z))
    h.frame = NSRect(origin: .zero, size: Hauptfenster.groesse)
    let w = NSWindow(contentRect: h.frame, styleMask: [.borderless], backing: .buffered, defer: false)
    w.isReleasedWhenClosed = false
    w.contentView = h
    for (coach, name) in [(CoachStil.normal, "stellung-fenster.png"), (.engine, "stellung-fenster-engine.png")] {
        z.coachStil = coach
        z.sprache = coach == .engine ? .en : .de
        h.layoutSubtreeIfNeeded()
        RunLoop.main.run(until: Date().addingTimeInterval(0.3))
        let rep = h.bitmapImageRepForCachingDisplay(in: h.bounds)!
        h.cacheDisplay(in: h.bounds, to: rep)
        try? rep.representation(using: .png, properties: [:])?.write(to: URL(filePath: ordner + "/" + name))
    }
    z.coachStil = .normal
    z.beendePartie()
    try? FileManager.default.removeItem(at: z.partien.ordner)
}

@MainActor func pruefeStellung(_ soll: (Bool, String) -> Void, _ ordner: String) {
    pruefeUnbekannte(soll)
    pruefeGedaechtnis(soll)
    pruefeStand(soll)
    pruefeTakt(soll)
    pruefeFeldUndTexte(soll)
    pruefeDienst(soll)
    pruefeKarteAllein(soll)
    pruefeWeb(soll, ordner)
    pruefeZustand(soll, ordner)
    bilder(ordner)
}

@MainActor func stellungPruefen(_ ordner: String) {
    setvbuf(stdout, nil, _IOLBF, 0)
    var fehler = 0
    pruefeStellung({ ok, name in
        if !ok { fehler += 1 }
        print(ok ? "ok    " : "FEHLER", name)
    }, ordner)
    print(fehler == 0 ? "ALLES OK" : "\(fehler) FEHLER")
    exit(fehler == 0 ? 0 : 1)
}

@MainActor func stellungFilm(_ ordner: [String]) -> Never {
    let leser = GegnerSeher(unitnamen: (Daten.alleUnits + Daten.alteUnits).map(\.name))
    guard let leser else { print("FEHLER: Leser fehlt"); exit(1) }
    for o in ordner {
        let bilder = ((try? FileManager.default.contentsOfDirectory(atPath: o)) ?? []).filter { $0.hasSuffix(".jpg") }.sorted()
        let stelle = (o.split(separator: "_").last ?? "").split(separator: "-").compactMap { Int($0) }
        guard !bilder.isEmpty, stelle.count == 2, case let r = Runde(stage: stelle[0], round: stelle[1]) else { print("FEHLER: \(o)"); continue }
        let d = StellungDienst()
        d.vonSelbst = false
        d.an = false
        var zeit = 0.0, laengste = 0.0
        d.spiel = { StellungSpiel(runde: r) }
        d.aufnahme = {
            let n = Int(zeit * 8)
            guard n < bilder.count, let b = NSImage(contentsOfFile: o + "/" + bilder[n])?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return nil }
            return (b, CGRect(x: 0, y: 0, width: 1, height: 1))
        }
        d.leser = leser
        d.partie(true)
        while Int(zeit * 8) < bilder.count, !d.stand.kampfGelesen || d.stand.nameFehlt {
            var pause: Double?
            let t = Date(), jetzt = Date(timeIntervalSinceReferenceDate: zeit)
            Task { pause = await d.schritt(jetzt: jetzt) }
            warte(10) { pause != nil }
            let dauer = -t.timeIntervalSinceNow
            laengste = max(laengste, dauer)
            zeit += dauer + (pause ?? 1)
        }
        d.stand.abschliessen()
        let b = d.stand.gedaechtnis.bretter.first
        if b == nil {
            let n = min(Int(zeit * 8), bilder.count) - 1
            for i in stride(from: 0, through: max(n, 0), by: 16) {
                guard let c = NSImage(contentsOfFile: o + "/" + bilder[i])?.cgImage(forProposedRect: nil, context: nil, hints: nil), let l = leser.lies(c, inhalt: CGRect(x: 0, y: 0, width: 1, height: 1), eigene: false, gegner: true) else { print("   Bild \(i): nicht im Spiel"); continue }
                print("   Bild \(i): \(l.phase), Start \(l.startbild), Figuren \(l.gegner.count), mit Namen \(l.gegner.filter { $0.unit != nil }.count), Gegnername \(l.gegnername == nil ? "fehlt" : "da"), Liste \(l.liste.count), davon lesbar \(l.liste.filter { !$0.name.isEmpty }.count), Marken \(l.liste.filter(\.marke).count)")
            }
        }
        print("\(URL(filePath: o).lastPathComponent) nach \(String(format: "%.1f", zeit)) s, längster Schritt \(Int(laengste * 1000)) ms: \(b.map { b in "\(b.units.count) Units, \(b.units.filter { $0.unit != StellungRegeln.unbekannt }.count) mit Namen" } ?? "kein Brett")")
    }
    exit(0)
}
