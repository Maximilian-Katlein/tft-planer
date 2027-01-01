import AppKit
import SwiftUI

@MainActor private final class Schaufenster {
    private let fenster: NSWindow
    private let inhalt: NSHostingView<AnyView>
    private let groesse: NSSize
    private let orte = Marken()

    init(_ v: some View, _ groesse: NSSize) {
        self.groesse = groesse
        inhalt = NSHostingView(rootView: AnyView(v.environment(\.marken, orte)))
        inhalt.sizingOptions = []
        inhalt.frame = NSRect(origin: .zero, size: groesse)
        fenster = NSWindow(contentRect: NSRect(origin: NSPoint(x: -9000, y: -9000), size: groesse), styleMask: [.borderless], backing: .buffered, defer: false)
        fenster.isReleasedWhenClosed = false
        fenster.contentView = inhalt
        fenster.alphaValue = 0
        fenster.orderFrontRegardless()
        inhalt.layoutSubtreeIfNeeded()
        ruhe(0.3)
    }

    func ruhe(_ dauer: Double = 0.1) { RunLoop.main.run(until: Date().addingTimeInterval(dauer)) }

    func marken(_ anfang: String) -> Set<String> {
        Set(orte.orte.keys.filter { $0.hasPrefix(anfang) }.map { String($0.dropFirst(anfang.count)) })
    }

    @discardableResult func klick(_ name: String) -> Bool {
        guard let r = orte.orte[name] else { return false }
        let punkt = NSPoint(x: r.midX, y: groesse.height - r.midY)
        for art in [NSEvent.EventType.leftMouseDown, .leftMouseUp] {
            guard let e = NSEvent.mouseEvent(with: art, location: punkt, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: fenster.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1) else { return false }
            fenster.sendEvent(e)
            ruhe(0.05)
        }
        ruhe(0.2)
        return true
    }

    func bild() -> Data {
        inhalt.layoutSubtreeIfNeeded()
        let rep = inhalt.bitmapImageRepForCachingDisplay(in: inhalt.bounds)!
        inhalt.cacheDisplay(in: inhalt.bounds, to: rep)
        return rep.representation(using: .png, properties: [:])!
    }

    func speichere(_ pfad: String) { try? bild().write(to: URL(filePath: pfad)) }

    func zu() {
        fenster.orderOut(nil)
        fenster.close()
    }
}

@MainActor private func fuelle(_ z: Zustand, _ vorschau: CGImage) {
    let comps = Daten.plan.comps
    let jpg = PartienSpeicher.jpg(vorschau)
    let plaetze = [3, 6, 1, 4, 8, 2, 5, 1, 7, 4, 3, 6, 2, 5, 4]
    let welche = [0, 1, 2, 0, 3, 1, 0, 2, 4, 0, 1, 3, 2, 0, 2]
    let start = Date().addingTimeInterval(-Double(plaetze.count) * 26_000)
    for (i, platz) in plaetze.enumerated() {
        let richtung: Double = platz <= 4 ? 0.05 : -0.05
        var werte: [Double] = []
        for n in 0...Uebungspartie.verlauf.count {
            let welle: Double = n % 3 == 1 ? 0.09 : -0.04
            let roh: Double = 0.5 + richtung * Double(n) + welle
            werte.append(min(0.92, max(0.06, roh)))
        }
        let kurve = Uebungspartie.verlauf.enumerated().map { n, s in
            PrognosePunkt(runde: s.runde, top4: werte[n], chance: (werte[n + 1] > werte[n]) == (n % 5 != 4) ? 0.64 : 0.38, gewonnen: werte[n + 1] > werte[n])
        }
        _ = Uebungspartie.spiele(z.partien, z.rekorder, comp: comps[welche[i] % comps.count], beginn: start.addingTimeInterval(Double(i) * 26_000), bild: vorschau, platz: platz,
                                 wechsel: i == 13 ? comps[2 % comps.count] : nil, aufnahme: i == 11 ? nil : jpg, prognose: kurve, stil: i % 4 == 1 ? .sologesang : .normal)
    }
    if z.partien.partien.count > 6 { z.partien.setzePlatz(nil, fuer: z.partien.partien[6].id) }
    for p in z.partien.partien.prefix(5).reversed() {
        if let m = z.rekorder.lade(p.id), let a = Auswertung.liesPartie(Uebungspartie.antwort, partie: p.id, mitschnitt: m) { z.analysen.merke(a) }
    }
    if let p = z.partien.partien.first, let m = z.rekorder.lade(p.id) { z.rekorder.ersetze(Uebungspartie.filme(m, ordner: z.film.ordner, bild: vorschau)) }
}

@MainActor func fensterTest(_ ordner: String) {
    NSApplication.shared.setActivationPolicy(.accessory)
    var fehler = 0
    let vorschau = ImageRenderer(content: LinearGradient(colors: [Color(red: 0.10, green: 0.14, blue: 0.18), Color(red: 0.16, green: 0.24, blue: 0.28)], startPoint: .top, endPoint: .bottom).frame(width: 1280, height: 720)).cgImage!
    pruefeHauptfenster({ ok, name in if !ok { fehler += 1 }; print(ok ? "ok    " : "FEHLER", name) }, vorschau, ordner)
    print(fehler == 0 ? "ALLES OK" : "\(fehler) FEHLER")
    exit(0)
}

@MainActor func pruefeHauptfenster(_ soll: (Bool, String) -> Void, _ vorschau: CGImage, _ ordner: String) {
    let suite = URL(filePath: ordner).standardizedFileURL.appending(path: "pruefung-fenster").path
    let d = UserDefaults(suiteName: suite)!
    d.removePersistentDomain(forName: suite)
    defer { d.removePersistentDomain(forName: suite) }
    let z = Zustand(d: d, schluesselbund: nil)
    let leer = Zustand(d: d, schluesselbund: nil)
    defer {
        try? FileManager.default.removeItem(at: z.partien.ordner)
        try? FileManager.default.removeItem(at: leer.partien.ordner)
    }
    fuelle(z, vorschau)
    soll(z.partien.partien.count == 15 && z.partien.partien.contains { $0.comps.count == 2 } && z.partien.partien.contains { $0.aufnahmen.isEmpty && $0.endbild == nil }, "Fünfzehn erfundene Partien, eine mit Wechsel, eine ohne Screenshots")

    for platz in [NSSize(width: 2560, height: 1307), NSSize(width: 1470, height: 860), NSSize(width: 1280, height: 700), NSSize(width: 1024, height: 620)] {
        let f = Hauptfenster.fenster(z, platz: platz)
        RunLoop.main.run(until: Date().addingTimeInterval(0.2))
        let g = f.contentLayoutRect.size
        soll(f.frame.width <= platz.width && f.frame.height <= platz.height && g.width == min(Hauptfenster.groesse.width, platz.width) && f.styleMask.contains(.resizable) && f.contentMinSize.width <= g.width && f.contentMinSize.height <= g.height, "Echtes Fenster passt auf \(Int(platz.width)) x \(Int(platz.height)): \(Int(g.width)) x \(Int(g.height))")
    }
    let weit = NSSize(width: 2560, height: 1275)
    let breit = Hauptfenster.fenster(z, platz: NSSize(width: 2560, height: 1307))
    for seite in [Seite.comps, .partien, .analyse, .chancen, .einstellungen] {
        z.seite = seite
        breit.setContentSize(weit)
        RunLoop.main.run(until: Date().addingTimeInterval(0.3))
        soll(breit.contentView!.bounds.size == weit, "Fenster lässt sich auf volle Größe ziehen, Seite \(seite.rawValue)")
        let rep = breit.contentView!.bitmapImageRepForCachingDisplay(in: breit.contentView!.bounds)!
        breit.contentView!.cacheDisplay(in: breit.contentView!.bounds, to: rep)
        try! rep.representation(using: .png, properties: [:])!.write(to: URL(filePath: ordner + "/fenster-weit-\(seite.rawValue).png"))
    }

    let groessen = [("", Hauptfenster.groesse), ("-klein", Hauptfenster.mindest)]
    for s in Sprache.allCases {
        for (zusatz, g) in groessen {
            func foto(_ zustand: Zustand, _ seite: Seite, _ name: String) {
                zustand.seite = seite
                fotografiere(Hauptfenster(z: zustand), g, ordner + "/fenster-\(name)-\(s.rawValue)\(zusatz).png")
            }
            z.sprache = s
            leer.sprache = s
            z.compIndex = 2
            for seite in [Seite.comps, .partien, .analyse, .chancen, .einstellungen] { foto(z, seite, seite.rawValue) }
            for seite in [Seite.partien, .analyse, .chancen] { foto(leer, seite, "leer-" + seite.rawValue) }
            if s == .en, zusatz.isEmpty {
                z.seite = .comps
                fotografiere(Hauptfenster(z: z), g, ordner + "/app-window.png", skala: 2)
            }
            z.laeuft = true
            z.phase = 2
            foto(z, .comps, "comps-laeuft")
            z.laeuft = false
        }
        z.seite = .einstellungen
        fotografiere(Hauptfenster(z: z), NSSize(width: Hauptfenster.groesse.width, height: 1300), ordner + "/fenster-einstellungen-ganz-\(s.rawValue).png")
        fotografiere(PartieAnsicht(z: z, speicher: z.partien, analysen: z.analysen, partie: z.partien.partien[0]), NSSize(width: 1096, height: 800), ordner + "/fenster-partie-\(s.rawValue).png")
        fotografiere(PartieAnsicht(z: z, speicher: z.partien, analysen: z.analysen, partie: z.partien.partien[1]), NSSize(width: 850, height: 600), ordner + "/fenster-partie-\(s.rawValue)-klein.png")
        if let p = z.partien.partien.first(where: { !$0.aufnahmen.isEmpty }) {
            fotografiere(BildAnsicht(speicher: z.partien, partie: p, sprache: s, auswahl: p.aufnahmen[0].datei), NSSize(width: 1040, height: 700), ordner + "/fenster-grossbild-\(s.rawValue).png")
        }
        fotografiere(KontoUndMetaSheet(z: z), NSSize(width: 620, height: 640), ordner + "/fenster-konto-\(s.rawValue).png")
    }

    z.sprache = .de
    z.seite = .comps
    var f = Schaufenster(Hauptfenster(z: z), Hauptfenster.groesse)
    for seite in [Seite.partien, .analyse, .chancen, .einstellungen, .comps] {
        soll(f.klick("nav.\(seite.rawValue)") && z.seite == seite, "Klick öffnet die Seite \(seite.rawValue)")
    }
    soll(f.klick("comp.1") && z.compIndex == 1 && z.seite == .comps, "Klick auf eine Comp-Karte wählt sie")
    if let nadel = f.marken("nadel.").compactMap(Int.init).sorted().first {
        let vorher = z.festeComps
        f.klick("nadel.\(nadel)")
        let um = z.festeComps != vorher
        f.klick("nadel.\(nadel)")
        soll(um && Set(z.festeComps) == Set(vorher), "Anheften geht an und wieder zurück")
    } else { soll(false, "Nadel an der Comp-Karte") }

    for laeuft in [false, true] {
        z.laeuft = laeuft
        z.phase = 2
        f.ruhe()
        let stand = (z.phase, z.runde, z.compIndex, z.rat, z.coachStil, z.laeuft)
        let vorher = f.bild()
        let geklickt = f.klick("runde.0")
        soll(geklickt && f.bild() != vorher, "Runde wählen zeigt ein anderes Brett\(laeuft ? " im laufenden Overlay" : "")")
        soll(z.phase == stand.0 && z.runde == stand.1 && z.compIndex == stand.2 && z.rat == stand.3 && z.coachStil == stand.4 && z.laeuft == stand.5, "Runde wählen ändert nichts am Coach\(laeuft ? " im laufenden Overlay" : "")")
    }
    f.speichere(ordner + "/fenster-comps-runde-de.png")
    z.laeuft = false

    for stil in [CoachStil.sologesang, .engine, .normal] {
        soll(f.klick("coach.\(stil.titel)") && z.coachStil == stil, "Coach \(stil.titel) wählbar")
        if stil == .engine { f.speichere(ordner + "/fenster-comps-engine-de.png") }
    }
    f.zu()

    z.seite = .einstellungen
    f = Schaufenster(Hauptfenster(z: z), NSSize(width: Hauptfenster.groesse.width, height: 1300))
    let schalter: [(String, () -> Bool)] = [("compSuche", { z.compSuche }), ("live", { z.liveAktiv }), ("auto", { z.autoBeiRunde }), ("brett", { z.brettmarken }), ("merken", { z.gegnerMerken }),
                                            ("chancen", { z.chancenAn }), ("stellung", { z.stellungAn }), ("tafel", { z.tafelAktiv }), ("sperren", { z.gesperrt }), ("autoUpdate", { z.autoUpdate })]
    let ohneEngine = z.tafelAktiv
    f.klick("schalter.tafel")
    soll(z.tafelAktiv == ohneEngine, "Rechtsklick-Schalter gehört zum Coach Engine")
    z.coachStil = .engine
    for (name, wert) in schalter {
        let vorher = wert()
        f.klick("schalter.\(name)")
        let um = wert() != vorher
        f.klick("schalter.\(name)")
        soll(um && wert() == vorher, "Schalter \(name) geht um und zurück")
    }
    f.klick("schalter.live")
    let gesperrte = [z.autoBeiRunde, z.gegnerMerken, z.chancenAn, z.stellungAn, z.tafelAktiv]
    for name in ["auto", "merken", "chancen", "stellung", "tafel"] { f.klick("schalter.\(name)") }
    soll(!z.liveAktiv && gesperrte == [z.autoBeiRunde, z.gegnerMerken, z.chancenAn, z.stellungAn, z.tafelAktiv], "Ohne Live-Feedback sind die abhängigen Schalter gesperrt")
    f.klick("schalter.live")
    f.speichere(ordner + "/fenster-einstellungen-engine-de.png")
    z.coachStil = .normal
    soll(f.klick("sprache.English") && z.sprache == .en, "Sprache auf Englisch")
    soll(f.klick("sprache.Deutsch") && z.sprache == .de, "Sprache zurück auf Deutsch")
    f.zu()

    z.seite = .analyse
    f = Schaufenster(Hauptfenster(z: z), Hauptfenster.groesse)
    for (name, wert) in [("analyse", { z.analyseAktiv }), ("video", { z.videoAktiv })] as [(String, () -> Bool)] {
        let vorher = wert()
        f.klick("schalter.\(name)")
        let um = wert() != vorher
        f.klick("schalter.\(name)")
        soll(um && wert() == vorher, "Schalter \(name) geht um und zurück")
    }
    f.zu()

    z.seite = .partien
    f = Schaufenster(Hauptfenster(z: z), NSSize(width: Hauptfenster.groesse.width, height: 1200))
    let alle = Set(z.partien.partien.map(\.id))
    soll(f.marken("zeile.") == alle, "Ohne Filter steht jede Partie in der Liste")
    let gruppen = PartienFilter.gespielt(z.partien.partien)
    var geprueft = 0
    for g in gruppen where f.marken("filter.").contains(g.kopf.name) {
        let soll_ = Set(PartienFilter.gefiltert(z.partien.partien, g.kopf.name).map(\.id))
        f.klick("filter.\(g.kopf.name)")
        soll(f.marken("zeile.") == soll_ && soll_.count == g.anzahl, "Filter \(g.kopf.name) zeigt \(g.anzahl) Partien")
        if geprueft == 0 { f.speichere(ordner + "/fenster-partien-filter-de.png") }
        geprueft += 1
        f.klick("filter.\(g.kopf.name)")
        soll(f.marken("zeile.") == alle, "Filter \(g.kopf.name) wieder aus")
        if geprueft == 3 { break }
    }
    soll(geprueft >= 2, "Filter in einer Zeile anklickbar")
    if let g = gruppen.first {
        f.klick("filter.\(g.kopf.name)")
        f.klick("filter.")
        soll(f.marken("zeile.") == alle, "Alle hebt den Filter auf")
    }
    f.zu()

    pruefeTeilen(z, soll, ordner)
}

@MainActor private func pruefeTeilen(_ z: Zustand, _ soll: (Bool, String) -> Void, _ ordner: String) {
    soll(!z.teilenMoeglich && !z.teilenFragen, "Ohne Adresse weder Frage noch Abschnitt zum Teilen")
    let ohne = z.versand
    z.versand = DatenVersand(ordner: z.partien.ordner, adresse: "http://127.0.0.1:9")
    defer {
        z.versand = ohne
        z.teilenWahl = nil
        z.teilenAb = nil
    }
    let hoch = NSSize(width: Hauptfenster.groesse.width, height: 1500)
    for s in Sprache.allCases {
        z.sprache = s
        z.teilenWahl = nil
        z.seite = .comps
        var f = Schaufenster(Hauptfenster(z: z), Hauptfenster.groesse)
        f.speichere(ordner + "/fenster-teilen-frage-\(s.rawValue).png")
        soll(f.klick("teilen.ja") && z.teilen && !z.teilenFragen && z.teilenAb != nil, "Ja in der Frage schaltet das Teilen ein (\(s.rawValue))")
        f.zu()
        z.seite = .einstellungen
        f = Schaufenster(Hauptfenster(z: z), hoch)
        f.speichere(ordner + "/fenster-teilen-\(s.rawValue).png")
        let aus = f.klick("schalter.teilen") && !z.teilen
        let an = f.klick("schalter.teilen") && z.teilen
        soll(aus && an, "Schalter zum Teilen geht aus und wieder an (\(s.rawValue))")
        f.zu()
        z.teilenWahl = nil
        z.seite = .comps
        f = Schaufenster(Hauptfenster(z: z), Hauptfenster.groesse)
        soll(f.klick("teilen.nein") && !z.teilen && !z.teilenFragen && z.teilenWahl == false, "Nein in der Frage lässt das Teilen aus (\(s.rawValue))")
        f.zu()
    }
}
