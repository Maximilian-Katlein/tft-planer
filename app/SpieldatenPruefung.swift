import CoreGraphics
import Foundation
import Network
import zlib

private typealias Soll = (Bool, String) -> Void

private let install = "0b6a3a52-51f4-4c0e-9a55-0d7c1a2b3c4d"
private let beginn = Calendar(identifier: .gregorian).date(from: DateComponents(year: 2027, month: 1, day: 2, hour: 20))!

@MainActor private func ausfuehren<T>(_ tu: @escaping @MainActor () async -> T) -> T {
    var wert: T?
    Task { @MainActor in wert = await tu() }
    while wert == nil { RunLoop.main.run(until: Date().addingTimeInterval(0.01)) }
    return wert!
}

@MainActor private func abwarten(_ sek: Double = 8, bis bedingung: () -> Bool = { false }) {
    let ende = Date().addingTimeInterval(sek)
    while !bedingung() && Date() < ende { RunLoop.main.run(until: Date().addingTimeInterval(0.01)) }
}

private func entpackt(_ gz: Data) -> Data? {
    var strom = z_stream()
    guard inflateInit2_(&strom, MAX_WBITS + 16, ZLIB_VERSION, Int32(MemoryLayout<z_stream>.size)) == Z_OK else { return nil }
    defer { inflateEnd(&strom) }
    var aus = Data(), block = [UInt8](repeating: 0, count: 1 << 16)
    let ok = gz.withUnsafeBytes { quelle in
        strom.next_in = UnsafeMutablePointer(mutating: quelle.bindMemory(to: Bytef.self).baseAddress)
        strom.avail_in = uInt(quelle.count)
        while true {
            let stand = block.withUnsafeMutableBufferPointer { ziel in
                strom.next_out = ziel.baseAddress
                strom.avail_out = uInt(ziel.count)
                return inflate(&strom, Z_NO_FLUSH)
            }
            aus.append(contentsOf: block[0..<block.count - Int(strom.avail_out)])
            if stand == Z_STREAM_END { return true }
            if stand != Z_OK { return false }
        }
    }
    return ok ? aus : nil
}

private struct Anfrage {
    var art = "", pfad = "", text = ""
    var kopf: [String: String] = [:]
}

private final class Empfang: @unchecked Sendable {
    private let sperre = NSLock()
    private let reihe = DispatchQueue(label: "daten-empfang")
    private let horcher: NWListener
    private var liste: [Anfrage] = []
    private var status = 204
    private var warten = 0.0
    private var ablauf: [String] = []
    private(set) var adresse = ""

    var anfragen: [Anfrage] { sperre.withLock { liste } }

    init() {
        let p = NWParameters.tcp
        p.requiredLocalEndpoint = .hostPort(host: "127.0.0.1", port: .any)
        horcher = try! NWListener(using: p)
        let da = DispatchSemaphore(value: 0)
        horcher.stateUpdateHandler = { if case .ready = $0 { da.signal() } }
        horcher.newConnectionHandler = { [weak self] v in
            guard let self else { return }
            v.start(queue: reihe)
            lies(v, Data())
        }
        horcher.start(queue: reihe)
        _ = da.wait(timeout: .now() + 5)
        adresse = "http://127.0.0.1:\(horcher.port?.rawValue ?? 0)"
    }

    func antworte(_ code: Int, nach: Double = 0) { sperre.withLock { (status, warten) = (code, nach) } }

    var reihenfolge: [String] { sperre.withLock { ablauf } }

    func zu() { horcher.cancel() }

    private func lies(_ v: NWConnection, _ bisher: Data) {
        v.receive(minimumIncompleteLength: 1, maximumLength: 1 << 20) { [weak self] teil, _, ende, fehler in
            guard let self else { return }
            let alles = bisher + (teil ?? Data())
            if bearbeite(v, alles) { return }
            if ende || fehler != nil { v.cancel(); return }
            lies(v, alles)
        }
    }

    private func bearbeite(_ v: NWConnection, _ daten: Data) -> Bool {
        guard let schnitt = daten.range(of: Data("\r\n\r\n".utf8)) else { return false }
        let zeilen = String(decoding: daten[daten.startIndex..<schnitt.lowerBound], as: UTF8.self).components(separatedBy: "\r\n")
        var a = Anfrage()
        let erste = zeilen[0].split(separator: " ").map(String.init)
        if erste.count > 1 { (a.art, a.pfad) = (erste[0], erste[1]) }
        for z in zeilen.dropFirst() {
            guard let i = z.firstIndex(of: ":") else { continue }
            a.kopf[z[..<i].lowercased()] = z[z.index(after: i)...].trimmingCharacters(in: .whitespaces)
        }
        let leib = Data(daten[schnitt.upperBound...])
        guard leib.count >= Int(a.kopf["content-length"] ?? "0") ?? 0 else { return false }
        a.text = leib.isEmpty ? "" : entpackt(leib).map { String(decoding: $0, as: UTF8.self) } ?? "kein gzip"
        let (code, pause) = sperre.withLock {
            liste.append(a)
            ablauf.append(a.art)
            return (status, a.art == "POST" ? warten : 0)
        }
        let ziel = (300..<400).contains(code) ? "Location: /v1/anderswo\r\n" : ""
        reihe.asyncAfter(deadline: .now() + pause) { [self] in
            sperre.withLock { ablauf.append(a.art + " fertig") }
            v.send(content: Data("HTTP/1.1 \(code) X\r\n\(ziel)Content-Length: 0\r\nConnection: close\r\n\r\n".utf8), completion: .contentProcessed { _ in v.cancel() })
        }
        return true
    }
}

private func geschlossen() -> String {
    let e = Empfang()
    let a = e.adresse
    e.zu()
    Thread.sleep(forTimeInterval: 0.2)
    return a
}

@MainActor private struct Buehne {
    let ordner: URL
    let partien: PartienSpeicher
    let rek: Rekorder
    let comp: Comp

    init() {
        ordner = FileManager.default.temporaryDirectory.appending(path: "tft-spieldaten-\(UUID().uuidString)", directoryHint: .isDirectory)
        try? FileManager.default.createDirectory(at: ordner, withIntermediateDirectories: true)
        partien = PartienSpeicher(ordner: ordner)
        rek = Rekorder(ordner: ordner)
        comp = Daten.plan.comps[0]
    }

    func weg() { try? FileManager.default.removeItem(at: ordner) }

    func lage(_ r: Runde) -> EngineLage { EngineLage(level: 6, xp: 4, gold: 52, hp: 74, serie: 0, runde: r) }

    func plan(_ r: Runde, gold: Int = 50) -> Zugplan {
        let (a, b, c) = (comp.board[0], comp.board[1], comp.board[2])
        let item = ItemInfo(name: "Geheimer Name", bild: "da_warmogsarmor")
        return Zugplan(runde: r, kaeufe: [ZugKauf(unit: a, plaetze: [2], sterne: 2, aufsFeld: true)], stellen: [ZugStellen(unit: b, row: 0, col: 3, vonBank: 4, ausShop: false, statt: c)],
                       verkaeufe: [ZugVerkauf(unit: c, platz: 7, gold: 1)], bau: ZugBau(item: item, teile: [], traeger: a, row: 0, col: 1),
                       gold: ZugGold(art: .levelRollen, zahl: gold, level: 7, bis: a, bisSterne: 2), weg: GoldenerWeg(compIndex: 0, comp: "", carry: nil, schritte: [], da: 0, von: 0, offen: false),
                       hinweis: "Hinweis mit Spielername Nordlicht", halten: ZugHalten(item: item, habe: "x", fehlt: "y", traeger: b), naechste: "Nordlicht scouten")
    }

    func hud(_ gold: Int, _ shop: [String]) -> HudStand { HudStand(level: 6, gold: gold, shopNamen: [], shopAlle: shop) }

    func spiele(platz: Int? = 3) -> Partie {
        for (i, text) in ["2-1", "3-2", "3-3"].enumerated() {
            let r = Runde.lesen(text)!, t = beginn.addingTimeInterval(Double(i) * 180)
            rek.neueRunde(r, comp: comp, jetzt: t)
            partien.neueRunde(r, comp: comp, patch: "19.2b", level: 6, hp: 74, jetzt: t, stil: .engine)
            rek.verbinde(partien.aktive)
            for n in 0..<2 { rek.hud(hud(52, ["Zac", "Olaf", "Vayne", "Graves", "Gnar"]), jetzt: t.addingTimeInterval(Double(n))) }
            rek.hud(hud(52, ["Zac", "Vayne", "Graves", "Gnar"]), jetzt: t.addingTimeInterval(3))
            rek.hud(hud(50, ["Taric", "Ekko", "Pyke", "Ahri", "Jinx"]), jetzt: t.addingTimeInterval(8))
            rek.bestand(r, EigenerStand(runde: r, brett: [LeserFigur(unit: "zac", sterne: 2, items: ["da_warmogsarmor"], row: 0, col: 3, sicher: 0.9), LeserFigur(unit: nil, sterne: 1, items: [], row: 1, col: 1, sicher: 0.2)],
                                        bank: [BankFigur(unit: "olaf", sterne: 1, items: [], platz: 4, sicher: 0.9)]))
            rek.zug(r, plan(r), anteil: 0.42, lage(r), lager: ["da_component_giantsbelt"], augments: ["Investment Strategy+"], jetzt: t.addingTimeInterval(5))
            rek.zug(r, plan(r), anteil: 0.44, lage(r), lager: ["da_component_giantsbelt"], augments: ["Investment Strategy+"], jetzt: t.addingTimeInterval(6))
            rek.zug(r, plan(r, gold: 30), anteil: 0.44, lage(r), lager: [], augments: ["Investment Strategy+"], jetzt: t.addingTimeInterval(9))
            rek.gegner(r, [LeserFigur(unit: "jinx", sterne: 2, items: ["da_guinsoosrageblade"], row: 3, col: 6, sicher: 0.9)])
            rek.gegner(r, [])
            rek.korrektur(r, war: "ahri", ist: "jinx", sterne: 2, bank: false)
            rek.korrektur(r, war: "zac", ist: "zac", sterne: 2, bank: false)
            partien.merkePrognose([PrognosePunkt(runde: text, top4: 0.61, sieg: 0.12, chance: 0.48, gewonnen: i == 1 ? false : nil)])
        }
        let id = partien.aktive!.id
        if let platz {
            for _ in 0..<2 { partien.gelesen(platz: platz, jpg: { nil }, jetzt: beginn.addingTimeInterval(12 * 60)) }
        } else {
            partien.beenden()
        }
        rek.schliesse()
        return partien.partien.first { $0.id == id }!
    }

    func satz(_ p: Partie) -> DatenPartie {
        Spieldaten.baue(p, Rekorder(ordner: ordner).lade(p.id)!, install: install, version: "0.27.0", sprache: .en, rang: "gold")
    }
}

private func kodiert(_ d: DatenPartie) -> Data { (try? JSONEncoder().encode(d)) ?? Data() }

private func objekt(_ d: Data) -> Any { (try? JSONSerialization.jsonObject(with: d)) ?? NSNull() }

private func abweichung(_ a: Any, _ b: Any, _ ort: String) -> String? {
    if let a = a as? [String: Any], let b = b as? [String: Any] {
        for k in Set(a.keys).union(b.keys).sorted() {
            guard let x = a[k], let y = b[k] else { return "\(ort).\(k) fehlt \(a[k] == nil ? "hier" : "in der Vorlage")" }
            if let f = abweichung(x, y, "\(ort).\(k)") { return f }
        }
        return nil
    }
    if let a = a as? [Any], let b = b as? [Any] {
        if a.count != b.count { return "\(ort): \(a.count) statt \(b.count) Einträge" }
        for (i, (x, y)) in zip(a, b).enumerated() { if let f = abweichung(x, y, "\(ort)[\(i)]") { return f } }
        return nil
    }
    if let a = a as? NSNumber, let b = b as? NSNumber {
        return CFGetTypeID(a) == CFGetTypeID(b) && a == b ? nil : "\(ort): \(a) statt \(b)"
    }
    if let a = a as? String, let b = b as? String { return a == b ? nil : "\(ort): \(a) statt \(b)" }
    return a is NSNull && b is NSNull ? nil : "\(ort): \(a) statt \(b)"
}

@MainActor private func mit(_ tu: (Buehne) -> Void) {
    let b = Buehne()
    tu(b)
    b.weg()
}

@MainActor private func pruefeSatz(_ soll: Soll, _ wurzel: URL) {
    mit { b in
        let d = b.satz(b.spiele())
        soll(d.schema == 1 && d.install == install && d.app == "0.27.0" && d.os == "mac" && d.sprache == "en" && d.rang == "gold" && d.patch == "19.2b" && d.tag == "2027-01-02" && d.platz == 3 && d.letzteRunde == "3-3", "Partie in der vereinbarten Form: Kopf")
        soll(UUID(uuidString: d.match)?.uuidString.lowercased() == d.match, "Partie hat eine zufällige ID in Kleinschreibung: \(d.match.count)")
        soll(d.coaches == ["engine"] && d.minuten == 12 && d.level == 6 && d.hp == 74, "Coach, Dauer, Level und HP: \(d.coaches) \(d.minuten)")
        guard let r = d.runden.first(where: { $0.runde == "3-2" }) else { return soll(false, "Runde 3-2 fehlt") }
        soll(r.comp != nil && r.comp == b.comp.quelle, "Comp-Schlüssel der Runde: \(r.comp ?? "-")")
        soll(r.xp == 4 && r.hp == 74 && r.shopGelesen && r.gewonnen == false, "XP, HP, Shop gelesen, Kampf verloren")
        soll(r.gold == [52, 52] && r.level == [6, 6] && r.rolls == 1, "Gold, Level und Rolls: \(r.gold) \(r.level) \(r.rolls)")
        soll(r.shops.count == 2 && r.shops.last == ["taric", "ekko", "pyke", "ahri", "jinx"], "Zwei Shops, ein Teil des vorigen zählt nicht neu")
        soll(r.gekauft == ["olaf"] && r.augments == ["investment-strategy"], "Gekauft und Augments: \(r.gekauft) \(r.augments)")
        soll(r.brett == [DatenFigur(u: "zac", s: 2, r: 0, c: 3, i: ["da_warmogsarmor"])], "Brett ohne die unbekannte Figur")
        soll(r.bank == [DatenFigur(u: "olaf", s: 1, p: 4)] && r.items.isEmpty, "Bank, und Items wie zuletzt gemeldet")
        soll(r.gegner.map(\.u) == ["jinx"], "Gegner bleibt, ein leeres Bild ersetzt ihn nicht")
        soll(r.chancen == DatenChancen(top4: 0.61, sieg: 0.12, kampf: 0.48), "Chancen der Runde")
        soll(r.korrekturen == [DatenKorrektur(war: "ahri", ist: "jinx", s: 2, ort: "board")], "Nur die echte Korrektur")
    }
    mit { b in
        guard let r = b.satz(b.spiele()).runden.first(where: { $0.runde == "3-2" }), let a = r.raete.first else { return soll(false, "Räte fehlen") }
        soll(r.raete.map(\.t) == [5, 9], "Jeder andere Rat einmal mit seiner Zeit: \(r.raete.map(\.t))")
        soll(a.gold == DatenGold(tun: "LEVEL_ROLL", n: 50, level: 7, bis: b.comp.board[0].bild, sterne: 2), "Rat: Gold")
        soll(a.plaetze == [DatenPlatz(u: b.comp.board[1].bild, r: 0, c: 3, bank: 4, statt: b.comp.board[2].bild)], "Rat: Stellen")
        soll(a.verkaeufe == [DatenVerkauf(u: b.comp.board[2].bild, p: 7)] && a.kaeufe == [DatenKauf(u: b.comp.board[0].bild, s: 2, feld: true)], "Rat: Verkaufen und Kaufen")
        soll(a.bau == DatenItem(item: "da_warmogsarmor", u: b.comp.board[0].bild) && a.halten == DatenItem(item: "da_warmogsarmor", u: b.comp.board[1].bild) && a.anteil == 0.42, "Rat: Bauen, Halten, Anteil")
    }
    mit { b in
        let text = String(decoding: kodiert(b.satz(b.spiele())), as: UTF8.self)
        let geheim = ["Nordlicht", "Hinweis", "Geheimer", b.ordner.path, NSUserName(), NSFullUserName(), ProcessInfo.processInfo.hostName, ".jpg"].filter { $0.count > 2 }
        soll(geheim.allSatisfy { text.range(of: $0, options: .caseInsensitive) == nil }, "Kein Name, Text oder Pfad verlässt den Rechner")
        var falsch = 0
        func pruefe(_ e: Any) {
            if let o = e as? [String: Any] { o.values.forEach(pruefe) } else if let l = e as? [Any] { l.forEach(pruefe) } else if let s = e as? String, s.range(of: "^[A-Za-z0-9_.-]{1,64}\\z", options: .regularExpression) == nil { falsch += 1 }
        }
        pruefe(objekt(Data(text.utf8)))
        soll(!text.isEmpty && falsch == 0, "Jeder Text ist ein Schlüssel: \(falsch) andere")
    }
    mit { b in
        let doku = (try? String(contentsOf: wurzel.appending(path: "docs/match-data.md"), encoding: .utf8)) ?? ""
        var namen = Set<String>()
        func pruefe(_ e: Any) {
            if let l = e as? [Any] { l.forEach(pruefe) }
            guard let o = e as? [String: Any] else { return }
            for (k, v) in o {
                namen.insert(k)
                pruefe(v)
            }
        }
        pruefe(objekt(kodiert(b.satz(b.spiele()))))
        let fehlt = namen.filter { !doku.contains("`\($0)`") }.sorted()
        soll(!doku.isEmpty && namen.count > 30 && fehlt.isEmpty, "Jedes Feld steht in der öffentlichen Beschreibung: \(namen.count) Felder, fehlt \(fehlt)")
    }
    mit { b in
        var d = b.satz(b.spiele())
        d.match = "11111111-2222-3333-4444-555555555555"
        let vorlage = (try? Data(contentsOf: wurzel.appending(path: "daten/golden.json"))).map(objekt) as? [String: Any]
        var hier = objekt(kodiert(d)) as? [String: Any] ?? [:]
        var soll_ = vorlage ?? [:]
        for k in ["match", "os"] { (hier[k], soll_[k]) = (nil, nil) }
        let f = vorlage == nil ? "daten/golden.json fehlt" : abweichung(hier, soll_, "partie")
        soll(f == nil, "Dasselbe Dokument wie unter Windows (daten/golden.json)\(f.map { ": \($0)" } ?? "")")
    }
}

@MainActor private func pruefeAufzeichnung(_ soll: Soll) {
    mit { b in
        let r = Runde.lesen("3-2")!
        b.rek.neueRunde(r, comp: b.comp, jetzt: beginn)
        b.partien.neueRunde(r, comp: b.comp, patch: "19.2b", level: 6, hp: 74, jetzt: beginn, stil: .engine)
        b.rek.verbinde(b.partien.aktive)
        b.rek.zug(r, b.plan(r), anteil: 0.4, b.lage(r), lager: [], augments: [], jetzt: beginn.addingTimeInterval(4))
        b.rek.korrektur(r, war: "ahri", ist: "jinx", sterne: 2, bank: true)
        b.rek.schliesse()
        let neu = Rekorder(ordner: b.ordner)
        neu.neueRunde(r, comp: b.comp, jetzt: beginn.addingTimeInterval(20))
        neu.zug(r, b.plan(r, gold: 20), anteil: 0.4, b.lage(r), lager: [], augments: [], jetzt: beginn.addingTimeInterval(26))
        neu.verbinde(b.partien.aktive)
        neu.schliesse()
        let d = Rekorder(ordner: b.ordner).lade(b.partien.aktive!.id)?.runden.first?.daten
        soll(d?.raete.count == 2 && d?.korrekturen.map(\.ort) == ["bench"], "Neustart mitten in der Partie verliert nichts")
    }
    mit { b in
        let p = b.spiele()
        let datei = b.ordner.appending(path: "mitschnitte/\(p.id).json")
        var knoten = (try? Data(contentsOf: datei)).map(objekt) as? [String: Any] ?? [:]
        let runden = (knoten["runden"] as? [[String: Any]] ?? []).map { $0.filter { $0.key != "compKey" && $0.key != "daten" } }
        let neuDrin = (knoten["runden"] as? [[String: Any]] ?? []).allSatisfy { $0["compKey"] != nil && $0["daten"] != nil }
        knoten["runden"] = runden
        try? JSONSerialization.data(withJSONObject: knoten).write(to: datei)
        let d = b.satz(p)
        soll(neuDrin && d.runden.count == 3 && d.runden.allSatisfy { $0.comp == nil && $0.raete.isEmpty && $0.brett.isEmpty }, "Alte Mitschnitte ohne den neuen Teil laden weiter")
    }
    var a = RundenDaten(xp: 2, shops: [["a"]], augments: ["x"], brett: [DatenFigur(u: "a")], bank: [DatenFigur(u: "b")], items: ["i"], ki: DatenItem(item: "k"))
    var n = RundenDaten(xp: 4, hp: 60, shops: [["b"]])
    n.bank = [DatenFigur(u: "neu")]
    let z = RundenDaten.zusammen(a, n)
    soll(z?.xp == 2 && z?.hp == 60 && z?.shops == [["a"], ["b"]] && z?.augments == ["x"] && z?.brett == a.brett && z?.bank == a.bank && z?.items == ["i"] && z?.ki == a.ki, "Zusammenführen zweier Stände wie unter Windows")
    soll(RundenDaten.zusammen(nil, n) == n && RundenDaten.zusammen(a, nil) == a, "Zusammenführen mit nur einem Stand")
    var s = RundenDaten()
    s.merke(shop: [])
    s.merke(shop: ["a", "a", "b"])
    s.merke(shop: ["a", "a", "b"])
    s.merke(shop: ["b", "a"])
    s.merke(shop: ["b", "b"])
    soll(s.shops == [["a", "a", "b"], ["b", "b"]], "Shop: leer, gleich und Teilmenge zählen nicht")
    for i in 0..<60 { s.merke(shop: ["s\(i)"]) }
    soll(s.shops.count == 40, "Höchstens 40 Shops")
    let plan = DatenRat(t: 1, gold: DatenGold(tun: "SAVE", n: 1))
    for i in 0..<20 { s.merke(rat: DatenRat(t: i, gold: DatenGold(tun: "SAVE", n: i))) }
    soll(s.raete.count == 12 && s.raete.last?.gold.n == 19 && s.raete.first?.gold.n == 0, "Höchstens 12 Räte, der letzte bleibt aktuell")
    s.merke(rat: DatenRat(t: 99, gold: DatenGold(tun: "SAVE", n: 19), anteil: 0.9))
    soll(s.raete.last?.t == 19 && plan.inhalt.t == 0, "Gleicher Rat mit anderer Zeit zählt nicht neu")
    mit { b in
        let r = Runde.lesen("3-2")!
        b.rek.neueRunde(r, comp: b.comp, jetzt: beginn)
        for _ in 0..<30 { b.rek.korrektur(r, war: nil, ist: "jinx", sterne: 1, bank: false) }
        b.rek.korrektur(Runde.lesen("3-1")!, war: nil, ist: "ahri", sterne: 1, bank: false)
        b.rek.mitspieler(r, MitZug(runde: r, item: nil, unit: "zac", lager: []))
        let ohne = b.rek.runden.last?.daten?.ki == nil
        b.rek.mitspieler(r, MitZug(runde: r, item: "da_warmogsarmor", unit: "Zac!", lager: []))
        soll(b.rek.runden.last?.daten?.korrekturen.count == 20, "Höchstens 20 Korrekturen, andere Runden zählen nicht")
        soll(ohne && b.rek.runden.last?.daten?.ki == DatenItem(item: "da_warmogsarmor"), "KI-Wahl nur mit Item, ungültige Unit fällt weg")
    }
    soll(Spieldaten.schluessel("da_19.a-b") != nil && ["", "A", "a b", "ä", "a\n", String(repeating: "a", count: 65)].allSatisfy { Spieldaten.schluessel($0) == nil }, "Schlüsselprüfung")
    soll(Spieldaten.ausName("Investment Strategy+") == "investment-strategy" && Spieldaten.ausName("DA_DanceParty") == "da_danceparty" && Spieldaten.ausName("19.2b") == "19.2b" && Spieldaten.ausName("++") == nil && Spieldaten.ausName(nil) == nil, "Schlüssel aus einem Namen")
    a.items = []
    soll(Spieldaten.sauber(["a", "B", "c"]) == ["a", "c"], "Ungültige Schlüssel fallen weg")
}

@MainActor private func pruefeVersand(_ soll: Soll) {
    let netz = Empfang()
    defer { netz.zu() }
    mit { b in
        let p = b.spiele()
        let v = DatenVersand(ordner: b.ordner, adresse: netz.adresse + "/")
        let jetzt = beginn.addingTimeInterval(3600), ab = beginn.addingTimeInterval(-60)
        soll(v.faellig(b.partien.partien, aktiv: nil, ab: ab, jetzt: jetzt)?.id == p.id, "Fertige Partie ist fällig")
        let d = b.satz(p)
        soll(ausfuehren { await v.sende(d) } == .gesendet, "Partie wird gesendet")
        v.merke(p)
        let a = netz.anfragen.first
        soll(netz.anfragen.count == 1 && a?.art == "POST" && a?.pfad == "/v1/matches" && a?.kopf["content-encoding"] == "gzip" && a?.kopf["content-type"] == "application/json", "POST /v1/matches mit gzip: \(a?.art ?? "-") \(a?.pfad ?? "-")")
        soll(((objekt(Data((a?.text ?? "").utf8)) as? [String: Any])?["rounds"] as? [Any])?.count == 3, "Drei Runden kommen an")
        soll(a?.kopf["cookie"] == nil && a?.kopf["authorization"] == nil && a?.kopf["user-agent"] == "TFT-Planer", "Ohne Cookie und ohne Angaben zum Rechner")
        soll(DatenVersand(ordner: b.ordner, adresse: netz.adresse).faellig(b.partien.partien, aktiv: nil, ab: ab, jetzt: jetzt) == nil, "Gesendetes bleibt nach Neustart gemerkt")
        b.partien.setzePlatz(5, fuer: p.id)
        soll(v.faellig(b.partien.partien, aktiv: nil, ab: ab, jetzt: jetzt)?.id == p.id, "Nach geändertem Ergebnis noch einmal fällig")
    }
    mit { b in
        let p = b.spiele(platz: nil)
        let v = DatenVersand(ordner: b.ordner, adresse: netz.adresse)
        soll(v.faellig(b.partien.partien, aktiv: nil, ab: beginn.addingTimeInterval(60), jetzt: p.ende.addingTimeInterval(3600)) == nil, "Vor der Zustimmung begonnen: nie fällig")
        soll(v.faellig(b.partien.partien, aktiv: p.id, ab: beginn, jetzt: p.ende.addingTimeInterval(3600)) == nil, "Während der Partie nicht fällig")
        soll(v.faellig(b.partien.partien, aktiv: nil, ab: beginn, jetzt: p.ende.addingTimeInterval(5 * 60)) == nil, "Ohne Ergebnis erst warten")
        soll(v.faellig(b.partien.partien, aktiv: nil, ab: beginn, jetzt: p.ende.addingTimeInterval(25 * 60)) != nil, "Ohne Ergebnis nach 20 Minuten fällig")
    }
    mit { b in
        let d = b.satz(b.spiele())
        let v = DatenVersand(ordner: b.ordner, adresse: netz.adresse)
        for (code, erwartet) in [(200, Sendung.gesendet), (400, .abgelehnt), (409, .abgelehnt), (413, .abgelehnt), (415, .abgelehnt), (401, .spaeter), (429, .spaeter), (502, .spaeter), (302, .spaeter), (307, .spaeter)] {
            netz.antworte(code)
            let vorher = netz.anfragen.count
            let ergebnis = ausfuehren { await v.sende(d) }
            abwarten(0.3)
            soll(ergebnis == erwartet && netz.anfragen.count == vorher + 1, "Antwort \(code): \(ergebnis), \(netz.anfragen.count - vorher) Anfrage")
        }
        netz.antworte(204)
    }
    mit { b in
        let d = b.satz(b.spiele())
        let ohne = DatenVersand(ordner: b.ordner, adresse: geschlossen())
        soll(ausfuehren { await ohne.sende(d) } == .spaeter, "Keine Verbindung: später noch einmal")
        soll(ausfuehren { await ohne.loesche(install) } == false, "Keine Verbindung: nicht gelöscht")
        let v = DatenVersand(ordner: b.ordner, adresse: netz.adresse)
        let vorher = netz.anfragen.count
        soll(ausfuehren { await v.loesche(install) }, "Löschen klappt")
        soll(netz.anfragen.count == vorher + 1 && netz.anfragen.last?.art == "DELETE" && netz.anfragen.last?.pfad == "/v1/installs/\(install)", "Löschen nennt die Installation")
    }
    mit { b in
        for (adresse, erwartet) in [("", false), ("http://daten.invalid", false), ("https://daten.invalid", true), ("http://127.0.0.1:5000", true), ("http://localhost:5000", true), ("http://[::1]:5000", true), ("http://127.daten.invalid", false), ("ftp://127.0.0.1", false), ("daten.invalid", false)] {
            soll(DatenVersand(ordner: b.ordner, adresse: adresse).moeglich == erwartet, "Adresse '\(adresse)' \(erwartet ? "gilt" : "gilt nicht")")
        }
        soll(Spieldaten.adresse.isEmpty || DatenVersand(ordner: b.ordner).moeglich, "Die eingebaute Adresse ist leer oder gilt")
    }
    mit { b in
        let basis = b.satz(b.spiele())
        var voll = basis.runden.first { $0.runde == "3-2" }!
        let figuren = (0..<10).map { DatenFigur(u: "missfortune", s: 2, r: $0 % 4, c: $0 % 7, i: ["da_guinsoosrageblade", "da_guinsoosrageblade", "da_guinsoosrageblade"]) }
        voll.shops = Array(repeating: Array(repeating: "missfortune", count: 5), count: 8)
        (voll.brett, voll.gegner, voll.bank) = (figuren, figuren, Array(figuren.prefix(9)))
        voll.raete = Array(repeating: voll.raete[0], count: 6)
        var d = basis
        d.runden = Array(repeating: voll, count: 40)
        let gepackt = Spieldaten.packe(d)
        soll((1...64 * 1024).contains(gepackt.count), "Lange Partie bleibt klein: \(gepackt.count) Byte gepackt")
        soll(gepackt.prefix(2) == Data([0x1f, 0x8b]) && entpackt(gepackt).map { abweichung(objekt($0), objekt(kodiert(d)), "partie") == nil } == true, "gzip lässt sich wieder auspacken")
        d.runden = Array(repeating: voll, count: 400)
        soll(Spieldaten.packe(d).isEmpty, "Über 256 KB wird nicht gesendet")
        let v = DatenVersand(ordner: b.ordner, adresse: netz.adresse)
        let vorher = netz.anfragen.count
        let zuGross = d
        soll(ausfuehren { await v.sende(zuGross) } == .abgelehnt && netz.anfragen.count == vorher, "Zu große Partie gilt als erledigt, ohne Anfrage")
    }
    mit { b in
        let v = DatenVersand(ordner: b.ordner, adresse: netz.adresse)
        let d = b.satz(b.spiele())
        let alt = v.ordner.appending(path: "match-alt.json")
        try? FileManager.default.createDirectory(at: v.ordner, withIntermediateDirectories: true)
        try? Data("x".utf8).write(to: alt)
        soll(v.zeige([d]), "Dateien zum Ansehen geschrieben")
        let dateien = ((try? FileManager.default.contentsOfDirectory(atPath: v.ordner.path)) ?? []).filter { $0.hasPrefix("match-") }
        soll(dateien == ["match-2027-01-02-\(d.match.prefix(8)).json"], "Eine Datei je Partie, alte sind weg: \(dateien.count)")
        let inhalt = (try? Data(contentsOf: v.ordner.appending(path: dateien.first ?? "-"))) ?? Data()
        soll((objekt(inhalt) as? [String: Any])?["placement"] as? Int == 3 && String(decoding: inhalt, as: UTF8.self).contains("\n"), "Lesbare Datei mit dem Platz")
    }
}

@MainActor private func pruefeApp(_ soll: Soll) {
    let netz = Empfang()
    defer { netz.zu() }
    mit { b in
        let suite = b.ordner.appending(path: "einstellungen").path
        let d = UserDefaults(suiteName: suite)!
        d.removePersistentDomain(forName: suite)
        defer { d.removePersistentDomain(forName: suite) }
        let stumm = Zustand(d: d, schluesselbund: nil, partien: b.partien)
        soll(!stumm.teilenMoeglich && !stumm.teilenFragen && !stumm.teilen, "Ohne Adresse keine Frage und kein Teilen")
        stumm.teilenWahl = true
        soll(!stumm.teilen, "Ohne Adresse wird auch mit altem Ja nichts geteilt")
        stumm.teilenWahl = nil

        _ = b.spiele()
        let z = Zustand(d: d, schluesselbund: nil, partien: b.partien)
        z.versand = DatenVersand(ordner: b.partien.ordner, adresse: netz.adresse)
        soll(z.teilenFragen && !z.teilen && z.teilenWahl == nil && z.installation == nil, "Vor der Antwort wird gefragt")
        let schleife = Task { await z.bewacheVersand(takt: 0.1) }
        defer { schleife.cancel() }
        abwarten(1)
        soll(netz.anfragen.isEmpty, "Ohne Zustimmung wird nichts gesendet")
        z.teilen = false
        z.teilenAb = beginn.addingTimeInterval(-3600)
        abwarten(0.5)
        soll(netz.anfragen.isEmpty && !z.teilenFragen && z.teilenWahl == false && z.installation == nil, "Nein: keine Frage mehr, nichts gesendet")
        soll(Zustand(d: d, schluesselbund: nil, partien: b.partien).teilenWahl == false, "Nein bleibt nach Neustart")
        z.teilen = true
        soll(z.teilen && z.installation.flatMap { UUID(uuidString: $0) } != nil && z.installation == z.installation?.lowercased() && z.teilenAb.map { abs($0.timeIntervalSinceNow) < 5 } == true, "Ja: Installations-ID und Zeitpunkt gemerkt")
        z.teilenAb = beginn.addingTimeInterval(60)
        abwarten(0.5)
        soll(netz.anfragen.isEmpty, "Partien von vor der Zustimmung bleiben da")
        z.teilenAb = beginn.addingTimeInterval(-3600)
        abwarten(10, bis: { !netz.anfragen.isEmpty })
        abwarten(0.8)
        let gesendet = objekt(Data((netz.anfragen.first?.text ?? "").utf8)) as? [String: Any]
        soll(netz.anfragen.count == 1 && gesendet?["placement"] as? Int == 3 && gesendet?["install"] as? String == z.installation && gesendet?["os"] as? String == "mac", "Nach der Zustimmung kommt die Partie einmal an: \(netz.anfragen.count)")
        let neu = Zustand(d: d, schluesselbund: nil, partien: b.partien)
        soll(neu.installation == z.installation && neu.teilenWahl == true && neu.teilenAb == z.teilenAb, "Zustimmung bleibt nach Neustart")
        let ordner = z.zeigeSpieldaten()
        soll(ordner.map { ((try? FileManager.default.contentsOfDirectory(atPath: $0.path)) ?? []).filter { $0.hasPrefix("match-") }.count == 1 } == true, "Meine Daten ansehen legt die Dateien ab")
        netz.antworte(502)
        ausfuehren { await z.loescheGesendetes() }
        soll(z.teilen && z.installation != nil && !z.loeschtDaten && z.teilenMeldung?.hasPrefix("Löschen hat nicht") == true, "Fehlgeschlagenes Löschen ändert nichts")
        netz.antworte(204)
        let id = z.installation ?? ""
        ausfuehren { await z.loescheGesendetes() }
        soll(netz.anfragen.last?.art == "DELETE" && netz.anfragen.last?.pfad == "/v1/installs/\(id)" && !z.teilen && z.teilenWahl == false && z.installation == nil && z.teilenAb == nil && z.teilenMeldung?.hasPrefix("Alles gelöscht") == true, "Löschen meldet sich ab")
        let nachher = netz.anfragen.count
        abwarten(1)
        soll(netz.anfragen.count == nachher, "Nach dem Löschen wird nichts mehr gesendet")
    }
    mit { b in
        let suite = b.ordner.appending(path: "warten").path
        let d = UserDefaults(suiteName: suite)!
        d.removePersistentDomain(forName: suite)
        defer { d.removePersistentDomain(forName: suite) }
        _ = b.spiele()
        netz.antworte(502)
        let z = Zustand(d: d, schluesselbund: nil, partien: b.partien)
        z.versand = DatenVersand(ordner: b.partien.ordner, adresse: netz.adresse)
        z.teilen = true
        z.teilenAb = beginn.addingTimeInterval(-3600)
        let vorher = netz.anfragen.count
        let schleife = Task { await z.bewacheVersand(takt: 0.2) }
        defer { schleife.cancel() }
        abwarten(2.5)
        let versuche = netz.anfragen.count - vorher
        soll((3...5).contains(versuche), "Bei Störung wachsen die Pausen: \(versuche) Versuche in 2,5 s")
        netz.antworte(204)
        abwarten(5, bis: { netz.anfragen.count - vorher > versuche })
        abwarten(1)
        soll(netz.anfragen.count - vorher == versuche + 1, "Nach der Störung kommt die Partie einmal an")
    }
    mit { b in
        let suite = b.ordner.appending(path: "loeschen").path
        let d = UserDefaults(suiteName: suite)!
        d.removePersistentDomain(forName: suite)
        defer { d.removePersistentDomain(forName: suite) }
        _ = b.spiele()
        netz.antworte(204, nach: 1)
        defer { netz.antworte(204) }
        let z = Zustand(d: d, schluesselbund: nil, partien: b.partien)
        z.versand = DatenVersand(ordner: b.partien.ordner, adresse: netz.adresse)
        z.teilen = true
        z.teilenAb = beginn.addingTimeInterval(-3600)
        let vorher = netz.reihenfolge.count
        let schleife = Task { await z.bewacheVersand(takt: 0.2) }
        defer { schleife.cancel() }
        abwarten(5, bis: { netz.reihenfolge.count > vorher })
        ausfuehren { await z.loescheGesendetes() }
        abwarten(0.6)
        let folge = Array(netz.reihenfolge.dropFirst(vorher))
        soll(folge == ["POST", "POST fertig", "DELETE", "DELETE fertig"] && z.installation == nil, "Löschen wartet auf eine laufende Sendung: \(folge)")
    }
}

private final class DatenLeser: GegnerLeserArt, @unchecked Sendable {
    private let sperre = NSLock()
    private var szene = (blick: GegnerBlick(phase: .unklar, roteBalken: 0), bild: GegnerBild(phase: .unklar))

    func zeige(_ bild: GegnerBild, rot: Int = 0, versatz: Int = 0) {
        let punkte = (0..<rot).map { BildPunkt(x: 400 + $0 * 120 + versatz, y: 200) }
        sperre.withLock { szene = (GegnerBlick(phase: bild.phase, roteBalken: rot, start: bild.startbild && rot >= 3, rote: punkte), bild) }
    }

    func blick(_ bild: CGImage, inhalt: CGRect) -> GegnerBlick { sperre.withLock { szene.blick } }
    func name(_ bild: CGImage, inhalt: CGRect, liste: [ListenZeile]) -> String? { sperre.withLock { szene.bild.gegnername } }
    func lies(_ bild: CGImage, inhalt: CGRect, eigene: Bool, gegner: Bool) -> GegnerBild? { sperre.withLock { szene.bild } }
}

@MainActor private func pruefeHaken(_ soll: Soll) {
    Daten.waehle(.normal)
    defer { Daten.waehle(.engine) }
    mit { b in
        let suite = b.ordner.appending(path: "haken").path
        let d = UserDefaults(suiteName: suite)!
        d.removePersistentDomain(forName: suite)
        defer { d.removePersistentDomain(forName: suite) }
        d.set(false, forKey: "autoBeiRunde")
        d.set(false, forKey: "videoAktiv")
        let z = Zustand(d: d, schluesselbund: nil, partien: b.partien)
        z.coachStil = .engine
        z.uebernehme(Runde(stage: 3, round: 3))
        z.liesEngineHud(HudStand(level: 6, gold: 34, shopNamen: ["Ahri", "Zed", "Jax"], xp: 4))
        abwarten(bis: { z.rekorder.runden.last?.daten?.raete.isEmpty == false })
        let runde = z.rekorder.runden.last
        soll(runde?.compKey != nil && runde?.compKey == z.comp.quelle, "Haken: Comp-Schlüssel in der Runde")
        soll(runde?.daten?.raete.count ?? 0 >= 1 && runde?.daten?.xp == 4, "Haken: Engine-Rat wird aufgezeichnet: \(runde?.daten?.raete.count ?? 0)")

        let eigene = [LeserFigur(unit: "zac", sterne: 2, items: [], row: 0, col: 3, sicher: 0.9), LeserFigur(unit: "jax", sterne: 1, items: [], row: 1, col: 2, sicher: 0.9)]
        _ = z.stellung.merkeBestand?(GegnerBild(phase: .planung, eigene: eigene), Runde(stage: 3, round: 3))
        soll(Set(z.rekorder.runden.last?.daten?.brett.map(\.u) ?? []) == ["zac", "jax"], "Haken: eigenes Brett wird aufgezeichnet")

        let leser = DatenLeser()
        let leer = CGContext(data: nil, width: 16, height: 9, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!.makeImage()!
        let dienst = z.stellung
        dienst.vonSelbst = false
        dienst.leser = leser
        dienst.aufnahme = { (leer, CGRect(x: 0, y: 0, width: 1, height: 1)) }
        dienst.spiel = { StellungSpiel(runde: Runde(stage: 3, round: 3), level: 6, gold: 20, hp: 70) }
        dienst.partie(true)
        @MainActor func schritt(_ nach: Double) { ausfuehren { _ = await dienst.schritt(jetzt: Date().addingTimeInterval(nach)) } }
        let fremde = [LeserFigur(unit: "ahri", sterne: 2, items: ["da_rabadonsdeathcap"], row: 3, col: 0, sicher: 0.9), LeserFigur(unit: "ekko", sterne: 2, items: [], row: 0, col: 2, sicher: 0.9)]
        let liste = [ListenZeile(name: "Nordlicht", hp: 60, marke: true), ListenZeile(name: "Ich", hp: 60, eigen: true)]
        let kampf = GegnerBild(phase: .kampf, gegner: fremde, liste: liste, gegnername: "Nordlicht", startbild: true)
        leser.zeige(kampf, rot: 5)
        for n in 0..<3 { schritt(Double(n) * 0.2) }
        leser.zeige(kampf, rot: 5, versatz: 40)
        schritt(0.6)
        schritt(0.8)
        soll(z.rekorder.runden.last?.daten?.gegner.map(\.u) == ["ahri", "ekko"], "Haken: Gegnerbrett wird aufgezeichnet: \(z.rekorder.runden.last?.daten?.gegner.map(\.u) ?? [])")
        dienst.partie(false)
        z.coachStil = .normal
    }
}

private func wurzelMit(_ pfad: String?) -> URL {
    if let pfad { return URL(filePath: pfad, directoryHint: .isDirectory) }
    var u = Bundle.main.bundleURL
    while u.path != "/", !FileManager.default.fileExists(atPath: u.appending(path: "docs/match-data.md").path) { u.deleteLastPathComponent() }
    return u
}

@MainActor func datenPruefen(_ pfad: String?) -> Never {
    setvbuf(stdout, nil, _IOLBF, 0)
    var fehler = 0, zahl = 0
    let soll: Soll = { ok, name in
        zahl += 1
        if !ok { fehler += 1 }
        print(ok ? "ok      \(name)" : "FEHLER  \(name)")
    }
    Daten.waehle(.engine)
    let wurzel = wurzelMit(pfad)
    pruefeSatz(soll, wurzel)
    pruefeAufzeichnung(soll)
    pruefeVersand(soll)
    pruefeApp(soll)
    pruefeHaken(soll)
    Daten.waehle(.normal)
    print("\(zahl - fehler) von \(zahl) Prüfungen ok")
    print(fehler == 0 ? "ALLES OK" : "\(fehler) FEHLER")
    exit(fehler == 0 ? 0 : 1)
}
