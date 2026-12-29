import SwiftUI

@MainActor func pruefeStartUndRivalen(_ soll: (Bool, String) -> Void, _ d: UserDefaults, _ platz: URL, _ ordner: String) {
    let comps = Daten.plan.comps, starter = Wissen.basis.starter ?? []
    func comp(_ n: String) -> Int { comps.firstIndex { $0.name.contains(n) }! }
    let qiyana = comp("Qiyana"), draven = comp("Draven"), vayne = comp("Vayne")
    func lager(_ i: [String]) -> ItemLage { ItemLage(traeger: [], lager: i) }

    soll(starter.count >= 20 && starter.allSatisfy { Bank.championKey($0.name) == $0.unit && $0.quelle.hasPrefix("https://") } && starter.filter { $0.wert >= 3 }.allSatisfy { Daten.unit(fuer: $0.unit) != nil }, "Jede Start-Unit ist bekannt und hat eine Quelle")
    let q = StartPlaner.lage(comps, starter: starter, gekauft: ["qiyana", "gragas"], shop: ["kennen", "draven"], items: lager(["da_component_sparringgloves"]), festgelegt: nil)
    soll(q.passung[0].comp == qiyana && q.passung[0].zeichen == 3 && StartPlaner.traegt(qiyana, q), "Start: Qiyana und Gragas führen zu Qiyana")
    soll(q.kaeufe.contains { $0.bild == "kennen" }, "Start: passende Unit im Shop wird empfohlen")
    let leer = StartPlaner.lage(comps, starter: starter, gekauft: [], shop: ["seraphine"], items: nil, festgelegt: nil)
    soll(leer.kaeufe.isEmpty && !StartPlaner.traegt(leer.passung[0].comp, leer), "Start: ohne Zeichen keine Käufe und keine Comp")
    let stark = StartPlaner.lage(comps, starter: starter, gekauft: [], shop: ["gnar", "seraphine"], items: nil, festgelegt: nil)
    soll(stark.kaeufe.map(\.bild) == ["gnar"], "Start: starke Unit wird auch ohne Comp empfohlen")
    let fest = StartPlaner.lage(comps, starter: starter, gekauft: ["qiyana", "gragas"], shop: ["kennen", "braum"], items: nil, festgelegt: draven)
    soll(fest.kaeufe.map(\.bild) == ["braum"] && StartPlaner.schutz(fest, comps: comps).isEmpty, "Start: selbst gewählte Comp bleibt maßgeblich")
    soll(StartPlaner.schutz(q, comps: comps).isSuperset(of: ["qiyana", "gragas"]), "Start: Units der passenden Comp werden nicht zum Verkauf markiert")
    soll(StartPlaner.komponenten(lager(["da_component_tearofthegoddess"])) == ["da_component_tearofthegoddess"], "Start: Komponenten gezählt")
    soll(StartPlaner.frueh(Runde(stage: 2, round: 5), festgelegt: false) && !StartPlaner.frueh(Runde(stage: 2, round: 5), festgelegt: true) && !StartPlaner.frueh(Runde(stage: 2, round: 6), festgelegt: false) && !StartPlaner.frueh(nil, festgelegt: false), "Startphase endet nach 2-5, bei eigener Wahl nach 2-3")

    func antwort(_ start: String) -> LiveRat {
        LiveRat.parsen(aus: #"{"aktion":"KAUFEN","runde":"2-1","level":4,"gold":12,"hp":100,"kaufen":["Kennen"],"schritt":"Kaufe Kennen","empfehlung":"Kennen macht dein Paar voll, danach alles aufstellen.","start":\#(start)}"#, comps: comps)!
    }
    let name = comps[qiyana].name
    soll(antwort(#"{"tempo":"STARK","comp":"\#(name)"}"#).start == StartUrteil(tempo: .stark, comp: qiyana) && antwort(#"{"tempo":"SPAREN","comp":null}"#).start == StartUrteil(tempo: .sparen, comp: nil) && antwort("null").start == nil && antwort(#"{"tempo":"EGAL"}"#).start == nil, "Startfeld der KI gelesen")

    let z = Zustand(d: d, schluesselbund: nil, partien: PartienSpeicher(ordner: platz.appending(path: "start")))
    z.liveAktiv = false
    z.waehle(vayne)
    z.uebernehme(Runde(stage: 1, round: 2))
    soll(z.startLage?.festgelegt == false && z.itemRat == nil, "Partiebeginn: Comp ist offen, keine Items für den Platzhalter")
    soll(!z.uebernimmStart(antwort(#"{"tempo":"OFFEN","comp":"\#(name)"}"#)) && z.compIndex == vayne, "Eine einzelne KI-Meinung ohne Zeichen stellt nichts um")
    soll(z.uebernimmStart(antwort(#"{"tempo":"OFFEN","comp":"\#(name)"}"#)) && z.compIndex == qiyana, "Zweimal dieselbe Comp stellt um")
    z.waehle(draven)
    soll(z.startLage?.festgelegt == true && !z.uebernimmStart(antwort(#"{"tempo":"STARK","comp":"\#(name)"}"#)) && z.compIndex == draven, "Eigene Wahl im Match hat Vorrang")
    z.uebernehme(Runde(stage: 2, round: 5))
    soll(z.startLage == nil, "Ab 2-5 gilt bei eigener Wahl wieder die Pivot-Prüfung")
    z.uebernehme(Runde(stage: 4, round: 1)); z.uebernehme(Runde(stage: 1, round: 1))
    soll(z.startLage?.festgelegt == false, "Neue Partie sucht neu")
    z.compSuche = false
    soll(z.startLage?.festgelegt == true, "Suche abgeschaltet: gewählte Comp bleibt")
    z.compSuche = true

    let c = comps[qiyana], kern = Rivalen.kern(c).map(\.bild)
    soll(Set(kern) == ["qiyana", "gragas", "evelynn"] && kern[0] == "qiyana" && comps.indices.filter { !Rivalen.istReroll(comps[$0]) }.allSatisfy { !Rivalen.faellig(Runde(stage: 3, round: 2), comps[$0]) }, "Kernunits der Reroll-Comp, Fast-8-Comps werden nicht geprüft")
    soll(Rivalen.faellig(Runde(stage: 3, round: 2), c) && !Rivalen.faellig(Runde(stage: 3, round: 4), c) && !Rivalen.faellig(Runde(stage: 3, round: 7), c) && !Rivalen.faellig(Runde(stage: 2, round: 1), c) && !Rivalen.faellig(Runde(stage: 5, round: 2), c), "Prüfung nur in Kämpfen gegen Gegner von 2-5 bis 5-1")
    let r32 = Runde(stage: 3, round: 2)
    let gelesen = Rivalen.lies(#"{"gegner":"Test A","units":[{"unit":"Qiyana","seite":"gegner","sterne":2,"sicher":92},{"unit":"Gragas","seite":"gegner","sterne":1,"sicher":60},{"unit":"Olaf","seite":"gegner","sterne":2,"sicher":99},{"unit":"Qiyana","seite":"spieler","sterne":1,"sicher":95}]}"#, runde: r32, comp: c)!
    soll(gelesen.units.count == 2 && gelesen.gegner == "test a" && Rivalen.lies("nichts", runde: r32, comp: c) == nil, "Unsichere und fremde Units fallen weg")
    func seh(_ g: String?, _ r: Runde, _ fremd: [(String, Int)], _ eigen: [(String, Int)] = []) -> Sichtung {
        Sichtung(gegner: g, runde: r, units: fremd.map { GeseheneUnit(unit: $0.0, gegner: true, sterne: $0.1, sicher: 90) } + eigen.map { GeseheneUnit(unit: $0.0, gegner: false, sterne: $0.1, sicher: 90) })
    }
    func rat(_ s: [Sichtung], _ r: Runde = r32, _ gold: Int? = 40, _ gewechselt: Bool = false) -> RivalenWarnung? { Rivalen.warnung(s, comp: c, runde: r, gold: gold, gewechselt: gewechselt) }
    let hinten = seh("a", r32, [("qiyana", 2), ("gragas", 2)], [("qiyana", 1)])
    soll(rat([hinten])?.rat == .wechseln && rat([hinten], r32, 12)?.rat == .halten && rat([hinten], r32, 40, true)?.rat == .halten && rat([seh("a", Runde(stage: 3, round: 6), [("qiyana", 2)])], Runde(stage: 4, round: 3))?.rat == .halten, "Hinter dem Rivalen: wechseln, ohne Gold oder zu spät halten")
    soll(rat([seh("a", r32, [("qiyana", 2)], [("qiyana", 2), ("gragas", 2)])])?.rat == .rollen, "Vor dem Rivalen: jetzt rollen")
    soll(rat([seh("a", r32, [("gragas", 1), ("evelynn", 1)])]) == nil && rat([seh("a", r32, [("gragas", 2)])]) == nil && rat([]) == nil, "Einzelne Units sind noch kein Rivale")
    soll(rat([seh("a", r32, [("qiyana", 2)], [("qiyana", 3)])]) == nil, "Carry mit drei Sternen: keine Warnung mehr")
    soll(rat([hinten], Runde(stage: 4, round: 2)) != nil && rat([hinten], Runde(stage: 4, round: 3)) == nil, "Alte Sichtungen verfallen")
    let zwei = Rivalen.merke(seh("b", Runde(stage: 3, round: 3), [("qiyana", 2)], [("qiyana", 2), ("gragas", 2)]), in: [hinten])
    soll(rat(zwei, Runde(stage: 3, round: 3))?.gegner == 2 && rat(zwei, Runde(stage: 3, round: 3))?.rat == .wechseln && Rivalen.merke(seh("a", Runde(stage: 3, round: 5), [("gragas", 1)]), in: [hinten]).count == 1 && Rivalen.merke(seh("a", Runde(stage: 3, round: 5), []), in: [hinten]).count == 2, "Zwei Rivalen gezählt, derselbe Gegner nur einmal, ein leeres Bild löscht nichts")
    soll(Rivalen.warnung([hinten], comp: comps[draven], runde: r32, gold: 40) == nil, "Nach einem Wechsel zählen nur Units der neuen Comp")
    let zr = rat([hinten])!.zeile(c, comps)
    soll(zr.contains("RIVALEN") && zr.contains("Qiyana ★★") && zr.contains("du 1") && zr.contains("Gegner 6") && !zr.contains("Test"), "Coach bekommt den Rivalen ohne Spielernamen")

    func rein(_ kaufen: [String], _ vorher: Set<String>?, _ shop: [String], _ treffer: [String]) -> Einkaufsliste {
        var r = LiveRat.parsen(aus: #"{"aktion":"KAUFEN","kaufen":[\#(kaufen.map { "\"\($0)\"" }.joined(separator: ","))],"empfehlung":"x"}"#, comps: comps)!
        r.shopVorher = vorher
        return Einkaufsliste.bilde(r, shop: shop, treffer: treffer.compactMap { Daten.unit(fuer: $0) }, comp: c)
    }
    let alt: Set = ["draven", "braum", "qiyana", "olaf"]
    soll(rein(["Draven"], alt, ["draven", "braum", "qiyana", "olaf"], ["Qiyana"]).units.map(\.bild) == ["draven"], "Kaufen zeigt nur die Units des Coachs")
    soll(rein(["Draven"], alt, ["braum", "qiyana", "olaf"], ["Qiyana"]).units.isEmpty, "Gekaufte Unit verschwindet aus Kaufen")
    soll(rein([], alt, ["qiyana", "olaf"], ["Qiyana"]) == Einkaufsliste(units: [], vomCoach: true), "Rät der Coach zu nichts, bleibt Kaufen leer")
    let gerollt = rein(["Qiyana"], alt, ["qiyana", "gragas", "kennen"], ["Gragas"])
    soll(gerollt.units.map(\.bild) == ["qiyana", "gragas"] && !gerollt.vomCoach, "Nach einem Roll stehen die Treffer im neuen Shop")
    soll(rein(["Kai'Sa"], alt, ["gragas", "kennen"], ["Gragas"]).units.isEmpty, "Spielt der Coach eine andere Comp, zeigt der Shop keine Plan-Units")

    func offen(_ comp: String, kaufen: String = "\"Kennen\"") -> [StartOption] {
        let r = LiveRat.parsen(aus: #"{"aktion":"KAUFEN","runde":"2-1","kaufen":[\#(kaufen)],"empfehlung":"x","start":{"tempo":"SPAREN","comp":\#(comp)}}"#, comps: comps)!
        return StartPlaner.optionen(q, r, ohne: r.kaufUnits, comps: comps)
    }
    soll(offen("null").contains { $0.unit.bild == "draven" && $0.comps == [draven] } && !offen("null").contains { $0.unit.bild == "kennen" }, "Bei offener Comp zeigt die Karte Units weiterer Comps mit Namen")
    soll(offen("\"\(name)\"").isEmpty && offen("null", kaufen: "").isEmpty && StartPlaner.optionen(q, nil, ohne: [], comps: comps).isEmpty, "Mit gewählter Comp oder ohne Kaufrat keine weiteren Units")

    let starkRat = antwort(#"{"tempo":"STARK","comp":"\#(name)"}"#)
    let sparRat = LiveRat.parsen(aus: #"{"aktion":"HALTEN","runde":"2-2","level":4,"gold":17,"hp":94,"kaufen":[],"schritt":"Warte auf 20 Gold","empfehlung":"Im Shop ist nichts, was ein Paar macht. Halte Ziggs und stelle alles auf.","start":{"tempo":"SPAREN","comp":null}}"#, comps: comps)!
    let rollRat = LiveRat.parsen(aus: #"{"aktion":"ROLLEN","runde":"3-2","level":5,"gold":42,"hp":71,"kaufen":["Qiyana"],"schritt":"Rolle bis 30 Gold","empfehlung":"Ein Gegner sammelt auch Qiyana. Rolle jetzt, bevor die Kopien weg sind."}"#, comps: comps)!
    func karte(_ r: LiveRat, _ hud: HudStand, _ s: StartLage?, _ w: RivalenWarnung?, _ sp: Sprache, _ deck: Double) -> some View {
        LiveFeedbackZeile(comp: c.fuer(sp), rat: r, shopTreffer: s?.kaeufe ?? [], ocrStand: hud, laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: sp, fontSkala: 1.1, verfuegbareBreite: 427, start: s, rivalen: w)
            .frame(width: 427).environment(\.overlayStil, OverlayStil(deckkraft: deck))
    }
    let vorn = rat([seh("a", r32, [("qiyana", 2)], [("qiyana", 2), ("gragas", 2)])])!
    let grund = LinearGradient(colors: [Color(red: 0.42, green: 0.27, blue: 0.62), Color(red: 0.16, green: 0.24, blue: 0.28)], startPoint: .topLeading, endPoint: .bottomTrailing)
    speichere(HStack(alignment: .top, spacing: 18) {
        karte(starkRat, HudStand(level: 4, gold: 12, shopNamen: []), q, nil, .de, 0.95)
        karte(sparRat, HudStand(level: 4, gold: 17, shopNamen: []), leer, nil, .de, 0.95)
        karte(rollRat, HudStand(level: 5, gold: 42, shopNamen: []), nil, vorn, .de, 0.95)
        karte(rollRat, HudStand(level: 5, gold: 42, shopNamen: []), nil, rat([hinten]), .de, 0.3)
    }.padding(18).background(grund), ordner + "/start-de.png")
    func en(_ j: String) -> LiveRat { LiveRat.parsen(aus: j, comps: comps)! }
    speichere(HStack(alignment: .top, spacing: 18) {
        karte(en(#"{"aktion":"KAUFEN","level":4,"gold":12,"hp":100,"kaufen":["Kennen"],"schritt":"Buy Kennen","ablauf":["STELLEN Kennen","SPAREN 10"],"empfehlung":"Kennen completes your pair.","start":{"tempo":"STARK","comp":null}}"#), HudStand(level: 4, gold: 12, shopNamen: []), q, nil, .en, 0.95)
        karte(en(#"{"aktion":"HALTEN","level":4,"gold":17,"hp":94,"kaufen":[],"schritt":"Wait for 20 gold","ablauf":["LEVEL 5 @2-5"],"empfehlung":"Nothing in this shop makes a pair. Hold Ziggs.","start":{"tempo":"SPAREN","comp":null}}"#), HudStand(level: 4, gold: 17, shopNamen: []), leer, nil, .en, 0.95)
        karte(en(#"{"aktion":"ROLLEN","level":5,"gold":42,"hp":71,"kaufen":["Qiyana"],"schritt":"Roll to 30 gold","ablauf":["SUCHEN Qiyana 3","SPAREN 50"],"empfehlung":"Your copies come first."}"#), HudStand(level: 5, gold: 42, shopNamen: []), nil, vorn, .en, 0.95)
    }.padding(18).background(grund), ordner + "/start-en.png", skala: 2)
}

@MainActor func spaeherTest(_ pfad: String, _ nr: Int) -> Never {
    guard let bild = NSImage(contentsOfFile: pfad)?.cgImage(forProposedRect: nil, context: nil, hints: nil), Daten.plan.comps.indices.contains(nr),
          let bogen = Rivalen.bogen(bild, Daten.plan.comps[nr]), let jpeg = BildKompressor.zuJpegDaten(bogen, maxBreite: 1920, qualitaet: 0.8) else { print("FEHLER: Bild oder Comp"); exit(1) }
    let c = Daten.plan.comps[nr]
    try? jpeg.write(to: URL(filePath: pfad + ".bogen.jpg"))
    Task {
        let start = Date()
        do {
            let t = try await ClaudeCoach().sieh(anbieter: .claude, modell: .sonnet, apiKey: "", auftrag: Rivalen.auftrag, text: "Runde 3-2. Gesucht: \(Rivalen.kern(c).map(\.name).joined(separator: ", ")).", jpeg: jpeg)
            print(String(format: "%.1f s", Date().timeIntervalSince(start)), t)
            exit(0)
        } catch { print("FEHLER:", error); exit(1) }
    }
    RunLoop.main.run()
    exit(1)
}
