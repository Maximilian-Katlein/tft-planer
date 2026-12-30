import Foundation
import SwiftUI

private func antwort(_ aufstellung: String, gold: String = "54", kaufen: String = "[]") -> String {
    #"{"aktion":"HALTEN","runde":"3-2","level":6,"gold":\#(gold),"hp":70,"kaufen":\#(kaufen),"empfehlung":"Halten.","aufstellung":\#(aufstellung),"pivot":{"empfohlen":false,"comp":null,"grund":""}}"#
}

private func comp(phasen: [Phase]) -> Comp {
    let q = Daten.plan.comps[1]
    return Comp(name: q.name, stil: q.stil, start: q.start, pivot: q.pivot, pivotKurz: q.pivotKurz, schnitt: q.schnitt, code: q.code, pivotZu: q.pivotZu, board: q.board, aufstellung: q.aufstellung, items: q.items, phasen: phasen)
}

private func phase(_ ab: String) -> Phase {
    let p = Daten.plan.comps[1].phasen[0]
    return Phase(ab: ab, aktion: p.aktion, kurz: p.kurz, ziel: p.ziel, board: p.board, aufstellung: nil)
}

@MainActor func pruefeRobustheit(_ soll: (Bool, String) -> Void, _ probe: UserDefaults) {
    let comps = Daten.plan.comps
    func felder(_ p: [HexPlatz]) -> Int { Set(p.map { $0.row * 7 + $0.col }).count }

    let doppelt = LiveRat.parsen(aus: antwort(#"[{"unit":"Qiyana","row":0,"col":3,"rolle":"carry"},{"unit":"Gragas","row":0,"col":3,"rolle":"tank"},{"unit":"Olaf","row":9,"col":-4,"rolle":"tank"}]"#), comps: comps, dauerMs: 1)
    soll(doppelt?.aufstellung.count == 3 && felder(doppelt?.aufstellung ?? []) == 3, "Doppelte Hex-Felder werden getrennt")
    let voll = (0..<40).map { HexPlatz(name: "U\($0)", bild: "u", kosten: 1, row: 0, col: 0, rolle: "tank") }
    soll(HexOrdnung.entzerren(voll).count == 28 && felder(HexOrdnung.entzerren(voll)) == 28, "Mehr Units als Felder")
    soll(LiveRat.parsen(aus: antwort("[]", gold: "1e30"), comps: comps, dauerMs: 1) != nil, "Riesige Goldzahl")
    soll(LiveRat.parsen(aus: antwort("[]", kaufen: "[null, 3, \"Qiyana\"]"), comps: comps, dauerMs: 1)?.empfehlung == "Halten.", "Null in der Kaufliste")

    let schief = comp(phasen: [phase("4-1"), phase("später"), phase("Stage 3"), phase("2-1")])
    soll(schief.index(fuer: Runde(stage: 3, round: 5)) == 2 && schief.index(fuer: Runde(stage: 5, round: 1)) == 0 && schief.index(fuer: Runde(stage: 1, round: 1)) == 0, "Unlesbare und unsortierte Phasen")
    soll(!Plan(patch: "", stand: "", comps: [comp(phasen: [])]).brauchbar, "Plan ohne Phasen wird abgelehnt")

    let phasenRoh: [[String: Any]] = [["ab": "Stage 4", "board": ["Vayne"]], ["ab": "irgendwann"], ["ab": "2-1", "board": ["Olaf", "Taric"]]]
    let gebaut = MetaResearchAgent.pruefeAufbau([
        ["slug": "gibtsnicht", "pivotZu": 1],
        ["slug": "eins", "pivotZu": 2.0, "phasen": phasenRoh],
        ["slug": "ZWEI", "pivotZu": "1"],
        ["slug": "eins"]
    ], slugs: ["eins", "zwei"])
    soll(gebaut.map(\.name) == ["eins", "zwei"] && gebaut.map(\.pivotZu) == [1, 0], "Meta-Agent: unbekannte und doppelte Slugs")
    soll(gebaut.first?.phasen.map(\.ab) == ["2-1", "4-1"] && gebaut.allSatisfy { !$0.phasen.isEmpty && felder($0.aufstellung ?? []) == 4 }, "Meta-Agent: Phasen und Felder")
    soll(MetaResearchAgent.pruefeAufbau([["slug": "x"]], slugs: ["eins"]).isEmpty, "Meta-Agent: nichts Passendes")

    let std = Daten.standardPlan
    soll(Set(Akademie.standard).isSubset(of: std.comps.compactMap(\.quelle)) && std.basis != nil && std.quelle == "TFTAcademy", "Ahri und Draven sind mitgeliefert")
    if let h = try? String(contentsOf: URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appending(path: "windows/TFTPlaner.Tests/tftacademy.html"), encoding: .utf8) {
        let (stand, comps) = Akademie.lies(h, champions: Set(Daten.alleUnits.map(\.bild)))
        soll(stand == "19.2b" && comps.map(\.slug) == ["set-19-draven-kaisa", "set-19-ahri-yuumi", "set-19-zweite"], "TFTAcademy: Reihenfolge, private, unvollständige und schwache Comps fehlen")
        soll(comps.first?.final.count == 8 && comps.first?.traeger.map(\.key) == ["draven", "kaisa", "braum"] && comps.first?.final.first { $0.key == "draven" }?.platz == 26, "TFTAcademy: Units, Träger und Felder")
        soll(Akademie.waehle(comps, fest: ["set-19-zweite"], anzahl: 1).map(\.slug) == ["set-19-zweite"], "TFTAcademy: angeheftete Comp zuerst")
        let neu = MetaResearchAgent.baueAkademie([["slug": "set-19-zweite", "phasen": [["ab": "2-1", "board": ["Olaf"]]]]], html: h, fest: Akademie.standard)
        soll(neu.compactMap(\.quelle) == ["set-19-zweite"] + Akademie.standard && neu.first?.schnitt == "–" && neu.enumerated().allSatisfy { neu.indices.contains($1.pivotZu) && $1.pivotZu != $0 }, "Angeheftete Comps bleiben, auch wenn die KI sie weglässt")
        soll(!neu[1].pivot.contains("Vayne") && neu[1].pivot.contains(neu[neu[1].pivotZu].name), "Pivot zeigt nur auf eine vorhandene Comp")
    } else { soll(false, "Beispielseite von TFTAcademy fehlt") }
    soll(Akademie.lies("<html>Patch 19.3</html>", champions: ["ahri"]).comps.isEmpty && Akademie.lies(#"<script type="application/json" data-url="/api/tierlist/comps?set=19">kaputt</script>"#, champions: ["ahri"]).comps.isEmpty, "TFTAcademy: unlesbare Seite ergibt keine Comps")

    let gold = ShopAbgleich.erkenneHud(aus: [HudZeile(text: "Lvl. 6", x: 0.1, y: 0.3), HudZeile(text: "12", x: 0.2, y: 0.3), HudZeile(text: "4", x: 0.46, y: 0.3)])
    soll(gold.gold == 4 && gold.level == 6, "Kleines Gold über die Position")
    soll(ShopAbgleich.erkenneHud(aus: ["Lvl. 6", "4", "12"]).gold == 12, "Gold ohne Position wie bisher")

    let anthropic = try? ClaudeCoach.leseAnthropic(["stop_reason": "end_turn", "content": [["type": "thinking", "thinking": ""], ["type": "text", "text": "ja"]]])
    soll(anthropic == "ja", "API-Antwort mit Denkblock")
    soll((try? ClaudeCoach.leseAnthropic(["stop_reason": "refusal", "content": []])) == nil && (try? ClaudeCoach.leseAnthropic(["stop_reason": "max_tokens", "content": [["type": "text", "text": "{"]]])) == nil, "API: abgelehnt und abgeschnitten")
    let (anfrage, _) = try! ClaudeCoach.baueApiAnfrage(key: "sk-ant-x", systemPrompt: "s", userPrompt: "u", jpegs: [], modell: .haiku, timeoutSek: 25)
    let koerper = anfrage.httpBody.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] }
    soll(koerper?["model"] as? String == "claude-haiku-5-5" && anfrage.timeoutInterval == 25, "API nutzt gewähltes Modell und Zeitlimit")
    let (gemini, _) = try! ClaudeCoach.baueApiAnfrage(key: "AIzaGeheim", systemPrompt: "s", userPrompt: "u", jpegs: [], modell: .sonnet, timeoutSek: 25)
    soll(gemini.url?.absoluteString.contains("Geheim") == false, "Gemini-Schlüssel nicht in der URL")
    soll(ClaudeCoach.codexArgumente(bilder: ["/b.jpg"]) == ["exec", "--skip-git-repo-check", "-i", "/b.jpg", "--", "-"], "Codex-Aufruf")

    let anfang = #"{"runde":"3-2","level":6,"gold":54,"hp":70,"aktion":"ROLLEN","kaufen":["Qiyana"],"empfehlung":"Rolle bis 50 \"Gold\".","ite"#
    let teil = LiveRat.teilweise(aus: anfang, vorher: nil)
    soll(teil?.empfehlung == #"Rolle bis 50 "Gold"."# && teil?.aktion == .rollen && teil?.gold == 54 && teil?.kaufen == ["Qiyana"], "Teilantwort lesbar")
    soll(LiveRat.teilweise(aus: String(anfang.prefix(110)), vorher: nil) == nil, "Unfertige Empfehlung wird nicht gezeigt")
    let frueh = #"{"aktion":"KAUFEN","schritt":"Kauf Qiyana","kaufen":["Qiyana"],"empfehlung":"Danach auf"#
    let erste = LiveRat.teilweise(aus: frueh, vorher: nil)
    soll(erste?.aktion == .kaufen && erste?.schritt == "Kauf Qiyana" && erste?.kaufen == ["Qiyana"] && erste?.empfehlung == "", "Aktion, Schritt und Kauf stehen vor der Begründung")
    soll(LiveRat.teilweise(aus: String(frueh.prefix(60)), vorher: nil) == nil && LiveRat.teilweise(aus: frueh.replacingOccurrences(of: "KAUFEN", with: "PIVOT"), vorher: nil) == nil, "Halbe Kaufliste und Pivot ohne Ziel warten")
    let sammler = Kasten()
    let strom = StreamSammler { sammler.text = $0 }
    let zeile = Data(#"{"type":"stream_event","event":{"delta":{"type":"text_delta","text":"Größe"}}}"#.utf8) + Data([0x0A])
    for b in zeile { strom.nimm(Data([b])) }
    soll(sammler.text == "Größe", "Stream in Einzelbytes")

    soll(SpielFenster.istSpiel(bundle: "com.riotgames.league.teamfighttactics", name: "Teamfight Tactics") && SpielFenster.istSpiel(bundle: "", name: "League of Legends (TM) Client.exe") && !SpielFenster.istSpiel(bundle: "com.riotgames.RiotGames.RiotClientUx", name: "Riot Client") && !SpielFenster.istSpiel(bundle: "com.apple.Safari", name: "Safari"), "Nur das Spielfenster")
    soll(Daten.istWebp(Data("RIFF1234WEBPVP8 ".utf8)) && !Daten.istWebp(Data("<html>Not found</html>".utf8)), "Bildprüfung")
    soll(MetaResearchAgent.bildUrl("https://cdn.example/a.webp") == "https://cdn.example/a.webp" && MetaResearchAgent.bildUrl("/img/a.webp") == "https://tft.build/img/a.webp", "Absolute und relative Bildadressen")
    soll([Sprache.de, .en].allSatisfy { CoachFehler.spielNichtGefunden.text($0).isEmpty == false } && CoachFehler.apiKeyFehlt.text(.en).hasPrefix("Please"), "Fehlertexte in beiden Sprachen")

    let bund = Schluesselbund(dienst: "dev.katlein.tftplaner.pruefung", konto: "\(getpid())")
    probe.set("alt-klartext", forKey: "customApiKey")
    let gelesen = Zustand.ladeApiKey(probe, bund)
    soll(gelesen == "alt-klartext" && probe.string(forKey: "customApiKey") == nil && bund.lesen() == "alt-klartext", "Schlüssel wandert in den Schlüsselbund")
    soll(bund.loeschen() && bund.lesen() == nil, "Schlüsselbund aufgeräumt")

    pruefeWissen(soll)
    pruefeSpielfeld(soll, probe)
    pruefeRangUndItems(soll)
    pruefeStil(soll)
    pruefeBildsprache(soll)
    pruefeItems(soll)
    pruefeZielboard(soll)
    pruefeSparsam(soll)
}

@MainActor private func pruefeSpielfeld(_ soll: (Bool, String) -> Void, _ probe: UserDefaults) {
    let eins = CGSize(width: 1, height: 1), t = BoardTrapez.standard
    let ecken = [(0.0, 0.0, t.topLeft), (1, 0, t.topRight), (0, 1, t.bottomLeft), (1, 1, t.bottomRight)]
    soll(ecken.allSatisfy { u, v, e in let p = t.punkt(u: u, v: v, in: eins); return abs(p.x - e.x) < 1e-9 && abs(p.y - e.y) < 1e-9 }, "Projektion trifft die vier Ecken")
    let zeilen = (0..<4).map { t.hexMitte(row: $0, col: 3, in: eins).y }
    soll(zip(zip(zeilen, zeilen.dropFirst()), zeilen.dropFirst(2)).allSatisfy { $1 - $0.1 > $0.1 - $0.0 }, "Reihen werden nach vorn größer")
    let q = BoardTrapez(topLeft: NormPunkt(x: 0, y: 0), topRight: NormPunkt(x: 1, y: 0), bottomLeft: NormPunkt(x: 0, y: 1), bottomRight: NormPunkt(x: 1, y: 1))
    soll(abs(q.punkt(u: 0.3, v: 0.7, in: eins).x - 0.3) < 1e-9, "Rechteck bleibt Rechteck")
    let mess = [425.0, 542, 658, 778, 892, 1010, 1128, 1244, 1359]
    soll((1...9).allSatisfy { abs(Bank.punkt($0).x * 1920 - mess[$0 - 1]) < 5 && abs(Bank.punkt($0).y * 1080 - 777) < 5 }, "Bankplätze wie gemessen")
    soll(SpielFeld.oberkante(rundeY: 22.0 / 1080) == 0 && SpielFeld.oberkante(rundeY: 0.5) == nil && abs((SpielFeld.oberkante(rundeY: 0.05) ?? 0) - 0.0302) < 0.001, "Titelleiste aus der Rundenanzeige")
    let breit = SpielFeld.inhalt(breite: 3440, hoehe: 1440, oben: 0)
    soll(abs(breit.midX - 0.5) < 1e-9 && abs(breit.width - 2560.0 / 3440) < 1e-6 && SpielFeld.inhalt(breite: 1440, hoehe: 900, oben: 0).width == 1, "Ultrawide mittig, 16:10 voll")

    let suite = probe.dictionaryRepresentation().keys.filter { $0.hasPrefix("board") }
    for k in suite { probe.removeObject(forKey: k) }
    probe.set(try! JSONEncoder().encode(BoardTrapez.alterStandard), forKey: "boardTrapez")
    let neu = Zustand(d: probe, schluesselbund: nil)
    soll(!neu.boardManuell && neu.boardTrapez == .standard && neu.rang == .ohne, "Alter Standard wird automatisch, Vorgabe ohne Rang")
    let flaeche = CGRect(x: 0.1, y: 0.1, width: 0.5, height: 0.5)
    neu.lege(flaeche, sicher: false)
    soll(neu.boardTrapez == BoardTrapez.standard.gelegt(auf: flaeche), "Board folgt dem Spielfenster")
    let eigen = BoardTrapez(topLeft: NormPunkt(x: 0.2663, y: 0.3731), topRight: NormPunkt(x: 0.7156, y: 0.3704), bottomLeft: NormPunkt(x: 0.2369, y: 0.6404), bottomRight: NormPunkt(x: 0.7378, y: 0.6374))
    probe.removeObject(forKey: "boardManuell")
    probe.set(try! JSONEncoder().encode(eigen), forKey: "boardTrapez")
    let alt = Zustand(d: probe, schluesselbund: nil)
    alt.lege(SpielFeld.vollbild, sicher: false)
    soll(alt.boardManuell && alt.boardTrapez == eigen, "Eigene Kalibrierung bleibt")
    alt.lege(CGRect(x: 0, y: 0.029, width: 1, height: 0.952), sicher: true)
    soll(!alt.boardManuell && alt.boardTrapez.abstand(zu: eigen) < 0.02, "Passende Kalibrierung geht in die Automatik über")
    var schief = eigen
    schief.topLeft.x = 0.35
    alt.boardTrapez = schief
    alt.boardVonHand()
    alt.lege(CGRect(x: 0.5, y: 0.5, width: 0.5, height: 0.476), sicher: true)
    soll(alt.boardManuell && abs(alt.boardTrapez.topLeft.x - (0.5 + 0.35 / 2)) < 1e-9, "Kalibrierung von Hand wandert mit dem Fenster")
    alt.boardZuruecksetzen()
    soll(!alt.boardManuell, "Zurücksetzen schaltet auf Automatik")
    for k in ["boardTrapez", "boardManuell", "boardBezug"] { probe.removeObject(forKey: k) }

    let c = Daten.plan.comps[1]
    let stand = BankStand(balken: [true, true, true, false, false, false, false, false, false], signatur: Array(repeating: [1, 0], count: 9))
    let bank: [BankPlatz?] = [BankPlatz("Kennen 90"), BankPlatz("Olaf 80"), BankPlatz("Ahri 50"), nil, nil, nil, nil, nil, nil]
    let roh = [Verkauf(platz: 1, unit: "Kennen", grund: ""), Verkauf(platz: 2, unit: "Olaf", grund: ""), Verkauf(platz: 2, unit: "Olaf", grund: ""), Verkauf(platz: 3, unit: "Teemo", grund: ""), Verkauf(platz: 4, unit: "Ahri", grund: ""), Verkauf(platz: 12, unit: "Ahri", grund: ""), Verkauf(platz: 3, unit: "Unsinn", grund: "")]
    soll(Bank.pruefe(roh, bank: bank, geschuetzt: c.behalten(ab: 0), stand: stand).map(\.platz) == [2], "Verkauf: gebrauchte, leere, falsche und unbekannte Plätze fallen weg")
    let unsicher = [Verkauf(platz: 3, unit: "Ahri", grund: "")]
    soll(Bank.pruefe(unsicher, bank: bank, geschuetzt: [], stand: stand).isEmpty && Bank.pruefe(unsicher, bank: bank, gekauft: ["ahri"], geschuetzt: [], stand: stand).count == 1, "Halb sichere Units nur, wenn sie gekauft wurden")
    let fremd: [BankPlatz?] = [BankPlatz("FREMD 85"), BankPlatz("FREMD 60"), BankPlatz("FREMD 90"), nil, nil, nil, nil, nil, nil]
    let fremdRoh = [Verkauf(platz: 1, unit: "Nasus", grund: "a"), Verkauf(platz: 2, unit: "Nasus", grund: ""), Verkauf(platz: 3, unit: "Kennen", grund: "")]
    soll(Bank.pruefe(fremdRoh, bank: fremd, geschuetzt: ["kennen"], stand: stand) == [Verkauf(platz: 1, unit: "", grund: "a")], "Fremde Unit ab 70 markiert, ohne geratenen Namen, nie eine gebrauchte")
    let streifen = CGContext(data: nil, width: 1400, height: 300, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!.makeImage()!
    soll(Bank.bogen(streifen, behalten: Array(repeating: "olaf", count: 15))?.height == 300 + 2 * 124 && Bank.bogen(streifen, behalten: [])?.height == 300, "Portraits der gebrauchten Units hängen am Bankbild")
    soll(Daten.plan.comps.allSatisfy { $0.behalten(ab: 0).allSatisfy { Daten.bild($0).isValid } }, "Jede gebrauchte Unit hat ein Portrait")
    let pivotRat = LiveRat.parsen(aus: #"{"aktion":"PIVOT","empfehlung":"Pivot auf Juggernaut Vayne: kauf Varus."}"#, comps: Daten.plan.comps)
    let beide = ClaudeCoach.schutz(comp: c, phase: 0, rat: pivotRat, comps: Daten.plan.comps)
    soll(beide.isSuperset(of: Daten.plan.comps[2].behalten(ab: 0)) && beide.isSuperset(of: c.behalten(ab: 0)), "Beim Pivot bleiben die Units beider Comps geschützt")
    soll(BankPlatz("Kai'Sa 72").unit == "Kai'Sa" && BankPlatz("Kai'Sa: 72%").sicher == 72 && BankPlatz("Olaf").sicher == 0, "Sicherheit je Bankplatz lesbar")
    var e = Einkauf()
    e.neu(["ahri", "garen", "locke", "varus", "viego"])
    e.neu(["ahri", "garen", "locke", "viego"])
    e.neu([])
    soll(e.gekauft == ["varus"], "Kauf erkannt, verdeckter Shop ist kein Kauf")
    e.neu(["ahri", "garen", "viego"])
    e.neu(["ahri", "garen", "locke", "viego"])
    soll(e.gekauft == ["varus"], "Kurz übersehener Name ist kein Kauf")
    e.neu(["draven", "gwen", "olaf", "sona", "zac"])
    soll(e.gekauft == ["varus"], "Neuer Shop ist kein Kauf")
    soll(HudStand(level: nil, gold: nil, shopNamen: ["Vayne"]).mitShop(["Jhin 4", "Kai'Sa", "Vayne", "Synthwave", "• 4"]) == HudStand(level: nil, gold: nil, shopNamen: ["Vayne", "Kai'Sa"], shopAlle: ["jhin", "kaisa", "vayne"]), "Shop kennt alle Champions")
    let vayne = Daten.plan.comps[2]
    soll(vayne.behalten(ab: 1).contains("varus") && !vayne.behalten(ab: 4).contains("varus"), "Halter bleibt, bis der Carry da ist")
    let rat = LiveRat.parsen(aus: #"{"aktion":"HALTEN","empfehlung":"x","bank":["Olaf 85",null,3],"verkaufen":[{"platz":"1","unit":"Olaf","grund":"Zins"},7,{"unit":"Olaf"}]}"#, comps: Daten.plan.comps)
    soll(rat?.bank == [BankPlatz("Olaf 85"), nil, nil] && rat?.verkaufen == [Verkauf(platz: 1, unit: "Olaf", grund: "Zins")], "Bank und Verkauf lesbar, kaputte Einträge fallen weg")
}

@MainActor private func pruefeStil(_ soll: (Bool, String) -> Void) {
    let normal = Wissen.basis, solo = Wissen.basis(fuer: .sologesang), plan = Daten.plan
    guard let s = StilWissen.lade(.sologesang) else { return soll(false, "Stil lesbar") }
    soll(Wissen.basis(fuer: .normal).regeln == normal.regeln && normal.denkweise == nil, "Normaler Coach unverändert")
    let ids = Set(normal.regeln.map(\.id) + normal.grundlagen.compactMap(\.id))
    soll(s.ohne.allSatisfy(ids.contains) && !solo.regeln.contains { s.ohne.contains($0.id) }, "Abgeschaltete Regeln gibt es und fehlen im Stil")
    let profi = ids.filter { $0.hasPrefix("profi-") }
    soll(profi.count >= 10 && profi.isSubset(of: Set(s.ohne)), "Regeln der vier Spieler nur im normalen Coach")
    soll(Set(solo.regeln.map(\.id)).count == solo.regeln.count && s.regeln.allSatisfy { $0.id.hasPrefix("coach-") ? $0.quelle?.hasPrefix("Coaching-Partie") == true : $0.zeitlos == true && $0.quelle?.contains("youtube.com/watch") == true }, "Stilregeln eindeutig, mit Beleg")
    soll(solo.starter?.count == normal.starter?.count && solo.passend(zu: "99.1").denkweise?.isEmpty == false, "Eröffnungen und Denkweise bleiben")
    let a = ClaudeCoach.baueSitzungsPrompt(plan: plan), b = ClaudeCoach.baueSitzungsPrompt(plan: plan, stil: .sologesang)
    soll(!a.contains("SPIELWEISE") && b.contains("SPIELWEISE") && !b.contains("Standard ist Fast 8"), "Denkweise nur im gewählten Coach")
    soll(b.contains("ITEMS JE CHAMPION") && b.contains("17. Werkzeuge") && b.count - a.count < 2800, "Item-Liste bleibt, Anweisung wächst kaum")
    for c in plan.comps {
        for stage in 1...7 { for runde in [1, 2, 5] { for (level, gold, hp) in [(3, 12, 95), (6, 52, 60), (7, 30, 38), (8, 70, 14)] {
            let lage = SpielLage(runde: Runde(stage: stage, round: runde), level: level, gold: gold, hp: hp, comp: c)
            let r = Wissen.auswahl(lage, aus: solo)
            if stage > 1 { soll(r.contains { $0.id.hasPrefix("solo-") } && r.count <= 10, "Stil wirkt auf \(stage)-\(runde)") }
        } } }
    }
    let kritisch = SpielLage(runde: Runde(stage: 5, round: 2), level: 8, gold: 40, hp: 12, comp: plan.comps[0])
    soll(["hp-allin", "solo-verkaufen"].contains(Wissen.sofortRegel(kritisch, aus: solo)?.id ?? ""), "Letzte Leben: alles ins Board")
    let ordner = FileManager.default.temporaryDirectory.appending(path: "tft-stil-\(UUID().uuidString)")
    defer { try? FileManager.default.removeItem(at: ordner) }
    let sp = PartienSpeicher(ordner: ordner)
    var t = Date(timeIntervalSince1970: 1_790_000_000)
    for (stil, platz) in [(CoachStil.normal, 5), (.sologesang, 2), (.sologesang, 3)] {
        for r in 1...3 { sp.neueRunde(Runde(stage: 2, round: r), comp: plan.comps[0], patch: "19.2", level: 5, hp: 90, jetzt: t, stil: stil); t += 60 }
        sp.beenden()
        sp.setzePlatz(platz, fuer: sp.partien[0].id)
        t += 7200
    }
    soll(CoachVergleich.von(sp.partien) == [CoachVergleich(stil: .normal, schnitt: 5, gewertet: 1), CoachVergleich(stil: .sologesang, schnitt: 2.5, gewertet: 2)], "Schnitt je Coach")
    soll(CoachVergleich.von(sp.partien.filter { $0.coach == .normal }).isEmpty && PartienSpeicher(ordner: ordner).partien == sp.partien, "Vergleich erst mit zweitem Coach, Coach wird gespeichert")
    sp.neueRunde(Runde(stage: 2, round: 1), comp: plan.comps[0], patch: "19.2", level: 5, hp: 90, jetzt: t, stil: .normal)
    sp.neueRunde(Runde(stage: 3, round: 1), comp: plan.comps[0], patch: "19.2", level: 5, hp: 90, jetzt: t, stil: .sologesang)
    soll(sp.aktive?.coaches == ["normal", "sologesang"] && sp.aktive?.coach == nil, "Gemischte Partie zählt für keinen")
}

private func pruefeRangUndItems(_ soll: (Bool, String) -> Void) {
    let plan = Daten.plan
    soll(plan.reihenfolge(fuer: .ohne) == [0, 3, 1, 4, 2, 5] && plan.reihenfolge(fuer: .diamant).first == 1, "Reihenfolge der Comps je Rang")
    soll(plan.comps[0].schnitt(fuer: .ohne) == "3.94" && plan.comps[1].schnitt(fuer: .meister) == "3.91", "Schnitt je Rang")
    var items = Set<String>()
    for c in plan.comps {
        let kits = c.items + c.phasen.flatMap { $0.halter ?? [] } + (c.itemplan?.alternativen.map { Kit(unit: $0.unit, items: $0.items) } ?? [])
        let p = c.itemplan
        items.formUnion(kits.flatMap(\.items).map(\.bild) + (p?.reihenfolge ?? []).map(\.bild) + (p?.komponenten ?? []).map(\.bild))
        soll(c.items.count == 3 && c.items.allSatisfy { $0.items.count == 3 } && p?.reihenfolge.count == 5 && p?.komponenten.count == 6 && c.phasen.allSatisfy { $0.halter?.isEmpty == false && $0.itemText != nil && max($0.itemText!.de.count, $0.itemText!.en.count) <= 90 }, "Item-Plan vollständig: \(c.name)")
        soll(c.phasen.allSatisfy { ph in (ph.halter ?? []).allSatisfy { $0.items.count <= 3 } }, "Höchstens drei Items je Unit: \(c.name)")
    }
    soll(items.allSatisfy { Daten.bild($0).size.width > 0 }, "Alle \(items.count) Item-Bilder vorhanden")

    let gueltig = Set(Rang.allCases.map(\.rawValue)), w = Wissen.basis
    soll(w.regeln.compactMap(\.rang).allSatisfy { !$0.isEmpty && $0.allSatisfy(gueltig.contains) }, "Rang-Angaben gültig")
    func ids(_ r: Rang, _ comp: Int, _ s: Int, _ n: Int, _ lv: Int) -> [String] {
        Wissen.auswahl(SpielLage(runde: Runde(stage: s, round: n), level: lv, gold: 40, hp: 70, comp: plan.comps[comp], rang: r), maximal: 40, jeThema: 40).map(\.id)
    }
    soll(ids(.ohne, 1, 4, 5, 7).contains("rang-ohne") && !ids(.diamant, 1, 4, 5, 7).contains("rang-ohne"), "Einstufungsregel nur ohne Rang")
    soll(ids(.diamant, 1, 2, 5, 5).contains("rang-reroll") && !ids(.ohne, 1, 2, 5, 5).contains("rang-reroll") && ids(.meister, 1, 3, 2, 6).contains("rang-nutzen"), "Regeln ab Diamond und Master")
    let p = { (r: Rang) in ClaudeCoach.baueSystemPrompt(plan: plan, rang: r) }
    soll(p(.ohne).contains("Standard ist Fast 8") && !p(.meister).contains("Standard ist Fast 8") && p(.meister).contains("Ab Diamond"), "Grundwissen je Rang")
    let oben = Wissen.auswahl(SpielLage(runde: Runde(stage: 2, round: 4), level: 4, gold: 12, hp: 90, comp: plan.comps[1])).map(\.id)
    soll(oben.contains("karussell-2"), "Karussellregel kommt beim Karussell an")

    let z = w.zeitlos
    soll(z.regeln.count >= 40 && z.regeln.allSatisfy { ($0.units ?? []).isEmpty } && z.regeln.count < w.regeln.count, "Zeitlose Regeln ohne Set-Champions")
    soll(w.passend(zu: "19.3").regeln.count == w.regeln.count && w.passend(zu: "20.1").regeln.count == z.regeln.count && w.passend(zu: "").regeln.count == w.regeln.count, "Neues Set nutzt nur zeitlose Regeln")
    let namen = Set(Daten.ladeChampionIds().keys).filter { $0.count >= 4 }
    let fremd = z.regeln.filter { r in r.de.split(whereSeparator: { !$0.isLetter }).contains { namen.contains($0.lowercased()) } }.map(\.id)
    soll(fremd.isEmpty, "Keine Champion-Namen im zeitlosen Wissen \(fremd)")
    let meta = MetaResearchAgent.baueMetaPrompt(patch: "20.1", rang: .ohne, kuerzel: ["Blue Buff"])
    soll(z.regeln.filter { $0.rang?.contains("ohne") ?? true }.allSatisfy { meta.contains($0.de) } && !meta.contains("Seraphine frei"), "Meta-Check bekommt das zeitlose Wissen")
    soll(CoachModell.meta.first == .opus && CoachModell.opus.cliName == "claude-opus-5-6" && !CoachModell.live.contains(.opus), "Opus 5.6 nur für den Meta-Check")
    let gebaut = MetaResearchAgent.pruefeAufbau([["slug": "eins", "reihenfolge": ["Blue Buff", "Quatsch"], "phasen": [["ab": "2-1", "board": ["Olaf"], "halter": [["unit": "Vayne", "items": ["blue buff", "Quatsch"]], ["unit": "Niemand", "items": ["Blue Buff"]]], "itemText": ["de": "a", "en": "b"]]]]], slugs: ["eins"])
    soll(gebaut.first?.itemplan?.reihenfolge.map(\.name) == ["Blue Buff"] && gebaut.first?.phasen.first?.halter?.map(\.unit.name) == ["Vayne"] && gebaut.first?.phasen.first?.itemText?.en == "b", "Meta-Check: Item-Plan ohne erfundene Items")
}

private final class Kasten: @unchecked Sendable { var text = "" }

private func regel(_ id: String, _ thema: String = "eco", ab: String? = nil, bis: String? = nil, gold: Bereich? = nil, hp: Bereich? = nil, stil: [String]? = nil, prio: Int = 2, sofort: Bool = false) -> Regel {
    Regel(id: id, thema: thema, ab: ab, bis: bis, level: nil, gold: gold, hp: hp, stil: stil, units: nil, prio: prio, sofort: sofort, de: id, en: id, quelle: nil, patch: nil)
}

private func pruefeWissen(_ soll: (Bool, String) -> Void) {
    let c = Daten.plan.comps[1]
    let basis = WissensBasis(patch: "19.2", stand: "", grundlagen: [], regeln: [
        regel("spaet", ab: "5-1", prio: 3),
        regel("passt", ab: "3-1", bis: "3-7", gold: Bereich(von: 50, bis: nil), sofort: true),
        regel("arm", gold: Bereich(von: nil, bis: 20), prio: 3, sofort: true),
        regel("fast8", stil: ["fast8"], prio: 3),
        regel("reroll", stil: ["reroll"]),
        regel("immer", prio: 1),
        regel("hp", "hp", hp: Bereich(von: nil, bis: 40), sofort: true)
    ])
    let lage = SpielLage(runde: Runde(stage: 3, round: 2), level: 6, gold: 54, hp: nil, comp: c)
    soll(Wissen.auswahl(lage, aus: basis).map(\.id) == ["passt", "reroll", "hp", "immer"], "Regelauswahl nach Lage")
    soll(Wissen.sofortRegel(lage, aus: basis)?.id == "passt", "Sofort-Regel nur bei sicherer Lage")
    let w = Wissen.basis
    let bilder = Set(Daten.plan.comps.flatMap(\.board).map(\.bild))
    soll(w.regeln.count >= 40 && Set(w.regeln.map(\.id)).count == w.regeln.count && w.regeln.allSatisfy { r in
        [r.ab, r.bis].allSatisfy { $0 == nil || Runde.lesen($0!) != nil } && (r.units ?? []).allSatisfy(bilder.contains) && !r.de.isEmpty && !r.en.isEmpty && r.quelle != nil && r.patch != nil
            && (r.sofort != true || max(r.de.count, r.en.count) <= 110)
    }, "Wissensbasis geladen und lesbar")
    let faelle: [(Int, Int, Int, Int, Int?, Int?, String?)] = [
        (1, 2, 1, 3, 10, nil, "lv4"),
        (3, 2, 1, 4, 12, nil, "jax-seraphine"),
        (4, 3, 2, 5, 30, nil, "lv6"),
        (1, 3, 2, 6, 54, 80, "slowroll6"),
        (1, 3, 5, 6, 30, 70, "reroll-sparen"),
        (0, 3, 5, 7, 60, 70, "slowroll7"),
        (4, 4, 1, 7, 50, 35, "lv8-kritisch"),
        (4, 4, 2, 7, 60, 70, "lv8"),
        (2, 4, 2, 7, 20, 70, "lv8-arm"),
        (2, 4, 2, 8, 40, 70, "roll8"),
        (4, 4, 5, 8, 40, 30, "hp-lv8"),
        (1, 4, 3, 6, 30, 25, "hp-reroll"),
        (4, 5, 1, 8, 60, 70, "lv9"),
        (4, 5, 3, 8, 30, 20, "hp-allin"),
        (4, 5, 5, 9, 40, 60, "fuenfkosten"),
        (1, 2, 2, 4, nil, nil, nil)
    ]
    for f in faelle {
        let l = SpielLage(runde: Runde(stage: f.1, round: f.2), level: f.3, gold: f.4, hp: f.5, comp: Daten.plan.comps[f.0])
        let id = Wissen.sofortRegel(l)?.id
        soll(id == f.6, "Tipp \(Daten.plan.comps[f.0].name) \(f.1)-\(f.2) Lv \(f.3): \(id ?? "keiner")")
    }
    soll(SpielLage.stilSchluessel("Reroll auf Level 6") == "reroll6" && SpielLage.stilSchluessel("Fast 8") == "fast8", "Stil erkannt")
}

@MainActor func pruefePartien(_ soll: (Bool, String) -> Void, _ demo: PartienSpeicher, _ vorschau: CGImage) {
    for (t, e) in [("4TH PLACE", 4), ("You finished 2nd", 2), ("1st Place!", 1), ("7. Platz", 7), ("Platz 3", 3), ("VICTORY", nil), ("Top 4", nil), ("Stage 4-1", nil), ("Platz 12", nil), ("14th place", nil)] as [(String, Int?)] {
        soll(PlatzLeser.platz(aus: [TextZeile(text: t, hoehe: 0.02)]) == e, "Platzierung lesen: \(t)")
    }
    soll(PlatzLeser.platz(aus: [TextZeile(text: "5th", hoehe: 0.06)]) == 5 && PlatzLeser.platz(aus: [TextZeile(text: "5th", hoehe: 0.02)]) == nil, "Einzelne Platzzahl nur in großer Schrift")
    for n in [1, 4, 8] {
        let i = ImageRenderer(content: Text("\(platzText(n, .en).uppercased()) PLACE").font(.system(size: 60, weight: .bold)).foregroundStyle(.white).frame(width: 1440, height: 810).background(Color(red: 0.08, green: 0.1, blue: 0.2)))
        soll(PlatzLeser.lesen(i.cgImage!) == n, "Endbild lesen: \(n)")
    }

    let ordner = FileManager.default.temporaryDirectory.appending(path: "tft-partien-test-\(UUID().uuidString)")
    defer { try? FileManager.default.removeItem(at: ordner) }
    let c = Daten.plan.comps, t0 = Date(timeIntervalSince1970: 1_790_000_000)
    let sp = PartienSpeicher(ordner: ordner)
    func runde(_ s: Int, _ r: Int, _ i: Int, _ min: Double) { sp.neueRunde(Runde(stage: s, round: r), comp: c[i], patch: "19.2", level: 6, hp: 50, jetzt: t0.addingTimeInterval(min * 60)) }
    let bild = Data([1, 2, 3])
    runde(1, 2, 0, 0)
    soll(sp.partien.isEmpty && !sp.bildFaellig(c[0]), "Vor 2-1 wird nichts gespeichert")
    runde(2, 1, 1, 3)
    soll(sp.partien.count == 1 && sp.partien[0].comps.map(\.name) == [c[1].name] && sp.bildFaellig(c[1]), "Partie ab 2-1")
    sp.merkeBild(bild, comp: c[1])
    soll(!sp.bildFaellig(c[1]), "Ein Bild je Runde")
    runde(3, 2, 2, 10)
    sp.merkeBild(bild, comp: c[2])
    soll(sp.partien[0].comps.count == 2 && sp.partien[0].aufnahmen.map(\.runde) == ["2-1", "3-2"], "Screenshot je gespielter Comp")
    runde(3, 4, 2, 12)
    soll(!sp.bildFaellig(c[2]), "Kein Bild vom Karussell")
    runde(3, 1, 2, 12)
    soll(sp.partien[0].runde.text == "3-4", "Runde läuft nie zurück")
    sp.beenden()
    runde(3, 5, 2, 14)
    soll(sp.partien.count == 1 && sp.laeuft, "Nach Neustart der Leiste dieselbe Partie")
    sp.gelesen(platz: 3, jpg: { bild })
    sp.gelesen(platz: nil, jpg: { bild })
    sp.gelesen(platz: 3, jpg: { bild })
    soll(sp.partien[0].platz == nil, "Platzierung braucht zwei gleiche Lesungen")
    sp.gelesen(platz: 3, jpg: { bild }, jetzt: t0.addingTimeInterval(30 * 60))
    soll(sp.partien[0].platz == 3 && sp.partien[0].endbild != nil && !sp.laeuft, "Platzierung und Endbild gespeichert")
    runde(5, 1, 2, 32)
    soll(sp.partien.count == 1 && !sp.laeuft, "Zuschauen nach dem Aus zählt nicht als neue Partie")
    runde(1, 1, 3, 40)
    runde(2, 2, 3, 44)
    runde(4, 5, 3, 60)
    runde(2, 1, 0, 80)
    soll(sp.partien.count == 3 && sp.partien[0].comp?.name == c[0].name && sp.partien[1].runde.text == "4-5", "Nächste Partie wird erkannt")
    sp.beenden()
    sp.setzePlatz(1, fuer: sp.partien[0].id)
    let b = PartienBilanz(sp.partien)
    soll(b.spiele == 3 && b.gewertet == 2 && b.siege == 1 && b.schnitt == 2 && sp.ohnePlatz == 1, "Bilanz")
    soll(PartienSpeicher(ordner: ordner).partien == sp.partien, "Verlauf übersteht Neustart")
    try? Data("kaputt".utf8).write(to: ordner.appending(path: "partien.json"))
    let neu = PartienSpeicher(ordner: ordner)
    soll(neu.partien.isEmpty && ((try? FileManager.default.contentsOfDirectory(atPath: ordner.path)) ?? []).contains { $0.hasPrefix("partien-defekt") }, "Kaputte Datei bleibt gesichert")

    let blind = PartienSpeicher(ordner: FileManager.default.temporaryDirectory.appending(path: "tft-blind-\(UUID().uuidString)"))
    blind.neueRunde(Runde(stage: 2, round: 1), comp: c[0], patch: "19.2", level: nil, hp: nil)
    blind.neueRunde(Runde(stage: 2, round: 2), comp: c[0], patch: "19.2", level: 5, hp: 90)
    blind.neueRunde(Runde(stage: 2, round: 3), comp: c[0], patch: "19.2", level: nil, hp: nil)
    soll(blind.aktive?.level == 5 && blind.aktive?.hp == 90 && blind.aktive?.round == 3, "Runde ohne gelesenes Level läuft weiter")
    try? FileManager.default.removeItem(at: blind.ordner)

    let jpg = PartienSpeicher.jpg(vorschau)!
    for (comp, platz, ende, level, vor, dauer) in [(4, 6, Runde(stage: 5, round: 3), 8, 75, 31), (0, 2, Runde(stage: 6, round: 5), 9, 51, 37), (1, nil, Runde(stage: 5, round: 5), 7, 27, 33), (2, 1, Runde(stage: 6, round: 6), 9, 3, 38)] as [(Int, Int?, Runde, Int, Double, Double)] {
        let t = Date().addingTimeInterval(-vor * 3600), schluss = t.addingTimeInterval(dauer * 60)
        demo.neueRunde(Runde(stage: 2, round: 1), comp: c[comp], patch: "19.2", level: 4, hp: 90, jetzt: t)
        demo.merkeBild(jpg, comp: c[comp])
        demo.neueRunde(ende, comp: c[comp], patch: "19.2", level: level, hp: 20, jetzt: schluss)
        demo.merkeBild(jpg, comp: c[comp])
        if platz != nil { for _ in 0..<2 { demo.gelesen(platz: platz, jpg: { jpg }, jetzt: schluss) } } else { demo.beenden() }
    }
}

@MainActor func pruefePivot(_ soll: (Bool, String) -> Void, _ d: UserDefaults, _ rat: LiveRat) {
    let comps = Daten.plan.comps
    let z = Zustand(d: d, schluesselbund: nil)
    z.waehle(1)
    z.uebernehme(Runde(stage: 4, round: 1))
    z.rat = rat
    soll(z.uebernimmPivot(rat) && z.compIndex == 0 && z.rat != nil && z.phase == comps[0].index(fuer: Runde(stage: 4, round: 1)), "Empfohlener Pivot stellt den Plan sofort um")
    z.uebernehme(Runde(stage: 5, round: 6))
    soll(z.compIndex == 0 && z.wechsel?.von == 1 && z.wechsel?.runde == "4-1", "Pivot bleibt in den nächsten Runden")
    soll(z.wechsel?.zeile(comps).contains("von \(comps[1].name) auf \(comps[0].name)") == true, "Coach bekommt den Wechsel in jeder Anfrage")
    let zurueck = LiveRat.parsen(aus: #"{"aktion":"PIVOT","empfehlung":"Pivot to Renegade Qiyana now.","pivot":{"empfohlen":true,"comp":null,"grund":""}}"#, comps: comps, dauerMs: 1)!
    soll(zurueck.pivotCompIndex == 1, "Pivot-Ziel aus der Empfehlung gelesen")
    soll(!z.uebernimmPivot(zurueck) && z.compIndex == 0, "Kein Hin und Her zurück zur alten Comp")
    let neuGestartet = Zustand(d: d, schluesselbund: nil)
    soll(neuGestartet.compIndex == 0 && neuGestartet.wechsel == z.wechsel, "Pivot übersteht einen Neustart der App")
    z.rat = nil
    z.pivotUmschalten()
    soll(z.compIndex == 1 && z.wechsel == nil, "Pivot rückgängig")
    z.uebernehme(Runde(stage: 6, round: 1))
    soll(!z.uebernimmPivot(rat) && z.compIndex == 1, "Rückgängig gemachter Pivot kommt nicht von selbst wieder")
    z.uebernehme(Runde(stage: 1, round: 1))
    z.uebernehme(Runde(stage: 3, round: 5))
    soll(z.uebernimmPivot(rat) && z.compIndex == 0, "Neue Partie darf wieder wechseln")
    z.uebernehme(Runde(stage: 1, round: 2))
    soll(z.compIndex == 1 && z.wechsel == nil, "Neue Partie startet mit der gewählten Comp")
}

private func pruefeItems(_ soll: (Bool, String) -> Void) {
    let vayne = mitVayneAb41(Daten.plan.comps[2])
    let bow = "da_component_recurvebow", rod = "da_component_needlesslylargerod", cloak = "da_component_negatroncloak", glove = "da_component_sparringgloves", vest = "da_component_chainvest"
    let rage = "da_guinsoosrageblade", kraken = "da_krakensfury", lw = "da_lastwhisper", garg = "da_gargoylestoneplate", rot = "da_redbuff"
    func t(_ unit: String?, _ items: [String], x: Double = 600, sicher: Bool = true) -> Traeger { Traeger(unit: unit, sicher: sicher, items: items, unbekannt: 0, balken: CGPoint(x: x, y: 500), bankplatz: nil) }
    func roh(_ items: [String], x: Double = 600) -> ItemTraeger { ItemTraeger(balken: CGPoint(x: x, y: 500), items: items, unbekannt: 0, bankplatz: nil) }
    func rat(_ ab: Int, _ l: ItemLage) -> ItemRat { ItemPlaner.rat(comp: vayne, phaseIndex: ab, lage: l) }
    let rezepte = ItemBuch.alle.filter { $0.aus != nil }
    soll(ItemBuch.alle.count > 130 && rezepte.count == 39 && rezepte.allSatisfy { $0.aus!.allSatisfy { ItemBuch.nach[$0]?.art == .komponente } } && ItemBuch.alle.allSatisfy { Daten.bild($0.bild).size.width > 0 }, "Item-Buch: Rezepte und Bilder")
    soll(Daten.plan.comps.allSatisfy { c in (c.items + c.phasen.flatMap { $0.halter ?? [] }).flatMap(\.items).allSatisfy { ItemBuch.rezept($0.bild) != nil } }, "Jedes Plan-Item hat ein Rezept")

    let phase = 3
    let r1 = rat(phase, ItemLage(traeger: [t("vayne", [rage, lw])], lager: [bow, cloak, rod]))
    soll(r1.status[0] == [.da, .bauen(bow, cloak), .da] || r1.status[0] == [.da, .bauen(cloak, bow), .da], "Getragene Items werden abgehakt, das fehlende ist baubar")
    soll(r1.schritte.map(\.item.bild) == [kraken] && r1.schritte.first?.unit.bild == "vayne", "Nur das fehlende Item wird gefordert")
    let r2 = rat(phase, ItemLage(traeger: [t("vayne", [rage, kraken, lw]), t("taric", [garg], x: 800)]))
    soll(r2.fertig && r2.schritte.isEmpty && r2.naechstes == nil, "Alles getragen: nichts mehr bauen")
    let r3 = rat(phase, ItemLage(traeger: [t("varus", [rage, kraken])], lager: [bow, glove]))
    soll(r3.status[0][0] == .anderswo("Varus") && r3.status[0][1] == .anderswo("Varus") && r3.schritte.map(\.item.bild) == [lw], "Items auf dem Zwischenträger werden nicht doppelt gebaut")
    let r4 = rat(phase, ItemLage(traeger: [t("vayne", [rot, rage, "da_infinityedge"])], lager: [bow, cloak, bow, glove]))
    soll(r4.status[0] == [.da, .ersetzt, .ersetzt] && !r4.schritte.contains { $0.unit.bild == "vayne" }, "Volle Unit bekommt kein viertes Item")
    let r5 = rat(phase, ItemLage(traeger: [t("vayne", [rot])], lager: [bow, rod, bow, cloak, bow, glove]))
    soll(r5.schritte.filter { $0.unit.bild == "vayne" }.count == 2 && r5.status[0].last == .ersetzt, "Nur freie Plätze werden belegt")
    let r6 = rat(phase, ItemLage(traeger: [t("vayne", [bow])], lager: [rod]))
    soll(r6.schritte.map(\.item.bild) == [rage], "Teil auf dem Champion wird vollendet")
    let r7 = rat(phase, ItemLage(lager: [bow]))
    if case .fehlt(let f)? = r7.naechstes?.status { soll(r7.schritte.isEmpty && f == [rod], "Fehlende Komponente wird genannt") } else { soll(false, "Fehlende Komponente wird genannt") }
    let r8 = rat(phase, ItemLage(lager: [bow, cloak, vest]))
    soll(r8.schritte.map(\.item.bild) == [kraken], "Baubares Item geht vor, Teile werden nicht doppelt verplant")
    let r9 = rat(phase, ItemLage(lager: [garg]))
    soll(r9.schritte.map(\.item.bild) == [garg] && r9.schritte.first?.status == .anlegen, "Fertiges Item auf der Bank wird angelegt")
    let r10 = rat(phase, ItemLage(traeger: [t("vayne", ["da_guinsoosragebladeradiant"])]))
    soll(r10.status[0][0] == .da, "Strahlendes Item zählt")
    let qiyana = ItemPlaner.rat(comp: Daten.plan.comps[1], phaseIndex: 2, lage: ItemLage(traeger: [t("qiyana", ["da_handofjustice"])]))
    soll(qiyana.status[0].filter { $0 == .da }.count == 1, "Doppelt geplantes Item zählt einzeln")

    let r11 = rat(4, ItemLage(traeger: [t("olaf", ["da_component_giantsbelt", garg])], lager: ["da_component_chainvest"]))
    soll(r11.schritte.contains { $0.item.bild == "da_sunfirecape" && $0.unit.bild == "olaf" }, "Zwischenträger wird weitergebaut")
    let r12 = rat(phase, ItemLage(traeger: [t("vayne", [rage])], lager: ["da_giantslayer"]))
    soll(r12.schritte.map(\.item.bild) == ["da_giantslayer"] && r12.schritte.first?.unit.bild == "vayne", "Fertige Alternative wird angelegt")

    let belt = "da_component_giantsbelt", sonne = "da_sunfirecape", morello = "da_morellonomicon", garMitWest = ItemLage(traeger: [t("vayne", [rot]), t("zac", [garg], x: 800)], lager: [belt, vest])
    let r13 = rat(4, garMitWest)
    soll(!r13.schritte.contains { $0.item.bild == sonne } && r13.status.flatMap { $0 }.contains(.ersetzt), "Zweites Antiheal wird nicht gebaut")
    soll(rat(4, ItemLage(traeger: [t("zac", [garg])], lager: [belt, vest])).schritte.contains { $0.item.bild == sonne }, "Erstes Antiheal wird gebaut")
    soll(rat(4, ItemLage(traeger: [t("katarina", [rot]), t("zac", [garg], x: 800)], lager: [belt, vest])).schritte.contains { $0.item.bild == sonne }, "Antiheal auf einer Unit außerhalb des Zielboards zählt nicht")
    soll(ItemSperre.verstoss("Baue Sunfire Cape auf Zac.", vayne, garMitWest)?.item == sonne && ItemSperre.verstoss("Baue Sunfire Cape auf Zac.", vayne, ItemLage()) == nil, "Rat zu einem zweiten Antiheal wird gesperrt")
    soll(ItemSperre.verstoss("Kein Sunfire Cape, Red Buff reicht.", vayne, garMitWest) == nil && ItemSperre.verstoss("Sunfire Cape auf Zac lassen.", vayne, ItemLage(traeger: [t("zac", [sonne])])) == nil, "Hinweis auf das vorhandene Antiheal bleibt")
    soll(Daten.standardPlan.comps.allSatisfy { c in c.phasen.map { $0.halter ?? c.items }.allSatisfy { $0.flatMap(\.items).filter { Antiheal.ist($0.bild) }.count <= 1 } }, "Kein Plan enthält zwei Antiheal-Items")
    let hinten = [HexPlatz(name: "Zac", bild: "zac", kosten: 1, row: 1, col: 0, rolle: "tank"), HexPlatz(name: "Olaf", bild: "olaf", kosten: 1, row: 0, col: 3, rolle: "tank"), HexPlatz(name: "Taric", bild: "taric", kosten: 1, row: 0, col: 2, rolle: "tank"), HexPlatz(name: "Yorick", bild: "yorick", kosten: 1, row: 0, col: 4, rolle: "tank")]
    let vorn = Stellung.richte(hinten, garMitWest)
    soll(vorn[0].row == 0 && vorn[0].col == 3 && vorn[1].row == 1 && vorn[1].col == 0 && Stellung.richte(hinten, nil) == hinten && Stellung.richte(vorn, garMitWest) == vorn, "Gargoyle-Träger steht vorne in der Mitte")
    let texte = ItemPlaner.zeilen(garMitWest, rat: r13, comp: vayne).joined(separator: "\n")
    soll(texte.contains("Antiheal ist im Team: Red Buff auf Vayne") && texte.contains("Gargoyle Stoneplate trägt: Zac") && texte.contains("Resistenz-Senkung fehlt noch. Zu dieser Comp passt: Last Whisper (Recurve Bow + Sparring Gloves) oder Evenshroud (Giant's Belt + Negatron Cloak). Falsche Schadensart, nicht dafür bauen: Void Staff und Ionic Spark."), "Coach erfährt Antiheal, Senkung und Gargoyle")
    soll(ItemPlaner.zeilen(ItemLage(traeger: [t("taric", ["da_evenshroud"])]), rat: r13, comp: vayne).contains { $0 == "Resistenz-Senkung ist im Team: Evenshroud auf Taric." }, "Senkung auf dem Tank zählt")
    soll(Senkung.zeile(ItemLage(lager: ["da_lastwhisper"]), vayne) == "Resistenz-Senkung liegt fertig auf der Item-Bank: Last Whisper. Jetzt anlegen.", "Fertige Senkung auf der Bank wird erkannt")
    soll(Daten.standardPlan.comps.map { Senkung.passend($0).count } == [2, 4, 2, 2, 2, 2], "Senkung passt zum Schaden der Comp")

    var g = ItemGedaechtnis()
    func neu(_ s: ItemStand) { g.neu(s, comp: vayne, phaseIndex: phase) }
    let voll = ItemStand(traeger: [roh([rage, lw]), roh([garg], x: 800)], lager: [bow], balken: 8)
    neu(voll)
    soll(g.lage.traeger.map(\.unit) == ["vayne", "taric"] && g.lage.traeger.allSatisfy { !$0.sicher }, "Träger aus dem Plan vermutet")
    soll(g.fraglich.count == 2, "Unbestätigte Träger gehen an den Coach")
    neu(ItemStand(traeger: [], lager: [], kampf: true, balken: 5))
    soll(g.fraglich.isEmpty, "Im Kampf wird nicht nach Trägern gefragt")
    neu(ItemStand(traeger: [], lager: [bow, cloak], balken: 0))
    neu(ItemStand(traeger: [], lager: [bow, cloak], balken: 0))
    soll(g.lage.traeger.count == 2 && g.lage.lager == [bow, cloak], "Kampf und leeres Feld löschen nichts, Item-Bank bleibt aktuell")
    neu(ItemStand(traeger: [], lager: [], balken: 90, imSpiel: false))
    soll(g.lage.lager == [bow, cloak], "Ladebildschirm zählt nicht")
    g.benannt(g.lage.traeger, [BankPlatz("Varus 90"), BankPlatz("Taric 40")])
    soll(g.lage.traeger.map(\.unit) == ["varus", "taric"] && g.lage.traeger.map(\.sicher) == [true, false], "Coach benennt den Träger")
    neu(ItemStand(traeger: [roh([rage, lw, kraken], x: 900), roh([garg], x: 500)], lager: [], balken: 8))
    soll(g.lage.traeger.first?.unit == "varus" && g.lage.traeger.first?.sicher == true, "Name bleibt nach Umstellen und neuem Item")
    let weniger = ItemStand(traeger: [roh([garg], x: 500)], lager: [rage, lw, kraken], balken: 7)
    neu(weniger)
    soll(g.lage.traeger.count == 2, "Ein einzelner Ausfall zählt nicht")
    neu(weniger)
    soll(g.lage.traeger.count == 1, "Verkaufte Unit verschwindet nach Bestätigung")

    let l = ItemLage(traeger: [t("vayne", [rage, kraken, lw])])
    soll(ItemPlaner.ueberholt("Build Last Whisper on Vayne now", rat: rat(phase, l), lage: l) && !ItemPlaner.ueberholt("Slam Bramble Vest on Taric", rat: rat(phase, l), lage: l), "Überholter Item-Tipp wird ausgeblendet")
    soll(ItemPlaner.zeilen(l, rat: rat(phase, l), comp: vayne).joined().contains("Vayne = Guinsoo's Rageblade, Kraken's Fury, Last Whisper"), "Coach erfährt die getragenen Items")
}

private func pruefeZielboard(_ soll: (Bool, String) -> Void) {
    let comps = Daten.plan.comps
    for c in comps { for p in c.phasen {
        guard let m = p.kurz.firstMatch(of: /Level (\d+)/), let level = Int(m.1), level >= 7 else { continue }
        soll(p.board.count == level, "\(c.name) \(p.ab): Board füllt Level \(level)")
    } }
    let kayle = comps.first { $0.name.contains("Kayle") }!
    let i42 = kayle.phasen.firstIndex { $0.ab == "4-2" }!, i52 = kayle.phasen.firstIndex { $0.ab == "5-2" }!
    for i in [i42, i52] { soll(kayle.zielBoard(level: 8, phaseIndex: i).count == 8 && kayle.zielBoard(level: 8, phaseIndex: i).contains { $0.bild == "mel" }, "Mel gehört auf Level 8 dazu, Phase \(kayle.phasen[i].ab)") }
    soll(comps.allSatisfy { c in (3...9).allSatisfy { l in c.phasen.indices.allSatisfy { i in let z = c.zielBoard(level: l, phaseIndex: i); return Set(z.map(\.bild)).count == z.count && z.count <= max(l, c.phasen[i].board.count) } } }, "Zielboard ohne Doppelte und nie zu groß")
    soll(kayle.fehlend(["Mel", "mel", "Teemo", "Draven"], level: 8, phaseIndex: i52).map(\.name) == ["Mel"], "Fehlende Unit nur aus dem Zielboard, ohne Doppelte")
    soll(kayle.fehlend(["Mel"], level: 8, phaseIndex: i52, gekauft: ["mel"]).isEmpty, "Gekaufte Unit fehlt nicht mehr")
    let zeilen = kayle.zielZeilen(level: 8, phaseIndex: i52, fehlt: kayle.fehlend(["Mel"], level: 8, phaseIndex: i52)).joined(separator: "\n")
    soll(zeilen.contains("Zielboard für Level 8") && zeilen.contains("Mel (4)") && zeilen.contains("Fehlte zuletzt im Zielboard: Mel"), "Coach bekommt Zielboard und fehlende Unit")
    let rat = LiveRat.parsen(aus: #"{"aktion":"ROLLEN","schritt":"Rolle bis 20 Gold.","empfehlung":"Mel fehlt.","fehlt":["Mel",null,3]}"#, comps: comps)
    soll(rat?.fehlt == ["Mel"] && rat?.schritt == "Rolle bis 20 Gold", "Fehlt und Schritt gelesen")
    let teil = LiveRat.teilweise(aus: #"{"aktion":"ROLLEN","kaufen":[],"schritt":"Rolle bis 10 Gold","empfehlung":"Weiter.""#, vorher: rat)
    soll(teil?.fehlt == ["Mel"] && teil?.schritt == "Rolle bis 10 Gold", "Fehlende Unit bleibt während der nächsten Prüfung stehen")
    soll(LiveRat.parsen(aus: #"{"aktion":"HALTEN","empfehlung":"x","schritt":"\#(String(repeating: "x", count: 60))"}"#, comps: comps)?.schritt == nil, "Zu langer Schritt fällt auf die Aktion zurück")
    let system = ClaudeCoach.baueSitzungsPrompt(plan: Daten.plan)
    soll(system.contains("traeger, fehlt, items") && system.contains("aktion, schritt, kaufen, ablauf, empfehlung"), "Sitzung fragt nach Schritt und fehlenden Units")
    soll(ShopAbgleich.erkenneHud(aus: ["Lvl. 8", "34", "Mel"]).shopNamen == ["Mel"] && HudStand(level: 8, gold: 34, shopNamen: []).mitShop(["Mel 4"]).shopAlle == ["mel"], "Mel wird im Shop gelesen")
}

private func tafel(_ text: String, rund: CGFloat = 0) -> CGImage {
    let c = CGContext(data: nil, width: 400, height: 100, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    c.setFillColor(CGColor(red: 0.07, green: 0.13, blue: 0.15, alpha: 1)); c.fill(CGRect(x: 0, y: 0, width: 400, height: 100))
    c.setFillColor(CGColor(red: rund, green: 0.4, blue: 0.4, alpha: 1)); c.fill(CGRect(x: 300, y: 0, width: 100, height: 100))
    c.textPosition = CGPoint(x: 20, y: 40)
    CTLineDraw(CTLineCreateWithAttributedString(NSAttributedString(string: text, attributes: [.font: NSFont.boldSystemFont(ofSize: 26), .foregroundColor: NSColor.white])), c)
    return c.makeImage()!
}

private func pruefeSparsam(_ soll: (Bool, String) -> Void) {
    let feld = [CGRect(x: 0, y: 0, width: 0.5, height: 1)]
    func gleich(_ a: CGImage, _ b: CGImage) -> Bool { Abdruck(a, feld).gleicht(Abdruck(b, feld)) }
    soll(gleich(tafel("39"), tafel("39", rund: 1)), "Änderung neben dem Text löst kein neues Lesen aus")
    let zahlen = (0...9).map { tafel("3\($0)") }
    soll(zahlen.indices.allSatisfy { a in zahlen.indices.allSatisfy { a == $0 || !gleich(zahlen[a], zahlen[$0]) } }, "Jede andere Ziffer fällt auf")
    let fertig = DispatchSemaphore(value: 0), werte = Kasten()
    Task.detached {
        let s = Lesespeicher<Int>(), t = Date()
        var n = 0
        func lies(_ b: CGImage, _ sek: Double) async -> Int { await s.lies(b, jetzt: t.addingTimeInterval(sek)) { _ in n += 1; return Lesung(wert: n, stellen: feld, sicher: true) } }
        var w: [Int] = []
        for (b, sek) in [("39", 0.0), ("39", 1.5), ("38", 3), ("38", 4.5), ("38", 9.1)] { w.append(await lies(tafel(b), sek)) }
        werte.text = w.map(String.init).joined(separator: ",")
        fertig.signal()
    }
    fertig.wait()
    soll(werte.text == "1,1,2,2,3", "Gelesen wird bei Änderung und spätestens nach sechs Sekunden: \(werte.text)")
    var takt = PlatzTakt()
    soll((0..<8).map { _ in takt.faellig(imSpiel: true, erwartet: false) } == [false, false, false, true, false, false, false, true], "Platzierung im Spiel jede vierte Runde")
    soll(takt.faellig(imSpiel: false, erwartet: false) && takt.faellig(imSpiel: nil, erwartet: false) && takt.faellig(imSpiel: true, erwartet: true), "Platzierung am Ende sofort")
    let schwarz = CGContext(data: nil, width: 1920, height: 1080, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    schwarz.setFillColor(CGColor(gray: 0, alpha: 1)); schwarz.fill(CGRect(x: 0, y: 0, width: 1920, height: 1080))
    soll(Bildpruefung.schwarz(schwarz.makeImage()!) && !Bildpruefung.schwarz(tafel("39")), "Schwarzes Bild wird verworfen")
}

func pruefeFensterlage(_ soll: (Bool, String) -> Void) {
    let hudAlt = HudStand(level: 5, gold: 20, shopNamen: [], shopAlle: ["annie", "zac"]), hudNeu = HudStand(level: 5, gold: 27, shopNamen: [], shopAlle: ["jax", "zoe"])
    soll(hudNeu.steht(vorher: hudNeu, alteRunde: hudAlt) && !hudNeu.steht(vorher: hudAlt, alteRunde: hudAlt) && !hudAlt.steht(vorher: hudAlt, alteRunde: hudAlt), "Der Coach startet, sobald Gold und Shop neu sind und zweimal gleich gelesen wurden")
    let halb = HudStand(level: 5, gold: 20, shopNamen: [], shopAlle: ["jax", "zoe"]), ohneGold = HudStand(level: 5, gold: nil, shopNamen: [], shopAlle: ["jax", "zoe"])
    soll(!halb.steht(vorher: halb, alteRunde: hudAlt) && !ohneGold.steht(vorher: ohneGold, alteRunde: hudAlt) && !hudNeu.steht(vorher: hudNeu, alteRunde: nil), "Altes oder fehlendes Gold wartet weiter")
    soll(ClaudeCoach.ansporn(geprueft: true).contains("Gold") && !ClaudeCoach.ansporn(geprueft: false).contains("Gold"), "Geprüft heißt es nur, wenn Runde, Level und Gold gelesen sind")
    let schirm = NSRect(x: 0, y: 0, width: 1440, height: 932)
    for coach in [Fensterlage.coach(auf: schirm), NSRect(x: 17, y: 107, width: 427, height: 472), NSRect(x: 17, y: 20, width: 427, height: 880), NSRect(x: 900, y: 20, width: 500, height: 880), NSRect(x: 0, y: 0, width: 1200, height: 900)] {
        let plan = Fensterlage.plan(neben: coach, auf: schirm, skala: 1.1)
        soll(schirm.contains(plan) && (coach.width == 1200 || !plan.intersects(coach)), "Planfenster frei neben dem Coach bei \(Int(coach.width)) × \(Int(coach.height))")
    }
    let fest = Fensterlage.obenFest(NSRect(x: 50, y: 300, width: 400, height: 200), NSSize(width: 100, height: 60))
    soll(fest == NSRect(x: 50, y: 440, width: 280, height: 60), "Größenänderung hält die Oberkante")
    let tief = Fensterlage.wachsend(NSRect(x: 17, y: 107, width: 427, height: 472), breite: 427, hoehe: 700, auf: schirm)
    soll(tief == NSRect(x: 17, y: 0, width: 427, height: 700), "Fenster wächst bis zum Rand und weicht dann nach oben aus")
    let gewachsen = NSRect(x: 24, y: 340, width: 650, height: 539)
    soll(Fensterlage.ausweichen(NSRect(x: 24, y: 400, width: 650, height: 165), gewachsen, auf: schirm) == NSRect(x: 24, y: 170, width: 650, height: 165), "Plan weicht dem gewachsenen Coach aus")
    soll(OverlayTeil.coach.schluessel != OverlayTeil.plan.schluessel, "Beide Fenster merken sich ihre Lage getrennt")
}

@MainActor private func pruefeBildsprache(_ soll: (Bool, String) -> Void) {
    let comps = Daten.plan.comps
    soll(AblaufSchritt("LEVEL 7 @4-1")?.text(.de) == "Level 7 auf 4-1" && AblaufSchritt("SUCHEN Jax 3")?.text(.en) == "Find Jax ★★★", "Ablauf wird gelesen")
    soll(["", "ROLLEN", "ROLLEN 400", "LEVEL 12", "SUCHEN Niemand", "SUCHEN Jax 9", "LEVEL 7 @9-9"].allSatisfy { AblaufSchritt($0) == nil }, "Unlesbare Schritte fallen weg")
    let r = LiveRat.parsen(aus: #"{"aktion":"ROLLEN","schritt":"Rolle bis 20 Gold","kaufen":["Jax"],"ablauf":["KAUFEN Jax","ROLLEN 20","LEVEL 6","SPAREN 50","Unfug"],"empfehlung":"Text.","level":6}"#, comps: comps)!
    soll(Bildsprache.offen(r, level: nil).map(\.art) == [.sparen], "Ablauf zeigt nur, was noch kommt")
    soll(LiveRat.teilweise(aus: #"{"aktion":"ROLLEN","schritt":"Rolle bis 20 Gold","kaufen":[],"ablauf":["SPAREN 50"],"empf"#, vorher: nil)?.ablauf == ["SPAREN 50"], "Ablauf kommt vor dem Text")
    let z = Bildsprache.items("Spear of Shojin auf Jax; Tear of the Goddess aufheben")
    soll(z?.count == 2 && z?[0].unit?.name == "Jax" && z?[0].teile.count == 2 && z?[1].halten == true, "Items als Bilder")
    soll(Bildsprache.items("B.F. Sword + Tear of the Goddess: Spear of Shojin auf Jax.")?.count == 1, "Item mit Rezept als Bild")
    let zwei = Bildsprache.items("2x Needlessly Large Rod für Rabadon's Deathcap auf Ahri aufheben")
    soll(zwei?.count == 1 && zwei?[0].teile.count == 2 && zwei?[0].halten == true && Bildsprache.items("Spear of Shojin für Yuumi aufheben")?.first?.teile == [], "Aufheben mit Ziel als Bild")
    soll(["Spear of Shojin nicht auf Jax", "Spear of Shojin auf Jax, wenn Vayne fehlt", "Item Remover auf Jax", "Alles gut."].allSatisfy { Bildsprache.items($0) == nil }, "Was kein Bild zeigen kann, bleibt Text")
}

@MainActor func pruefeAnweisung(_ ordner: String) {
    let comps = Daten.plan.comps, kayle = comps.first { $0.name.contains("Kayle") }!, i = kayle.phasen.count - 1
    func rat(_ aktion: String, _ schritt: String, _ kaufen: String, _ text: String, _ ablauf: String = "[]", _ items: String = "Shojin aus Tear und B.F. Sword für Mel bauen.") -> LiveRat {
        LiveRat.parsen(aus: #"{"aktion":"\#(aktion)","level":8,"gold":46,"hp":38,"kaufen":\#(kaufen),"schritt":"\#(schritt)","ablauf":\#(ablauf),"empfehlung":"\#(text)","items":"\#(items)","board":"Yorick mittig vor Kayle, Bard daneben.","fehlt":["Mel","Locke"],"pivot":{"empfohlen":false,"comp":null,"grund":"Kayle steht, bleib dabei."}}"#, comps: comps, dauerMs: 2900)!
    }
    func karte(_ r: LiveRat, _ breite: CGFloat, _ f: CGFloat, _ deck: Double, _ verkauf: [Verkauf] = []) -> some View {
        VStack(spacing: 5) {
            LiveFeedbackZeile(comp: kayle, rat: r, shopTreffer: [], ocrStand: HudStand(level: 8, gold: 46, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, fontSkala: f, verfuegbareBreite: breite, verkauf: verkauf, fehlt: kayle.fehlend(r.fehlt, level: 8, phaseIndex: i))
            Leiste(comp: kayle, index: i - 1, runde: "5-1", schmal: breite < 470, fontSkala: f, verfuegbareBreite: breite)
        }.frame(width: breite).environment(\.overlayStil, OverlayStil(deckkraft: deck))
    }
    let a = rat("ROLLEN", "Rolle bis 20 Gold", "[]", "Mel ist die achte Unit und fehlt dir. Verlierst du vorher, rolle weiter.", #"["SUCHEN Mel","SPAREN 50","LEVEL 9 @5-5"]"#, "Spear of Shojin auf Mel; Tear of the Goddess aufheben")
    let b = rat("KAUFEN", "Kaufe Mel", #"["Mel","Kayle"]"#, "Mel macht dein Board stärker als jedes Item.", #"["STELLEN Mel","VERKAUFEN Olaf","ROLLEN 20","SUCHEN Kayle 2"]"#, "Guinsoo's Rageblade auf Kayle")
    let v = [Verkauf(platz: 2, unit: "Karthus", grund: "bringt 50 Gold"), Verkauf(platz: 5, unit: "Ziggs", grund: "wird nicht mehr gebraucht")]
    let grund = LinearGradient(colors: [Color(red: 0.42, green: 0.27, blue: 0.62), Color(red: 0.16, green: 0.24, blue: 0.28), Color(red: 0.70, green: 0.62, blue: 0.66)], startPoint: .topLeading, endPoint: .bottomTrailing)
    speichere(HStack(alignment: .top, spacing: 20) {
        karte(a, 427, 1.1, 0.95, v)
        karte(b, 427, 1.1, 0.45, v)
        karte(a, 427, 1.1, 0)
        karte(b, 760, 1.4, 0.75)
    }.padding(20).background(grund), ordner + "/anweisung.png")
    let vayne = comps.first { $0.name.contains("Vayne") }!.fuer(.en)
    let bild = LiveRat.parsen(aus: #"{"aktion":"ROLLEN","level":8,"gold":38,"hp":66,"kaufen":[],"schritt":"Roll to 20 gold","ablauf":["SUCHEN Vayne 2","SPAREN 50","LEVEL 9 @5-5"],"empfehlung":"Two-star Vayne wins your next fights.","items":"Kraken's Fury auf Vayne","board":"","pivot":{"empfohlen":false,"comp":null,"grund":""}}"#, comps: comps)!
    speichere(LiveFeedbackZeile(comp: vayne, rat: bild, shopTreffer: [], ocrStand: HudStand(level: 8, gold: 38, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: false, sprache: .en, fontSkala: 1.1, verfuegbareBreite: 620, verkauf: [], fehlt: []).frame(width: 620).environment(\.overlayStil, OverlayStil(deckkraft: 1)), ordner + "/karte-en.png", skala: 3)
}
