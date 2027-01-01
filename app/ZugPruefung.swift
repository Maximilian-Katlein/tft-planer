import AppKit
import SwiftUI

@MainActor private func warte(_ sek: Double = 8, _ bedingung: () -> Bool) {
    let ende = Date().addingTimeInterval(sek)
    while !bedingung() && Date() < ende { RunLoop.main.run(until: Date().addingTimeInterval(0.01)) }
}

@MainActor func pruefeZug(_ soll: (Bool, String) -> Void, _ ordner: String) {
    pruefeZugTexte(soll)
    pruefeFreiLeser(soll)
    Daten.waehle(.engine)
    defer { Daten.waehle(.normal) }
    pruefeZugPlaner(soll)
    pruefeZugRegeln(soll)
    pruefeZugGargoyle(soll)
    pruefeZugHalten(soll)
    pruefeMitspieler(soll)
    pruefeBestand(soll)
    pruefeTafel(soll)
    pruefeKader(soll)
    pruefePlatzierung(soll)
    pruefeBauart(soll)
    let v = Zugvergleich.pruefe("zugfaelle.jsonl")
    soll(v.faelle > 100 && v.plaene.isEmpty, "Zugplan wie unter Windows: \(v.faelle) Fälle, \(v.plaene.count) Abweichungen \(v.plaene.first ?? "")")
    soll(v.lesungen > 20 && v.bestand.isEmpty, "Brettgedächtnis wie unter Windows: \(v.lesungen) Lesungen, \(v.bestand.count) Abweichungen \(v.bestand.first ?? "")")
    soll(v.varianten > 500 && v.texte > 40 && v.antworten > 100 && v.systeme == 2 && v.mitspieler.isEmpty,
         "KI-Spieler wie unter Windows: \(v.varianten) Wünsche, \(v.texte) Rundentexte, \(v.antworten) Antworten, \(v.mitspieler.count) Abweichungen \(v.mitspieler.first ?? "")")
    zugBilder(soll, ordner)
    halteBild(soll, ordner)
    pruefeZugApp(soll)
    pruefeZielbrett(soll, ordner)
}

private let zugIndex = 0
private var zugComp: Comp { Daten.plan.comps[zugIndex] }
private var plan1: String { zugComp.board[0].bild }
private var plan2: String { zugComp.board[1].bild }
private var plan3: String { zugComp.board[2].bild }

private var fremd: [String] {
    let belegt = Set(zugComp.board.map(\.bild) + zugComp.phasen.flatMap(\.board).map(\.bild))
    return StrategieBasis.basis.units.filter { $0.value.kosten == 1 && Traits.buch.units[$0.key] != nil && !belegt.contains($0.key) }.map(\.key).sorted()
}

private func zugRat(_ zug: String, _ karten: [VerlaufKarte] = [], boden: Int = 0, noch: Int = 0, ziellevel: Int = 0, ziel: EngineZiel = EngineZiel(unit: "", habe: 0, will: 0), offen: Bool = false) -> VerlaufRat {
    VerlaufRat(zug: EngineZug(rawValue: zug)!, comp: zugComp.quelle ?? "", wechsel: false, von: nil, boden: boden, teil: 0, noch: noch, ziellevel: ziellevel, karten: karten,
               erledigt: false, marker: [], faelle: EngineFaelle(n: 0, xp: 0, roll: 0, sparen: 0), kompass: [], ziel: ziel, offen: offen, anteil: 0)
}

private func f(_ unit: String, _ row: Int, _ col: Int, _ sterne: Int = 1, _ items: [String] = []) -> LeserFigur { LeserFigur(unit: unit, sterne: sterne, items: items, row: row, col: col, sicher: 0.9) }
private func b(_ unit: String, _ platz: Int, _ sterne: Int = 1) -> BankFigur { BankFigur(unit: unit, sterne: sterne, platz: platz, sicher: 0.9) }
private func k(_ unit: String, _ platz: Int, _ spaeter: Bool = false) -> VerlaufKarte { VerlaufKarte(platz: platz, unit: unit, wert: 1, grund: "", spaeter: spaeter) }
private func stand(_ brett: [LeserFigur], _ bank: [BankFigur], _ runde: String = "3-2", frei: Bool? = nil) -> EigenerStand {
    EigenerStand(runde: Runde.lesen(runde)!, brett: brett, bank: bank, frei: frei)
}

private func baue(_ rat: VerlaufRat, _ s: EigenerStand?, _ level: Int, _ gold: Int, _ runde: String = "3-2", lager: [String] = [], shop: [String?] = [], schutz: Set<String> = [], gesperrt: Set<String> = []) -> Zugplan {
    let r = Runde.lesen(runde)!
    return ZugPlaner.baue(ZugFrage(rat: rat, level: level, gold: gold, runde: r, shop: shop, stueck: s.map(Bestand.kopien) ?? [:], comp: zugComp, compIndex: zugIndex,
                                   phaseIndex: zugComp.index(fuer: r), stand: s, brettSicher: [], lager: lager, naechstes: nil, schutz: schutz, gesperrt: gesperrt))
}

private func ohneTausch(_ p: Zugplan) -> Bool { !p.stellen.contains { $0.vonBank != nil || $0.statt != nil } }

private func pruefeZugPlaner(_ soll: (Bool, String) -> Void) {
    let x = fremd
    soll(x.count >= 4, "Genug fremde Ein-Gold-Units für die Prüfung")
    let frei = baue(zugRat("SPAREN"), stand([f(plan1, 0, 3), f(x[0], 0, 2)], [b(plan2, 4)]), 3, 20)
    soll(frei.stellen.count == 1 && frei.stellen[0].unit.bild == plan2 && frei.stellen[0].vonBank == 4 && !frei.stellen[0].ausShop && frei.stellen[0].statt == nil
         && !(frei.stellen[0].row == 0 && [2, 3].contains(frei.stellen[0].col)), "Freier Platz wird von der Bank gefüllt, mit Feld und Bankplatz")
    soll(ohneTausch(baue(zugRat("SPAREN"), stand([f(x[0], 0, 3), f(x[1], 0, 2)], [b(x[2], 1)]), 2, 20)), "Volles Brett bleibt ohne klaren Tausch")
    let stark = zugComp.aktuelleAufstellung(phaseIndex: zugComp.index(fuer: Runde(stage: 4, round: 2))).max { $0.kosten < $1.kosten }!.bild
    let klar = baue(zugRat("SPAREN"), stand([f(plan1, 0, 3, 2), f(x[0], 3, 3)], [b(stark, 5, 2)], "4-2"), 2, 20, "4-2")
    soll(klar.stellen.count == 1 && klar.stellen[0].unit.bild == stark && klar.stellen[0].statt?.bild == x[0] && klar.stellen[0].vonBank == 5, "Klarer Tausch wird genannt")
    let teuer = zugComp.board.max { $0.kosten < $1.kosten }!.bild
    soll(ohneTausch(baue(zugRat("SPAREN"), stand([f(x[0], 3, 3, 1, ["bf"]), f(x[1], 0, 3, 1, ["bf"])], [b(teuer, 5, 2)], "4-2"), 2, 20, "4-2")), "Unit mit Items wird nie getauscht")
    let karten = [k(plan2, 0), k(plan3, 3, true)]
    let ohne = baue(zugRat("SPAREN", karten), stand([f(plan1, 0, 3)], []), 1, 20)
    let mit = baue(zugRat("LEVEL", karten, noch: 8, ziellevel: 2), stand([f(plan1, 0, 3)], []), 1, 20)
    soll(ohne.kaeufe.count == 1 && ohne.kaeufe[0].unit.bild == plan2 && !ohne.kaeufe[0].aufsFeld, "Kauf ohne freien Platz bleibt auf der Bank")
    soll(mit.kaeufe.count == 1 && mit.kaeufe[0].aufsFeld && mit.stellen.count == 1 && mit.stellen[0].ausShop && mit.gold.art == .level && mit.gold.zahl == 8 && mit.gold.level == 2,
         "Levelaufstieg schafft den Platz für den Kauf")
    let doppelt = baue(zugRat("SPAREN", [k(plan1, 1), k(plan1, 4)]), stand([f(plan1, 0, 3)], []), 1, 20)
    soll(doppelt.kaeufe.count == 1 && doppelt.kaeufe[0].plaetze == [1, 4] && doppelt.kaeufe[0].sterne == 2 && doppelt.kaeufe[0].aufsFeld, "Zwei Kopien im Shop sind ein Auftrag")
    let weg = baue(zugRat("SPAREN", [k(x[1], 0)]), stand([f(plan1, 0, 3), f(x[0], 0, 2)], [b(plan2, 1), b(x[1], 2), b(x[2], 3)], "4-2"), 2, 50, "4-2")
    soll(weg.verkaeufe.count == 1 && weg.verkaeufe[0].unit.bild == x[2] && weg.verkaeufe[0].platz == 3, "Nur Unnützes wird verkauft, nie Gekauftes oder Gestelltes")
    let paar = baue(zugRat("ROLLEN", boden: 30), stand([f(plan1, 0, 3)], [b(x[0], 1), b(x[0], 2)]), 1, 40)
    soll(paar.verkaeufe.isEmpty && paar.gold.art == .rollen && paar.gold.zahl == 30, "Frühe Paare bleiben auf der Bank")
    let blind = baue(zugRat("ROLLEN", [k(plan2, 2)], boden: 20, ziel: EngineZiel(unit: plan1, habe: 2, will: 3)), nil, 6, 50)
    soll(blind.stellen.isEmpty && blind.verkaeufe.isEmpty && blind.kaeufe.count == 1 && blind.gold.bis?.bild == plan1 && blind.gold.bisSterne == 2, "Ohne gelesenes Brett Aufträge ohne Felder")
    let pfad = baue(zugRat("SPAREN"), stand([f(plan1, 0, 3)], [b(plan2, 1)]), 6, 20).weg
    soll(pfad.compIndex == zugIndex && pfad.da == 2 && pfad.von == zugComp.board.count && pfad.schritte.count == zugComp.phasen.count
         && pfad.schritte.filter { $0.stand == .jetzt }.count == 1, "Goldener Weg hat einen aktuellen Schritt und zählt eigene Units")
    let teile = ["da_component_needlesslylargerod", "da_component_tearofthegoddess", "da_component_giantsbelt", "da_component_negatroncloak"]
    let zwei = stand([f(plan1, 0, 3), f(x[0], 3, 2)], [])
    let bau = baue(zugRat("SPAREN"), zwei, 2, 20, lager: teile).bau
    soll(bau.map { $0.teile.count == 2 && $0.teile.allSatisfy(teile.contains) && ($0.row == 0 && $0.col == 3 || $0.row == 3 && $0.col == 2) } == true
         && baue(zugRat("SPAREN"), zwei, 2, 20, lager: Array(teile.prefix(2))).bau == nil, "Vier lose Bauteile werden zum Item auf dem Brett")
    let voll = [f(plan1, 0, 3), f(x[0], 0, 2)]
    soll(baue(zugRat("SPAREN"), stand(voll, [b(plan2, 4)], frei: false), 3, 20).stellen.isEmpty
         && baue(zugRat("SPAREN"), stand(voll, [b(plan2, 4)], frei: true), 2, 20).stellen.count == 1, "Das Zeichen im Spiel schlägt das Zählen")
    let leer = stand([f(plan1, 0, 3)], [], frei: true)
    let shop = baue(zugRat("SPAREN"), leer, 2, 20, shop: [nil, plan1, x[0], nil, nil])
    soll(shop.kaeufe.count == 1 && shop.kaeufe[0].unit.bild == x[0] && shop.kaeufe[0].plaetze == [2] && shop.stellen.count == 1 && shop.stellen[0].ausShop
         && baue(zugRat("SPAREN"), leer, 2, 0, shop: [nil, plan1, x[0], nil, nil]).kaeufe.isEmpty, "Freier Platz wird aus dem Shop gefüllt, wenn die Bank nichts hat")
    soll(["SPAREN", "ROLLEN"].allSatisfy { z in
        let p = baue(zugRat(z), stand([f(plan1, 0, 3)], []), 5, 40)
        return p.weg.schritte.first { $0.stand == .jetzt }?.art == p.gold.art
    } && baue(zugRat("LEVEL", ziellevel: 7), stand([f(plan1, 0, 3)], []), 6, 40).weg.schritte.first { $0.stand == .jetzt }?.level == 7, "Weg und Gold nennen denselben Zug")
    let alle = [k(plan1, 0), k(plan2, 1), k(plan3, 2), k(x[0], 3)]
    soll((0..<14).allSatisfy { g in baue(zugRat("SPAREN", alle), nil, 5, g).kaeufe.reduce(0) { $0 + $1.unit.kosten * $1.plaetze.count } <= g }, "Käufe kosten nie mehr als das Gold")
}

private func pruefeZugRegeln(_ soll: (Bool, String) -> Void) {
    let x = fremd, runde = Runde(stage: 3, round: 2), phase = zugComp.index(fuer: runde)
    let lage = stand([f(plan1, 0, 3)], [b(plan2, 4)])
    let warten = ZugWarten(titel: "3-2", text: "liest")
    let leer = ZugPlaner.warte(zugComp, zugIndex, phase, runde, lage, offen: false, vorschau: false, warten, nil)
    soll(leer.kaeufe.isEmpty && leer.stellen.isEmpty && leer.verkaeufe.isEmpty && leer.bau == nil && leer.weg.schritte.count == zugComp.phasen.count && leer.weg.comp == zugComp.name
         && leer.weg.da == 2 && leer.weg.schritte[phase].stand == .jetzt && ZugTexte.teile(leer, ZugLage()) == [.warten], "Warten behält den Weg und gibt keine Aufträge")
    let vorschau = ZugPlaner.warte(zugComp, zugIndex, phase, runde, lage, offen: false, vorschau: true, warten, nil)
    soll(vorschau.stellen.count == zugComp.aktuelleAufstellung(phaseIndex: phase).count && ZugTexte.teile(vorschau, ZugLage()) == [.warten], "Vorschau zeigt die Aufstellung, die Karte nur das Warten")

    let knapp = baue(zugRat("SPAREN"), stand([f(plan1, 0, 3)], [b(x[0], 1), b(x[1], 2), b(x[2], 3), b(x[3], 4)]), 1, 28)
    soll(knapp.verkaeufe.compactMap(\.platz).sorted() == [1, 2, 3, 4] && knapp.verkaeufe.allSatisfy { $0.gold == 1 } && knapp.nachVerkauf == 32 && knapp.gold.art == .sparen && knapp.gold.zahl == 30
         && ZugTexte.erloes(knapp, .de) == "+4 Gold, dann 32" && ZugTexte.verkaufsgruppen(knapp).count == 4, "Jede unnütze Unit auf der Bank wird verkauft")

    let preise = zugComp.board.map { ($0.bild, StrategieBasis.basis.units[$0.bild]?.kosten ?? 0) }
    let teuer = preise.first { $0.1 >= ZugPlaner.drittsternlos }!.0, billig = preise.first { $0.1 > 0 && $0.1 < ZugPlaner.drittsternlos }!.0
    let satt = baue(zugRat("SPAREN"), stand([f(teuer, 3, 3, 2), f(billig, 0, 3, 2)], [b(teuer, 1), b(teuer, 2), b(billig, 3)], "4-5"), 2, 34, "4-5")
    let gruppen = ZugTexte.verkaufsgruppen(satt)
    soll(satt.verkaeufe.compactMap(\.platz).sorted() == [1, 2] && gruppen.count == 1 && gruppen[0].unit.bild == teuer && gruppen[0].zahl == 2,
         "Kopien einer fertigen teuren Unit gehen weg, billige bleiben für drei Sterne")

    let haupt = preise.first { $0.1 == 4 }!.0, erreicht = EngineZiel(unit: haupt, habe: 3, will: 3)
    let weiter = baue(zugRat("ROLLEN", boden: 20, ziel: erreicht), stand([f(haupt, 3, 3, 2)], [], "4-5"), 8, 50, "4-5")
    let alle = preise.filter { $0.1 > 0 }.enumerated().map { f($0.element.0, $0.offset / 7, $0.offset % 7, 2) }
    soll(weiter.gold.art == .rollen && weiter.gold.bis != nil && weiter.gold.bis?.bild != haupt && weiter.gold.bisSterne == 2
         && baue(zugRat("ROLLEN", boden: 20, ziel: erreicht), stand(alle, [], "4-5"), 8, 50, "4-5").gold.art == .sparen, "Fertige Haupt-Unit ist nie der Grund zum Rollen")

    let offen = EngineZiel(unit: haupt, habe: 0, will: 3), ohneHaupt = preise.filter { $0.1 > 0 && $0.0 != haupt }.enumerated().map { f($0.element.0, $0.offset / 7, $0.offset % 7, 2) }
    func rolle(_ brett: [LeserFigur], _ zu: Set<String>) -> ZugGold { baue(zugRat("ROLLEN", boden: 20, ziel: offen), stand(brett, [], "4-2"), 8, 50, "4-2", gesperrt: zu).gold }
    let gesperrt = rolle([f(plan1, 0, 3)], [haupt])
    soll(rolle([f(plan1, 0, 3)], []).bis?.bild == haupt && gesperrt.art == .rollen && gesperrt.bis != nil && gesperrt.bis?.bild != haupt
         && rolle(ohneHaupt, [haupt]).art == .rollen && rolle(ohneHaupt, [haupt]).bis?.bild == haupt, "Gesperrte Unit ist kein Rollziel, solange eine andere offen ist")
    let wenig = baue(zugRat("SPAREN", offen: true), stand([f(plan1, 0, 3)], [b(x[0], 1), b(x[1], 2)], "2-3"), 1, 18, "2-3", schutz: [x[0]])
    let voll = (1...9).map { b(x[$0 - 1], $0) }
    soll(wenig.verkaeufe.map(\.unit.bild) == [x[1]]
         && baue(zugRat("SPAREN", offen: true), stand([f(plan1, 0, 3)], voll, "2-3"), 1, 18, "2-3", schutz: Set(x.prefix(9))).verkaeufe.count == 2, "Geschützte Units gehen nur bei voller Bank")

    let karte = stand([f(plan1, 0, 3)], [])
    func schwach(_ zug: String, _ wert: Double, _ gold: Int) -> Int {
        baue(zugRat(zug, [VerlaufKarte(platz: 0, unit: x[0], wert: wert, grund: "", spaeter: false)]), karte, 1, gold).kaeufe.count
    }
    soll(schwach("SPAREN", 0.3, 30) == 0 && schwach("SPAREN", 0.3, 31) == 1 && schwach("SPAREN", 0.5, 30) == 1 && schwach("SPAREN", 0.3, 60) == 1 && schwach("ROLLEN", 0.3, 30) == 1,
         "Schwache Karte kostet beim Sparen keinen Zins")

    let paar = [b(x[0], 1), b(x[0], 2)]
    soll(baue(zugRat("SPAREN"), stand([f(plan1, 0, 3)], paar, "2-5"), 1, 19, "2-5").verkaeufe.count == 1
         && baue(zugRat("SPAREN"), stand([f(plan1, 0, 3)], paar, "2-5"), 1, 17, "2-5").verkaeufe.isEmpty, "Loses Paar geht nur, wenn der Zehner in Reichweite ist")

    let fehlgestellt = Zuglehre.buch.felder.keys.sorted().first { u in
        Zuglehre.buch.feld(u, "ohne").map { Zuglehre.reihe($0, 3) - Zuglehre.reihe($0, 0) > ZugPlaner.fehlstellung } ?? false
    }
    soll(fehlgestellt != nil, "Gezählte Felder sind geladen")
    if let unit = fehlgestellt, let feld = Zuglehre.buch.feld(unit, "ohne") {
        let zug = baue(zugRat("SPAREN"), stand([f(unit, 0, 3)], [], "4-2"), 1, 20, "4-2").stellen
        soll(zug.count == 1 && zug[0].unit.bild == unit && zug[0].vonFeld == Hexfeld(row: 0, col: 3) && Zuglehre.reihe(feld, zug[0].row) > Zuglehre.reihe(feld, 0), "Falsch stehende Unit zieht von Feld zu Feld")
        soll(zug.first.map { baue(zugRat("SPAREN"), stand([f(unit, $0.row, $0.col)], [], "4-2"), 1, 20, "4-2").stellen.isEmpty } == true
             && baue(zugRat("SPAREN"), stand([f(unit, 0, 3)], [], "2-2"), 1, 20, "2-2").stellen.isEmpty, "Richtig stehend und in Stage 2 bleibt alles stehen")
    }

    let fertig = baue(zugRat("SPAREN"), stand([f(plan1, 0, 3)], []), 1, 20, lager: ["da_warmogsarmor", "da_component_bfsword", "da_component_bfsword", "da_component_bfsword"]).bau
    soll(fertig.map { $0.item.bild == "da_warmogsarmor" && $0.teile.isEmpty && $0.traeger.bild == plan1 } == true, "Fertiges Item von der Bank kommt vor jedem Bau")
    let heilen = baue(zugRat("SPAREN"), stand([f(plan1, 0, 3, 1, ["da_redbuff"]), f(plan2, 3, 3)], [], "4-2"), 2, 20, "4-2", lager: ItemBuch.rezept("da_morellonomicon") ?? []).bau
    soll(heilen.map { !Antiheal.ist($0.item.bild) } ?? true, "Zweites Antiheal wird nie gebaut")

    let gold = ZugGold(art: .sparen, zahl: 50, dann: ZugDann(level: 7, bei: Runde(stage: 3, round: 5)))
    var ohne = gold, rollen = gold
    ohne.dann = nil
    rollen.art = .rollen
    soll(ZugTexte.dann(gold, .de) == "dann Level 7 bei 3-5" && ZugTexte.dann(ohne, .de) == nil && ZugTexte.dann(rollen, .de) == nil, "Sparen nennt das nächste Level nur, wenn es noch kommt")
}

private var tanks: [String] {
    Array(StrategieBasis.basis.units.keys.filter { Traits.buch.units[$0] != nil && BrettPlaner.rolle($0) == "tank" && Zuglehre.buch.feld($0, "ohne") != nil }.sorted().prefix(3))
}

private let gargoyle = "da_gargoylestoneplate"

private func pruefeZugGargoyle(_ soll: (Bool, String) -> Void) {
    let t = tanks
    soll(t.count == 3, "Drei Tanks mit gezählten Feldern für die Prüfung")
    guard t.count == 3 else { return }
    let halter = f(t[0], 0, 3, 2, [gargoyle])
    let dahinter = baue(zugRat("SPAREN"), stand([halter, f(t[1], 0, 2), f(t[2], 0, 4)], []), 3, 20).stellen
    soll(dahinter.map(\.unit.bild).sorted() == [t[1], t[2]].sorted() && dahinter.allSatisfy { $0.row > 0 && $0.vonFeld != nil } && Set(dahinter.map { Hexfeld(row: $0.row, col: $0.col) }).count == 2,
         "Neben dem Gargoyle-Halter rücken die anderen Tanks nach hinten")
    soll(baue(zugRat("SPAREN"), stand([halter] + dahinter.map { f($0.unit.bild, $0.row, $0.col) }, []), 3, 20).stellen.isEmpty
         && baue(zugRat("SPAREN"), stand([f(t[0], 0, 3, 2), f(t[1], 0, 2), f(t[2], 0, 4)], [], "2-5"), 3, 20, "2-5").stellen.isEmpty, "Danach und ohne Gargoyle bleibt alles stehen")
    let vor = baue(zugRat("SPAREN"), stand([f(t[0], 2, 3, 2, [gargoyle])], [b(t[1], 4)]), 2, 20).stellen
    soll(vor.first { $0.unit.bild == t[0] }?.row == 0 && (vor.first { $0.unit.bild == t[1] }?.row ?? 0) > 0, "Gargoyle-Halter geht nach vorne, ein neuer Tank landet dahinter")
    let brett = [halter, f(t[1], 1, 2), f(t[2], 0, 5)]
    func stoert(_ row: Int, _ col: Int, _ zr: Int, _ zc: Int, _ tausch: Bool = false, _ auf: [LeserFigur]? = nil) -> Bool {
        Stellung.stoertGargoyle([StellungPfeil(nr: 1, unit: t[1], row: row, col: col, zielRow: zr, zielCol: zc, tausch: tausch)], auf ?? brett)
    }
    soll(stoert(1, 2, 0, 2) && stoert(0, 3, 1, 3) && stoert(1, 2, 0, 3, true) && !stoert(0, 3, 0, 2) && !stoert(1, 2, 2, 2) && !stoert(1, 2, 0, 2, false, [f(t[0], 0, 3)]),
         "Simulator-Pfeile neben den Gargoyle-Halter fallen weg")
}

private func pruefeZugHalten(_ soll: (Bool, String) -> Void) {
    let x = fremd, kit = zugComp.items[0]
    let plan = Set(zugComp.items.prefix(2).flatMap(\.items).map(\.bild))
    guard let (teil, fehlt) = kit.items.compactMap({ i -> (String, String)? in ItemBuch.rezept(i.bild).flatMap { $0.count == 2 && $0[0] != $0[1] ? ($0[0], $0[1]) : nil } }).first,
          let fremdes = ItemBuch.alle.first(where: { i in
              i.aus.map { $0.count == 2 && $0.contains(teil) && !$0.contains(fehlt) } == true && !plan.contains(i.bild) && Zuglehre.buch.item(kit.unit.bild, i.bild) != nil
          })?.aus
    else {
        soll(false, "Kein Bauteil für die Prüfung der Reserve")
        return
    }
    let s = stand([f(kit.unit.bild, 3, 3, 2), f(x[0], 0, 3)], [])
    func mit(_ runde: String, _ lager: [String]) -> Zugplan {
        let r = Runde.lesen(runde)!
        return ZugPlaner.baue(ZugFrage(rat: zugRat("SPAREN"), level: 2, gold: 20, runde: r, shop: [], stueck: Bestand.kopien(s), comp: zugComp, compIndex: zugIndex, phaseIndex: zugComp.index(fuer: r),
                                       stand: s, brettSicher: [], lager: lager, naechstes: ItemPlaner.rat(comp: zugComp, phaseIndex: zugComp.index(fuer: r), lage: ItemLage(lager: lager)).naechstes, hp: 80))
    }
    let halten = mit("3-2", fremdes)
    soll(halten.bau == nil && halten.halten.map { h in fremdes.contains(h.habe) && (ItemBuch.rezept(h.item.bild) ?? []).sorted() == [h.habe, h.fehlt].sorted() } == true,
         "Ein Teil, das der Carry braucht, bleibt liegen")
    soll(ZugTexte.teile(halten, ZugLage()).contains(.bauen) && ZugTexte.bauwort(halten, .de) == "Aufheben" && ZugTexte.bauwort(halten, .en) == "Hold", "Karte sagt Aufheben")
    let jetzt = mit("3-2", [teil, fehlt])
    soll(mit("5-1", fremdes).bau != nil && jetzt.bau != nil && jetzt.halten == nil, "Spät oder mit beiden Teilen wird gebaut")
    var vorschau = kartenplan()
    vorschau.naechste = "Shen suchen"
    soll(ZugTexte.teile(vorschau, ZugLage()) == [.gold, .vorschau], "Nächste Runde steht unter dem Gold")
}

private func pruefeMitspieler(_ soll: (Bool, String) -> Void) {
    let kit = zugComp.items[0], carry = kit.unit.bild, wunsch = kit.items[0]
    let runde = Runde(stage: 3, round: 2), phase = zugComp.index(fuer: runde)
    func frage(_ lager: [String], _ mit: MitZug? = nil, _ amCarry: [String] = []) -> ZugFrage {
        let s = stand([f(carry, 3, 3, 2, amCarry), f(zugComp.items[1].unit.bild, 0, 3)], [])
        let r = zugRat("SPAREN")
        let rat = VerlaufRat(zug: r.zug, comp: r.comp, wechsel: false, von: nil, boden: 0, teil: 0, noch: 0, ziellevel: 0, karten: [], erledigt: false, marker: [], faelle: r.faelle,
                             kompass: [EngineAnteil(comp: zugComp.quelle ?? "", wert: 0.8)], ziel: r.ziel, offen: false, anteil: 0)
        return ZugFrage(rat: rat, level: 6, gold: 34, runde: runde, shop: [nil, carry], stueck: Bestand.kopien(s), comp: zugComp, compIndex: zugIndex, phaseIndex: phase, stand: s, brettSicher: [],
                        lager: lager, naechstes: ItemPlaner.rat(comp: zugComp, phaseIndex: phase, lage: ItemLage(lager: lager)).naechstes, hp: 71, mit: mit)
    }
    let de = Mitspieler.system(.de)
    soll(Daten.plan.comps.allSatisfy { de.contains("- \($0.name) [") } && de.contains("\"naechste\"") && de.contains("auf Deutsch") && Mitspieler.system(.en).contains("auf English"),
         "KI-Spieler kennt alle Comps und das Antwortformat")
    guard let kern = Engine(ordner: Daten.ordner), let teile = ItemBuch.rezept(wunsch.bild) else {
        soll(false, "Engine oder Rezept für den KI-Spieler fehlt")
        return
    }
    let q = frage(teile)
    let lage = EngineLage(level: 6, xp: 8, gold: 34, hp: 71, serie: -3, runde: runde, shop: q.shop, stueck: q.stueck)
    let text = Mitspieler.lage(q, lage, ZugPlaner.baue(q), kern, zusatz: ["CHANCE AUF TOP 4: 55%"], letzter: MitZug(runde: Runde(stage: 3, round: 1), lager: [], naechste: "Auf 50 sparen"))
    let fehlend = ["FELD (2 von 6)", "ITEM-BANK: ", "MÖGLICHE ZÜGE:", "RECHNER: Gold: Sparen", "RECHNER: Items: ", "CHANCE AUF TOP 4: 55%", "DEIN PLAN AUS 3-1: Auf 50 sparen",
                   "\(zugComp.name) 80%", "SPAREN: nächste Runde etwa 43 Gold", "LEVEL 7 für 28 Gold: bleiben 6"].filter { !text.contains($0) }
    soll(text.hasPrefix("RUNDE 3-2: Level 6, XP 8/36, 34 Gold, 71 HP, 3 Niederlagen in Folge") && fehlend.isEmpty, "Rundentext nennt Feld, Bank, Gold, Züge und Kandidaten: \(fehlend)")

    func lies(_ t: String) -> MitZug? { Mitspieler.lies(t, runde, []) }
    func antwort(_ bauen: String, _ naechste: String = "Shen suchen, er ersetzt Gnar") -> String { #"{"bauen":\#(bauen),"warum":"passt","naechste":"\#(naechste)"}"# }
    let gut = lies("Gern: " + antwort(#"{"item":"\#(wunsch.name)","auf":"\#(Daten.unitOderStart(carry)?.name ?? carry)**"}"#))
    soll(gut?.item == wunsch.bild && gut?.unit == carry && gut?.naechste == "Shen suchen, er ersetzt Gnar" && lies(antwort("null"))?.wartet == true,
         "Vollständige Antwort wird gelesen, null heißt warten")
    soll(lies(antwort(#"{"item":"Zauberhut","auf":"Niemand"}"#)) == nil && lies("{}") == nil && lies("keine Ahnung") == nil
         && lies(antwort("null", "Bis 0 rollen, dann Level 8"))?.naechste == nil && lies(antwort("null", String(repeating: "x", count: Mitspieler.textlaenge + 1)))?.naechste == nil,
         "Unbrauchbares, Gold-Ansagen und zu lange Sätze fallen weg")

    func zug(_ item: String?, _ unit: String?, _ lager: [String]) -> MitZug { MitZug(runde: runde, item: item, unit: unit, lager: lager, naechste: "Shen suchen") }
    guard let bau = ZugPlaner.baue(q).bau else {
        soll(false, "Ohne KI wird aus beiden Teilen gebaut")
        return
    }
    func plan(_ m: MitZug) -> (String?, String?, String?) {
        let p = ZugPlaner.baue(frage(teile, m))
        return (p.bau?.item.bild, p.bau?.traeger.bild, p.naechste)
    }
    soll(plan(zug(bau.item.bild, bau.traeger.bild, teile)) == (bau.item.bild, bau.traeger.bild, "Shen suchen")
         && plan(zug("da_warmogsarmor", bau.traeger.bild, teile)) == (bau.item.bild, bau.traeger.bild, nil), "Vorschau nur, wenn KI und Rechner dasselbe bauen")
    soll(plan(zug(nil, nil, teile)) == (nil, nil, "Shen suchen") && plan(zug(nil, nil, [])) == (bau.item.bild, bau.traeger.bild, "Shen suchen"),
         "KI hält den Bau nur bei unveränderter Item-Bank")

    let a = frage(["da_component_bfsword"])
    var armer = a
    armer.gold = 3
    soll(Mitspieler.schluessel(a) == Mitspieler.schluessel(frage(["da_component_bfsword"])) && Mitspieler.schluessel(a) == Mitspieler.schluessel(armer)
         && Mitspieler.schluessel(a) != Mitspieler.schluessel(frage(["da_component_chainvest"])) && Mitspieler.schluessel(a) != Mitspieler.schluessel(frage(["da_component_bfsword"], nil, [wunsch.bild])),
         "Neu gefragt wird nur bei anderen Items oder anderem Brett")
}

@MainActor private func halteBild(_ soll: (Bool, String) -> Void, _ ordner: String) {
    let spiel = LinearGradient(colors: [Color(red: 0.25, green: 0.36, blue: 0.38), Color(red: 0.16, green: 0.20, blue: 0.30)], startPoint: .topLeading, endPoint: .bottomTrailing)
    for sprache in [Sprache.de, .en] {
        let kuerzel = sprache == .de ? "de" : "en"
        let comp = Daten.plan.comps[2].fuer(sprache), runde = Runde(stage: 3, round: 2)
        let s = stand([f("varus", 3, 6), f("olaf", 0, 3), f("gnar", 1, 2, 1, [gargoyle]), f("gragas", 0, 4), f("taric", 0, 2), f("kennen", 3, 1)], [])
        var plan = ZugPlaner.baue(ZugFrage(rat: zugRat("SPAREN"), level: 6, gold: 50, runde: runde, shop: [], stueck: Bestand.kopien(s), comp: comp, compIndex: 2, phaseIndex: comp.index(fuer: runde),
                                           stand: s, brettSicher: [], lager: [], naechstes: nil, hp: 74))
        if sprache == .de {
            soll(plan.stellen.count == 3 && plan.stellen[0].unit.bild == "gnar" && plan.stellen[0].row == 0 && plan.stellen.allSatisfy { $0.unit.bild == "gnar" || $0.row > 0 },
                 "Gargoyle-Beispiel stellt den Halter vor die anderen: \(plan.stellen.map { "\($0.unit.bild) \($0.row),\($0.col)" })")
        }
        guard let kit = comp.items.first, let item = kit.items.first(where: { ItemBuch.rezept($0.bild)?.count == 2 }), let rezept = ItemBuch.rezept(item.bild) else {
            soll(false, "Kein Carry-Item mit Rezept für das Bild")
            return
        }
        plan.bau = nil
        plan.halten = ZugHalten(item: item, habe: rezept[0], fehlt: rezept[1], traeger: kit.unit)
        plan.naechste = L("Shen suchen, er ersetzt Gragas hinter Gnar.", "Look for Shen, he replaces Gragas behind Gnar.", sprache)
        let lage = zugFestlage()
        for (name, breite, schmal) in [("halten", ZugKarte.breite(lage, 1), false), ("halten-schmal", CGFloat(520), true)] {
            let karte = ZugKarte(plan: plan, lage: lage, breite: breite, f: 1, schmal: schmal, sprache: sprache, stil: OverlayStil(deckkraft: 0.95)).frame(width: breite, alignment: .leading)
            speichere(karte.background(spiel), ordner + "/zug-\(name)-\(kuerzel).png", skala: 2)
        }
    }
}

private func bild(_ brett: [LeserFigur], _ bank: [BankFigur] = [], ruhig: Bool = true, phase: GegnerPhase = .planung) -> GegnerBild {
    var g = GegnerBild(phase: phase, eigene: brett)
    (g.bank, g.ruhig) = (bank, ruhig)
    return g
}

private func pruefeBestand(_ soll: (Bool, String) -> Void) {
    let x = fremd, r = Runde(stage: 3, round: 2)
    var m = Bestand()
    let drei = [f(plan1, 0, 3), f(plan2, 0, 2), f(plan3, 3, 3)], zwei = Array(drei.prefix(2))
    let erstes = m.merke(bild(drei, [b(x[0], 1)]), r, level: 5, gekauft: [])
    let einmal = m.merke(bild(zwei, [b(x[0], 1)]), r, level: 5, gekauft: [])
    let noch = m.stand?.brett.count
    let zweimal = m.merke(bild(zwei, [b(x[0], 1)]), r, level: 5, gekauft: [])
    soll(erstes && !einmal && noch == 3 && zweimal && m.stand?.brett.count == 2, "Fehlende Unit zählt erst beim zweiten Blick")
    m.vergiss()
    func vorn() -> String? { m.stand?.brett.first { $0.row == 0 && $0.col == 3 }?.unit }
    _ = m.merke(bild(drei), r, level: 5, gekauft: [])
    let anders = [f(x[0], 0, 3), f(x[1], 0, 2), f(x[2], 3, 3), f(x[3], 3, 4)]
    soll(!m.merke(bild([f(x[0], 0, 3)], phase: .kampf), r, level: 5, gekauft: []) && !m.merke(bild([f(x[0], 0, 3)], ruhig: false), r, level: 5, gekauft: [])
         && !m.merke(bild(anders), r, level: 5, gekauft: []) && vorn() == plan1, "Kampf, laufende Units und ein fremdes Brett ersetzen nichts")
    for _ in 0..<Bestand.fremdNoetig { _ = m.merke(bild(anders), r, level: 5, gekauft: []) }
    let uebernommen = vorn() == x[0]
    let zurueck = m.merke(bild(drei), r, level: 5, gekauft: [])
    soll(uebernommen && zurueck && vorn() == plan1 && m.gueltig(Runde(stage: 3, round: 3)) != nil && m.gueltig(Runde(stage: 4, round: 1)) == nil,
         "Dauerhaft neues Brett gilt, das alte kommt sofort zurück, nach einer Runde verfällt es")

    m.vergiss()
    func lies(_ stage: Int, _ round: Int, _ sterne: Int, _ mal: Int = 2, weg: Bool = false, verdeckt: Bool = false) {
        var haupt = f(plan1, 3, 3, sterne)
        if verdeckt { haupt.unit = nil }
        let brett = (weg ? [] : [haupt]) + [f(plan2, 0, 2), f(plan3, 0, 3)]
        for _ in 0..<mal { _ = m.merke(bild(brett), Runde(stage: stage, round: round), level: 7, gekauft: []) }
    }
    func sterne() -> Int? { m.stand?.brett.first { $0.unit == plan1 }?.sterne }
    lies(4, 1, 2)
    let zuFrueh = m.fertig.isEmpty
    lies(4, 2, 2)
    let sicher = m.fertig[plan1]
    lies(4, 3, 0)
    let unlesbar = sterne()
    lies(4, 5, 1)
    let verlesen = sterne()
    lies(5, 1, 2, verdeckt: true)
    soll(zuFrueh && sicher == 3 && unlesbar == 2 && verlesen == 2 && m.fertig[plan1] == 3, "Fertige Unit bleibt bekannt, auch wenn der Leser sie verfehlt")
    lies(5, 2, 2, 3, weg: true)
    lies(5, 3, 2, 3, weg: true)
    soll(m.fertig.isEmpty, "Verkaufte Unit ist nach zwei Runden vergessen")
}

private func tafelbild(_ sterne: Int, _ items: [String], tiefer: Double = 0) -> CGImage? {
    let c = CGContext(data: nil, width: 1920, height: 1080, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    func feld(_ x: Double, _ y: Double, _ b: Double, _ h: Double, _ farbe: (Double, Double, Double)) {
        c.setFillColor(CGColor(colorSpace: CGColorSpaceCreateDeviceRGB(), components: [farbe.0 / 255, farbe.1 / 255, farbe.2 / 255, 1])!)
        c.fill(CGRect(x: x, y: 1080 - y - h, width: b, height: h))
    }
    func wort(_ t: String, _ x: Double, _ y: Double) {
        c.textPosition = CGPoint(x: x, y: 1080 - y)
        CTLineDraw(CTLineCreateWithAttributedString(NSAttributedString(string: t, attributes: [.font: NSFont.systemFont(ofSize: 19), .foregroundColor: NSColor.white])), c)
    }
    feld(0, 0, 1920, 1080, (70, 110, 60))
    guard sterne > 0 else { return c.makeImage() }
    feld(1680, 185, 240, 560, (19, 29, 28))
    feld(1680, 206, 240, 142, (60, 40, 90))
    wort("Encore", 1725, 290)
    wort("Hitmaker", 1725, 328)
    feld(1680, 348 + tiefer, 240, 28, (25, 30, 70))
    wort("Ahri", 1687, 369 + tiefer)
    wort("3", 1900, 369 + tiefer)
    feld(1696, 519, 208, 2, (60, 60, 60))
    for i in 0..<3 { feld(1697 + 72 * Double(i), 540, 62, 62, (12, 18, 18)) }
    for (i, name) in items.enumerated() {
        guard let bild = Daten.bild(name).cgImage(forProposedRect: nil, context: nil, hints: nil) else { continue }
        let rand = 62.0 * 6 / 120, x = 1697 + 72 * Double(i)
        c.saveGState()
        c.clip(to: CGRect(x: x, y: 1080 - 601.5, width: 62, height: 62))
        c.draw(bild, in: CGRect(x: x - rand, y: 1080 - 601.5 - rand, width: 62 + 2 * rand, height: 62 + 2 * rand))
        c.restoreGState()
    }
    let farbe = [(152.0, 82.0, 30.0), (185, 204, 215), (240, 190, 50)][sterne - 1]
    for i in 0..<sterne { feld(Double(1800 - sterne * 7 + i * 14 + 1), 189, 11, 11, farbe) }
    return c.makeImage()
}

private func pruefeTafel(_ soll: (Bool, String) -> Void) {
    let units = StrategieBasis.basis.units.map { (key: $0.key, name: $0.value.name) }, items = ["da_guinsoosrageblade", "da_warmogsarmor"]
    let gelesen = (1...3).map { s in tafelbild(s, items).flatMap { b in ItemLeser.Pixel(b, breite: 1920, hoehe: 1080).flatMap { TafelLeser.lies(b, $0, units) } } }
    soll(gelesen == (1...3).map { TafelFigur(unit: "ahri", sterne: $0, items: items) }, "Infofenster: Name, Sterne und Items: \(gelesen)")
    soll(tafelbild(2, [], tiefer: 24).flatMap { b in ItemLeser.Pixel(b, breite: 1920, hoehe: 1080).flatMap { TafelLeser.lies(b, $0, units)?.unit } } == "ahri", "Infofenster ohne Manaleiste")
    soll(tafelbild(0, []).flatMap { ItemLeser.Pixel($0, breite: 1920, hoehe: 1080) }.map { TafelLeser.finde($0) == nil } == true, "Ohne Infofenster wird nichts gelesen")
    let lage = TafelLage(x: 1696, y: 520, breite: 208)
    func wer(_ t: String, _ trait: String = "") -> String? { TafelLeser.unit([TextStueck(text: trait, links: 1725, y: 284), TextStueck(text: t, links: 1687, y: 362)], lage, units) }
    soll(wer("Viego 3") == "viego" && wer("Kai'5a") == "kaisa" && wer("MeI") == "mel" && wer("Me1") == "mel" && wer("Attack Fighter") == nil && wer("Akali", "True Damage") == "akali_truedamage" && wer("Akali", "K/DA") == "akalikda" && wer("Akali") == nil,
         "Namen trotz kleiner Lesefehler, die zwei Akali am Trait")
    let hex = BoardTrapez.standard.punkt(u: 4.5 / 7.5, v: 2.5 / 4, in: CGSize(width: 1920, height: 1080)), platz = BoardTrapez.standard.punkt(u: Bank.u(6), v: 1.229, in: CGSize(width: 1920, height: 1080))
    let erster = GegnerLeser.plaetze(x: hex.x + 6, y: hex.y - 30).first
    soll(erster?.row == 2 && erster?.col == 4 && GegnerLeser.plaetze(x: platz.x, y: platz.y - 25).first?.bank == 6 && GegnerLeser.plaetze(x: 1700, y: 400).isEmpty, "Klick trifft Feld und Bankplatz")

    let r = Runde(stage: 3, round: 2), r3 = Runde(stage: 3, round: 3)
    let rest = [f("taric", 0, 3), f("gnar", 0, 2, 2), f("varus", 3, 5)]
    func auf(_ row: Int, _ col: Int, _ weit: Double = 0.2) -> GegnerLeser.Platz { GegnerLeser.Platz(row: row, col: col, bank: nil, abstand: weit) }
    func lies(_ m: inout Bestand, _ g: GegnerBild, _ runde: Runde, _ mal: Int = 2) {
        for _ in 0..<mal { let g = m.zugesagt(g, runde, gekauft: []); _ = m.merke(g, runde, level: 6, gekauft: []) }
    }
    func gesagt(_ falsch: LeserFigur, _ sterne: Int) -> Bestand {
        var m = Bestand()
        let g = bild(rest + [falsch])
        _ = m.merke(g, r, level: 6, gekauft: [])
        _ = m.bestaetige(g, TafelFigur(unit: "ahri", sterne: sterne), [auf(falsch.row, falsch.col)], r, gekauft: [])
        lies(&m, g, r, 1)
        return m
    }
    func wo(_ m: Bestand, _ row: Int, _ col: Int) -> String? { m.stand?.brett.first { $0.row == row && $0.col == col }?.unit }
    var m = gesagt(f("zoe", 3, 2, 2), 2)
    let sofort = wo(m, 3, 2) == "ahri" && m.fertig["ahri"] == 3
    lies(&m, bild(rest + [f("zoe", 3, 2, 2)]), r)
    lies(&m, bild(rest + [f("zoe", 3, 2, 2)]), r3)
    soll(sofort && wo(m, 3, 2) == "ahri" && m.stand?.brett.contains { $0.unit == "zoe" } == false, "Gelesener Champion ersetzt den verlesenen und bleibt")
    m = gesagt(f("zoe", 3, 2, 2), 2)
    lies(&m, bild(rest + [f("zoe", 3, 0, 2)]), r)
    let gezogen = wo(m, 3, 0)
    lies(&m, bild(rest, [BankFigur(unit: "zoe", sterne: 2, platz: 4, sicher: 0.95)]), r)
    soll(gezogen == "ahri" && m.stand?.bank.map(\.unit) == ["ahri"], "Er behält den Namen auf neuem Feld und auf der Bank")
    m = gesagt(f("zoe", 3, 2), 1)
    var anderer = f("jinx", 3, 2)
    anderer.sicher = 0.97
    lies(&m, bild(rest + [anderer]), r, 3)
    let jinx = wo(m, 3, 2)
    m = Bestand()
    let beide = bild(rest + [f("zoe", 3, 2), f("zoe", 3, 0)])
    _ = m.merke(beide, r, level: 6, gekauft: [])
    _ = m.bestaetige(beide, TafelFigur(unit: "ahri", sterne: 1), [auf(3, 2)], r, gekauft: [])
    lies(&m, beide, r)
    let getrennt = wo(m, 3, 2) == "ahri" && wo(m, 3, 0) == "zoe"
    lies(&m, bild(rest + [f("zoe", 3, 0)]), r, Bestand.zusageLocker + 1)
    soll(jinx == "jinx" && getrennt && wo(m, 3, 0) == "zoe", "Andere Units behalten ihren Namen")
    m = Bestand()
    _ = m.merke(bild(rest), r, level: 6, gekauft: [])
    let t = TafelFigur(unit: "ahri", sterne: 2)
    let leer = m.bestaetige(bild(rest), t, [auf(2, 2)], r, gekauft: []), kampf = m.bestaetige(bild(rest, phase: .kampf), t, [auf(0, 3)], r, gekauft: [])
    let fremdes = m.bestaetige(bild([f("jinx", 0, 3), f("kayn", 1, 1), f("sett", 2, 2, 2)]), t, [auf(0, 3)], r, gekauft: [])
    soll(leer == nil && kampf == nil && fremdes == nil, "Klicks auf leere Felder, fremde Bretter und im Kampf ändern nichts")
    m = gesagt(f("zoe", 3, 2, 2, ["da_bluebuff"]), 2)
    lies(&m, bild(rest), r, 5)
    lies(&m, bild(rest + [f("zoe", 3, 2, 2, ["da_bluebuff"])]), r)
    let wieder = wo(m, 3, 2)
    lies(&m, bild(rest + [f("jinx", 1, 1)]), r, 30)
    lies(&m, bild(rest + [f("ahri", 3, 2)]), r3)
    soll(wieder == "ahri" && m.stand?.brett.first { $0.unit == "ahri" }?.sterne == 2, "Gelesener Champion übersteht viele Lesungen ohne ihn")
    m = Bestand()
    let nur = bild(rest)
    _ = m.merke(nur, r, level: 6, gekauft: [])
    let mit = Bestand.ergaenzt(nur, t, [auf(3, 2)])
    let daneben = Bestand.getroffen(nur, [auf(3, 2)]) == nil && Bestand.getroffen(nur, [auf(3, 5)]) != nil && Bestand.ergaenzt(nur, t, [auf(3, 5)]) == nur
    let bestaetigt = m.bestaetige(mit, t, [auf(3, 2)], r, gekauft: []) != nil
    _ = m.merke(m.zugesagt(mit, r, gekauft: []), r, level: 6, gekauft: [])
    soll(daneben && bestaetigt && wo(m, 3, 2) == "ahri", "Klick auf eine übersehene Figur trägt sie ein")
    m = Bestand()
    _ = m.merke(nur, r, level: 6, gekauft: [])
    soll(m.bestaetige(bild([f("jinx", 0, 3), f("kayn", 1, 1), f("sett", 2, 2, 2)]), TafelFigur(unit: "ahri", sterne: 1), [auf(0, 3)], r, gekauft: ["ahri"]) != nil, "Bekannter Champion gilt auch, wenn der Rest fremd aussieht")
    func klicks(_ z: [(Bool, UInt32)]) -> Int { var k = Klicktaste(); return z.filter { k.neu(unten: $0.0, zahl: $0.1) }.count }
    soll(klicks([(false, 7), (true, 8), (false, 8)]) == 1 && klicks([(false, 7), (false, 8), (false, 8)]) == 1 && klicks([(false, 7), (true, 8), (true, 8), (false, 8), (false, 9)]) == 2 && klicks([(false, 7), (false, 7)]) == 0, "Kurze und lange Rechtsklicks zählen einmal")
}

private func pruefeFreiLeser(_ soll: (Bool, String) -> Void) {
    func px(_ farbe: (UInt8, UInt8, UInt8)?) -> ItemLeser.Pixel? {
        var roh = [UInt8](repeating: 0, count: 1920 * 1080 * 4)
        for o in stride(from: 0, to: roh.count, by: 4) { (roh[o], roh[o + 1], roh[o + 2], roh[o + 3]) = (90, 90, 100, 255) }
        if let farbe {
            for p in FreiLeser.punkte where p.helm {
                let o = (p.y * 1920 + p.x) * 4
                (roh[o], roh[o + 1], roh[o + 2], roh[o + 3]) = (farbe.0, farbe.1, farbe.2, 255)
            }
        }
        return roh.withUnsafeMutableBytes { m -> ItemLeser.Pixel? in
            let c = CGContext(data: m.baseAddress, width: 1920, height: 1080, bitsPerComponent: 8, bytesPerRow: 1920 * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                              bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)
            return c?.makeImage().flatMap { ItemLeser.Pixel($0, breite: 1920, hoehe: 1080) }
        }
    }
    soll(px((50, 50, 58)).map(FreiLeser.frei) == .some(false) && px((80, 130, 230)).map(FreiLeser.frei) == .some(true) && px(nil).flatMap(FreiLeser.frei) == nil,
         "Helm-Zeichen: grau belegt, blau frei, leer unbekannt")
}

private let olaf = UnitInfo(name: "Olaf", bild: "olaf", kosten: 1)
private let gnar = UnitInfo(name: "Gnar", bild: "gnar", kosten: 2)
private let lillia = UnitInfo(name: "Lillia", bild: "lillia", kosten: 1)

private func kartenplan(_ gold: ZugGold = ZugGold(art: .sparen, zahl: 50), voll: Bool = false, hinweis: String? = nil) -> Zugplan {
    Zugplan(runde: Runde(stage: 3, round: 2), kaeufe: voll ? [ZugKauf(unit: olaf, plaetze: [0, 2], sterne: 2, aufsFeld: true)] : [],
            stellen: voll ? [ZugStellen(unit: olaf, row: 0, col: 3, vonBank: nil, ausShop: true, statt: nil), ZugStellen(unit: gnar, row: 3, col: 6, vonBank: 4, ausShop: false, statt: lillia)] : [],
            verkaeufe: voll ? [ZugVerkauf(unit: lillia, platz: 5)] : [], bau: voll ? ZugBau(item: ItemInfo(name: "Last Whisper", bild: "da_lastwhisper"), teile: [], traeger: gnar) : nil,
            gold: gold, weg: GoldenerWeg(compIndex: 0, comp: "Comp", carry: gnar, schritte: [], da: 0, von: 0, offen: false), hinweis: hinweis)
}

private func chancen(_ top4: Double? = 0.49, zufall: Bool = false, gesamt: Double? = nil, _ gegner: [PrognoseGegner] = []) -> Prognose {
    var p = Prognose(runde: Runde(stage: 3, round: 2))
    (p.gegner, p.zufall, p.chance, p.top4, p.sieg, p.beiSieg, p.beiNiederlage) = (gegner, zufall, gesamt, top4, 0.13, 0.58, 0.42)
    return p
}

private func urteil(_ name: String, _ punkte: Double) -> AugmentUrteil {
    let json = #"{"key":"\#(name)","name":"\#(name)","stufe":1,"rang":{},"art":"","comps":[],"schlecht":false,"text":{"de":"","en":""}}"#
    let info = try! JSONDecoder().decode(AugmentInfo.self, from: Data(json.utf8))
    return AugmentUrteil(karte: AugmentKarte(info: info, x: 0), punkte: punkte, rang: nil, comp: nil, ausserhalb: nil)
}

private func pruefeZugTexte(_ soll: (Bool, String) -> Void) {
    soll(ZugTexte.teile(kartenplan(), ZugLage()) == [.gold], "Leere Teile der Zugkarte fallen weg")
    let lage = ZugLage(chance: chancen(0.49, [PrognoseGegner(name: "A", chance: 0.3)]), augments: [urteil("Dummify", 2)])
    soll(ZugTexte.teile(kartenplan(voll: true, hinweis: "Neuer Plan"), lage) == [.chancen, .augment, .kaufen, .stellen, .verkaufen, .bauen, .gold, .hinweis, .naechster], "Reihenfolge der Zeilen")
    let kampf = ZugLage(chance: chancen(0.49, [PrognoseGegner(name: "A", chance: 0.3)]), kampf: PrognoseGegner(name: "A", chance: 0.34))
    soll(ZugTexte.teile(kartenplan(voll: true), kampf) == [.chancen, .kaufen, .verkaufen, .bauen, .gold], "Im Kampf ohne Stellen und Gegner")
    var nurShop = kartenplan()
    nurShop.stellen = [ZugStellen(unit: olaf, row: 0, col: 3, vonBank: nil, ausShop: true, statt: nil)]
    soll(ZugTexte.stellen(kartenplan(voll: true)).map(\.unit.name) == ["Gnar"] && !ZugTexte.teile(nurShop, ZugLage()).contains(.stellen), "Unter Stellen nur Units von der Bank")
    soll(!ZugTexte.teile(kartenplan(), ZugLage(chance: chancen(nil))).contains(.chancen), "Ohne Top 4 keine Chancen")
    let vier = (1...4).map { PrognoseGegner(name: "S\($0)", chance: Double($0) / 10) }
    soll(ZugTexte.naechste(chancen(0.49, vier)).map(\.name) == ["S1", "S2", "S3"] && ZugTexte.naechste(chancen(zufall: true, gesamt: 0.5, vier)).map(\.name) == [""]
         && ZugTexte.naechste(nil).isEmpty, "Nächster Kampf zeigt drei oder den Zufall")
    soll([(0, 0), (1, 3), (2, 5), (3, 1)].map { ZugTexte.ort($0.0, $0.1, .en) } == ["front left", "second row middle", "third row right", "back left"]
         && [(0, 0), (1, 3), (2, 5), (3, 1)].map { ZugTexte.ort($0.0, $0.1, .de) } == ["vorne links", "zweite Reihe Mitte", "dritte Reihe rechts", "hinten links"], "Ort in Worten")
    let gold = [ZugGold(art: .sparen, zahl: 50), ZugGold(art: .xp, zahl: 3), ZugGold(art: .level, zahl: 2, level: 7), ZugGold(art: .rollen, zahl: 20), ZugGold(art: .levelRollen, zahl: 20, level: 8)]
    soll(gold.map { ZugTexte.goldMarke($0, .en) } == ["Save 50", "Buy XP 3×", "Level 7", "Roll to 20", "Level 8, roll to 20"] && ZugTexte.goldMarke(gold[0], .de) == "Sparen 50"
         && ZugTexte.rollziel(ZugGold(art: .rollen, zahl: 20, bis: olaf, bisSterne: 2), .en) == "for Olaf ★★"
         && ZugTexte.rollziel(ZugGold(art: .sparen, zahl: 20, bis: olaf, bisSterne: 2), .en) == nil, "Gold in kurzen Befehlen")
    soll(ZugTexte.anzahl(ZugKauf(unit: olaf, plaetze: [0, 1], sterne: 1, aufsFeld: false)) == "2×" && ZugTexte.anzahl(ZugKauf(unit: olaf, plaetze: [0], sterne: 1, aufsFeld: false)) == nil
         && ZugTexte.sterne(1) == "" && ZugTexte.sterne(3) == "★★★", "Mehrere Karten und Sterne")
    soll(ZugTexte.augment([urteil("Dummify", 1.5), urteil("Zwei", 1)], .en) == "Take Dummify" && ZugTexte.augment([urteil("Dummify", 1.4)], .en) == "Reroll", "Augment nehmen oder neu rollen")
    let weg = [WegStand.fertig, .jetzt, .kommt, .kommt, .kommt].map { WegSchritt(runde: "2-1", level: 4, art: .sparen, units: [], stand: $0) }
    soll(weg.indices.map { ZugTexte.mitBildern(weg, $0, senkrecht: true) } == [false, true, true, true, true] && weg.indices.allSatisfy { ZugTexte.mitBildern(weg, $0, senkrecht: false) },
         "Schmaler Weg zeigt Bilder ab jetzt")
}

@MainActor func zugDemo(_ sprache: Sprache) -> Zugplan {
    let comp = Daten.plan.comps[2].fuer(sprache), runde = Runde(stage: 3, round: 2)
    func u(_ unit: String, _ row: Int, _ col: Int, _ items: [String] = []) -> LeserFigur { f(unit, row, col, 1, items) }
    let s = stand([u("varus", 3, 6), u("olaf", 1, 3), u("gnar", 0, 2, ["da_guinsoosrageblade", "da_krakensfury"]), u("gragas", 0, 4)], [b("kennen", 3), b("lillia", 5), b("camille", 7)], frei: true)
    var rat = zugRat("SPAREN", [k("olaf", 0), k("taric", 1)], boden: 50)
    rat = VerlaufRat(zug: rat.zug, comp: comp.quelle ?? comp.name, wechsel: false, von: nil, boden: 50, teil: 0, noch: 0, ziellevel: 0, karten: rat.karten, erledigt: false,
                     marker: [], faelle: rat.faelle, kompass: [], ziel: rat.ziel, offen: false, anteil: 0)
    var plan = ZugPlaner.baue(ZugFrage(rat: rat, level: 6, gold: 50, runde: runde, shop: ["olaf", "taric", "ekko", "kayle", "graves"], stueck: Bestand.kopien(s), comp: comp,
                                       compIndex: 2, phaseIndex: comp.index(fuer: runde), stand: s, brettSicher: [], lager: [], naechstes: nil))
    let whisper = ItemBuch.alle.first { $0.name == "Last Whisper" }?.bild ?? "da_lastwhisper"
    plan.bau = ZugBau(item: ItemInfo(name: "Last Whisper", bild: whisper), teile: ["da_component_recurvebow", "da_component_sparringgloves"],
                      traeger: Daten.unitOderStart("gnar") ?? gnar, row: 0, col: 2)
    return plan
}

private func zugRichtungen(_ sprache: Sprache) -> [EngineRichtung] {
    [(2, 0.41), (0, 0.24), (1, 0.15)].map { i, a in
        let c = Daten.plan.comps[i].fuer(sprache)
        return EngineRichtung(index: i, carry: c.items.first?.unit, name: c.name, anteil: a, fest: false)
    }
}

private func zugFestlage(kampf: Bool = false, augment: Bool = false) -> ZugLage {
    var p = chancen(0.49, gesamt: 0.45, [PrognoseGegner(name: "Kupferkessel", chance: 0.34), PrognoseGegner(name: "Nordlicht", chance: 0.44), PrognoseGegner(name: "Ahorn", chance: 0.58)])
    (p.hpVerlust, p.platz) = (6, 4.6)
    let gesichter = ["Kupferkessel": "camille", "Nordlicht": "jinx", "Ahorn": "ahri"]
    return ZugLage(chance: p, kampf: kampf ? PrognoseGegner(name: "Wolke", chance: 0.34) : nil, augments: augment ? [urteil("Dummify", 2)] : []) { g in
        gesichter[g.name].flatMap { Daten.unitOderStart($0) }
    }
}

@MainActor private func zugBilder(_ soll: (Bool, String) -> Void, _ ordner: String) {
    let spiel = LinearGradient(colors: [Color(red: 0.25, green: 0.36, blue: 0.38), Color(red: 0.16, green: 0.20, blue: 0.30)], startPoint: .topLeading, endPoint: .bottomTrailing)
    let dunkel = LinearGradient(colors: [Color(red: 0.06, green: 0.08, blue: 0.12), Color(red: 0.12, green: 0.10, blue: 0.18)], startPoint: .top, endPoint: .bottom)
    func karte(_ plan: Zugplan, _ lage: ZugLage, _ sprache: Sprache, _ deck: Double, _ breite: CGFloat, schmal: Bool = false) -> some View {
        ZugKarte(plan: plan, lage: lage, breite: breite, f: 1, schmal: schmal, sprache: sprache, stil: OverlayStil(deckkraft: deck)).frame(width: breite, alignment: .leading)
    }
    func wegtafel(_ weg: GoldenerWeg, _ sprache: Sprache, _ deck: Double, _ breite: CGFloat, _ senkrecht: Bool) -> some View {
        WegKarte(weg: weg, breite: breite, f: 1, senkrecht: senkrecht, sprache: sprache, stil: OverlayStil(deckkraft: deck), richtungen: zugRichtungen(sprache))
            .background(Color.white.opacity(deck)).clipShape(RoundedRectangle(cornerRadius: 11))
    }
    var hoehen: [CGFloat] = []
    Daten.waehle(.normal)
    defer { Daten.waehle(.engine) }
    for (sprache, deck, art) in [(Sprache.de, 0.95, "hell-de"), (.en, 0.95, "hell-en"), (.en, 0.3, "dunkel-en")] {
        let plan = zugDemo(sprache)
        let grund = deck < 0.6 ? dunkel : spiel
        for (name, lage) in [("karte", zugFestlage()), ("kampf", zugFestlage(kampf: true)), ("augment", zugFestlage(augment: true))] {
            let k = karte(plan, lage, sprache, deck, ZugKarte.breite(lage, 1))
            hoehen.append(ZugStil.mass(k).height)
            speichere(k.background(grund), ordner + "/zug-\(name)-\(art).png", skala: 2)
        }
        for (name, breite, senkrecht) in [("weg", CGFloat(640), false), ("weg-schmal", 300, true)] {
            speichere(wegtafel(plan.weg, sprache, deck, breite, senkrecht).background(grund), ordner + "/zug-\(name)-\(art).png", skala: 2)
        }
    }
    let demo = zugDemo(.de)
    speichere(karte(demo, zugFestlage(), .de, 0.95, 520, schmal: true).background(spiel), ordner + "/zug-schmal.png", skala: 2)
    for (name, bilder) in [("wenig", ["kennen", "lillia", "kennen", "gragas"]), ("viel", ["kennen", "lillia", "gnar", "gragas", "taric", "olaf", "varus", "camille"])] {
        var plan = demo
        plan.verkaeufe = bilder.enumerated().map { ZugVerkauf(unit: Daten.unitOderStart($0.element) ?? gnar, platz: $0.offset, gold: 1) }
        speichere(karte(plan, zugFestlage(), .de, 0.95, ZugKarte.breite(zugFestlage(), 1)).background(spiel), ordner + "/zug-verkauf-\(name).png", skala: 2)
    }
    for sprache in [Sprache.de, .en] {
        let plan = zugDemo(sprache), lage = zugFestlage(), groesse = CGSize(width: 1920, height: 1080)
        let grund: AnyView = ProcessInfo.processInfo.environment["TFT_ZUGGRUND"].flatMap { NSImage(contentsOfFile: $0) }.map {
            AnyView(Image(nsImage: $0).resizable().frame(width: 1920, height: 1080))
        } ?? AnyView(spiel)
        speichere(ZStack(alignment: .topLeading) {
            grund
            ZugBrett(plan: plan, trapez: .standard, bankTrapez: .standard, inhalt: CGRect(x: 0, y: 0, width: 1, height: 1), size: groesse, sprache: sprache)
            karte(plan, lage, sprache, 0.95, ZugKarte.breite(lage, 1)).offset(x: 70, y: 60)
            wegtafel(plan.weg, sprache, 0.95, 520, false).offset(x: 1170, y: 60)
        }.frame(width: 1920, height: 1080, alignment: .topLeading).clipped(), ordner + "/zug-in-game-\(sprache == .de ? "de" : "en").png")
    }
    soll(demo.kaeufe.count == 2 && demo.stellen.filter { $0.vonFeld == nil }.count == 2 && !demo.verkaeufe.isEmpty && demo.gold.art == .sparen, "Demo-Zugplan nennt Kauf, Platz, Verkauf und Sparen: \(demo.kaeufe.count) \(demo.stellen.count) \(demo.verkaeufe.count) \(demo.gold.art)")
    for sprache in [Sprache.de, .en] {
        let kuerzel = sprache == .de ? "de" : "en"
        var sparen = zugDemo(sprache)
        sparen.gold.dann = ZugDann(level: 7, bei: Runde(stage: 3, round: 5))
        sparen.stellen.removeAll { $0.vonFeld != nil }
        sparen.stellen.append(ZugStellen(unit: Daten.unitOderStart("gragas") ?? gnar, row: 1, col: 5, vonBank: nil, ausShop: false, statt: nil, vonFeld: Hexfeld(row: 3, col: 1)))
        let comp = Daten.plan.comps[2].fuer(sprache), runde = Runde(stage: 3, round: 2)
        let warten = ZugPlaner.warte(comp, 2, comp.index(fuer: runde), runde, nil, offen: false, vorschau: false,
                                     ZugWarten(titel: runde.text, text: L("liest Shop und Gold", "reading shop and gold", sprache)), nil)
        let vorschau = ZugPlaner.warte(comp, 2, comp.index(fuer: runde), runde, nil, offen: false, vorschau: true,
                                       ZugWarten(titel: "3-2", text: uebersetzeAktion(comp.phasen[comp.index(fuer: runde)].aktion, sprache)), nil)
        for (name, plan) in [("neu", sparen), ("warten", warten), ("vorschau", vorschau)] {
            let lage = ZugLage(), groesse = CGSize(width: 1920, height: 1080)
            speichere(karte(plan, lage, sprache, 0.95, ZugKarte.breite(lage, 1)).background(spiel), ordner + "/zug-\(name)-\(kuerzel).png", skala: 2)
            speichere(karte(plan, lage, sprache, 0.95, 520, schmal: true).background(spiel), ordner + "/zug-\(name)-schmal-\(kuerzel).png", skala: 2)
            speichere(ZStack(alignment: .topLeading) {
                spiel
                ZugBrett(plan: plan, trapez: .standard, bankTrapez: .standard, inhalt: CGRect(x: 0, y: 0, width: 1, height: 1), size: groesse, sprache: sprache)
                karte(plan, lage, sprache, 0.95, ZugKarte.breite(lage, 1)).offset(x: 70, y: 60)
            }.frame(width: 1920, height: 1080, alignment: .topLeading).clipped(), ordner + "/zug-brett-\(name)-\(kuerzel).png")
        }
    }
    soll(hoehen.count == 9 && hoehen.allSatisfy { $0 > 300 && $0 < 1000 }, "Zugkarten haben eine brauchbare Höhe: \(hoehen.map { Int($0) })")
}

@MainActor private func klick(_ fenster: NSWindow, _ p: CGPoint, _ hoehe: CGFloat) {
    for art in [NSEvent.EventType.leftMouseDown, .leftMouseUp] {
        let e = NSEvent.mouseEvent(with: art, location: NSPoint(x: p.x, y: hoehe - p.y), modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
                                   windowNumber: fenster.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: art == .leftMouseDown ? 1 : 0)!
        fenster.sendEvent(e)
        RunLoop.main.run(until: Date().addingTimeInterval(0.05))
    }
}

@MainActor private func pruefeZugKlick(_ soll: (Bool, String) -> Void) {
    let plan = zugDemo(.de), richtungen = zugRichtungen(.de)
    var flaechen: [CGRect] = [], gewaehlt: [Int] = []
    let sicht = WegKarte(weg: plan.weg, breite: 640, f: 1, senkrecht: false, sprache: .de, stil: OverlayStil(), richtungen: richtungen, waehle: { gewaehlt.append($0) })
        .frame(width: 640, height: 500, alignment: .topLeading)
        .onPreferenceChange(KlickFlaechen.self) { f in MainActor.assumeIsolated { flaechen = f } }
    let fenster = Panel(NSRect(x: 60, y: 60, width: 640, height: 500))
    fenster.contentView = NSHostingView(rootView: sicht)
    fenster.alphaValue = 0.01
    fenster.orderFrontRegardless()
    defer { fenster.orderOut(nil) }
    warte(3) { flaechen.count == 3 }
    soll(flaechen.count == 3, "Weg: Carry und zwei andere Wege zum Anklicken, \(flaechen.count) Flächen")
    fenster.direktZiehbar = true
    fenster.klickFlaechen = flaechen
    for r in flaechen { klick(fenster, CGPoint(x: r.midX, y: r.midY), 500) }
    warte(1) { gewaehlt.count == 3 }
    soll(gewaehlt.sorted() == richtungen.map(\.index).sorted(), "Klick auf Carry und andere Wege wählt die Richtung: \(gewaehlt)")
}

@MainActor private func pruefeZugApp(_ soll: (Bool, String) -> Void) {
    pruefeZugKlick(soll)
    let name = "zug-pruefung-app"
    let d = UserDefaults(suiteName: name)!
    let platz = FileManager.default.temporaryDirectory.appending(path: "tft-zug-\(UUID().uuidString)")
    Daten.waehle(.normal)
    defer {
        d.removePersistentDomain(forName: name)
        try? FileManager.default.removeItem(at: platz)
    }
    d.removePersistentDomain(forName: name)
    d.set(false, forKey: "autoBeiRunde")
    let z = Zustand(d: d, schluesselbund: nil, partien: PartienSpeicher(ordner: platz))
    z.uebernehme(Runde(stage: 3, round: 2))
    soll(z.zugplan == nil && z.zuganzeige == nil && z.eigenerStand == nil && !z.stellung.bestand, "Normal-Coach ohne Zugplan und ohne Brettlesen")
    soll(!z.brettmarken && z.zugmarken, "Normal-Coach: Board-Hex aus, Zugmarken ab Werk an")
    z.coachStil = .engine
    soll(z.zugplan == nil && z.stellung.bestand, "Engine ohne Rat noch ohne Zugplan, Brett wird gelesen")
    soll(z.zuganzeige?.warten != nil && z.brettmarken && !z.boardAktiv, "Engine zeigt nie die alte Karte, Marken im Spiel ab Werk an")
    soll(z.zuganzeige?.stellen.isEmpty == true && z.brettansicht?.stellen.isEmpty == true, "Im Spiel ohne Rat keine Felder")
    z.taste(9)
    soll(!z.brettmarken && !z.zugmarken && !z.boardAktiv && d.bool(forKey: "zugmarkenAus"), "Taste schaltet nur die Zugmarken aus")
    z.taste(9)
    soll(z.brettmarken && !d.bool(forKey: "zugmarkenAus"), "Und wieder ein")
    z.taste(1)
    soll(z.vonHand && z.zuganzeige?.warten?.titel == z.comp.phasen[z.phase].ab && z.zuganzeige?.stellen.isEmpty == false, "Blättern von Hand zeigt den neuen Weg")
    z.taste(3)
    z.taste(1)
    z.liveAktiv = true
    z.uebernehme(Runde(stage: 3, round: 3))
    soll(!z.vonHand && z.zuganzeige?.warten?.titel == "3-3", "Neue Runde beendet das Blättern und wartet mit der neuen Karte")
    z.liesEngineHud(HudStand(level: 6, gold: 34, shopNamen: ["Ahri", "Zed", "Jax"], xp: 4))
    warte { z.zugplan != nil }
    soll(z.zugplan?.runde == Runde(stage: 3, round: 3) && z.zugplan?.weg.compIndex == z.compIndex, "Engine-Rat ergibt einen Zugplan zur Runde")
    z.coachStil = .normal
    soll(z.zugplan == nil && !z.stellung.bestand, "Zurück auf Normal: alte Karte")
}

@MainActor private func pruefeZielbrett(_ soll: (Bool, String) -> Void, _ ordner: String) {
    let name = "tft-planer-zielbrett"
    let d = UserDefaults(suiteName: name)!
    let platz = FileManager.default.temporaryDirectory.appending(path: name)
    defer {
        d.removePersistentDomain(forName: name)
        try? FileManager.default.removeItem(at: platz)
        Daten.waehle(.normal)
    }
    for (vorher, nachher) in [(nil, "engine"), ("normal", "engine"), ("engine", "engine"), ("sologesang", "sologesang")] as [(String?, String)] {
        d.removePersistentDomain(forName: name)
        if let vorher { d.set(vorher, forKey: "coachStil") }
        Planwahl.engineAlsStandard(d)
        let einmal = d.string(forKey: "coachStil")
        d.set("normal", forKey: "coachStil")
        Planwahl.engineAlsStandard(d)
        soll(einmal == nachher && d.string(forKey: "coachStil") == "normal", "Engine wird einmal Standard, vorher \(vorher ?? "nichts")")
    }
    d.removePersistentDomain(forName: name)
    Planwahl.engineAlsStandard(d)
    let z = Zustand(d: d, schluesselbund: nil, partien: PartienSpeicher(ordner: platz))
    z.sprache = .en
    z.boardTrapez = .standard
    let ende = z.comp.fuer(.en).aktuelleAufstellung(phaseIndex: z.comp.phasen.count - 1)
    soll(z.mitEngine && z.brettansicht?.stellen.count == ende.count && ende.count >= 7 && z.brettansicht?.warten != nil, "Vor dem Spiel zeigt die Engine das fertige Board: \(ende.count) Units")
    func bild(_ datei: String) { speichere(BoardOverlayView(z: z).frame(width: 1440, height: 810).background(Color(red: 0.25, green: 0.36, blue: 0.38)), ordner + "/" + datei) }
    bild("zielbrett-engine.png")
    z.taste(9)
    soll(z.brettansicht == nil, "Marken aus: auch vor dem Spiel nichts auf dem Board")
    z.taste(9)
    z.coachStil = .normal
    soll(z.brettansicht == nil, "Normal ohne Board-Felder zeigt nichts")
    z.boardAktiv = true
    z.laeuft = true
    z.setzeVerkauf([Verkauf(platz: 4, unit: "Galio", grund: "")], vorlage: BankStand(balken: [], signatur: Array(repeating: [1, 0], count: 9)))
    z.zeigeVerkauf(BankStand(balken: [], signatur: Array(repeating: [1, 0], count: 9)))
    soll(z.brettansicht?.stellen.map { [$0.row, $0.col] } == z.aktuelleBoardPlaetze.map { [$0.row, $0.col] } && z.brettansicht?.verkaeufe.map(\.platz) == [4], "Normal nutzt dieselben Marken für Felder und Verkauf")
    bild("zielbrett-normal.png")
    z.setzeVerkauf([], vorlage: nil)
    soll(z.brettansicht?.verkaeufe.isEmpty == true, "Verkaufsmarke verschwindet wieder")
    z.laeuft = false
}

@MainActor func zugPruefen(_ ordner: String) -> Never {
    var fehler = 0
    pruefeZug({ ok, name in
        print(ok ? "ok      \(name)" : "FEHLER  \(name)")
        if !ok { fehler += 1 }
    }, ordner)
    print(fehler == 0 ? "ALLES OK" : "\(fehler) FEHLER")
    exit(fehler == 0 ? 0 : 1)
}
