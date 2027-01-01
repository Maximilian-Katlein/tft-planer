import Foundation

private func f(_ row: Int, _ col: Int, _ sterne: Int, _ items: [String], _ p: [(String, Double)]) -> LeserFigur {
    let erster = p.first
    return LeserFigur(unit: (erster?.1 ?? 0) >= 0.5 ? erster?.0 : nil, sterne: sterne, items: items, row: row, col: col, sicher: erster?.1 ?? 0, moeglich: p.map { UnitWert(unit: $0.0, wert: $0.1) })
}

private func bild(_ brett: [LeserFigur], _ bank: [BankFigur] = []) -> GegnerBild {
    var g = GegnerBild(phase: .planung, eigene: brett, gegner: [])
    (g.bank, g.ruhig) = (bank, true)
    return g
}

private func wer(_ b: GegnerBild, _ row: Int, _ col: Int) -> String? { b.eigene.first { $0.row == row && $0.col == col }?.unit }

func pruefeKader(_ soll: (Bool, String) -> Void) {
    let r = Runde(stage: 3, round: 2), nichts = KaderWissen(kosten: { _ in 1 }, level: 6)
    let rest = [f(0, 3, 1, [], [("amumu", 0.95)]), f(1, 1, 1, [], [("garen", 0.95)]), f(2, 5, 1, [], [("jinx", 0.95)])]
    func lies(_ k: inout Kader, _ f: [LeserFigur], _ mal: Int = 1, _ runde: Runde? = nil, _ w: KaderWissen? = nil) -> GegnerBild {
        var b = bild(rest + f)
        for _ in 0..<mal { b = k.lies(bild(rest + f), runde ?? r, w ?? nichts) }
        return b
    }

    var k = Kader()
    _ = lies(&k, [f(2, 0, 2, ["da_bluebuff"], [("kayn", 0.94)])])
    let unklar = f(2, 0, 2, ["da_bluebuff"], [("kayn", 0.3), ("olaf", 0.25)])
    soll((0..<10).allSatisfy { _ in wer(lies(&k, [unklar], 1, Runde(stage: 3, round: 3)), 2, 0) == "kayn" }, "Kader: bekannter Champion behält seinen Namen bei unklarem Bild")

    k = Kader()
    var name: String?
    for n in [1, 2, 3, 5] { name = wer(lies(&k, [f(3, 2, 1, [], [("briar", 0.35), ("olaf", 0.12), ("kayn", 0.1)])], 4, Runde(stage: 3, round: n)), 3, 2) }
    soll(name == "briar", "Kader: viele unklare Blicke ergeben einen Namen")

    k = Kader()
    for n in [1, 2] { _ = lies(&k, [f(3, 2, 1, [], [("camille", 0.9)])], 4, Runde(stage: 3, round: n)) }
    soll(wer(lies(&k, [f(3, 2, 1, [], [("katarina", 0.55), ("camille", 0.3)])]), 3, 2) == "camille", "Kader: ein falscher Blick benennt nicht um")

    k = Kader()
    for n in [1, 2] { _ = lies(&k, [f(3, 2, 1, [], [("lillia", 0.95)])], 6, Runde(stage: 3, round: n)) }
    let getauscht = lies(&k, [f(3, 2, 1, [], [("neeko", 0.85), ("lillia", 0.02)]), f(3, 6, 1, [], [("lillia", 0.4), ("yunara", 0.3)])])
    soll(wer(getauscht, 3, 2) == "neeko" && wer(getauscht, 3, 6) == "lillia", "Kader: klar anderer Champion am selben Platz ist neu")

    k = Kader()
    _ = lies(&k, [f(2, 0, 2, ["da_bluebuff", "da_warmogsarmor"], [("kayn", 0.9)])], 3)
    soll(wer(lies(&k, [f(3, 6, 2, ["da_bluebuff", "da_warmogsarmor"], [("kayn", 0.3), ("olaf", 0.28)])]), 3, 6) == "kayn", "Kader: Name zieht mit auf das neue Feld")

    k = Kader()
    _ = lies(&k, [f(2, 0, 1, [], [("kayn", 0.9)])], 3)
    let gleich = wer(lies(&k, []), 2, 0)
    soll(gleich == "kayn" && wer(lies(&k, [], 8), 2, 0) == nil, "Kader: verdeckter Champion bleibt kurz und geht dann")

    k = Kader()
    _ = lies(&k, [f(2, 0, 1, [], [("kayn", 0.9)])], 3)
    var voll = nichts
    voll.level = 3
    soll(wer(lies(&k, [], 1, nil, voll), 2, 0) == nil, "Kader: bei vollem Brett kommt niemand dazu")

    var gekauft = nichts
    gekauft.kopien = ["olaf": 1]
    let beide = [f(3, 2, 1, [], [("briar", 0.3), ("olaf", 0.3)])]
    k = Kader()
    let ohne = wer(lies(&k, beide), 3, 2)
    k = Kader()
    soll(ohne == nil && wer(lies(&k, beide, 1, nil, gekauft), 3, 2) == "olaf", "Kader: der Kauf entscheidet bei unklarem Bild")

    k = Kader()
    for n in [1, 2] { _ = lies(&k, [f(3, 3, 1, [], [("kayn", 0.95)])], 5, Runde(stage: 3, round: n)) }
    var gesagt = f(3, 3, 1, [], [("kayn", 0.95)])
    (gesagt.unit, gesagt.sicher) = ("yone", Kader.gewiss)
    let sofort = wer(lies(&k, [gesagt]), 3, 3)
    soll(sofort == "yone" && wer(lies(&k, []), 3, 3) == "yone", "Kader: der Rechtsklick gilt vor allem Gesehenen")

    k = Kader()
    _ = lies(&k, [], 3)
    _ = k.lies(bild([f(3, 0, 2, [], [("ahri", 0.95)]), f(3, 1, 2, [], [("zoe", 0.95)]), f(0, 0, 2, [], [("sett", 0.95)]), f(0, 6, 1, [], [("bard", 0.95)])]), r, nichts)
    soll(wer(k.lies(bild([f(0, 3, 1, [], [("amumu", 0.3), ("zac", 0.3)]), rest[1], rest[2]]), r, nichts), 0, 3) == "amumu", "Kader: fremdes Brett ändert das Gedächtnis nicht")

    k = Kader()
    let ohneListe = k.lies(bild([LeserFigur(unit: "zoe", sterne: 2, row: 3, col: 2, sicher: 0.8), LeserFigur(unit: "taric", sterne: 1, row: 0, col: 3, sicher: 0.97)], [BankFigur(unit: "jinx", sterne: 1, platz: 4, sicher: 0.7)]), r, nichts)
    soll(ohneListe.eigene.map(\.unit) == ["zoe", "taric"] && ohneListe.bank[0].unit == "jinx", "Kader: ein Name ohne Kandidatenliste zählt")
}

func pruefePlatzierung(_ soll: (Bool, String) -> Void) {
    let lehre = Zuglehre.buch
    func h(_ r: Int, _ c: Int) -> Hexfeld { Hexfeld(row: r, col: c) }
    func u(_ n: String, _ rolle: String, _ carry: Bool = false, _ gargoyle: Bool = false, _ feld: [Int]? = nil, _ von: Hexfeld? = nil) -> PlatzUnit { PlatzUnit(unit: n, rolle: rolle, carry: carry, gargoyle: gargoyle, feld: feld, von: von) }
    func vier(_ o: [Hexfeld?] = [nil, nil, nil, nil]) -> [PlatzUnit] { [u("a", "tank", false, false, nil, o[0]), u("b", "tank", false, false, nil, o[1]), u("c", "schuss", true, false, nil, o[2]), u("d", "schuss", false, false, nil, o[3])] }
    func ordne(_ units: [PlatzUnit], _ plan: [String: Hexfeld], _ zuege: Int, _ frei: Set<Hexfeld> = []) -> [Hexfeld] { Platzierung.ordne(units, frei, plan, zuege, lehre) }
    let plan = ["a": h(0, 2), "b": h(0, 3), "c": h(3, 0), "d": h(3, 1)], wie = [h(0, 2), h(0, 3), h(3, 0), h(3, 1)], spiegel = [h(0, 4), h(0, 3), h(3, 6), h(3, 5)]
    let neu = ordne(vier(), plan, 2)
    soll(neu == wie || neu == spiegel, "Aufstellung wie im Plan: \(neu)")
    soll(ordne(vier(spiegel), plan, 2) == spiegel && ordne(vier([h(0, 4), h(0, 3), nil, h(3, 5)]), plan, 2)[2] == h(3, 6), "Gespiegelter Plan zählt gleich")
    let steht = [h(3, 2), h(3, 3), h(0, 0), h(0, 1)]
    soll(zip(ordne(vier(steht), plan, 2), steht).filter { $0 != $1 }.count == 2 && ordne(vier(steht), plan, 0) == steht, "Höchstens zwei Umstellungen")
    let o = ordne([u("x", "schuss", true), u("t", "tank"), u("s", "tank"), u("y", "magie"), u("z", "nahad")], [:], 2, [h(0, 3)])
    soll(Set(o).count == 5 && !o.contains(h(0, 3)) && o[0].row >= 2 && o[1].row == 0 && o[2].row == 0 && abs(Platzierung.mitte(o[1]) - Platzierung.mitte(o[2])) <= 2, "Tanks decken den Carry: \(o)")
    let g = ordne([u("a", "tank", false, true), u("b", "tank"), u("c", "schuss", true), u("d", "schuss")], plan, 3)
    soll(g[0].row == 0 && g.dropFirst().allSatisfy { $0.row > 0 }, "Gargoyle steht allein vorn: \(g)")
    var richtig = 0, alle = 0
    for comp in Daten.plan.comps {
        guard let auf = comp.aufstellung, auf.count >= 7 else { continue }
        var layout: [String: Hexfeld] = [:], reihe: [PlatzUnit] = []
        for s in auf where layout[s.bild] == nil {
            layout[s.bild] = h(s.row, s.col)
            reihe.append(u(s.bild, BrettPlaner.rolle(s.bild), s.rolle == "carry", false, lehre.feld(s.bild, "ohne")))
        }
        let orte = ordne(reihe, layout, 0)
        richtig += zip(reihe, orte).filter { ($1.row >= 2) == (layout[$0.unit]!.row >= 2) }.count
        alle += reihe.count
    }
    soll(alle > 100 && Double(richtig) >= 0.97 * Double(alle), "Vorn und hinten wie in den Guides: \(richtig) von \(alle)")
}

@MainActor func pruefeBauart(_ soll: (Bool, String) -> Void) {
    let alle = Daten.plan.comps, ap = ["da_jeweledgauntlet", "da_rabadonsdeathcap"]
    func neben(_ c: Comp) -> Bool { c.items.contains { ["magie", "nahap"].contains(BrettPlaner.rolle($0.unit.bild)) } }
    soll(alle.contains { Bauart.art($0) < 0 } && alle.contains { Bauart.art($0) > 0 } && alle.allSatisfy { Bauart.gegen(ap, $0) == (Bauart.art($0) < 0 ? (neben($0) ? 1 : 2) : 0) }, "Zwei gebaute AP-Items sprechen gegen AD-Comps")
    let neutral = ["da_gargoylestoneplate", "da_warmogsarmor", "da_spearofshojin", "da_guinsoosrageblade", "da_handofjustice", "da_bluebuff", "da_strikersflail"]
    soll(alle.allSatisfy { Bauart.gegen(neutral, $0) == 0 }, "Tank-Items und Items für beide sperren keine Comp")
    let ad = alle.first { Bauart.art($0) < 0 && !neben($0) }!
    soll(Bauart.gegen(["da_voidstaff", "da_voidstaff"], ad) == 2 && Bauart.gegen(["da_voidstaff", "da_voidstaff", "da_infinityedge"], ad) == 1 && Bauart.gegen(["da_voidstaff", "da_infinityedge"], ad) == 0, "Passende Items wiegen falsche auf")
    let stand = EigenerStand(runde: Runde(stage: 3, round: 2), brett: [LeserFigur(unit: "ahri", sterne: 2, items: ["da_voidstaff", "da_rabadonsdeathcap"], row: 3, col: 0, sicher: 1)],
                             bank: [BankFigur(unit: "zoe", sterne: 1, items: ["da_voidstaff"], platz: 1, sicher: 1)], frei: nil)
    let gebaut = Bauart.gebaut(["da_voidstaff"], stand).sorted()
    soll(gebaut == ["da_rabadonsdeathcap", "da_voidstaff", "da_voidstaff"], "Gebaute Items zählen einmal: \(gebaut)")
    let ahri = alle.firstIndex { Bauart.art($0) > 0 }!, viele = ap + ["da_voidstaff", "da_voidstaff"], ziel = Bauart.gesperrt(viele, alle, aktuell: ahri)[0]
    let json = #"{"aktion":"PIVOT","empfehlung":"x","pivot":{"empfohlen":true,"comp":"\#(alle[ziel].name)","grund":""}}"#
    let rat = LiveRat.parsen(aus: json, comps: alle)
    let neu = rat.map { Bauart.ohneWiderspruch($0, viele, alle, aktuell: ahri, .de) }
    soll(rat?.pivotCompIndex == ziel && neu?.pivot.empfohlen == false && neu?.pivotCompIndex == nil && neu?.empfehlung.contains("Jeweled Gauntlet") == true, "Pivot gegen gebaute Items wird angehalten")
}
