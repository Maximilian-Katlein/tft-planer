import SwiftUI

private struct KartenBild: View {
    let namen: [String]

    var body: some View {
        ZStack {
            Color(red: 0.10, green: 0.12, blue: 0.22)
            ForEach(Array(namen.enumerated()), id: \.offset) { i, n in
                VStack(spacing: 24) {
                    Circle().fill(Color(red: 0.75, green: 0.62, blue: 0.35)).frame(width: 130, height: 130)
                    Text(n).font(.system(size: 27, weight: .bold)).foregroundStyle(.white).multilineTextAlignment(.center)
                    Text("Gain gold now. Your team gains 15 Attack Damage and Ability Power for the rest of the game.").font(.system(size: 19)).foregroundStyle(.gray).multilineTextAlignment(.center)
                    Spacer()
                }
                .padding(.top, 40).padding(.horizontal, 30).frame(width: 380, height: 540)
                .background(Color(red: 0.16, green: 0.19, blue: 0.32))
                .position(x: 520 + Double(i) * 440, y: 520)
            }
        }.frame(width: 1920, height: 1080)
    }
}

@MainActor func pruefeStrategie(_ soll: (Bool, String) -> Void, _ d: UserDefaults, _ platz: URL, _ ordner: String) {
    let comps = Daten.plan.comps, b = StrategieBasis.basis, r21 = Runde(stage: 2, round: 1), r32 = Runde(stage: 3, round: 2)
    func comp(_ n: String) -> Int { comps.firstIndex { $0.name.contains(n) }! }
    let qiyana = comp("Qiyana"), vayne = comp("Vayne")
    func augment(_ key: String) -> AugmentInfo { b.augments.first { $0.key == "DA_" + key }! }
    func karten(_ namen: [String]) -> [AugmentKarte] {
        AugmentLeser.lies(namen.enumerated().flatMap { i, n in [HudZeile(text: n, x: 0.2 + Double(i) * 0.3, y: 0.45), HudZeile(text: "Gain 6 gold now.", x: 0.2 + Double(i) * 0.3, y: 0.62)] })
    }

    soll(b.augments.count > 340 && b.openers.count > 25 && b.items.count > 90 && b.patch == Daten.standardPlan.patch, "Strategiedaten geladen und auf dem Stand des Plans")
    soll(b.augments.allSatisfy { a in a.comps.allSatisfy { b.comps[$0] != nil } && !a.text.de.isEmpty && !a.text.en.isEmpty && a.text.de.count <= 90 }, "Jedes Augment hat Rat und bekannte Comps")
    soll(b.openers.allSatisfy { $0.units.allSatisfy { Daten.unitOderStart($0) != nil && Daten.bild($0) != nil } }, "Jede Unit der Startboards hat Name und Bild")
    soll(Daten.standardPlan.comps.allSatisfy { c in c.quelle.map { b.comps[$0] != nil } == true }, "Jede Comp des Plans ist in den Strategiedaten")

    let gelesen = karten(["Investment Strategy II", "Dummify", "Pandora's Items"])
    soll(gelesen.count == 3 && gelesen[0].info.name.hasPrefix("Investment Strategy") && gelesen[1].info.key == "DA_Dummify", "Augment-Karten erkannt")
    soll(karten(["lnvestment Strategv", "Dummify", "Pandoras Items"]).first?.info.name.hasPrefix("Investment Strategy") == true, "Lesefehler im Namen stören nicht")
    soll(karten(["Investment Strategy", "Shop", "Refresh"]).isEmpty, "Ein einzelner Treffer ist keine Augment-Wahl")
    soll(AugmentLeser.teile("Cloning Il").zahl == 2 && AugmentLeser.teile("Cloning I") == AugmentLeser.teile("Cloning"), "Römische Zahlen gelesen")

    let bild = ImageRenderer(content: KartenBild(namen: ["Investment Strategy", "Dummify", "Stats On Stats"])).cgImage!
    let f = AugmentLeser.feld
    let teil = bild.cropping(to: CGRect(x: 1920 * f.minX, y: 1080 * f.minY, width: 1920 * f.width, height: 1080 * f.height))!
    let ocr = AugmentLeser.lies(HudScanner.zeilen(teil))
    soll(ocr.map(\.info.name) == ["Investment Strategy", "Dummify", "Stats On Stats"] && abs((ocr.first?.x ?? 0) - 520.0 / 1920) < 0.02, "Texterkennung liest drei Karten aus einem Bild: \(ocr.map(\.info.name))")

    let invest = augment("InvestmentStrategyI"), dummify = augment("Dummify")
    let dreier = [dummify, invest, augment("StatsOnStats")].enumerated().map { AugmentKarte(info: $1, x: 0.27 + Double($0) * 0.23) }
    let leer = StartPlaner.passung(comps, gekauft: [], shop: [], komponenten: [])
    let urteil = AugmentPlaner.bewerte(dreier, runde: r32, comps: comps, passung: leer, aktuell: qiyana, fest: false)
    soll(urteil.last?.karte.info == dummify && urteil.last!.punkte < 0, "Dummify wird nie empfohlen")
    let fuerVayne = AugmentPlaner.bewerte(dreier, runde: r32, comps: comps, passung: [], aktuell: vayne, fest: true)
    soll(fuerVayne[0].karte.info.key == "DA_StatsOnStats" && AugmentPlaner.schritt(fuerVayne, .de) == "Nimm Stats On Stats" && AugmentPlaner.schritt(Array(fuerVayne.suffix(1)), .de) == "Augments neu rollen" && AugmentPlaner.schritt([], .de) == nil, "In Fast 8 steht Investment Strategy nicht oben")
    let mitReroll = AugmentPlaner.bewerte([dreier[1]], runde: r21, comps: comps, passung: [], aktuell: qiyana, fest: true)[0].punkte
    let mitFast = AugmentPlaner.bewerte([dreier[1]], runde: r21, comps: comps, passung: [], aktuell: vayne, fest: true)[0].punkte
    soll(mitReroll > mitFast + 1, "Investment Strategy ist in einer Reroll-Comp besser als in Fast 8")

    let genommen = [GewaehltesAugment(runde: "2-1", info: invest, sicher: true)]
    let passung = StartPlaner.passung(comps, gekauft: ["olaf", "taric"], shop: [], komponenten: [], augments: genommen)
    soll(b.stil(comps[passung[0].comp]) == "reroll" && b.stil(comps[passung[1].comp]) == "reroll", "Investment Strategy zieht die Suche zu Reroll-Comps")
    let ziel = AugmentPlaner.folge(genommen, comps, passung, aktuell: vayne)
    soll(ziel.map { b.stil(comps[$0]) } == "reroll" && AugmentPlaner.folge(genommen, comps, passung, aktuell: qiyana) == nil, "Investment Strategy stellt Fast 8 auf Reroll um und lässt Reroll stehen")
    let zeile = AugmentPlaner.zeilen(genommen, [], comp: comps[vayne], comps: comps).joined()
    soll(zeile.contains("Verlangt Reroll") && zeile.contains("Widerspruch"), "Coach erfährt Richtung und Widerspruch")

    let weg = LiveRat.parsen(aus: #"{"aktion":"PIVOT","schritt":"Wechsle","empfehlung":"x","pivot":{"empfohlen":true,"comp":"\#(comps[vayne].name)","grund":"x"}}"#, comps: comps)!
    let bleib = AugmentPlaner.ohneWiderspruch(weg, genommen, comps, aktuell: qiyana, runde: r32, .de)
    soll(weg.pivotCompIndex == vayne && bleib.aktion == .halten && bleib.pivotCompIndex == nil && bleib.empfehlung.hasPrefix("Investment Strategy passt nicht zu"), "Kein Wechsel gegen das genommene Augment")
    soll(AugmentPlaner.ohneWiderspruch(weg, [], comps, aktuell: qiyana, runde: r32, .de) == weg && AugmentPlaner.ohneWiderspruch(weg, genommen, comps, aktuell: qiyana, runde: Runde(stage: 5, round: 1), .de) == weg, "Ohne Augment und ab Stage 5 bleibt der Wechsel frei")
    soll(AugmentPlaner.zeilen(genommen, [], comp: comps[qiyana], comps: comps).contains { $0.hasPrefix("Kein PIVOT zu") && $0.contains(comps[vayne].name) }, "Coach kennt die gesperrten Wechsel")

    let ausweg = comps.indices.map { AugmentPlaner.ausweg(genommen, comps, aktuell: $0) }
    soll(comps.indices.allSatisfy { ausweg[$0] != $0 && (b.stil(comps[$0]) != "reroll" || b.stil(comps[ausweg[$0]]) == "reroll") } && AugmentPlaner.ausweg([], comps, aktuell: qiyana) == comps[qiyana].pivotZu, "Pivot-Taste und Rivalen-Warnung zeigen auf eine Comp, die zum Augment passt")

    var g = AugmentGedaechtnis()
    soll(g.neu(r21, dreier) { _ in nil } && !g.neu(r21, dreier) { _ in nil }, "Angebot gemerkt")
    g.klick(x: 0.51, y: 0.5)
    soll(!g.neu(r21, []) { _ in nil } && g.neu(r21, []) { _ in nil } && g.genommen == genommen, "Der Klick bestimmt das genommene Augment")
    soll(g.weiter() && g.genommen.map(\.info.key) == ["DA_StatsOnStats"], "Falsch erkanntes Augment von Hand geändert")
    soll(g.neu(r21, dreier) { _ in nil } && g.genommen.isEmpty, "Karten wieder offen: Wahl zurückgenommen")
    g.klick(x: 0.51, y: 0.9)
    _ = g.neu(r21, []) { _ in invest }
    _ = g.neu(r21, []) { _ in invest }
    soll(g.genommen == [GewaehltesAugment(runde: "2-1", info: invest, sicher: false)], "Ohne Klick auf eine Karte bleibt die Wahl vermutet")

    let er = StartPlaner.lage(comps, starter: [], gekauft: ["qiyana", "kennen"], shop: ["ekko", "seraphine"], items: ItemLage(traeger: [], lager: []), festgelegt: nil)
    soll(er.eroeffnung.map { Set($0.board.units) } == ["ekko", "evelynn", "kennen", "qiyana"] && er.eroeffnung?.comps == [qiyana] && er.kaeufe.contains { $0.bild == "ekko" }, "Startboard aus Qiyana und Kennen, Ekko wird gekauft")
    soll(StartPlaner.lage(comps, starter: [], gekauft: [], shop: ["ekko", "kennen"], items: nil, festgelegt: nil).eroeffnung == nil, "Ohne eigene Unit kein Startboard")
    soll(StartPlaner.zeilen(er, comps: comps).contains { $0.hasPrefix("ERÖFFNUNG") && $0.contains("Es fehlt: Ekko, Evelynn") }, "Coach bekommt das Startboard")

    let v = comps[vayne]
    soll(ItemSperre.verstoss("Baue Hextech Gunblade auf Vayne.", v)?.unit == "vayne" && ItemSperre.verstoss("Vayne: Hextech Gunblade", v) != nil && ItemSperre.verstoss("Build Hextech Gunblade on Vayne", v) != nil, "Gunblade auf Vayne gesperrt")
    soll(ItemSperre.verstoss("Guinsoo's Rageblade auf Vayne, Hextech Gunblade auf Ahri", v) == nil && ItemSperre.verstoss("Halte den Bow für Vayne.", v) == nil, "Richtige Items bleiben")
    soll(Daten.standardPlan.comps.allSatisfy { c in c.items.allSatisfy { k in k.items.allSatisfy { StrategieBasis.basis.items[k.unit.bild]?.contains($0.bild) ?? true } } }, "Der Plan selbst enthält nur passende Items")
    let falsch = LiveRat.parsen(aus: #"{"aktion":"HALTEN","schritt":"Gunblade auf Vayne","empfehlung":"Level auf 7. Baue Hextech Gunblade auf Vayne.","items":"Hextech Gunblade auf Vayne bauen"}"#, comps: comps)!
    let sauber = ItemSperre.saeubere(falsch, v, ItemLage(traeger: [], lager: ["da_component_recurvebow", "da_component_needlesslylargerod"]), .de)
    soll(sauber.empfehlung == "Level auf 7." && sauber.itemsTipp?.hasPrefix("Guinsoo's Rageblade auf Vayne") == true, "Falsches Item wird durch das beste baubare ersetzt: \(sauber.itemsTipp ?? "nil")")
    soll(ItemSperre.saeubere(falsch, v, nil, .de).itemsTipp == nil, "Ohne passende Komponenten kein Itemrat")
    let prompt = ClaudeCoach.baueSystemPrompt(plan: Daten.plan)
    soll(prompt.contains("ITEMS JE CHAMPION") && prompt.contains("- Vayne: Guinsoo's Rageblade") && prompt.contains("16. Augments"), "Prompt kennt Items und Augment-Regel (\(prompt.count) Zeichen)")

    let z = Zustand(d: d, schluesselbund: nil, partien: PartienSpeicher(ordner: platz.appending(path: "strategie")))
    z.liveAktiv = false
    z.uebernehme(Runde(stage: 1, round: 2))
    let start = z.compIndex
    z.uebernehme(r21)
    if b.stil(comps[start]) == "reroll" { z.pivotUmschalten() }
    z.merkeAugments(r21, dreier)
    soll(z.augmentWahl.count == 3, "Zustand zeigt die Augment-Wahl")
    z.klickeAugment(x: 0.5, y: 0.5)
    z.merkeAugments(r21, []); z.merkeAugments(r21, [])
    soll(z.augmentDieserRunde?.info == invest && z.augmentWahl.isEmpty, "Zustand merkt das Augment")
    z.uebernehme(Runde(stage: 4, round: 1)); z.uebernehme(Runde(stage: 1, round: 1))
    soll(z.augments.genommen.isEmpty, "Neue Partie vergisst die Augments")

    func karte(_ s: Sprache, _ wahl: [AugmentUrteil], _ a: GewaehltesAugment?, _ l: StartLage?, _ json: String) -> some View {
        LiveFeedbackZeile(comp: comps[qiyana].fuer(s), rat: LiveRat.parsen(aus: json, comps: comps), shopTreffer: l?.kaeufe ?? [], ocrStand: HudStand(level: 4, gold: 14, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: s, fontSkala: 1.1, verfuegbareBreite: 427, start: l, augmentWahl: wahl, augment: a)
            .frame(width: 427).environment(\.overlayStil, OverlayStil(deckkraft: 0.95))
    }
    speichere(HStack(alignment: .top, spacing: 18) {
        karte(.de, urteil, nil, er, #"{"aktion":"HALTEN","schritt":"Nimm Stats On Stats","empfehlung":"Der frühe Carry trägt es bis zum Ende. Spare danach auf 50 Gold."}"#)
        karte(.en, urteil, nil, er, #"{"aktion":"HALTEN","schritt":"Take Stats On Stats","empfehlung":"Your early carry keeps it to the end. Save to 50 gold after that."}"#)
        karte(.de, [], genommen[0], er, #"{"aktion":"KAUFEN","kaufen":["Ekko"],"schritt":"Kaufe Ekko","empfehlung":"Ekko macht die Frontline voll. Danach sparst du auf 50 Gold."}"#)
    }.padding(18).background(Color(red: 0.25, green: 0.36, blue: 0.38)), ordner + "/strategie.png")
}

@MainActor func pruefePlanbindung(_ soll: (Bool, String) -> Void, _ d: UserDefaults, _ ordner: String) {
    let comps = Daten.plan.comps
    func comp(_ n: String) -> Int { comps.firstIndex { $0.name.contains(n) }! }
    let vayne = comp("Vayne"), qiyana = comp("Qiyana")
    func passung(_ units: Set<String>) -> [StartPassung] { StartPlaner.passung(comps, gekauft: units, shop: [], komponenten: []) }
    let start = passung(Set(comps[vayne].phasen[0].board.map(\.bild) + ["vayne"]))
    soll(Planbindung.gebunden(vayne, start) && Planbindung.noetig(qiyana, jetzt: vayne, start, festgelegt: false, rivale: false) == 3, "Guter Start: eine Coach-Meinung stellt nichts um")
    soll(Planbindung.noetig(vayne, jetzt: qiyana, start, festgelegt: false, rivale: false) == 1, "Klar bessere Comp stellt sofort um")
    soll(Planbindung.noetig(qiyana, jetzt: vayne, [], festgelegt: false, rivale: false) == 2 && Planbindung.noetig(vayne, jetzt: qiyana, start, festgelegt: true, rivale: false) == 2, "Ohne Belege oder bei eigener Wahl braucht es zwei Runden")
    soll(Planbindung.noetig(qiyana, jetzt: vayne, start, festgelegt: true, rivale: true) == 1, "Rivale mit mehr Kopien stellt sofort um")
    soll(Planbindung.zeile(vayne, start, comps)?.contains("Bleib dabei") == true && Planbindung.zeile(qiyana, start, comps) == nil && Planbindung.zeile(vayne, [], comps) == nil, "Coach erfährt die Bindung nur, wenn sie trägt")

    var stimmen = PlanStimmen()
    stimmen.merke(1, "3-1"); stimmen.merke(1, "3-1")
    soll(stimmen.mit(1, "3-1") == 1 && stimmen.mit(1, "3-2") == 2 && stimmen.mit(2, "3-2") == 1, "Mehrere Antworten in einer Runde zählen einmal")
    stimmen.merke(nil, "3-2")
    soll(stimmen.mit(1, "3-3") == 1, "Eine Antwort ohne Pivot setzt zurück")

    let z = Zustand(d: d, schluesselbund: nil)
    z.uebernehme(Runde(stage: 1, round: 1))
    z.waehle(vayne)
    z.uebernehme(Runde(stage: 3, round: 5))
    let rat = LiveRat.parsen(aus: #"{"aktion":"PIVOT","kaufen":["Qiyana"],"empfehlung":"Pivot to \#(comps[qiyana].name) now.","pivot":{"empfohlen":true,"comp":null,"grund":"x"}}"#, comps: comps, dauerMs: 1)!
    let erst = z.pruefePlan(rat, zaehle: true)
    soll(erst.aktion == .halten && !erst.pivot.empfohlen && erst.pivotCompIndex == nil && erst.kaufen.isEmpty && !z.uebernimmPivot(erst) && z.compIndex == vayne, "Erster Pivot-Rat: Plan bleibt stehen")
    z.uebernehme(Runde(stage: 3, round: 6))
    let dann = z.pruefePlan(rat, zaehle: true)
    soll(z.uebernimmPivot(dann) && z.compIndex == qiyana, "Bestätigter Pivot wird durchgezogen")

    let bow = "da_component_recurvebow", remover = "da_consumable_itemremover", reforger = "da_reforger"
    func t(_ u: String, _ i: [String], x: Double = 700) -> Traeger { Traeger(unit: u, sicher: true, items: i, unbekannt: 0, balken: CGPoint(x: x, y: 500), bankplatz: nil) }
    func tipps(_ l: ItemLage, _ gekauft: Set<String>) -> [WerkzeugTipp] {
        ItemPlaner.werkzeuge(l, rat: ItemPlaner.rat(comp: mitVayneAb41(comps[vayne]), phaseIndex: 3, lage: l), comp: comps[vayne], gekauft: gekauft, .de)
    }
    let frueh = ItemLage(traeger: [t("varus", ["da_guinsoosrageblade"])], lager: [remover, bow])
    let l1 = tipps(frueh, ["vayne"])
    soll(l1.count == 1 && l1[0].bild == remover && l1[0].text.hasPrefix("Auf Varus, dann Guinsoo's Rageblade auf Vayne"), "Item Remover holt die Items zum Carry: \(l1.map(\.text))")
    soll(tipps(frueh, []).isEmpty, "Ohne Carry bleibt der Remover liegen")
    let falsch = ItemLage(traeger: [t("vayne", ["da_hextechgunblade"])], lager: [reforger])
    soll(tipps(falsch, ["vayne"]).first?.bild == reforger, "Reforger für ein falsches Item")
    soll(tipps(ItemLage(traeger: [t("vayne", ["da_guinsoosrageblade"])], lager: [reforger, remover]), ["vayne"]).isEmpty, "Passende Items bleiben, wo sie sind")
    let zeilen = ItemPlaner.zeilen(frueh, rat: ItemPlaner.rat(comp: comps[vayne], phaseIndex: 3, lage: frueh), comp: comps[vayne]).joined(separator: "\n")
    soll(zeilen.contains("Item-Bank: Recurve Bow.") && zeilen.contains("Werkzeuge auf der Item-Bank: Item Remover."), "Werkzeuge stehen getrennt von den Komponenten")
    pruefeFreischaltung(soll, comps[vayne], ordner)
    pruefeSerie(soll, comps[vayne], ordner)
    soll(ItemBuch.alle.filter { $0.art == .werkzeug }.count == 5 && ClaudeCoach.baueSitzungsPrompt(plan: Daten.plan).contains("17. Werkzeuge"), "Coach kennt Remover, Reforger und Duplicator")
}

func mitVayneAb41(_ c: Comp) -> Comp {
    var c = c
    c.phasen[3].halter = [c.phasen[4].halter![0], c.phasen[3].halter![1]]
    return c
}

@MainActor private func pruefeFreischaltung(_ soll: (Bool, String) -> Void, _ vayne: Comp, _ ordner: String) {
    let regeln = Freischalt.alle
    soll(regeln.count == 28 && regeln.values.allSatisfy { r in (r.units + [r.unit]).allSatisfy { Daten.unitOderStart($0) != nil } }, "Bedingungen für 28 Units")
    for c in Daten.standardPlan.comps {
        for (i, p) in c.phasen.enumerated() {
            for u in p.board where !c.phasen.prefix(i).contains(where: { $0.board.contains { $0.bild == u.bild } }) {
                guard let r = regeln[u.bild], !r.units.isEmpty else { continue }
                soll(c.phasen.prefix(i + 1).contains { v in
                    let level = v.kurz.firstMatch(of: /Level ([0-9]+)/).flatMap { Int($0.1) } ?? 0
                    let passend = v.board.filter { r.units.contains($0.bild) }
                    return level >= r.level && (r.art == "anzahl" ? passend.count : passend.reduce(0) { $0 + ($1.kosten == 1 ? 2 : 1) }) >= r.ziel
                }, "\(c.name) \(p.ab) schaltet \(u.name) vorher frei")
            }
        }
    }
    func offen(_ phase: Int, _ level: Int, _ runde: String, da: Set<String> = [], gekauft: Set<String> = []) -> [FreischaltTipp] {
        Freischalt.offen(vayne, phaseIndex: phase, level: level, runde: Runde.lesen(runde), da: da, gekauft: gekauft)
    }
    let t = offen(2, 6, "3-5")
    let v = t.first { $0.unit.bild == "vayne" }
    soll(Set(t.map(\.unit.bild)) == ["vayne", "zac"] && Set(["olaf", "gnar", "varus"]).isSubset(of: Set(v?.helfer.map(\.bild) ?? [])), "Vayne und Zac werden rechtzeitig angekündigt")
    soll(offen(0, 4, "2-1").isEmpty && offen(3, 7, "4-1", da: ["vayne"]).map(\.unit.bild) == ["zac"] && offen(4, 8, "4-2", gekauft: ["zac"]).map(\.unit.bild) == ["vayne"], "Gesehene und gekaufte Units gelten als frei")
    soll(Set(["olaf", "gnar", "taric"]).isSubset(of: Freischalt.schutz(t)) && Freischalt.zeilen(t).contains { $0.hasPrefix("GESPERRT: Vayne") && $0.contains("zusammen 5 Sternen") && $0.contains("Olaf") }, "Coach erfährt Bedingung und nötige Units")
    let rat = LiveRat.parsen(aus: #"{"aktion":"ROLLEN","kaufen":[],"ablauf":["SUCHEN Vayne","SUCHEN Taric 3"],"fehlt":["Vayne","Taric"],"empfehlung":"x"}"#, comps: Daten.plan.comps, dauerMs: 1)!
    let sauber = Freischalt.saeubere(rat, offen(3, 7, "4-1"))
    soll(sauber.ablauf == ["SUCHEN Taric 3"] && sauber.fehlt == ["Taric"], "Gesperrte Units werden nicht gesucht")
    for c in Daten.standardPlan.comps where c.board.contains(where: { $0.bild == "smeech" }) {
        func bei(_ level: Int, _ da: Set<String> = []) -> FreischaltTipp? {
            Freischalt.offen(c, phaseIndex: c.phasen.count - 1, level: level, runde: Runde(stage: 5, round: 5), da: da, gekauft: []).first { $0.unit.bild == "smeech" }
        }
        let tipp = bei(8), weg = tipp?.traits?.weg
        let board = c.board.map(\.bild).filter { $0 != "smeech" && Traits.buch.units[$0] != nil && weg?.raus.contains($0) == false } + (weg?.rein ?? [])
        soll(bei(7) == nil && bei(9, ["smeech"]) == nil && board.count == 9 && Traits.aktiv(board).count >= 9 && weg?.rein.allSatisfy { regeln[$0] == nil } == true, "\(c.name): Weg zu neun Traits: \(weg?.raus ?? []) raus, \(weg?.rein ?? []) rein")
        soll(tipp.map { Freischalt.zeilen([$0]).first?.contains("hat \($0.traits!.aktiv.count) davon aktiv") == true && $0.text(.en).contains("emblem") } == true, "Coach und Karte nennen den Weg: \(tipp.map { Freischalt.zeilen([$0]) } ?? [])")
    }
    soll(Traits.aktiv(["ksante", "leona", "leona"]) == ["Bodyguard", "Heartsteel"] && Traits.buch.units["garen"] == ["Choreographer"], "Einzigartige Traits zählen nicht")
    var e = Einkauf()
    e.neu(["vayne", "olaf"])
    e.neu(["gnar", "taric"])
    soll(e.gesehen.contains("vayne") && !e.gekauft.contains("vayne"), "Shop-Gedächtnis merkt sich gesehene Units")
    let block = ItemSperre.block(Daten.plan.comps)
    soll(block.contains("FREISCHALTUNG") && block.contains("- Vayne: Level 7") && ClaudeCoach.baueSitzungsPrompt(plan: Daten.plan).contains("18. Freischaltung"), "Prompt kennt die Bedingungen")
    soll(Freischalt.block(alleFuer: "19.3").contains("- Vayne: Level 7") && Freischalt.block(alleFuer: "20.1").isEmpty, "Bedingungen gelten nur in ihrem Set")

    func karte(_ s: Sprache, _ breite: CGFloat, _ json: String) -> some View {
        LiveFeedbackZeile(comp: vayne.fuer(s), rat: LiveRat.parsen(aus: json, comps: Daten.plan.comps), shopTreffer: [], ocrStand: HudStand(level: 6, gold: 34, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: s, fontSkala: 1.1, verfuegbareBreite: breite, gesperrt: offen(2, 6, "3-5", gekauft: ["olaf", "gnar", "taric"]))
            .frame(width: breite).environment(\.overlayStil, OverlayStil(deckkraft: 0.95))
    }
    speichere(HStack(alignment: .top, spacing: 18) {
        karte(.de, 427, #"{"aktion":"HALTEN","schritt":"Spare bis Level 7","ablauf":["SPAREN 50","LEVEL 7 @4-1"],"empfehlung":"Halte Olaf, Gnar und Camille für Vayne."}"#)
        karte(.en, 620, #"{"aktion":"HALTEN","schritt":"Save for level 7","ablauf":["SPAREN 50","LEVEL 7 @4-1"],"empfehlung":"Keep Olaf, Gnar and Camille for Vayne."}"#)
        if let ahri = Daten.standardPlan.comps.first(where: { $0.name.hasPrefix("Ahri") }) {
            LiveFeedbackZeile(comp: ahri, rat: LiveRat.parsen(aus: #"{"aktion":"LEVELN","schritt":"Level 9 kaufen","ablauf":["LEVEL 9"],"empfehlung":"Der neunte Trait schaltet Smeech frei."}"#, comps: Daten.plan.comps), shopTreffer: [], ocrStand: HudStand(level: 8, gold: 60, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: .de, fontSkala: 1.1, verfuegbareBreite: 427, gesperrt: Freischalt.offen(ahri, phaseIndex: ahri.phasen.count - 1, level: 8, runde: Runde(stage: 5, round: 1), da: [], gekauft: ["neeko"]))
                .frame(width: 427).environment(\.overlayStil, OverlayStil(deckkraft: 0.95))
        }
    }.padding(18).background(Color(red: 0.25, green: 0.36, blue: 0.38)), ordner + "/freischalten.png")
}

@MainActor private func pruefeSerie(_ soll: (Bool, String) -> Void, _ comp: Comp, _ ordner: String) {
    typealias Rgb = (Int, Int, Int)
    func bild(_ flamme: Rgb, x: Int = 1115, zahl: Rgb = (235, 230, 215), grund: Rgb = (22, 28, 34), k: Double = 1, teil: CGRect = CGRect(x: 0, y: 0, width: 1, height: 1)) -> Flamme? {
        let w = 1920 * k * teil.width, h = 1080 * k * teil.height
        return SerieLeser.finde(breite: Int(w), hoehe: Int(h), teil: teil) { px, py in
            let rx = (Double(px) + 0.5) / k + 1920 * teil.minX, ry = (Double(py) + 0.5) / k + 1080 * teil.minY
            if abs(rx - Double(x)) < 6, abs(ry - 891) < 9 { return flamme }
            if abs(rx - Double(x + 34)) < 3, abs(ry - 891) < 8 { return zahl }
            return grund
        }?.flamme
    }
    let rot: [Rgb] = [(190, 90, 30), (236, 104, 72)], blau: [Rgb] = [(70, 130, 185), (110, 220, 232)], grau: Rgb = (205, 205, 205)
    soll(rot.allSatisfy { bild($0) == .sieg } && blau.allSatisfy { bild($0) == .niederlage } && bild(grau) == .keine, "Rote Flamme heißt Sieg, blaue Niederlage, graue keine Serie")
    soll([0.75, 1.3333, 2].allSatisfy { k in bild(rot[1], k: k) == .sieg && bild(blau[1], x: 1048, k: k, teil: SerieLeser.streifen) == .niederlage }, "Flamme wird in jeder Größe und verschoben gefunden")
    soll(bild(rot[0], zahl: (22, 28, 34)) == nil && bild((60, 40, 30), zahl: (90, 90, 88)) == nil && bild((22, 28, 34)) == nil, "Ohne Zahl, abgedunkelt oder ohne Flamme keine Aussage")
    soll(SerieLeser.zahl(aus: "Lvl 5 Lvl S") == 5 && SerieLeser.zahl(aus: "Lvl 12 Lvl 12") == 12 && SerieLeser.zahl(aus: "Lvl 1 Lvl 7") == nil && SerieLeser.zahl(aus: "Lvl Lvl") == nil && SerieLeser.zahl(aus: "Lvl O") == 0, "Länge der Serie gelesen")
    soll(SerieLeser.serie(.sieg, 0) == nil && SerieLeser.serie(.keine, 3) == nil && SerieLeser.serie(.niederlage, 3)?.wert == -3, "Farbe und Zahl müssen zusammenpassen")

    func ids(_ s: Serie?, _ basis: WissensBasis = Wissen.basis) -> Set<String> {
        Set(Wissen.auswahl(SpielLage(runde: Runde(stage: 3, round: 1), level: 5, gold: 40, hp: 55, comp: comp, serie: s), aus: basis, maximal: 60, jeThema: 60).map(\.id))
    }
    let sieg = Serie(flamme: .sieg, zahl: 4), pech = Serie(flamme: .niederlage, zahl: 3)
    soll(ids(sieg).contains("winstreak-31") && !ids(sieg).contains("serie-ende") && ids(pech).isSuperset(of: ["serie-ende", "profi-serie-hp", "vayne-serie"]) && !ids(pech).contains("winstreak-31"), "Regeln folgen der gelesenen Serie")
    soll(ids(nil).isSuperset(of: ["winstreak-31", "serie-ende"]) && ids(Serie(flamme: .niederlage, zahl: 1)).isDisjoint(with: ["winstreak-31", "serie-ende"]), "Ohne Messung bleiben alle Regeln, eine Niederlage ist noch keine Serie")
    soll(sieg.zeile.contains("Siegesserie, 4 Siege") && pech.zeile.contains("Niederlagenserie, 3 Niederlagen") && ClaudeCoach.baueSitzungsPrompt(plan: Daten.plan).contains("19. Serie"), "Coach erfährt die Serie")

    func karte(_ s: Sprache, _ breite: CGFloat, _ serie: Serie, _ schritt: String) -> some View {
        LiveFeedbackZeile(comp: comp.fuer(s), rat: LiveRat.parsen(aus: #"{"aktion":"HALTEN","schritt":"\#(schritt)","ablauf":["SPAREN 50"],"hp":74,"empfehlung":"Test"}"#, comps: Daten.plan.comps), shopTreffer: [], ocrStand: HudStand(level: 6, gold: 34, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: s, fontSkala: 1.1, verfuegbareBreite: breite, serie: serie)
            .frame(width: breite).environment(\.overlayStil, OverlayStil(deckkraft: 0.95))
    }
    speichere(VStack(alignment: .leading, spacing: 18) {
        karte(.de, 427, pech, "Serie jetzt beenden")
        karte(.en, 520, Serie(flamme: .sieg, zahl: 12), "Keep the win streak")
    }.padding(18).background(Color(red: 0.25, green: 0.36, blue: 0.38)), ordner + "/serie.png")
}
