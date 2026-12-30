import SwiftUI

@MainActor func pruefeBrett(_ soll: (Bool, String) -> Void, _ ordner: String) {
    let comps = Daten.plan.comps
    let ahri = comps.first { $0.items.first?.unit.bild == "ahri" }!
    func r(_ t: String) -> Runde { Runde.lesen(t)! }
    func frage(_ runde: String, _ level: Int, _ bestand: [String: Int], _ lesung: [BrettUnit] = [], shop: [String] = [], gesehen: Set<String> = [], items: ItemLage? = nil, serie: Serie? = nil, comp: Comp? = nil) -> BrettLage? {
        let c = comp ?? ahri
        return BrettPlaner.lage(BrettFrage(comp: c, phaseIndex: c.index(fuer: r(runde)), runde: r(runde), level: level, gold: 20, bestand: bestand, figuren: lesung.map(\.sterne), shop: shop, gesehen: gesehen, items: items, serie: serie))
    }
    func u(_ b: String, _ s: Int = 1) -> BrettUnit { BrettUnit(bild: b, sterne: s) }

    soll(Traits.buch.units.keys.allSatisfy { !BrettPlaner.rolle($0).isEmpty && Daten.unitOderStart($0) != nil && Daten.bild($0).isValid }, "Jede Unit hat Rolle, Name und Bild")
    soll(Daten.unitOderStart("Miss Fortune")?.bild == "missfortune" && Daten.unitOderStart("Lux")?.bild == "lux" && Daten.unitOderStart("Kai'Sa")?.bild == "kaisa" && Daten.unitOderStart("Quatsch") == nil, "Champions außerhalb des Plans sind lesbar")

    let ohneZoe = frage("2-5", 5, ["taric": 3, "karthus": 1, "lucian": 1, "illaoi": 2], shop: ["ziggs", "camille", "olaf"])!
    let statt = ohneZoe.ersatz.first { $0.fuer.bild == "zoe" }
    soll(statt?.units.first?.bild == "karthus" && statt?.units.contains { $0.bild == "ziggs" } == true && statt?.items.contains("da_spearofshojin") == true, "Statt Zoe: Karthus und Ziggs")
    soll(ohneZoe.uebergang && ohneZoe.kaeufe.contains { $0.bild == "ziggs" } && !ohneZoe.kaeufe.contains { $0.bild == "camille" }, "Ersatz im Shop wird zum Kauf")
    soll(ohneZoe.schutz.contains("karthus") && !ohneZoe.schutz.contains("ziggs"), "Eigener Ersatz ist vor dem Verkauf geschützt")
    soll(!frage("2-5", 5, ["taric": 3, "karthus": 1, "lucian": 1, "illaoi": 2], shop: ["zoe", "olaf"])!.ersatz.contains { $0.fuer.bild == "zoe" }, "Kein Ersatz für eine Unit, die im Shop liegt")
    let leer = frage("2-5", 5, ["taric": 1])!
    soll(leer.ersatz.flatMap(\.units).allSatisfy { Freischalt.alle[$0.bild] == nil && $0.kosten <= 2 }, "Kein gesperrter und kein zu teurer Ersatz")
    soll(frage("2-5", 5, ["taric": 1], gesehen: ["seraphine"])!.ersatz.count == 2, "Höchstens zwei Lücken")
    for c in comps {
        for p in c.phasen.indices {
            guard let runde = Runde.ausPhase(c.phasen[p].ab) else { continue }
            let l = BrettPlaner.lage(BrettFrage(comp: c, phaseIndex: p, runde: runde, level: c.phasen[p].board.count, gold: 20, bestand: ["gnar": 1], figuren: [], shop: [], gesehen: [], items: nil, serie: nil))
            let ziel = Set(c.phasen[p].board.map(\.bild))
            soll(l == nil || l!.ersatz.count == 2 && l!.ersatz.allSatisfy { !$0.units.isEmpty && $0.units.allSatisfy { !ziel.contains($0.bild) } }, "\(c.name) \(c.phasen[p].ab): Ersatz vorhanden")
        }
    }

    let schwach = [u("zoe"), u("taric"), u("lucian"), u("illaoi"), u("galio"), u("annie")]
    let stark = [u("zoe", 2), u("taric", 2), u("lucian", 2), u("illaoi", 2), u("galio", 2), u("annie")]
    func besitz(_ b: [BrettUnit]) -> [String: Int] { Dictionary(uniqueKeysWithValues: b.map { ($0.bild, $0.sterne == 2 ? 3 : 1) }) }
    func urteil(_ b: [BrettUnit], _ runde: String = "3-2", items: ItemLage? = nil, serie: Serie? = nil) -> BrettUrteil? { frage(runde, 6, besitz(b), b, items: items, serie: serie)?.urteil }
    func traeger(_ n: Int) -> ItemLage { ItemLage(traeger: [Traeger(unit: "zoe", items: Array(repeating: "da_spearofshojin", count: n), unbekannt: 0, balken: .zero, bankplatz: nil)]) }
    soll(urteil(schwach) == .schwach && urteil(schwach, items: traeger(0)) == .schwach, "Sechs Units mit einem Stern auf 3-2 sind schwach")
    soll(urteil(stark, items: traeger(3)) == .stark && urteil(stark, serie: Serie(flamme: .sieg, zahl: 3)) == .stark, "Fünf Upgrades mit Items sind stark")
    soll(urteil(stark, items: traeger(3), serie: Serie(flamme: .niederlage, zahl: 2)) == .ok, "Wer verliert, ist nicht stark")
    soll(urteil(schwach, serie: Serie(flamme: .sieg, zahl: 3)) == .ok, "Wer drei Siege in Folge hat, ist nicht schwach")
    soll(urteil(stark, "5-1", items: traeger(3)) == .schwach || urteil(stark, "5-1", items: traeger(3)) == .ok, "Stage 5 verlangt mehr")
    soll(frage("3-2", 6, besitz(schwach))?.urteil == nil && frage("1-3", 3, ["zoe": 1]) == nil, "Ohne gelesenes Board kein Urteil")

    let fertig = ahri.phasen[4].board
    let ganz = frage("4-2", 8, Dictionary(uniqueKeysWithValues: fertig.map { ($0.bild, 3) }), fertig.map { u($0.bild, 2) })!
    soll(!ganz.uebergang && ganz.ersatz.isEmpty && !ganz.zeigtBoard(offen: false), "Steht die Comp, gibt es keinen Übergang")
    let ohneCarry = frage("4-2", 8, Dictionary(uniqueKeysWithValues: fertig.filter { $0.bild != "ahri" }.map { ($0.bild, 1) }).merging(["karthus": 3]) { a, _ in a })!
    soll(ohneCarry.uebergang && ohneCarry.fehlt.first?.bild == "ahri" && ohneCarry.ersatz.first?.fuer.bild == "ahri" && ohneCarry.ersatz.first?.units.first?.bild == "karthus", "Ohne Ahri trägt Karthus ihre Items")

    let mix = frage("3-2", 6, ["ashe": 3, "sett": 3, "elise": 3, "zoe": 1, "karthus": 1, "annie": 1, "taric": 1, "lux": 1], shop: ["olaf"])!
    soll(mix.jetzt.count == 6 && Set(mix.jetzt.map(\.bild)).isSuperset(of: ["ashe", "sett", "elise"]) && mix.jetzt.filter { BrettPlaner.rolle($0.bild) == "tank" }.count >= 2, "Upgrades außerhalb der Comp kommen aufs Board")

    let sicher = ItemLage(traeger: [Traeger(unit: "zoe", sicher: true, items: [], unbekannt: 0, balken: .zero, bankplatz: nil), Traeger(unit: "lux", items: [], unbekannt: 0, balken: .zero, bankplatz: nil)])
    soll(BrettPlaner.bestand(sicher, kopien: ["sett": 2]) == ["sett": 2, "zoe": 1], "Erkannte Träger zählen zum Besitz, vermutete nicht")
    soll(BrettPlaner.frisch(FigurenStand(sterne: [1], runde: r("3-2")), r("3-3")) == [1] && BrettPlaner.frisch(FigurenStand(sterne: [1], runde: r("3-2")), r("3-6")) == nil, "Alte Lesungen verfallen")
    let mitten = frage("4-2", 7, ["taric": 1], schwach)!
    soll(!mitten.uebergang && mitten.ersatz.isEmpty && mitten.jetzt.isEmpty && mitten.urteil == .schwach, "Mitten im Spiel gestartet: Urteil ja, keine falschen Lücken")
    var e = Einkauf()
    e.neu(["ahri", "zoe", "zoe"])
    e.neu(["ahri"])
    soll(e.kopien == ["zoe": 2] && e.gekauft == ["zoe"], "Kopien werden gezählt")
    e.neu(["ahri", "zoe"])
    soll(e.kopien == ["zoe": 1], "Kurz übersehene Kopie wird zurückgenommen")

    let rat = LiveRat.parsen(aus: #"{"aktion":"KAUFEN","empfehlung":"x","kaufen":["Lux","Karthus"]}"#, comps: comps)!
    soll(BrettPlaner.lage(BrettFrage(comp: ahri, phaseIndex: 2, runde: r("3-2"), level: 6, gold: 20, bestand: [:], figuren: [1, 1, 1, 1, 1, 1], shop: [], gesehen: [], items: nil, serie: nil))?.urteil == .schwach, "Urteil steht schon ohne Namen")
    soll(rat.kaufUnits.map(\.bild) == ["lux", "karthus"] && rat.unzugeordneteKaeufe.isEmpty, "Fremde Käufe haben ein Bild")
    let zeilen = BrettPlaner.zeilen(frage("3-2", 6, besitz(schwach.filter { $0.bild != "zoe" }).merging(["karthus": 1]) { a, _ in a }, schwach.filter { $0.bild != "zoe" } + [u("karthus")])!, comp: ahri, level: 6, offen: false).joined(separator: "\n")
    soll(zeilen.contains("BRETT: SCHWACH") && zeilen.contains("ÜBERGANG: Ahri") && zeilen.contains("STÄRKSTES BOARD") && zeilen.contains("statt Zoe: Karthus (gekauft)"), "Der Coach bekommt Urteil, Übergang und Ersatz")
    let prompt = ClaudeCoach.baueSitzungsPrompt(plan: Daten.plan)
    soll(prompt.contains("20. Stärkstes Board") && prompt.contains("traeger, fehlt"), "Anweisung kennt das stärkste Board")

    let l1 = frage("3-2", 6, ["taric": 1, "karthus": 1, "sett": 3, "lucian": 1, "illaoi": 1, "annie": 1, "ashe": 2], [u("taric"), u("karthus"), u("lucian"), u("illaoi"), u("annie"), u("galio")], shop: ["ziggs", "ashe"], serie: Serie(flamme: .niederlage, zahl: 3))!
    let l2 = frage("2-5", 5, ["taric": 3, "karthus": 1, "lucian": 1, "illaoi": 2], shop: ["ziggs", "lux", "olaf"])!
    func karte(_ l: BrettLage, _ s: Sprache, _ json: String, _ deck: Double, _ level: Int, _ breite: CGFloat = 427) -> some View {
        LiveFeedbackZeile(comp: ahri.fuer(s), rat: LiveRat.parsen(aus: json, comps: comps), shopTreffer: [], ocrStand: HudStand(level: level, gold: 32, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: s, fontSkala: 1.1, verfuegbareBreite: breite, brett: l)
            .frame(width: breite).environment(\.overlayStil, OverlayStil(deckkraft: deck))
    }
    let de = #"{"aktion":"KAUFEN","hp":64,"kaufen":["Ashe","Ziggs"],"schritt":"Kaufe Ashe auf zwei Sterne","ablauf":["STELLEN Ashe","STELLEN Sett","SPAREN 30"],"empfehlung":"Dein Board ist schwach. Upgrades zuerst, Ahri kommt auf Level 8."}"#
    let en = #"{"aktion":"KAUFEN","hp":64,"kaufen":["Ashe","Ziggs"],"schritt":"Buy Ashe for two stars","ablauf":["STELLEN Ashe","STELLEN Sett","SPAREN 30"],"empfehlung":"Your board is weak. Upgrades first, Ahri comes at level 8."}"#
    let grund = LinearGradient(colors: [Color(red: 0.42, green: 0.27, blue: 0.62), Color(red: 0.16, green: 0.24, blue: 0.28)], startPoint: .topLeading, endPoint: .bottomTrailing)
    speichere(HStack(alignment: .top, spacing: 18) {
        karte(l1, .de, de, 0.95, 6)
        karte(l1, .en, en, 0.95, 6)
        karte(l2, .en, #"{"aktion":"KAUFEN","hp":88,"kaufen":["Ziggs"],"schritt":"Buy Ziggs","ablauf":["STELLEN Ziggs"],"empfehlung":"Zoe is missing, Ziggs holds the same items."}"#, 0.3, 5)
    }.padding(18).background(grund), ordner + "/brett.png", skala: 2)
}
