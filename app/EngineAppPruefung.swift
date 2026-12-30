import CryptoKit
import SwiftUI

private let hauptSumme = "388830 0fc4dedc85a8b80f475d3f5c76503b019fc4a0a3b48bbeb1f3ba197e8dae2027"

@MainActor private func promptSumme() -> String {
    var t = ""
    for s in [Sprache.de, .en] {
        for r in [Rang.ohne, .diamant] {
            t += ClaudeCoach.baueSystemPrompt(plan: Daten.standardPlan, sprache: s, rang: r)
            for stil in [CoachStil.normal, .sologesang] { t += ClaudeCoach.baueSitzungsPrompt(plan: Daten.standardPlan, sprache: s, rang: r, stil: stil) }
        }
    }
    t += ItemSperre.block(Daten.standardPlan.comps)
    t += Freischalt.block(alleFuer: Daten.standardPlan.patch)
    t = t.replacingOccurrences(of: "\r\n", with: "\n")
    return "\(t.utf8.count) " + SHA256.hash(data: Data(t.utf8)).map { String(format: "%02x", $0) }.joined()
}

private struct Ablaeufe: Decodable {
    struct Schritt: Decodable {
        let lage: EngineFaelleDatei.Lage
        let bonus: [String: Double]?
        let fest: String?
    }
    struct Folge: Decodable {
        let name: String
        let start: String?
        let schritte: [Schritt]

        var anfragen: [EngineAnfrage] { schritte.map { EngineAnfrage(lage: $0.lage.wert, bonus: $0.bonus ?? [:], fest: $0.fest, hp: 70) } }
    }
    let verlaeufe: [Folge]

    static func lade() -> [Folge] {
        (try? JSONDecoder().decode(Ablaeufe.self, from: Data(contentsOf: URL(filePath: "../windows/TFTPlaner.Tests/engineverlauf.json"))))?.verlaeufe ?? []
    }
}

private struct Rechenfall {
    let ort: String
    let stand: EngineStand
    let kontext: EngineKontext

    var rat: LiveRat { stand.rat(kontext)! }
}

@MainActor private func faelle(_ engine: Engine, _ texte: EngineTexte, _ sprache: Sprache) -> [Rechenfall] {
    let comps = Daten.plan.comps
    return Ablaeufe.lade().flatMap { folge -> [Rechenfall] in
        var verlauf = EngineVerlauf(engine: engine, start: folge.start), stand = EngineStand()
        return folge.anfragen.enumerated().map { n, a in
            _ = stand.setze(EngineErgebnis(anfrage: a, rat: verlauf.neu(a.lage, bonus: a.bonus, fest: a.fest), stand: n), fest: a.fest != nil)
            let index = comps.firstIndex { $0.quelle == stand.rechnung!.comp } ?? 0
            return Rechenfall(ort: "\(folge.name)[\(n)]", stand: stand, kontext: EngineKontext(comps: comps, texte: texte, sprache: sprache, compIndex: index, fest: a.fest != nil))
        }
    }
}

private func stand(_ gold: Int?, _ shop: [String] = [], level: Int = 6) -> HudStand {
    HudStand(level: level, gold: gold, shopNamen: [], shopAlle: shop)
}

@MainActor func pruefeEngineApp(_ soll: (Bool, String) -> Void, _ engine: Engine, _ texte: EngineTexte) {
    let vorher = Daten.plan
    defer { Daten.waehle(.normal) }
    pruefePrompts(soll, vorher)
    pruefePlanwahl(soll)
    Daten.waehle(.engine)
    soll(Daten.plan.comps.count == 50 && Daten.alterPlan.comps == vorher.comps && Daten.plan(fuer: .sologesang).comps == vorher.comps, "Engine: eigener Plan mit 50 Comps, der alte bleibt für die anderen Coaches")
    let de = faelle(engine, texte, .de), en = faelle(engine, texte, .en)
    soll(de.count >= 378, "Engine App: Abläufe geladen")
    guard let beispiel = de.first(where: { $0.stand.lage!.runde.stage >= 3 && $0.stand.lage!.shop.contains { $0 != nil } }) else { return soll(false, "Engine App: Beispiel") }
    pruefeKi(soll, beispiel)
    pruefeTexte(soll, de + en, texte)
    pruefePlaner(soll)
    pruefeRechner(soll, engine, texte)
    pruefeLagebau(soll, engine)
    pruefeLesen(soll)
    pruefeNachbessern(soll, engine, beispiel)
    Daten.waehle(.normal)
    soll(Daten.plan.comps == vorher.comps && promptSumme() == hauptSumme, "Engine: nach dem Zurückschalten alter Plan und alte Prompts")
    pruefeApp(soll)
}

@MainActor private func pruefePrompts(_ soll: (Bool, String) -> Void, _ vorher: Plan) {
    let jetzt = promptSumme()
    soll(jetzt == hauptSumme, "Prompts von Normal und Sologesang Byte für Byte wie main (\(jetzt.prefix(24)))")
    Daten.waehle(.engine)
    soll(promptSumme() == hauptSumme && Daten.alterPlan.comps == vorher.comps, "Prompts auch bei aktivem Engine-Plan unverändert")
    Daten.waehle(.normal)
}

@MainActor private func pruefePlanwahl(_ soll: (Bool, String) -> Void) {
    let name = "engine-pruefung-planwahl"
    let d = UserDefaults(suiteName: name)!
    defer { d.removePersistentDomain(forName: name) }
    d.removePersistentDomain(forName: name)
    let alt = Daten.plan(fuer: .normal), alle = Daten.plan(fuer: .engine)
    let fremd = alle.comps.first { c in !alt.comps.contains { $0.quelle == c.quelle } }!
    let bisher = alt.comps[min(5, alt.comps.count - 1)]

    d.set(2, forKey: "comp")
    d.set(fremd.quelle, forKey: "engineComp")
    let hin = Planwahl.umschalten(d, bisher: bisher, neu: alle, engine: true)
    soll(alle.comps[hin].quelle == bisher.quelle && d.string(forKey: "engineComp") == fremd.quelle, "Umschalten: gleiche Comp, gespeicherter Index bleibt")
    soll(Planwahl.umschalten(d, bisher: fremd, neu: alt, engine: false) == 2 && d.integer(forKey: "comp") == 2, "Umschalten: fehlende Comp fällt auf den gespeicherten Index")

    d.set(0, forKey: "comp")
    Planwahl.merkeWechsel(d, engine: false, Wechsel(anfang: 0, von: 0, zu: 4, runde: "3-2", zeit: Date()))
    soll(Planwahl.umschalten(d, bisher: fremd, neu: alt, engine: false) == 4 && d.integer(forKey: "comp") == 4 && d.data(forKey: "wechsel") == nil, "Umschalten: Ziel eines alten Wechsels bleibt erhalten")

    soll(Planwahl.anfang(d, alle, uebernommen: bisher.quelle) == bisher.quelle && Planwahl.anfang(d, alle, uebernommen: nil) == fremd.quelle && Planwahl.anfang(d, alle, uebernommen: "gibt-es-nicht") == fremd.quelle, "Start-Comp: übernommene, sonst gespeicherte")
    d.removeObject(forKey: "engineComp")
    soll(Planwahl.anfang(d, alle, uebernommen: nil) == nil, "Start-Comp: ohne Gespeichertes leer")

    d.removePersistentDomain(forName: name)
    d.set(2, forKey: "comp")
    Planwahl.merke(d, alle, engine: true, index: 41)
    Planwahl.merkeWechsel(d, engine: true, Wechsel(anfang: 3, von: 3, zu: 41, runde: "4-1", zeit: Date()))
    let mit = Planwahl.lade(d, alle, engine: true), ohne = Planwahl.lade(d, alt, engine: false)
    soll(mit.index == 41 && mit.wechsel?.zu == 41 && ohne.index == 2 && ohne.wechsel == nil, "Neustart: gespeicherter Index je Coach")
    let umsortiert = Plan(patch: alle.patch, stand: alle.stand, comps: Array(alle.comps.reversed()), quelle: alle.quelle)
    let neu = Planwahl.lade(d, umsortiert, engine: true)
    soll(umsortiert.comps[neu.index].quelle == alle.comps[41].quelle && neu.wechsel == nil, "Neustart: Engine findet die Comp auch nach neuer Reihenfolge")
    d.removePersistentDomain(forName: name)
    d.set(4, forKey: "comp")
    let frueher = Planwahl.lade(d, alt, engine: false), frisch = Planwahl.lade(d, alle, engine: true)
    soll(frueher.index == 4 && frueher.wechsel == nil && frisch.index == 0 && frisch.wechsel == nil, "Neustart: alte Einstellungen landen wie bisher, Engine beginnt vorn")
}

@MainActor private func pruefeKi(_ soll: (Bool, String) -> Void, _ f: Rechenfall) {
    let antwort = """
    {"aktion":"PIVOT","kaufen":["Ahri","Zed"],"schritt":"Alles verkaufen","ablauf":["ROLLEN 0"],"empfehlung":"Mach etwas anderes","runde":"6-6","level":9,"gold":99,
     "pivot":{"empfohlen":true,"comp":"Andere","grund":"weil"},"start":{"tempo":"stark"},"hp":41,"traeger":["Vayne 90"],"fehlt":["Zed"],"items":"Bogen aufheben","board":"Zac vorne",
     "bank":["Olaf 85",null],"verkaufen":[{"platz":1,"unit":"Olaf","grund":"raus"}]}
    """
    guard let ki = EngineKi.lies(antwort, comps: Daten.plan.comps, dauerMs: 1200) else { return soll(false, "KI-Antwort lesbar") }
    var stand = f.stand
    let vorher = stand.rat(f.kontext)!
    stand.details(ki, runde: stand.lage!.runde, comp: stand.rechnung!.comp)
    let nachher = stand.rat(f.kontext)!
    soll(vorher.aktion == nachher.aktion && vorher.kaufen == nachher.kaufen && vorher.schritt == nachher.schritt && vorher.ablauf == nachher.ablauf && vorher.empfehlung == nachher.empfehlung && vorher.pivot == nachher.pivot && vorher.rechnung == nachher.rechnung && (vorher.runde, vorher.level, vorher.gold) == (nachher.runde, nachher.level, nachher.gold), "KI mit anderem Wunsch ändert die Entscheidung nicht")
    soll(nachher.itemsTipp == "Bogen aufheben" && nachher.fehlt == ["Zed"] && nachher.verkaufen.count == 1 && nachher.traeger.count == 1 && nachher.boardTipp == "Zac vorne", "KI ergänzt nur Details")
    soll(EngineKi.lies(#"{"aktion":"ROLLEN","empfehlung":"x","kaufen":["Ahri"]}"#, comps: Daten.plan.comps) == nil && EngineKi.lies("kein JSON", comps: Daten.plan.comps) == nil, "KI-Antwort ohne Details zählt nicht")

    var kaputt = f.stand
    kaputt.gescheitert("Zeitüberschreitung")
    soll(kaputt.rat(f.kontext) == f.stand.rat(f.kontext) && kaputt.fehler == "Zeitüberschreitung", "KI-Fehler lässt den Rat stehen")

    for s in [Sprache.de, .en] {
        let p = EngineKi.sitzungsPrompt(patch: Daten.plan.patch, sprache: s, items: ItemSperre.block(Daten.plan.comps))
        print("Engine-Prompt \(s): \(p.count) Zeichen")
        soll(!p.contains("\"aktion\"") && !p.contains("\"pivot\"") && !p.contains("\"hp\"") && !p.contains("HP,") && p.contains("\"traeger\"") && !p.contains(Daten.plan.comps[10].name), "Engine-Prompt \(s) ohne Comp-Liste und Entscheidung")
    }
    let rat = f.rat
    soll(EngineKi.vorgabe(rat).contains { $0.hasPrefix("Zug: ") } && EngineKi.vorgabe(nil).count == 1, "KI bekommt die Vorgabe")
    let schutz = EngineKi.schutz(rat, phase: 0, runde: Runde(stage: 3, round: 1), comps: Daten.plan.comps, compIndex: f.kontext.compIndex, gekauftRunde: ["gekauft"], gesperrt: [], brett: nil)
    soll(schutz.contains("gekauft") && rat.rechnung!.kaeufe.allSatisfy { schutz.contains($0.unit.bild) } && rat.rechnung!.richtungen.allSatisfy { schutz.isSuperset(of: Daten.plan.comps[$0.index].behalten(ab: 0)) }, "Verkaufsschutz deckt Käufe und Richtungen")
}

@MainActor private func pruefeTexte(_ soll: (Bool, String) -> Void, _ alle: [Rechenfall], _ texte: EngineTexte) {
    var fehler: [String] = [], zuege = Set<String>(), marker = Set<String>(), kampf = 0
    let offen = /\{[^}]*\}|[–—]/
    for f in alle {
        let r = f.stand.rechnung!, rat = f.rat, a = rat.rechnung!, s = f.kontext.sprache
        zuege.insert(r.zug.rawValue)
        for m in r.marker {
            marker.insert(m.id)
            let satz = texte.satz(m, s) ?? ""
            if satz.isEmpty || satz.contains(offen) { fehler.append("\(f.ort) Satz \(m.id)") }
        }
        let alleTexte = a.gruende + [a.titel, a.beleg, rat.schritt, rat.empfehlung, rat.pivot.grund].compactMap { $0 } + a.kaeufe.compactMap(\.zusatz) + a.richtungen.map(\.name) + [Bildsprache.notiz(rat)] + Bildsprache.lies(rat.ablauf, engine: true).map { $0.text(s) }
        if alleTexte.contains(where: { $0.contains(offen) }) { fehler.append("\(f.ort) Platzhalter oder Strich") }
        if a.gruende.count > 2 || rat.kaufen.count > 3 || !(1...3).contains(a.richtungen.count) { fehler.append("\(f.ort) Anzahl") }
        let erlaubt: [String] = switch r.zug { case .sparen: ["SPAREN"]; case .rollen: ["ROLLEN"]; case .levelRollen: ["LEVEL", "ROLLEN"]; default: ["LEVEL"] }
        for m in EngineRat.passende(r, wechsel: rat.pivot.empfohlen) where !(erlaubt.contains(m.richtung) || m.richtung == "WECHSELN" || m.id == "richtung_klar" || m.id == "carry_da") { fehler.append("\(f.ort) Marker \(m.id) widerspricht \(r.zug.rawValue)") }
        if Bildsprache.lies(rat.ablauf, engine: true).count != rat.ablauf.count { fehler.append("\(f.ort) Ablauf \(rat.ablauf)") }
        let aktion: LiveAktion = switch r.zug { case .level, .levelRollen, .xpTeil: .leveln; case .rollen: .rollen; case .sparen: rat.kaufen.isEmpty ? .halten : .kaufen }
        if rat.aktion != aktion { fehler.append("\(f.ort) Aktion") }
        if let xp = rat.ablauf.first(where: { $0.hasPrefix("XP ") }), AblaufSchritt(xp) != nil || AblaufSchritt(xp, engine: true)?.art != .xp { fehler.append("\(f.ort) XP nur mit Engine") }
        for k in a.kaeufe {
            if k.zusatz == "nach dem Leveln" || k.zusatz == "after leveling" { fehler.append("\(f.ort) nach dem Leveln") }
            if k.zusatz == "nach dem Kampf" || k.zusatz == "after the fight" {
                kampf += 1
                if r.zug != .sparen || k.unit.kosten != f.stand.lage!.gold + 1 || k.jetzt { fehler.append("\(f.ort) nach dem Kampf") }
            }
        }
        if r.zug == .sparen, let ziel = rat.ablauf.last.flatMap({ $0.split(separator: " ").last }).flatMap({ Int($0) }), !(10...85).contains(ziel) { fehler.append("\(f.ort) Sparziel \(ziel)") }
    }
    print("Engine App: \(alle.count) Räte, Züge \(zuege.sorted().joined(separator: ",")), \(marker.count) Marker, nach dem Kampf \(kampf)")
    soll(fehler.isEmpty, "Alle Züge und Marker in beiden Sprachen sauber \(fehler.prefix(5))")
    soll(zuege.isSuperset(of: ["SPAREN", "LEVEL", "ROLLEN"]), "Alle Grundzüge kommen vor")
}

@MainActor private func pruefePlaner(_ soll: (Bool, String) -> Void) {
    let plan = Daten.plan
    let lage = ItemLage(traeger: [], lager: Array(ItemBuch.alle.filter { $0.art == .komponente }.prefix(4).map(\.bild)))
    let runde = Runde(stage: 3, round: 2)
    var ok = true
    for comp in plan.comps {
        let units = Array(comp.behalten(ab: 0).sorted().prefix(4))
        let kopien = Dictionary(uniqueKeysWithValues: units.map { ($0, 1) })
        for phase in comp.phasen.indices {
            for level in [4, 6, 8, 9] {
                _ = BrettPlaner.lage(BrettFrage(comp: comp, phaseIndex: phase, runde: runde, level: level, gold: 30, bestand: BrettPlaner.bestand(lage, kopien: kopien), figuren: [1, 1, 2], shop: units, gesehen: Set(units), items: lage, serie: nil))
                ok = ok && !comp.zielZeilen(level: level, phaseIndex: phase, fehlt: []).isEmpty
                _ = Freischalt.offen(comp, phaseIndex: phase, level: level, runde: runde, da: Set(units), gekauft: Set(units))
            }
            _ = ItemPlaner.rat(comp: comp, phaseIndex: phase, lage: lage)
            _ = comp.aktuelleAufstellung(phaseIndex: phase)
            ok = ok && !comp.behalten(ab: phase).isEmpty
        }
        _ = comp.index(fuer: runde)
        let kern = Rivalen.kern(comp)
        _ = Rivalen.warnung([Sichtung(gegner: "Gegner", runde: runde, units: kern.map { GeseheneUnit(unit: $0.bild, gegner: true, sterne: 2, sicher: 90) })], comp: comp, runde: runde, gold: 30)
        ok = ok && !comp.fuer(.en).name.isEmpty && !comp.items.isEmpty
    }
    soll(plan.comps.count == 50 && ok, "Alle 50 Comps laufen durch Brett, Items, Zielboard, Rivalen und Freischaltung")
    let liste = CompListe.engine(plan, rang: .ohne, suche: "")
    let stufen = liste.map { i in CompListe.stufe(plan.comps[i]).flatMap { ["S", "A", "B", "C", "X"].firstIndex(of: $0) } ?? 5 }
    soll(Set(liste).count == 50 && stufen == stufen.sorted(), "Comp-Liste sortiert nach Stufe")
    let eine = plan.comps[liste[7]].name
    soll(CompListe.engine(plan, rang: .diamant, suche: " " + eine.uppercased() + " ").contains(liste[7]) && CompListe.engine(plan, rang: .ohne, suche: "gibt es nicht").isEmpty, "Comp-Liste durchsuchbar")
}

@MainActor private func warte(_ bedingung: () -> Bool) {
    let ende = Date().addingTimeInterval(5)
    while !bedingung() && Date() < ende { RunLoop.main.run(until: Date().addingTimeInterval(0.001)) }
}

@MainActor private func pruefeRechner(_ soll: (Bool, String) -> Void, _ engine: Engine, _ texte: EngineTexte) {
    let folgen = Ablaeufe.lade()
    var zeiten: [Double] = []
    for folge in folgen {
        var verlauf = EngineVerlauf(engine: engine, start: folge.start), stand = EngineStand()
        for a in folge.anfragen {
            let start = Date()
            let bonus = EngineLagebau.bonus([], Daten.plan.comps)
            _ = stand.setze(EngineErgebnis(anfrage: a, rat: verlauf.neu(a.lage, bonus: bonus.isEmpty ? a.bonus : bonus, fest: a.fest), stand: 0), fest: a.fest != nil)
            _ = stand.rat(EngineKontext(comps: Daten.plan.comps, texte: texte, sprache: .de, compIndex: 0, fest: a.fest != nil))
            zeiten.append(-start.timeIntervalSinceNow * 1000)
        }
    }
    zeiten.sort()
    print(String(format: "Engine App: Auslöser bis Rat ohne Sammelfenster Median %.2fms, größte %.2fms", zeiten[zeiten.count / 2], zeiten.last!))
    soll(zeiten.last! < 50, "Vom Auslöser bis zum Rat unter 50 ms")

    let anfragen = folgen[0].anfragen
    func mit(_ gold: Int) -> EngineAnfrage {
        var l = anfragen[0].lage
        l.gold = gold
        return EngineAnfrage(lage: l, bonus: [:], fest: nil, hp: 70)
    }
    var raus: [EngineErgebnis] = [], mitFenster: [Double] = []
    let rechner = EngineRechner(engine)
    for i in 0..<10 {
        let start = Date()
        rechner.rechne(mit(10 + i)) { raus.append($0) }
        warte { raus.count == i + 1 }
        mitFenster.append(-start.timeIntervalSinceNow * 1000)
    }
    mitFenster.sort()
    print(String(format: "Engine App: Auslöser bis Rat mit 80ms Sammelfenster Median %.1fms, größte %.1fms", mitFenster[5], mitFenster.last!))
    raus = []
    rechner.vergiss()
    for gold in 1...5 { rechner.rechne(mit(gold)) { raus.append($0) } }
    warte { !raus.isEmpty }
    RunLoop.main.run(until: Date().addingTimeInterval(0.2))
    soll(raus.count == 1 && raus.first?.anfrage.lage.gold == 5 && rechner.aktuell(raus.first?.stand ?? -1), "Der Rechner sammelt Auslöser")
    rechner.rechne(mit(5)) { raus.append($0) }
    rechner.rechne(mit(6)) { raus.append($0) }
    rechner.vergiss()
    RunLoop.main.run(until: Date().addingTimeInterval(0.25))
    soll(raus.count == 1 && !rechner.aktuell(raus[0].stand), "Gleiche Anfrage rechnet nicht neu, Veraltetes wird verworfen")
}

@MainActor private func pruefeLagebau(_ soll: (Bool, String) -> Void, _ engine: Engine) {
    let comp = Daten.plan.comps[0], runde = Runde(stage: 3, round: 2)
    let champion = comp.items[0].unit
    var eingabe = EngineEingabe(runde: runde, hud: HudStand(level: 6, gold: 30, shopNamen: [], shopAlle: [champion.name, "akali"], xp: 4), hp: nil, serie: 2,
                                brett: BrettKenntnis(units: ["ahri": 0.9, "zed": 0.2], beste: [], anteil: 1, traits: [TraitStand(name: "Arcanist", aktiv: true, zahl: 2)], mehr: false, ganz: true, runde: Runde(stage: 2, round: 7)),
                                kopien: [champion.name: 2], gesehen: [champion.name: 3], items: nil, figuren: FigurenStand(sterne: [1, 1, 1, 1, 2], runde: runde))
    var merker = XpGedaechtnis()
    let s: (String) -> String = { EngineLagebau.schluessel($0, engine, comp) }
    guard let lage = EngineLagebau.baue(eingabe, engine, merker: &merker, schluessel: s) else { return soll(false, "Engine-Lage") }
    soll(lage.hp == engine.lageTabelle(runde)?.hp[1] && lage.brett.keys.sorted() == ["ahri"] && lage.traits == ["Arcanist": 2] && lage.figuren == 5 && lage.xp == 4, "Lage: HP-Ersatzwert, Brettschwelle, Traits, Figuren, XP")
    soll(lage.kopien == lage.stueck && lage.kopien.values.first == 2 && lage.shop.compactMap { $0 }.count == 2 && lage.shop.count == 5, "Lage: Kopien und Shopplätze")
    eingabe.hp = 41
    eingabe.brett = BrettKenntnis(units: ["ahri": 0.9], beste: [], anteil: 1, traits: [], mehr: false, ganz: true, runde: Runde(stage: 2, round: 1))
    eingabe.figuren = FigurenStand(sterne: [1, 1], runde: runde)
    let alt = EngineLagebau.baue(eingabe, engine, merker: &merker, schluessel: s)
    soll(alt?.hp == 41 && alt?.brett.isEmpty == true && alt?.figuren == nil, "Lage: eigene HP, altes Brett und zu wenige Figuren zählen nicht")
    eingabe.hud = HudStand(level: nil, gold: 30, shopNamen: [])
    soll(EngineLagebau.baue(eingabe, engine, merker: &merker, schluessel: s) == nil, "Ohne Level keine Lage")
    eingabe.hud = HudStand(level: 6, gold: nil, shopNamen: [])
    soll(EngineLagebau.baue(eingabe, engine, merker: &merker, schluessel: s) == nil, "Ohne Gold keine Lage")
    eingabe.hud = HudStand(level: 6, gold: 3, shopNamen: [])
    eingabe.runde = nil
    soll(EngineLagebau.baue(eingabe, engine, merker: &merker, schluessel: s) == nil && engine.buch.kosten(s("akali")) > 0, "Ohne Runde keine Lage, akali findet seinen Schlüssel")

    let normal = Daten.plan.comps
    let gewaehlt = StrategieBasis.basis.augments.first { a in normal.contains { AugmentPlaner.zug(a, $0) != 0 } }
    if let gewaehlt {
        let sicher: [String: Double] = EngineLagebau.bonus([GewaehltesAugment(runde: "2-1", info: gewaehlt, sicher: true)], normal)
        let unsicher: [String: Double] = EngineLagebau.bonus([GewaehltesAugment(runde: "2-1", info: gewaehlt, sicher: false)], normal)
        let werte: Set<Double> = Set(sicher.values)
        soll(!sicher.isEmpty && werte.isSubset(of: [-1.0, 0.6]) && unsicher.isEmpty, "Augment-Bonus nur bei sicherer Erkennung")
    } else {
        soll(false, "Augment mit Wirkung gefunden")
    }
}

@MainActor private func pruefeLesen(_ soll: (Bool, String) -> Void) {
    var einkauf = Einkauf()
    einkauf.neu(["ahri", "zed", "olaf"])
    einkauf.neu(["ahri", "zed", "olaf"])
    einkauf.neu(["ahri", "olaf"])
    einkauf.neu(["ahri", "olaf", "zed"])
    let nachKauf = einkauf.gesehenZahl
    einkauf.neu(["ahri", "jax"])
    soll(nachKauf == ["ahri": 1, "zed": 1, "olaf": 1] && einkauf.gesehenZahl["ahri"] == 2 && einkauf.gesehenZahl["jax"] == 1, "Shopkarten zählen je Auftauchen einmal")

    let x = { (platz: Int) in ((486 + 201 * (Double(platz) + 0.5)) / 1920 - 0.08) / 0.84 }
    let woerter = [HudZeile(text: "Ahri", x: (x(0) - 0.19) / 0.66), HudZeile(text: "Olaf", x: (x(3) - 0.19) / 0.66)]
    let plaetze = ShopAbgleich.plaetze(woerter, breite: 1920 * 0.84, hoehe: 1080 * 0.26)
    soll(plaetze == ["ahri", nil, nil, "olaf", nil], "Shopplätze aus den Wortpositionen \(plaetze)")

    let xp: [(String, Int, Int?)] = [("10160", 7, 10), ("2/34", 6, 4), ("2/6", 3, 2), ("216", 3, 2), ("36/68", 8, 36), ("59/60", 8, 67), ("216", 8, nil)]
    for (text, level, erwartet) in xp {
        let l = ShopAbgleich.leiste([HudZeile(text: "Lvl. \(level)", x: 0.1), HudZeile(text: text, x: 0.2)])
        soll(l.level == level && l.xp == erwartet, "XP \(text) auf Level \(level): \(l.xp.map(String.init) ?? "-")")
    }

    var merker = XpGedaechtnis()
    let a = merker.stand(level: 6, gelesen: nil, runde: Runde(stage: 3, round: 1))
    let b = merker.stand(level: 6, gelesen: 10, runde: Runde(stage: 3, round: 2))
    let c = merker.stand(level: 6, gelesen: nil, runde: Runde(stage: 3, round: 5))
    let d = merker.stand(level: 7, gelesen: nil, runde: Runde(stage: 4, round: 1))
    let e = merker.stand(level: 7, gelesen: nil, runde: Runde(stage: 4, round: 3))
    soll([a, b, c, d, e] == [18, 10, 16, 0, 4] && merker.stand(level: 10, gelesen: nil, runde: Runde(stage: 6, round: 1)) == nil, "XP-Gedächtnis \([a, b, c, d, e])")

    func hp(_ text: String, x: Double = 938, y: Double = 184) -> Int? { HpLeser.deute([HudZeile(text: text, x: x, y: y)]) }
    soll(hp("72") == 72 && hp("*72*") == 72 && hp("100") == 100 && hp("0", y: 184 + 75.6 * 7) == 0, "HP lesen")
    soll([hp("1OO"), hp("10o"), hp("O7"), hp("Nova92"), hp("Nova 92"), hp("101"), hp("7%"), hp("2/6"), hp("1,5"), hp("72", x: 955), hp("72", y: 220), hp("72", y: 184 + 75.6 * 8)].allSatisfy { $0 == nil }, "HP: O an der Zahl, Wörter, fremde Zeichen und falsche Lage zählen nicht")
    soll(HpLeser.deute([HudZeile(text: "72", x: 938, y: 184), HudZeile(text: "60", x: 940, y: 260)]) == nil && HpLeser.deute([HudZeile(text: "72", x: 938, y: 184), HudZeile(text: "60", x: 960, y: 260)]) == 72, "HP: nur genau die eigene Zeile")
    var kappt = HpGedaechtnis()
    kappt.neu(80)
    let gehalten = (0..<3).allSatisfy { _ in kappt.neu(8); return kappt.wert == 80 }
    kappt.neu(78)
    soll(gehalten && kappt.wert == 78, "Abgeschnittene HP-Zahl ersetzt die echte nicht")
    var reihe = SerieGedaechtnis()
    let serie = [(Flamme.niederlage, 3, "4-2", true), (.niederlage, 31, "4-5", false), (.niederlage, 5, "4-5", true), (.sieg, 1, "4-6", true), (.sieg, 11, "4-6", false)].allSatisfy { f, n, r, ja in
        reihe.gilt(Serie(flamme: f, zahl: n), Runde.lesen(r)) == ja
    }
    soll(serie, "Serie wächst nicht schneller als die Runden")
    for (ziffern, himmel) in [(1, false), (2, false), (3, false), (1, true), (2, true)] {
        let fund = Muenze.finde(breite: 163, hoehe: 48) { x, y in
            if himmel && x > 95 + y { return (190, 230, 232) }
            if (40..<44).contains(y) { return (150, 118, 60) }
            if (30..<48).contains(x) && (16..<30).contains(y) { return (205, 175, 110) }
            if (54..<54 + ziffern * 12).contains(x) && (x - 54) % 12 < 10 && (15..<30).contains(y) { return (236, 228, 208) }
            return (24, 32, 32)
        }
        soll(fund?.ziffern == ziffern && fund?.x == 54 && fund?.breite == ziffern * 12 - 2, "Münze ist keine Ziffer: \(ziffern) \(himmel)")
    }
    func null(_ kreis: (Int, Int) -> Bool) -> Bool? {
        Muenze.finde(breite: 163, hoehe: 48) { x, y in
            if (30..<48).contains(x) && (16..<30).contains(y) { return (205, 175, 110) }
            return (54..<65).contains(x) && (15..<31).contains(y) && kreis(x - 54, y - 15) ? (236, 228, 208) : (24, 32, 32)
        }?.null
    }
    let ring = { (x: Int, y: Int) in x < 3 || x > 7 || y < 3 || y > 12 }
    soll(null(ring) == true && null { ring($0, $1) || (7...8).contains($1) } == false && null { x, y in ring(x, y) && !(x < 3 && y > 8) } == false, "Null an der Form erkannt, 8 und 9 nicht")
    func duenn(_ da: (Int, Int) -> Int) -> MuenzFeld? {
        Muenze.finde(breite: 163, hoehe: 48) { x, y in
            if (30..<48).contains(x) && (16..<30).contains(y) { return (205, 175, 110) }
            let h = (54..<65).contains(x) && (15..<32).contains(y) ? da(x - 54, y - 15) : 32
            return (h, h, h)
        }
    }
    let zwei = { (x: Int, y: Int) in y == 16 ? ((3...7).contains(x) ? 120 : 34) : x < 4 || x > 6 ? 226 : y == 0 ? 120 : 34 }
    let elf = duenn { x, y in y == 16 ? 34 : x < 4 || x > 6 ? 226 : y == 15 ? 120 : 34 }
    let dichteAcht = duenn { x, y in y == 8 ? 226 : zwei(x, y) }
    soll(duenn(zwei) == MuenzFeld(ziffern: 1, x: 54, y: 15, breite: 11, hoehe: 16, null: true) && elf?.ziffern == 2 && dichteAcht?.ziffern == 1 && dichteAcht?.null == false, "Dünne 0 und 8 sind eine Ziffer, 11 sind zwei")
    let halb = Muenze.finde(breite: 163, hoehe: 48) { x, y in
        if (30..<48).contains(x) && (16..<30).contains(y) { return (205, 175, 110) }
        if (54..<64).contains(x) && (15..<30).contains(y) || (66..<90).contains(x) && (15..<30).contains(y) { return (236, 228, 208) }
        return (24, 32, 32)
    }
    let wiese = Muenze.finde(breite: 163, hoehe: 48) { x, y in (54..<64).contains(x) && (15..<30).contains(y) ? (236, 228, 208) : (170, 140, 90) }
    soll(halb == nil && wiese == nil, "Verschmolzene Ziffern und Landschaft ergeben keine Münze")
    var g = HpGedaechtnis()
    var verlauf: [Int?] = []
    for wert in [100, nil, 88, 3, 88, 95, 95, 0, 0] as [Int?] {
        g.neu(wert)
        verlauf.append(g.wert)
    }
    soll(verlauf == [100, 100, 88, 88, 88, 88, 95, 95, 0], "HP-Gedächtnis \(verlauf.map { $0.map(String.init) ?? "-" })")
    var takt = HpTakt()
    let t = Date()
    takt.neueRunde(t)
    soll(!takt.faellig(t) && takt.faellig(t.addingTimeInterval(1.1)) && !takt.faellig(t.addingTimeInterval(5)) && takt.faellig(t.addingTimeInterval(9.2)), "HP-Takt")
}

@MainActor private func pruefeNachbessern(_ soll: (Bool, String) -> Void, _ engine: Engine, _ f: Rechenfall) {
    var hud = EngineHud()
    func nach(_ gold: Int?, _ shop: [String]) -> Int? {
        hud.lies(stand(gold, shop))
        return hud.stand?.gold
    }
    var folge = [nach(50, ["a"]), nach(30, ["b"])]
    let shopAlt = hud.stand?.shopAlle
    folge += [nach(80, ["b"]), nach(85, ["b"]), nach(74, ["b"]), nach(70, ["b"]), nach(40, ["b"]), nach(20, ["b"]), nach(10, ["b"]), nach(30, ["b"]), nach(51, ["b"]), nach(32, ["b"]), nach(11, ["b"]), nach(nil, ["b"]), nach(12, ["b"])]
    hud.neueRunde(Date())
    folge.append(nach(60, ["c"]))
    soll(folge == [50, 50, 50, 85, 85, 70, 70, 20, 10, 30, 30, 32, 32, 32, 12, 60] && shopAlt == ["a"], "Goldsprung erst nach Bestätigung \(folge.map { $0.map(String.init) ?? "-" })")

    var frisch = EngineHud()
    let t = Date(timeIntervalSince1970: 1000)
    frisch.lies(stand(30, ["a"]))
    frisch.lies(stand(30))
    let ergaenzt = frisch.stand?.shopAlle == ["a"]
    frisch.neueRunde(t)
    let ohne = !frisch.frisch(t.addingTimeInterval(10))
    frisch.lies(stand(nil, ["b"]))
    let nurShop = !frisch.frisch(t.addingTimeInterval(10))
    frisch.neueRunde(t)
    frisch.lies(stand(30))
    let leer = frisch.stand?.shopAlle.isEmpty == true
    let zuFrueh = !frisch.frisch(t.addingTimeInterval(1)), spaet = frisch.frisch(t.addingTimeInterval(3))
    frisch.lies(stand(30, ["c"]))
    frisch.lies(stand(30))
    soll(ergaenzt && ohne && nurShop && leer && zuFrueh && spaet && frisch.stand?.shopAlle == ["c"], "Frisch erst mit gelesenem Gold, alter Shop nicht in die neue Runde")

    let basis = f.stand.rechnung!, lage = f.stand.lage!
    let andere = Daten.plan.comps.first { $0.quelle != basis.comp }!.quelle!
    func ergebnis(_ comp: String, _ runde: Runde, anfang: String? = nil) -> EngineErgebnis {
        var l = lage
        l.runde = runde
        let r = VerlaufRat(zug: basis.zug, comp: comp, wechsel: basis.wechsel, von: basis.von, boden: basis.boden, teil: basis.teil, noch: basis.noch, ziellevel: basis.ziellevel, karten: basis.karten,
                           erledigt: basis.erledigt, marker: basis.marker, faelle: basis.faelle, kompass: basis.kompass, ziel: basis.ziel, offen: true, anteil: 0.1)
        return EngineErgebnis(anfrage: EngineAnfrage(lage: l, bonus: [:], fest: nil, hp: 70, start: anfang), rat: r, stand: 0)
    }
    var tafel = EngineStand()
    let still = !tafel.setze(ergebnis(basis.comp, Runde(stage: 2, round: 6)), fest: false) && !tafel.setze(ergebnis(andere, Runde(stage: 2, round: 6)), fest: false)
    let laut = tafel.setze(ergebnis(basis.comp, Runde(stage: 3, round: 2)), fest: false)
    let karte = tafel.rat(f.kontext)
    soll(still && laut && karte?.pivot.empfohlen == true && karte?.pivot.grund.isEmpty == false, "Ab Stage 3 jeder Wechsel mit Tafel und Grund")
    soll(!tafel.setze(ergebnis(andere, Runde(stage: 3, round: 3)), fest: true) && tafel.rat(f.kontext)?.pivot.empfohlen == false, "Festgelegt ohne Tafel")
    var start = EngineStand()
    soll(start.setze(ergebnis(andere, Runde(stage: 3, round: 2), anfang: basis.comp), fest: false), "Abkehr von der Start-Comp zeigt die Tafel")
    var fehler = f.stand
    fehler.gescheitert("x")
    fehler.neueRunde()
    soll(fehler.fehler == nil, "KI-Fehler verschwindet mit der nächsten Runde")

    var spaetStart = EngineVerlauf(engine: engine, start: basis.comp)
    var l = lage
    l.runde = Runde(stage: 3, round: 2)
    let erster = spaetStart.neu(l)
    soll(erster.comp == basis.comp ? !erster.wechsel : erster.von == basis.comp, "Verlauf beginnt mit der Start-Comp")

    let units = Array(Daten.alleUnits.prefix(8))
    let ansicht = EngineAnsicht(titel: "t", kaeufe: [EngineKauf(unit: units[1], zusatz: nil, jetzt: true), EngineKauf(unit: units[2], zusatz: "nach dem Kampf", jetzt: false)], gruende: [], beleg: nil, richtungen: [], offen: false, suche: true, rollt: false)
    let verkauf = [Verkauf(platz: 1, unit: units[1].name, grund: "g"), Verkauf(platz: 2, unit: units[7].name, grund: "g"), Verkauf(platz: 3, unit: "", grund: "g")]
    soll(EngineRat.ohneKaeufe(verkauf, ansicht).map(\.platz) == [2, 3] && EngineRat.ohneKaeufe(verkauf, nil).count == 3, "Kaufempfehlung löscht den Verkaufsmarker derselben Unit")
    func brett(_ zahl: Int) -> BrettLage {
        BrettLage(jetzt: units.prefix(zahl).map { BrettUnit(bild: $0.bild, sterne: 1) }, besitz: [units[0].bild, units[3].bild])
    }
    let kaufen: Set<String> = [units[1].bild]
    let klein = BrettPunkt(lage: brett(6), sprache: .de, f: 1, engineKaeufe: kaufen), gross = BrettPunkt(lage: brett(8), sprache: .de, f: 1, engineKaeufe: kaufen)
    soll(klein.units.count == 6 && klein.units.compactMap(klein.wort) == ["★", "Kaufen", "★"] && gross.units.map(\.bild) == [units[0].bild, units[1].bild, units[3].bild], "Stärkstes Board: Kaufen nur, was die Engine jetzt kauft")
    soll(BrettPunkt(lage: brett(6), sprache: .de, f: 1).units.compactMap { BrettPunkt(lage: brett(6), sprache: .de, f: 1).wort($0) }.count == 6, "Stärkstes Board ohne Engine wie bisher")

    let comp = Daten.plan.comps.first { Rivalen.istReroll($0) }!
    let w = RivalenWarnung(rat: .wechseln, gegner: 2, units: [], runde: Runde(stage: 3, round: 2), eigene: 1, fremde: 4, ziel: 0)
    let eins = RivalenWarnung(rat: .rollen, gegner: 1, units: [], runde: w.runde, eigene: 4, fremde: 1, ziel: 0)
    soll(w.engineText(comp: comp.name, carry: "X", alternative: "Y", rollt: false, .de) == "2 Gegner spielen \(comp.name). Deine Chance auf X sinkt. Alternative: Y."
         && eins.engineText(comp: "C", carry: "X", alternative: "Y", rollt: false, .de) == "Ein Gegner spielt C. Deine Chance auf X sinkt."
         && eins.engineText(comp: "C", carry: "X", alternative: nil, rollt: true, .de).hasSuffix(" Rolle jetzt.")
         && w.engineText(comp: "C", carry: "X", alternative: nil, rollt: true, .en).hasPrefix("2 rivals are playing"), "Rivalen-Warnung sachlich, ohne eigenen Befehl")

    var malus = RivalenMalus()
    func nachMalus(_ warnung: RivalenWarnung?, _ q: String, augment: Double? = nil) -> [String: Double] {
        var bonus = augment.map { [q: $0] } ?? [:]
        malus.wende(&bonus, warnung, q)
        return bonus
    }
    let halten = RivalenWarnung(rat: .halten, gegner: 1, units: [], runde: w.runde, eigene: 1, fremde: 4, ziel: 0)
    soll(nachMalus(halten, "a").isEmpty && nachMalus(nil, "a").isEmpty && abs(nachMalus(w, "a")["a"]! + 0.3) < 1e-9 && abs(nachMalus(nil, "a", augment: 0.6)["a"]! - 0.3) < 1e-9
         && nachMalus(nil, "a", augment: -0.9)["a"] == -1 && abs(nachMalus(nil, "b")["a"]! + 0.3) < 1e-9, "Rivalen-Malus für den Rest der Partie")
}

@MainActor private func pruefeApp(_ soll: (Bool, String) -> Void) {
    let name = "engine-pruefung-app"
    let d = UserDefaults(suiteName: name)!
    let platz = FileManager.default.temporaryDirectory.appending(path: "tft-engine-\(UUID().uuidString)")
    defer {
        d.removePersistentDomain(forName: name)
        try? FileManager.default.removeItem(at: platz)
        Daten.waehle(.normal)
    }
    d.removePersistentDomain(forName: name)
    d.set(false, forKey: "autoBeiRunde")
    let z = Zustand(d: d, schluesselbund: nil, partien: PartienSpeicher(ordner: platz))
    let gewaehlt = min(3, Daten.plan.comps.count - 1)
    z.waehle(gewaehlt)
    let bisher = z.comp.quelle
    z.uebernehme(Runde(stage: 3, round: 2))
    z.coachStil = .engine
    soll(Daten.plan.comps.count == 50 && z.comp.quelle == bisher, "Coach mitten in der Partie auf Engine: gleiche Comp")
    z.uebernehme(Runde(stage: 3, round: 3))
    z.liesEngineHud(HudStand(level: 6, gold: 34, shopNamen: ["Ahri", "Zed", "Jax"], xp: 4))
    warte { z.rat?.rechnung != nil }
    let ersterRat = z.rat
    soll(ersterRat?.rechnung != nil && ersterRat?.gold == 34 && z.engineKiFehler == nil && !z.engineFehlt, "Engine-Rat steht ohne KI auf der Karte")
    soll(z.comp.quelle == ersterRat?.rechnung.flatMap { a in a.richtungen.first(where: \.fest)?.index }.map { Daten.plan.comps[$0].quelle } ?? z.comp.quelle, "Plan folgt dem Rat")
    let neuGestartet = Zustand(d: d, schluesselbund: nil, partien: PartienSpeicher(ordner: platz.appending(path: "neu")))
    soll(neuGestartet.coachStil == .engine && neuGestartet.comp.quelle == z.comp.quelle, "Neustart der App landet in der Engine auf derselben Comp")

    let jetzt = z.compIndex
    if let andere = z.rat?.rechnung?.richtungen.first(where: { $0.index != jetzt }) {
        z.waehleRichtung(andere.index)
        warte { z.rat?.rechnung?.richtungen.contains { $0.fest && $0.index == andere.index } == true }
        soll(z.compIndex == andere.index && z.rat?.rechnung?.richtungen.contains { $0.fest } == true, "Klick auf eine Richtung legt fest")
        z.waehleRichtung(andere.index)
        warte { z.rat?.rechnung?.richtungen.contains { $0.fest } == false }
        soll(z.rat?.rechnung?.richtungen.contains { $0.fest } == false, "Zweiter Klick löst")
    } else {
        soll(false, "Zweite Richtung vorhanden")
    }
    let vorPivot = z.compIndex
    z.pivotUmschalten()
    let weg = z.compIndex
    z.pivotUmschalten()
    soll(weg != vorPivot, "Taste wechselt in der Engine und gibt wieder frei")

    z.waehle(Daten.plan.comps.firstIndex { c in !Daten.plan(fuer: .normal).comps.contains { $0.quelle == c.quelle } }!)
    z.coachStil = .normal
    soll(Daten.plan.comps.count != 50 && z.compIndex == gewaehlt && z.rat == nil && z.wechsel == nil, "Zurück auf Normal: gespeicherter Index, kein falscher Verweis")
}

@MainActor func engineTest(_ pfade: [String]) {
    let name = "engine-partie-\(ProcessInfo.processInfo.processIdentifier)", d = UserDefaults(suiteName: name)!
    let platz = FileManager.default.temporaryDirectory.appending(path: name)
    d.set(false, forKey: "autoBeiRunde")
    d.set(false, forKey: "videoAktiv")
    d.set(CoachStil.engine.rawValue, forKey: "coachStil")
    let z = Zustand(d: d, schluesselbund: nil, partien: PartienSpeicher(ordner: platz))
    z.coachStil = .engine
    z.liveAktiv = true
    Task { @MainActor in
        var b = Bestaetigung()
        for pfad in pfade {
            guard let sekunde = Double(URL(filePath: pfad).deletingPathExtension().lastPathComponent),
                  let bild = NSImage(contentsOfFile: pfad)?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { continue }
            await z.engineAusBild(bild, sekunde: sekunde, &b)
            let r = z.rat, a = r?.rechnung, v = z.engineRechnung
            let lage = z.engineLage.map { l -> [String: Any] in
                ["runde": [l.runde.stage, l.runde.round], "level": l.level, "xp": l.xp ?? -1, "gold": l.gold, "hp": l.hp, "serie": l.serie ?? 0, "brett": l.brett, "traits": l.traits, "kopien": l.kopien,
                 "gesehen": l.gesehen, "komponenten": l.komponenten, "fertig": l.fertig, "figuren": l.figuren ?? -1, "shop": l.shop.map { $0 ?? "" }]
            }
            let zeile: [String: Any] = [
                "lage": lage ?? [:], "bonus": z.engineBonus, "serie": z.serie?.wert ?? 0,
                "t": Int(sekunde), "runde": z.runde?.text ?? "", "level": r?.level ?? 0, "gold": r?.gold ?? 0, "hp": r?.hp ?? -1, "zug": v?.zug.rawValue ?? "", "titel": a?.titel ?? "",
                "comp": z.comp.quelle ?? "", "name": z.comp.name, "offen": a?.offen ?? false, "pivot": r?.pivot.empfohlen ?? false, "erledigt": v?.erledigt ?? false,
                "kaufen": (a?.kaeufe ?? []).filter(\.jetzt).map(\.unit.name), "gruende": a?.gruende ?? [], "richtungen": (a?.richtungen ?? []).map { "\($0.name) \(Int($0.anteil * 100))" },
                "brett": z.brettKenntnis?.units.filter { $0.value > 0.6 }.keys.sorted() ?? [], "xp": z.ocrStand?.xp ?? -1
            ]
            if let j = try? JSONSerialization.data(withJSONObject: zeile, options: [.sortedKeys]) { print(String(decoding: j, as: UTF8.self)); fflush(stdout) }
        }
        if pfade.contains("--ki"), let pfad = pfade.last(where: { $0 != "--ki" }), let bild = NSImage(contentsOfFile: pfad)?.cgImage(forProposedRect: nil, context: nil, hints: nil) {
            let vorher = z.rat
            do {
                let ki = try await z.engineKi(bild)
                print("KI \(ki.dauerMs ?? 0)ms gleich \(vorher?.aktion == z.rat?.aktion && vorher?.kaufen == z.rat?.kaufen && vorher?.schritt == z.rat?.schritt)")
                print("Rat: \(z.rat?.schritt ?? "-") · \(z.rat?.empfehlung ?? "-")\nItems: \(z.rat?.itemsTipp ?? "-")\nBrett: \(z.rat?.boardTipp ?? "-")\nFehlt: \(z.rat?.fehlt ?? [])\nTräger: \(ki.traeger.map { $0.map { "\($0.unit) \($0.sicher)" } ?? "-" })\nBank: \(ki.bank.map { $0.map { "\($0.unit) \($0.sicher)" } ?? "-" })\nVerkaufen: \(ki.verkaufen.map { "\($0.platz) \($0.unit): \($0.grund)" })")
            } catch { print("FEHLER: \(error)") }
            fflush(stdout)
        }
        d.removePersistentDomain(forName: name)
        try? FileManager.default.removeItem(at: platz)
        _exit(0)
    }
    RunLoop.main.run()
}
