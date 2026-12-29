import AppKit
import AVFoundation
import ScreenCaptureKit
import SwiftUI

@MainActor enum Uebungspartie {
    struct Schritt {
        let runde: String, level: [Int], gold: [Int], hp: Int, aktion: String, schritt: String, rat: String
        var kaufen: [String] = [], lager: [String] = [], fehlt: [String] = []
    }

    static let verlauf: [Schritt] = [
        .init(runde: "2-1", level: [3, 4], gold: [12, 8], hp: 100, aktion: "LEVELN", schritt: "Buy level 4", rat: "Then field your strongest four units."),
        .init(runde: "2-3", level: [4], gold: [18], hp: 94, aktion: "HALTEN", schritt: "Hold 10 gold", rat: "Keep interest and look for pairs."),
        .init(runde: "2-5", level: [4], gold: [28], hp: 86, aktion: "LEVELN", schritt: "Buy level 5", rat: "Level 5 now, then build interest.", lager: ["da_component_recurvebow", "da_component_tearofthegoddess"]),
        .init(runde: "3-1", level: [5], gold: [36], hp: 80, aktion: "HALTEN", schritt: "Hold 30 gold", rat: "Save for level 6 at 3-2."),
        .init(runde: "3-2", level: [5], gold: [44], hp: 74, aktion: "LEVELN", schritt: "Buy level 6", rat: "Level 6 and add one frontliner.", lager: ["da_component_recurvebow", "da_component_tearofthegoddess", "da_component_giantsbelt"], fehlt: ["Zac"]),
        .init(runde: "3-5", level: [5, 6], gold: [52, 48], hp: 61, aktion: "LEVELN", schritt: "Buy level 7", rat: "Go to 7 now and save for 8.", lager: ["da_component_recurvebow", "da_component_tearofthegoddess", "da_component_giantsbelt", "da_component_negatroncloak"], fehlt: ["Zac"]),
        .init(runde: "4-1", level: [6], gold: [62], hp: 49, aktion: "LEVELN", schritt: "Buy level 7", rat: "You are behind on levels, buy 7 now.", lager: ["da_component_recurvebow", "da_component_tearofthegoddess", "da_component_giantsbelt", "da_component_negatroncloak"], fehlt: ["Zac", "Olaf"]),
        .init(runde: "4-2", level: [6, 7], gold: [70, 58], hp: 41, aktion: "ROLLEN", schritt: "Roll down to 20 gold", rat: "Your board is too weak, find Vayne two stars.", kaufen: ["Vayne"], lager: ["da_component_recurvebow", "da_component_tearofthegoddess", "da_component_giantsbelt", "da_component_negatroncloak"], fehlt: ["Zac", "Olaf"]),
        .init(runde: "4-5", level: [7], gold: [76], hp: 29, aktion: "ROLLEN", schritt: "Roll down to 10 gold", rat: "Two losses from death, spend it all.", kaufen: ["Zac"], lager: ["da_component_recurvebow", "da_component_tearofthegoddess", "da_component_giantsbelt", "da_component_negatroncloak"], fehlt: ["Zac"]),
        .init(runde: "5-1", level: [7, 8], gold: [84, 40], hp: 18, aktion: "ROLLEN", schritt: "Roll to zero", rat: "Now or never, roll everything.", kaufen: ["Zac"], lager: ["da_component_giantsbelt"], fehlt: ["Zac"]),
        .init(runde: "5-3", level: [8], gold: [44, 6], hp: 6, aktion: "ROLLEN", schritt: "Roll to zero", rat: "Find Zac two stars.", kaufen: ["Zac"])
    ]

    static func spiele(_ partien: PartienSpeicher, _ rekorder: Rekorder, comp: Comp, beginn: Date, bild: CGImage?, platz: Int) -> Partie {
        for (i, s) in verlauf.enumerated() {
            let r = Runde.lesen(s.runde)!, t = beginn.addingTimeInterval(Double(i) * 170)
            rekorder.neueRunde(r, comp: comp, jetzt: t)
            partien.neueRunde(r, comp: comp, patch: Daten.plan.patch, level: s.level.last, hp: s.hp, jetzt: t)
            rekorder.verbinde(partien.aktive)
            for k in 0..<max(s.level.count, s.gold.count) {
                for n in 0..<2 {
                    rekorder.hud(HudStand(level: s.level[min(k, s.level.count - 1)], gold: s.gold[min(k, s.gold.count - 1)], shopNamen: [], shopAlle: ["a\(i)\(k)", "b\(i)\(k)", "c\(i)\(k)", "zac", "olaf"]), jetzt: t.addingTimeInterval(Double(k * 6 + n * 2)))
                }
            }
            rekorder.items(ItemLage(traeger: [Traeger(unit: "vayne", sicher: true, items: ["da_guinsoosrageblade"], unbekannt: 0, balken: .zero, bankplatz: nil)], lager: s.lager))
            let rat: [String: Any] = ["aktion": s.aktion, "runde": s.runde, "level": s.level[0], "gold": s.gold[0], "hp": s.hp, "kaufen": s.kaufen, "schritt": s.schritt, "empfehlung": s.rat, "fehlt": s.fehlt]
            if let d = try? JSONSerialization.data(withJSONObject: rat), let text = String(data: d, encoding: .utf8), let l = LiveRat.parsen(aus: text, comps: Daten.plan.comps) { rekorder.rat(l, runde: r, comp: comp) }
            if let bild { rekorder.bild(bild, runde: r) }
        }
        let p = partien.aktive!
        let ende = beginn.addingTimeInterval(Double(verlauf.count) * 170)
        for _ in 0..<2 { partien.gelesen(platz: platz, jpg: { nil }, jetzt: ende) }
        rekorder.schliesse()
        return partien.partien.first { $0.id == p.id }!
    }

    static let antwort = """
    ```json
    {"fazit":{"de":"Du hattest ab 4-1 über 60 Gold auf der Bank, während deine HP von 49 auf 18 fielen.","en":"From 4-1 you sat on more than 60 gold while your health fell from 49 to 18."},
     "fokus":{"de":"Unter 50 HP rollst du auf 4-2 bis 20 Gold.","en":"Below 50 HP, roll down to 20 gold on 4-2."},
     "staerken":[{"runde":"2-1","text":{"de":"Level 4 pünktlich auf 2-1.","en":"Level 4 on time at 2-1."}}],
     "fehler":[
      {"runde":"4-5","art":"rollen","schwere":3,"urheber":"spieler","was":{"de":"76 Gold bei 29 HP behalten, obwohl der Coach Rollen riet.","en":"You kept 76 gold at 29 HP although the coach told you to roll."},"besser":{"de":"Auf 4-2 bis 20 Gold rollen, bis Vayne zwei Sterne hat.","en":"Roll down to 20 gold on 4-2 until Vayne has two stars."},"regel":"gibtesnicht"},
      {"runde":"3-2","art":"level","schwere":2,"urheber":"spieler","was":{"de":"Mit 44 Gold auf Level 5 geblieben, Level 6 kam erst auf 3-5.","en":"You stayed level 5 with 44 gold, level 6 only came on 3-5."},"besser":{"de":"Level 6 auf 3-2 kaufen, die Zinsen bleiben fast gleich.","en":"Buy level 6 on 3-2, your interest barely changes."},"regel":"lv6"},
      {"runde":"4-1","art":"items","schwere":2,"urheber":"coach","was":{"de":"Vier Komponenten lagen seit 3-5 ungenutzt, der Coach hat das nicht erwähnt.","en":"Four components sat unused since 3-5 and the coach never mentioned it."},"besser":{"de":"Spätestens auf 4-1 zwei Items für den Tank bauen.","en":"Build two tank items by 4-1 at the latest."},"regel":null},
      {"runde":"9-9","art":"level","schwere":2,"was":{"de":"x","en":"x"},"besser":{"de":"x","en":"x"}},
      {"runde":"3-1","art":"quatsch","was":{"de":"x","en":"x"},"besser":{"de":"x","en":"x"}}]}
    ```
    """

    static let training = """
    {"anweisungen":[
     {"id":"rollen-unter-50","art":"rollen","urheber":"spieler","ab":"4-1","bis":"5-1","level":null,"gold":{"von":50,"bis":null},"hp":{"von":null,"bis":50},"text":{"de":"Sag klar, dass er jetzt bis 20 Gold rollt. Nenne die HP und die Unit, die er sucht.","en":"Tell them to roll down to 20 gold now. Name their HP and the unit they need."},"grund":{"de":"Du hältst dein Gold fest, wenn deine HP fallen.","en":"You hold on to your gold while your health drops."},"belege":["P1","P2","P3"]},
     {"id":"level-6","art":"level","urheber":"spieler","ab":"3-2","bis":"3-3","level":{"von":null,"bis":5},"gold":null,"hp":null,"text":{"de":"Level 6 ist der erste Klick dieser Runde, vor jedem Kauf.","en":"Level 6 is the first click of this round, before any purchase."},"grund":{"de":"Du levelst in Stage 3 eine bis zwei Runden zu spät.","en":"You level one or two rounds late in stage 3."},"belege":["P1","P2"]},
     {"id":"komponenten","art":"items","urheber":"coach","ab":"3-5","bis":"4-5","level":null,"gold":null,"hp":null,"text":{"de":"Liegen drei oder mehr Komponenten auf der Item-Bank, nenne im Feld items ein Item, das er sofort baut.","en":"With three or more components on the item bench, name one item to build right now."},"grund":{"de":"Der Coach hat ungenutzte Komponenten mehrfach übersehen.","en":"The coach overlooked unused components several times."},"belege":["P2","P3"]},
     {"id":"nur-einmal","art":"items","text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1"]},
     {"id":"verdreht","art":"level","ab":"5-1","bis":"3-1","text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1","P2"]},
     {"id":"unsinn","art":"level","level":{"von":40,"bis":50},"text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1","P2"]}]}
    """
}

@MainActor func pruefeAnalyse(_ soll: (Bool, String) -> Void, _ d: UserDefaults, _ vorschau: CGImage, _ ordner: String) {
    let platz = FileManager.default.temporaryDirectory.appending(path: "tft-analyse-\(UUID().uuidString)")
    defer { try? FileManager.default.removeItem(at: platz) }
    let partien = PartienSpeicher(ordner: platz)
    let z = Zustand(d: d, schluesselbund: nil, partien: partien)
    let comp = Daten.plan.comps[2], rek = z.rekorder, an = z.analysen
    var ids: [String] = []
    for i in 0..<5 { ids.append(Uebungspartie.spiele(partien, rek, comp: comp, beginn: Date().addingTimeInterval(Double(i - 6) * 5400), bild: i == 4 ? vorschau : nil, platz: [6, 5, 3, 7, 6][i]).id) }
    RunLoop.main.run(until: Date().addingTimeInterval(0.6))
    let frisch = Rekorder(ordner: platz)
    let m = frisch.lade(ids[4])!
    let r42 = m.runden.first { $0.id == "4-2" }!
    soll(m.runden.count == Uebungspartie.verlauf.count && r42.levelStart == 6 && r42.level == 7 && r42.goldStart == 70 && r42.goldEnde == 58 && r42.hp == 41 && r42.rolls == 1, "Mitschnitt übersteht Neustart: Level, Gold, HP, Rolls")
    soll(r42.lager.count == 4 && r42.traeger.first?.unit == "Vayne" && r42.fehlt == ["Zac", "Olaf"], "Mitschnitt: Items und fehlende Units")
    func folge(_ r: String) -> Bool? { m.befolgt(m.runden.firstIndex { $0.id == r }!) }
    soll(folge("2-1") == true && folge("2-5") == true && folge("4-1") == false && folge("4-2") == true && folge("4-5") == false && folge("2-3") == true, "Coach-Rat befolgt oder nicht")
    soll(m.reicht && m.schluesselBilder.map(\.id) == ["2-5", "3-5", "4-5", "5-3"] && rek.bildBogen(m)?.text.contains("2-5, 3-5, 4-5, 5-3") == true, "Vier Schlüsselbilder als Bogen")

    pruefeFilm(soll, z, m, vorschau, ordner)
    pruefeStartUndRivalen(soll, d, platz, ordner)
    pruefeStrategie(soll, d, platz, ordner)
    pruefePlanbindung(soll, d)

    var ruhe = Bestaetigt()
    soll(ruhe.neu(54) == nil && ruhe.neu(5) == nil && ruhe.neu(54) == nil && ruhe.neu(54) == 54, "Ein einzelner Lesefehler beim Gold zählt nicht")

    let lauf = PartienSpeicher(ordner: platz.appending(path: "b")), rb = Rekorder(ordner: platz.appending(path: "b"))
    func runde(_ t: String, _ r: Rekorder) { r.neueRunde(Runde.lesen(t)!, comp: comp); lauf.neueRunde(Runde.lesen(t)!, comp: comp, patch: "19.2", level: 5, hp: 80); r.verbinde(lauf.aktive) }
    runde("2-1", rb); runde("2-2", rb); lauf.beenden(); rb.schliesse()
    let rc = Rekorder(ordner: platz.appending(path: "b"))
    runde("2-3", rc); runde("2-2", rc)
    soll(rc.runden.map(\.id) == ["2-1", "2-2", "2-3"], "Nach Neustart läuft derselbe Mitschnitt weiter")
    runde("1-1", rc); runde("2-1", rc)
    soll(rc.runden.map(\.id) == ["1-1", "2-1"] && lauf.partien.count == 2 && rc.id == lauf.partien[0].id, "Neue Partie, neuer Mitschnitt")
    soll(an.faellig(lauf, rc) == nil, "Während einer Partie läuft keine Analyse")

    soll(an.faellig(partien, rek)?.id == ids[0], "Älteste offene Partie zuerst")
    let enden = partien.partien.map(\.ende).sorted()
    soll(an.faellig(partien, rek, ab: enden[0])?.id == ids[1], "Nach dem Einschalten zählen nur spätere Partien")
    soll(an.faellig(partien, rek, ab: enden[enden.count - 1]) == nil, "Übersprungene Partien werden nicht nachgeholt")
    an.gescheitert(ids[0], "x")
    soll(an.faellig(partien, rek)?.id == ids[1], "Fehlschlag wartet zehn Minuten")
    let a = Auswertung.liesPartie(Uebungspartie.antwort, partie: ids[0], mitschnitt: m)
    soll(a?.fehler.map(\.runde) == ["4-5", "3-2", "4-1"] && a?.fehler[0].regel == nil && a?.fehler[1].regel == "lv6" && a?.fehler[2].urheber == .coach, "Analyse: erfundene Runden, Arten und Regeln fallen weg")
    soll(Auswertung.liesPartie("Sorry, no", partie: "x", mitschnitt: m) == nil && Auswertung.liesTraining("{}", analysen: []) == nil, "Unlesbare Antwort wird nicht gespeichert")

    for id in ids { if let x = Auswertung.liesPartie(Uebungspartie.antwort, partie: id, mitschnitt: m) { soll(an.trainingFaellig == false, "Anpassung wartet auf fünf Partien"); an.merke(x) } }
    soll(an.trainingFaellig && an.faellig(partien, rek) == nil, "Nach fünf Analysen ist die Anpassung fällig")
    let alle = an.akte.analysen
    let neu = Auswertung.liesTraining(Uebungspartie.training, analysen: alle)!
    soll(neu.map(\.id) == ["rollen-unter-50", "level-6", "komponenten"], "Anweisungen ohne Beleg oder mit falscher Lage fallen weg")
    an.merke(neu, aus: alle)
    z.uebernimmAnweisungen()
    soll(!an.trainingFaellig && z.persoenlich.count == 3 && AnalyseSpeicher(ordner: platz).anweisungen == neu, "Anweisungen gespeichert und beim Coach")
    let lage = SpielLage(runde: Runde(stage: 4, round: 2), level: 7, gold: 66, hp: 38, comp: comp)
    soll(Auswertung.passend(neu, lage).map(\.id) == ["rollen-unter-50", "komponenten"], "Nur passende Anweisungen in der Lage")
    soll(Auswertung.passend(neu, SpielLage(runde: Runde(stage: 4, round: 2), level: 7, gold: nil, hp: nil, comp: comp)).map(\.id) == ["komponenten"], "Ohne gelesene HP keine HP-Anweisung")
    let ohne = ClaudeCoach.baueSitzungsPrompt(plan: Daten.plan), mit = ClaudeCoach.baueSitzungsPrompt(plan: Daten.plan, persoenlich: neu)
    soll(!ohne.contains("SPIELERPROFIL") && mit.contains("SPIELERPROFIL") && mit.count - ohne.count < 1600, "Coach bekommt das Spielerprofil, \(mit.count - ohne.count) Zeichen")
    an.schalte("level-6", false)
    z.uebernimmAnweisungen()
    an.merke(neu, aus: alle)
    soll(z.persoenlich.count == 2 && an.anweisungen.first { $0.id == "level-6" }?.aktiv == false, "Abgeschaltete Anweisung bleibt abgeschaltet")
    an.schalte("level-6", true)
    z.anweisungenAktiv = false
    soll(z.persoenlich.isEmpty, "Schalter nimmt alle Anweisungen heraus")
    z.anweisungenAktiv = true
    soll(ClaudeCoach.claudeArgumente(systemPrompt: "", modell: .opus, teilweise: false, gruendlich: true).contains("high") && !ClaudeCoach.claudeArgumente(systemPrompt: "", modell: .sonnet, teilweise: true).contains("high"), "Analyse denkt gründlich, Live-Coach bleibt schnell")

    let gefilmt = Uebungspartie.filme(m, ordner: z.film.ordner, bild: vorschau)
    rek.ersetze(gefilmt)
    for s in Sprache.allCases {
        z.sprache = s
        z.seite = .training
        fotografiere(Hauptfenster(z: z), Hauptfenster.groesse, ordner + "/training-\(s.rawValue).png")
        z.seite = .partien
        fotografiere(Hauptfenster(z: z), Hauptfenster.groesse, ordner + "/verlauf-analyse-\(s.rawValue).png")
        fotografiere(PartieAnsicht(z: z, speicher: partien, analysen: an, partie: partien.partien[0]), NSSize(width: 1080, height: 760), ordner + "/analyse-\(s.rawValue).png")
    }
    z.loeschePartie(ids[4])
    soll(rek.lade(ids[4]) == nil && an.analyse(ids[4]) == nil && partien.partien.count == 4, "Partie löschen nimmt Mitschnitt und Analyse mit")
    for i in 0..<21 { try? Data([1]).write(to: platz.appending(path: "partien/alt\(i)-r3-2.jpg")) }
    let viele = (0..<21).map { i in Partie(id: "alt\(i)", beginn: Date(), ende: Date(), patch: "", stage: 3, round: 2, comps: []) }
    rek.raeumeAuf(viele, videosFuer: 5)
    soll(((try? FileManager.default.contentsOfDirectory(atPath: platz.appending(path: "partien").path)) ?? []).filter { $0.hasPrefix("alt") }.count == 20, "Rundenbilder nur für die letzten 20 Partien")
}

extension Uebungspartie {
    static func filme(_ m: Mitschnitt, ordner: URL, bild: CGImage) -> Mitschnitt {
        try? FileManager.default.createDirectory(at: ordner, withIntermediateDirectories: true)
        var neu = m
        let mitte = m.runden[6].zeit.addingTimeInterval(-10), ende = m.runden.last!.zeit.addingTimeInterval(170)
        neu.filme = [m.runden[0].zeit, mitte].enumerated().map { i, beginn in
            let t = FilmTeil(datei: "\(m.id)-\(i).mp4", beginn: beginn)
            schreibe(ordner.appending(path: t.datei), dauer: Int((i == 0 ? mitte : ende).timeIntervalSince(beginn)), bild: bild) { s in
                let d = beginn.addingTimeInterval(Double(s))
                return m.runden.last { $0.zeit <= d }.map { "\($0.id) +\(Int(d.timeIntervalSince($0.zeit)))" } ?? ""
            }
            return t
        }
        for i in neu.runden.indices where i % 2 == 0 {
            neu.runden[i].kampfAb = m.runden[i].zeit.addingTimeInterval(40)
            neu.runden[i].kampfBis = m.runden[i].zeit.addingTimeInterval(70)
        }
        return neu
    }

    private static func schreibe(_ url: URL, dauer: Int, bild: CGImage, text: (Int) -> String) {
        try? FileManager.default.removeItem(at: url)
        let b = 960, h = 540
        let w = try! AVAssetWriter(outputURL: url, fileType: .mp4)
        let spur = AVAssetWriterInput(mediaType: .video, outputSettings: [AVVideoCodecKey: AVVideoCodecType.hevc, AVVideoWidthKey: b, AVVideoHeightKey: h])
        let zu = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: spur, sourcePixelBufferAttributes: [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA, kCVPixelBufferWidthKey as String: b, kCVPixelBufferHeightKey as String: h])
        w.add(spur)
        w.startWriting()
        w.startSession(atSourceTime: .zero)
        for s in stride(from: 0, through: dauer, by: 2) {
            while !spur.isReadyForMoreMediaData { usleep(500) }
            var p: CVPixelBuffer?
            CVPixelBufferPoolCreatePixelBuffer(nil, zu.pixelBufferPool!, &p)
            CVPixelBufferLockBaseAddress(p!, [])
            let c = CGContext(data: CVPixelBufferGetBaseAddress(p!), width: b, height: h, bitsPerComponent: 8, bytesPerRow: CVPixelBufferGetBytesPerRow(p!), space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue)!
            c.draw(bild, in: CGRect(x: 0, y: 0, width: b, height: h))
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: false)
            NSAttributedString(string: text(s), attributes: [.font: NSFont.boldSystemFont(ofSize: 64), .foregroundColor: NSColor.white, .backgroundColor: NSColor.systemBlue]).draw(at: NSPoint(x: 30, y: 440))
            NSGraphicsContext.restoreGraphicsState()
            CVPixelBufferUnlockBaseAddress(p!, [])
            zu.append(p!, withPresentationTime: CMTime(value: Int64(s), timescale: 1))
        }
        spur.markAsFinished()
        let fertig = DispatchSemaphore(value: 0)
        w.finishWriting { fertig.signal() }
        fertig.wait()
    }
}

final class Ablage<T>: @unchecked Sendable { var wert: T?; var da = false }

@MainActor func warte<T>(_ tu: @escaping @Sendable () async -> T) -> T {
    let a = Ablage<T>()
    Task.detached { let w = await tu(); await MainActor.run { a.wert = w; a.da = true } }
    while !a.da { RunLoop.main.run(until: Date().addingTimeInterval(0.02)) }
    return a.wert!
}

@MainActor func pruefeFilm(_ soll: (Bool, String) -> Void, _ z: Zustand, _ m: Mitschnitt, _ bild: CGImage, _ ordner: String) {
    let f = Uebungspartie.filme(m, ordner: z.film.ordner, bild: bild)
    let sz = FilmBilder.szenen(f)
    soll(sz.count == m.runden.filter { $0.stage >= 2 && $0.round != 4 }.count, "Szene je Kampfrunde")
    let r = f.runden.first { $0.kampfAb != nil && $0.stage >= 2 && $0.round != 4 }!, s = sz.first { $0.runde == r.id }!
    soll(s.vorher == r.zeit.addingTimeInterval(35) && s.kampf == r.zeit.addingTimeInterval(61), "Bild vor dem Kampf und im Kampf")
    soll(FilmBilder.stelle(f.filme[1].beginn.addingTimeInterval(5), in: f.filme)?.teil == f.filme[1] && FilmBilder.stelle(f.filme[0].beginn.addingTimeInterval(-1), in: f.filme) == nil, "Zeit trifft den richtigen Filmteil")
    let ziel = z.film.ordner
    let b = warte { await FilmBilder.boegen(f, ordner: ziel) }
    soll(b?.jpegs.count == (sz.count + 2) / 3 && b?.text.contains("Bild 1 = \(sz.prefix(3).map(\.runde).joined(separator: ", "))") == true, "Bilderbogen aus dem Video")
    for (i, j) in (b?.jpegs ?? []).enumerated() { try? j.write(to: URL(filePath: ordner + "/film-bogen-\(i + 1).jpg")) }
    let ohne = Mitschnitt(id: m.id, runden: m.runden, filme: [FilmTeil(datei: "fehlt.mp4", beginn: m.runden[0].zeit)])
    soll(warte { await FilmBilder.boegen(ohne, ordner: ziel) } == nil, "Fehlendes Video fällt auf Rundenbilder zurück")
    soll(FilmAufnahme.masse(CGSize(width: 1440, height: 900), faktor: 2) == (1920, 1200) && FilmAufnahme.masse(CGSize(width: 1281, height: 721), faktor: 1) == (1280, 720), "Videomaße gerade und höchstens 1920 breit")
    var lange = f
    lange.runden = (0..<60).map { i in var n = m.runden[0]; n = RundenNotiz(stage: 2 + i / 7, round: 1 + i % 7, zeit: m.runden[0].zeit.addingTimeInterval(Double(i) * 40), comp: n.comp); return n }
    soll(FilmBilder.szenen(lange).count == FilmBilder.maxRunden, "Sehr lange Partie bleibt begrenzt")
}

@MainActor func filmTest(_ sekunden: Double, abbruch: Bool) {
    NSApplication.shared.setActivationPolicy(.accessory)
    let w = NSWindow(contentRect: NSRect(x: 80, y: 80, width: 1280, height: 720), styleMask: [.titled], backing: .buffered, defer: false)
    w.contentView = NSHostingView(rootView: TimelineView(.animation) { t in
        let x = t.date.timeIntervalSinceReferenceDate
        ZStack {
            AngularGradient(colors: [.blue, .orange, .green, .pink, .blue], center: .center, angle: .degrees(x * 40))
            Text(String(format: "%.2f", x.truncatingRemainder(dividingBy: 1000))).font(.system(size: 120, weight: .bold).monospacedDigit()).foregroundStyle(.white)
        }
    })
    w.orderFrontRegardless()
    Task {
        do {
            let klang = NSSound(contentsOfFile: "/System/Library/Sounds/Submarine.aiff", byReference: true)
            klang?.volume = 0.05
            klang?.loops = true
            klang?.play()
            try await Task.sleep(for: .seconds(1))
            let inhalt = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            guard let f = inhalt.windows.first(where: { $0.windowID == CGWindowID(w.windowNumber) }) else { print("FEHLER: Fenster fehlt"); exit(1) }
            let ordner = FileManager.default.temporaryDirectory.appending(path: "tft-filmtest", directoryHint: .isDirectory)
            let rek = FilmRekorder(ordner: ordner)
            guard let t = await rek.pflege(f, sprache: .de, eigenerTon: true) else { print("FEHLER: \(rek.fehler ?? "kein Start")"); exit(1) }
            print(rek.url(t).path)
            let vorher = clock()
            try await Task.sleep(for: .seconds(sekunden))
            print("CPU \(Int(Double(clock() - vorher) / Double(CLOCKS_PER_SEC) / sekunden * 100)) %")
            if abbruch { kill(getpid(), SIGKILL) }
            rek.beende()
            await rek.fertigstellung?.value
            print("Größe \(rek.belegt()) Bytes")
            klang?.stop()
            let spieler = FilmSpieler(filme: [t], ordner: ordner.appending(path: "videos")), pw = NSWindow(contentRect: NSRect(x: 120, y: 120, width: 700, height: 420), styleMask: [.titled], backing: .buffered, defer: false)
            pw.contentView = NSHostingView(rootView: FilmFenster(player: spieler.player))
            pw.orderFrontRegardless()
            spieler.springe(t.beginn.addingTimeInterval(sekunden / 2))
            try await Task.sleep(for: .seconds(2))
            let neu = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            guard let pf = neu.windows.first(where: { $0.windowID == CGWindowID(pw.windowNumber) }) else { print("FEHLER: Spieler fehlt"); exit(1) }
            let bild = try await SpielFenster.bild(von: pf), ziel = ordner.appending(path: "spieler.png")
            try NSBitmapImageRep(cgImage: bild).representation(using: .png, properties: [:])?.write(to: ziel)
            print("Spieler: \(spieler.hatFilm) \(ziel.path)")
            exit(0)
        } catch { print("FEHLER: \(error)"); exit(1) }
    }
    NSApplication.shared.run()
}

@MainActor func fotografiere<V: View>(_ v: V, _ g: NSSize, _ pfad: String) {
    let h = NSHostingView(rootView: v)
    h.frame = NSRect(origin: .zero, size: g)
    let w = NSWindow(contentRect: h.frame, styleMask: [.borderless], backing: .buffered, defer: false)
    w.isReleasedWhenClosed = false
    w.contentView = h
    h.layoutSubtreeIfNeeded()
    RunLoop.main.run(until: Date().addingTimeInterval(0.2))
    let rep = h.bitmapImageRepForCachingDisplay(in: h.bounds)!
    h.cacheDisplay(in: h.bounds, to: rep)
    try! rep.representation(using: .png, properties: [:])!.write(to: URL(filePath: pfad))
}

@MainActor func analyseTest(_ pfade: [String]) {
    let fotos = pfade.compactMap { NSImage(contentsOfFile: $0)?.cgImage(forProposedRect: nil, context: nil, hints: nil) }
    let bilder = fotos.isEmpty ? nil : Bildraster.jpeg(fotos, spalten: 2, breite: 1080, hoehe: 608).map { AnalyseBilder(jpegs: [$0], text: "Bild 1, zeilenweise von links: " + fotos.indices.map { "Runde \(["3-1", "5-3"][min($0, 1)])" }.joined(separator: ", ") + ".") }
    Task {
        let platz = FileManager.default.temporaryDirectory.appending(path: "tft-analysetest-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: platz) }
        let partien = PartienSpeicher(ordner: platz), rek = Rekorder(ordner: platz), agent = AnalyseAgent()
        let zwei = (0..<2).map { Uebungspartie.spiele(partien, rek, comp: Daten.plan.comps[2], beginn: Date().addingTimeInterval(Double($0 - 3) * 5400), bild: nil, platz: 6 + $0) }
        let start = Date()
        do {
            async let eins = agent.analysiere(zwei[0], rek.lade(zwei[0].id)!, bilder: bilder, plan: Daten.plan, anbieter: .claude, apiKey: "", rang: .ohne)
            async let zweite = AnalyseAgent().analysiere(zwei[1], rek.lade(zwei[1].id)!, bilder: nil, plan: Daten.plan, anbieter: .claude, apiKey: "", rang: .ohne)
            let l = try await [eins, zweite]
            print("Analysen in \(Int(Date().timeIntervalSince(start)))s")
            let e = JSONEncoder()
            e.outputFormatting = [.prettyPrinted, .sortedKeys]
            print(String(data: try e.encode(l[0]), encoding: .utf8)!)
            let t = Date()
            let a = try await agent.trainiere(l, text: Auswertung.trainingText(l, partien: partien.partien, mitschnitte: Dictionary(uniqueKeysWithValues: zwei.map { ($0.id, rek.lade($0.id)!) }), bisher: [], neue: Set(l.map(\.id))), patch: Daten.plan.patch, anbieter: .claude, apiKey: "", rang: .ohne)
            print("Training in \(Int(Date().timeIntervalSince(t)))s")
            print(String(data: try e.encode(a), encoding: .utf8)!)
            exit(0)
        } catch { print("FEHLER: \(error)"); exit(1) }
    }
    RunLoop.main.run()
}
