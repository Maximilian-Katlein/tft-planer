import Foundation

enum Json: Decodable, Equatable {
    case nichts, ja(Bool), zahl(Double), text(String), liste([Json]), satz([String: Json])

    init(from d: Decoder) throws {
        let c = try d.singleValueContainer()
        if c.decodeNil() { self = .nichts }
        else if let x = try? c.decode(Bool.self) { self = .ja(x) }
        else if let x = try? c.decode(Double.self) { self = .zahl(x) }
        else if let x = try? c.decode(String.self) { self = .text(x) }
        else if let x = try? c.decode([Json].self) { self = .liste(x) }
        else { self = .satz(try c.decode([String: Json].self)) }
    }

    func gleicht(_ b: Json, _ genau: Double) -> Bool {
        switch (self, b) {
        case (.zahl(let x), .zahl(let y)): abs(x - y) <= genau
        case (.liste(let x), .liste(let y)): x.count == y.count && zip(x, y).allSatisfy { $0.gleicht($1, genau) }
        case (.satz(let x), .satz(let y)): x.count == y.count && x.allSatisfy { k, v in y[k].map { v.gleicht($0, genau) } ?? false }
        default: self == b
        }
    }

    static func von(_ x: Double?) -> Json { x.map { .zahl($0) } ?? .nichts }
    static func von(_ x: Int) -> Json { .zahl(Double(x)) }
    static func von(_ x: [Double]) -> Json { .liste(x.map { .zahl($0) }) }
}

struct EngineFaelleDatei: Decodable {
    struct Lage: Decodable {
        let level, gold, hp: Int
        let xp, serie, figuren: Int?
        let brett: [String: Double]
        let traits, kopien, gesehen: [String: Int]
        let komponenten, fertig: [String]
        let runde: [Int]
        let shop: [String?]
        let stueck: [String: Int]?

        var wert: EngineLage {
            EngineLage(level: level, xp: xp, gold: gold, hp: hp, serie: serie, brett: brett, traits: traits, kopien: kopien, gesehen: gesehen,
                       komponenten: komponenten, fertig: fertig, figuren: figuren, runde: Runde(stage: runde[0], round: runde[1]), shop: shop, stueck: stueck ?? [:])
        }
    }
    struct Fall: Decodable {
        let lage: Lage
        let comp: String?
        let bonus: [String: Double]?
        let fest: Bool?
        let kompassMerkmale, kompass, tempoMerkmale, xp, level, roll, kaufMerkmale, kauf, urteil: Json
    }
    struct Treffer: Decodable {
        let level, kosten, habe, will, gold, weg: Int
        let p: Double
    }
    struct Brett: Decodable {
        struct Stand: Decodable {
            let aktiv: Int
            let zahl: Int?
            init(from d: Decoder) throws {
                var c = try d.unkeyedContainer()
                aktiv = try c.decode(Int.self)
                zahl = try c.decodeIfPresent(Int.self)
            }
        }
        struct Loesung: Decodable {
            let beste: [String]
            let anteil: Double
            let zahl: Int
            let p: [String: Double]
            let emblem: String?
        }
        let traits: [String: Stand]
        let level: Int
        let mehr: Bool
        let vor: [String: Double]
        let figuren: Int?
        let loesung: Loesung?
    }
    let faelle: [Fall]
    let treffer: [Treffer]
    let bretter: [Brett]
}

private func alsJson(_ u: EngineUrteil) -> Json {
    func wert(_ w: EngineWert) -> Json {
        switch w {
        case .zahl(let n): .von(n)
        case .text(let s): .text(s)
        case .liste(let l): .liste(l.map { .text($0) })
        }
    }
    return .satz([
        "zug": .text(u.zug.rawValue), "xp": .zahl(u.xp), "level": .zahl(u.level), "teil": .von(u.teil), "roll": .zahl(u.roll), "plan": .text(u.plan),
        "wechsel": .ja(u.wechsel), "kompass": .liste(u.kompass.map { .liste([.text($0.comp), .zahl($0.wert)]) }), "boden": .von(u.boden), "xpgold": .von(u.xpgold),
        "treffer": .von(u.treffer), "trefferNachLevel": .von(u.trefferNachLevel),
        "ziel": .satz(["unit": .text(u.ziel.unit), "habe": .von(u.ziel.habe), "will": .von(u.ziel.will)]),
        "karten": .liste(u.karten.map { .satz(["platz": .von($0.platz), "unit": .text($0.unit), "wert": .zahl($0.wert), "spaeter": .ja($0.spaeter), "grund": .text($0.grund)]) }),
        "faelle": .satz(["n": .von(u.faelle.n), "xp": .von(u.faelle.xp), "roll": .von(u.faelle.roll), "sparen": .von(u.faelle.sparen)]),
        "marker": .liste(u.marker.map { .satz(["id": .text($0.id), "staerke": .zahl($0.staerke), "richtung": .text($0.richtung), "werte": .satz($0.werte.mapValues(wert))]) })
    ])
}

private func urteilAbweichung(_ a: Json, _ b: Json) -> [String] {
    guard case .satz(let x) = a, case .satz(let y) = b else { return ["kein Objekt"] }
    let gerundet: Set = ["xp", "level", "roll", "kompass", "treffer", "trefferNachLevel", "karten"]
    return Set(x.keys).union(y.keys).sorted().filter { k in
        guard let v = x[k], let w = y[k] else { return true }
        return !v.gleicht(w, gerundet.contains(k) ? 0.0011 : 1e-9)
    }
}

private func compFolge(_ ordner: URL, _ namen: [String]) -> [String] {
    let text = (try? String(contentsOf: ordner.appending(path: "strategie.json"), encoding: .utf8)) ?? ""
    return namen.compactMap { n in text.range(of: "\"\(NSRegularExpression.escapedPattern(for: n))\"\\s*:", options: .regularExpression).map { (n, $0.lowerBound) } }
        .sorted { $0.1 < $1.1 }.map(\.0)
}

private struct VerlaufDatei: Decodable {
    struct Schritt: Decodable {
        let lage: EngineFaelleDatei.Lage
        let bonus: [String: Double]?
        let fest: String?
        let soll: Json
    }
    struct Folge: Decodable {
        let name: String
        let start: String?
        let schritte: [Schritt]
    }
    let verlaeufe: [Folge]
}

private func alsJson(_ m: EngineMarker) -> Json {
    func wert(_ w: EngineWert) -> Json {
        switch w {
        case .zahl(let n): .von(n)
        case .text(let s): .text(s)
        case .liste(let l): .liste(l.map { .text($0) })
        }
    }
    return .satz(["id": .text(m.id), "staerke": .zahl(m.staerke), "richtung": .text(m.richtung), "werte": .satz(m.werte.mapValues(wert))])
}

private func alsJson(_ r: VerlaufRat) -> Json {
    .satz([
        "zug": .text(r.zug.rawValue), "comp": .text(r.comp), "wechsel": .ja(r.wechsel), "von": r.von.map { .text($0) } ?? .nichts,
        "boden": .von(r.boden), "teil": .von(r.teil), "noch": .von(r.noch), "ziellevel": .von(r.ziellevel),
        "karten": .liste(r.karten.map { .satz(["platz": .von($0.platz), "unit": .text($0.unit), "wert": .zahl($0.wert), "grund": .text($0.grund), "spaeter": .ja($0.spaeter)]) }),
        "erledigt": .ja(r.erledigt), "marker": .liste(r.marker.map(alsJson)),
        "faelle": .satz(["n": .von(r.faelle.n), "xp": .von(r.faelle.xp), "roll": .von(r.faelle.roll), "sparen": .von(r.faelle.sparen)]),
        "kompass": .liste(r.kompass.map { .liste([.text($0.comp), .zahl($0.wert)]) }),
        "ziel": .satz(["unit": .text(r.ziel.unit), "habe": .von(r.ziel.habe), "will": .von(r.ziel.will)]), "offen": .ja(r.offen)
    ])
}

private func pruefeVerlauf(_ soll: (Bool, String) -> Void, _ engine: Engine) {
    let pfad = URL(filePath: "../windows/TFTPlaner.Tests/engineverlauf.json")
    let datei: VerlaufDatei
    do { datei = try JSONDecoder().decode(VerlaufDatei.self, from: Data(contentsOf: pfad)) } catch {
        soll(false, "Engine Verlauf: \(pfad.path) lesbar (\(error))")
        return
    }
    var schritte = 0, zeiten: [Double] = []
    for folge in datei.verlaeufe {
        var verlauf = EngineVerlauf(engine: engine, start: folge.start)
        for (i, q) in folge.schritte.enumerated() {
            let start = Date()
            let rat = verlauf.neu(q.lage.wert, bonus: q.bonus ?? [:], fest: q.fest)
            zeiten.append(-start.timeIntervalSinceNow * 1000)
            schritte += 1
            let ist = alsJson(rat)
            guard !ist.gleicht(q.soll, 0.0011), case .satz(let x) = ist, case .satz(let y) = q.soll else { continue }
            let falsch = Set(x.keys).union(y.keys).sorted().filter { k in x[k].map { v in y[k].map { !v.gleicht($0, 0.0011) } ?? true } ?? true }
            soll(false, "Engine Verlauf \(folge.name) Schritt \(i): \(falsch.joined(separator: ", "))")
        }
    }
    print(String(format: "Engine: %d Verläufe, %d Schritte, je Schritt im Mittel %.2fms, höchstens %.2fms", datei.verlaeufe.count, schritte, zeiten.reduce(0, +) / Double(max(1, zeiten.count)), zeiten.max() ?? 0))
    soll(datei.verlaeufe.count >= 32 && schritte >= 378, "Engine: alle Verläufe geprüft")
}

private func pruefeStufen(_ soll: (Bool, String) -> Void, _ engine: Engine) {
    guard let datei = try? JSONDecoder().decode(VerlaufDatei.self, from: Data(contentsOf: URL(filePath: "../windows/TFTPlaner.Tests/engineverlauf.json"))) else {
        soll(false, "Engine Stufen: Verläufe lesbar")
        return
    }
    func stark(_ c: String) -> Bool { ["S", "A"].contains(engine.buch.plaene[c]?.comp.stufe ?? "") }
    let partien = datei.verlaeufe.filter { $0.name.hasPrefix("partie") }.map { $0.schritte.map(\.lage.wert) }
    var vorher = 0, nachher = 0, schritte = 0
    for partie in partien {
        var frei = EngineVerlauf(engine: engine), nur = EngineVerlauf(engine: engine, nurStark: true)
        for lage in partie {
            if frei.neu(lage).wechsel { vorher += 1 }
            let rat = nur.neu(lage)
            if rat.wechsel { nachher += 1 }
            soll(stark(rat.comp) && rat.kompass.allSatisfy { stark($0.comp) }, "Engine Stufen: \(rat.comp) in \(lage.runde.text)")
            schritte += 1
        }
    }
    print("Engine Stufen: \(schritte) Schritte, Wechsel \(vorher) ohne und \(nachher) mit S/A-Regel")
    soll(schritte >= 200 && nachher <= vorher, "Engine Stufen: nicht mehr Wechsel (\(nachher) statt \(vorher))")
    var not = 0, spart = 0
    for lage in partien.flatMap({ $0 }) where lage.runde.stage >= 4 {
        for hp in [2, 20] {
            for gold in [7, 24, 45] {
                var l = lage, v = EngineVerlauf(engine: engine, nurStark: true)
                (l.hp, l.gold) = (hp, gold)
                let r = v.neu(l)
                not += 1
                if r.zug == .sparen || r.zug == .xpTeil || (r.zug != .level && r.boden != 0) { spart += 1 }
            }
        }
    }
    soll(not >= 300 && spart == 0, "Engine: mit höchstens 20 HP wird das Gold ausgegeben (\(spart) von \(not) sparen)")
    guard let schwach = engine.buch.namen.first(where: { engine.buch.plaene[$0]?.comp.stufe == "B" }), let lagen = partien.first, var spaet = lagen.first(where: { $0.runde.stage >= 3 }) else {
        soll(false, "Engine Stufen: Beispiele da")
        return
    }
    var fest = EngineVerlauf(engine: engine, nurStark: true), laufend = EngineVerlauf(engine: engine, start: schwach, nurStark: true)
    soll(lagen.allSatisfy { fest.neu($0, fest: schwach).comp == schwach }, "Engine Stufen: fest gewählte Comp bleibt")
    soll(lagen.allSatisfy { let c = laufend.neu($0).comp; return c == schwach || stark(c) }, "Engine Stufen: laufende Comp oder S/A")
    spaet.brett = [:]
    var gewechselt = EngineVerlauf(engine: engine, nurStark: true)
    _ = gewechselt.neu(spaet)
    soll(gewechselt.neu(spaet, fest: schwach).comp == schwach, "Engine Stufen: feste Wahl ohne Board")
    let zu = Dictionary(uniqueKeysWithValues: engine.buch.namen.filter(stark).map { ($0, -1.0) })
    soll(engine.auswahl().count == zu.count && engine.auswahl().allSatisfy(stark), "Engine Stufen: Auswahl ist immer S/A")
    var ohne = EngineVerlauf(engine: engine, nurStark: true), mit = EngineVerlauf(engine: engine, nurStark: true)
    soll(lagen.allSatisfy { ohne.neu($0).comp == mit.neu($0, bonus: zu).comp }, "Engine Stufen: widersprüchliche Augments lösen keinen Wechsel aus")
    soll(["2-1", "3-2", "4-2"].map(EngineLagebau.augmentmalus) == [1, 0.6, 0.3], "Engine: späte Augments zählen weniger")
}

@MainActor func pruefeEngine(_ soll: (Bool, String) -> Void) {
    let pfad = URL(filePath: "../windows/TFTPlaner.Tests/enginefaelle.json")
    guard FileManager.default.fileExists(atPath: pfad.path) else {
        soll(false, "Engine: \(pfad.path) fehlt (aus app/ starten)")
        return
    }
    let f: EngineFaelleDatei
    do { f = try JSONDecoder().decode(EngineFaelleDatei.self, from: Data(contentsOf: pfad)) } catch {
        soll(false, "Engine: Fälle lesbar (\(error))")
        return
    }
    let ladeStart = Date()
    guard let engine = Engine(ordner: Daten.ordner), let texte = EngineTexte(ordner: Daten.ordner, buch: engine.buch) else {
        soll(false, "Engine: Daten lesbar")
        return
    }
    print("Engine: Daten geladen in \(String(format: "%.0f", -ladeStart.timeIntervalSinceNow * 1000))ms")
    pruefeVerlauf(soll, engine)
    pruefeStufen(soll, engine)
    pruefeEngineApp(soll, engine, texte)
    let folge = compFolge(Daten.ordner, engine.buch.namen)
    soll(folge.count == engine.buch.namen.count, "Engine: Reihenfolge der Comps gelesen")
    guard folge.count == engine.buch.namen.count else { return }
    var zeiten: [Double] = [], saetze = 0
    for (i, q) in f.faelle.enumerated() {
        let st = q.lage.wert, bonus = q.bonus ?? [:]
        let start = Date()
        let u = engine.urteil(st, comp: q.comp, bonus: bonus, fest: q.fest ?? false)
        zeiten.append(-start.timeIntervalSinceNow * 1000)
        var falsch = urteilAbweichung(alsJson(u), q.urteil)
        func roh(_ name: String, _ ist: Json, _ soll: Json) { if !ist.gleicht(soll, 1e-6) { falsch.append(name) } }
        let merkmale = engine.kompassMerkmale(st), k = engine.buch.namen.firstIndex(of: folge[i % folge.count])!
        roh("kompassMerkmale", .liste([.von(merkmale.linear[k]), .von(merkmale.baum[k])]), q.kompassMerkmale)
        roh("kompassRoh", .liste(engine.kompass(st, bonus: bonus).map { .liste([.text($0.name), .zahl($0.wert)]) }), q.kompass)
        let t = engine.tempoMerkmale(st)
        roh("tempoMerkmale", .von(t), q.tempoMerkmale)
        roh("xpRoh", .zahl(Engine.sigma(engine.modell.xp.wert(t))), q.xp)
        roh("levelRoh", .zahl(Engine.sigma(engine.modell.level.wert(t))), q.level)
        roh("rollRoh", .zahl(Engine.sigma(engine.modell.roll.wert(t))), q.roll)
        let kauf = engine.kaufMerkmale(st)
        roh("kaufMerkmale", .liste(kauf.map { $0.map { .von($0) } ?? .nichts }), q.kaufMerkmale)
        roh("kauf", .liste(kauf.map { .von($0.map { Engine.sigma(engine.modell.kauf.wert($0)) }) }), q.kauf)
        soll(falsch.isEmpty, "Engine Fall \(i)\(falsch.isEmpty ? "" : ": " + falsch.joined(separator: ", "))")
        for s in [Sprache.de, .en] {
            let alle = u.marker.map { texte.satz($0, s) } + [texte.zug(u, s)] + (u.wechsel ? [texte.wechsel(u, s)] : [])
            saetze += alle.count
            if !alle.allSatisfy({ $0.map { !$0.contains("{") } ?? false }) { soll(false, "Engine Texte Fall \(i) \(s.rawValue)") }
        }
    }
    for (i, q) in f.treffer.enumerated() {
        soll(abs(engine.treffer(level: q.level, kosten: q.kosten, habe: q.habe, will: q.will, gold: q.gold, weg: q.weg) - q.p) <= 1e-6, "Engine Trefferchance \(i)")
    }
    let kosten = engine.buch.units.mapValues(\.kosten)
    var brettZeit = 0.0, laengste = 0.0
    for (i, q) in f.bretter.enumerated() {
        let traits = q.traits.keys.sorted().map { TraitStand(name: $0, aktiv: q.traits[$0]!.aktiv == 1, zahl: q.traits[$0]!.zahl) }
        let start = Date()
        let l = BrettLoeser.loese(traits, level: q.level, mehr: q.mehr, vor: q.vor, buch: Traits.buch, kosten: kosten, figuren: q.figuren)
        let ms = -start.timeIntervalSinceNow * 1000
        brettZeit += ms
        laengste = max(laengste, ms)
        if let e = q.loesung {
            let gut = l != nil && l!.units.sorted() == e.beste.sorted() && l!.loesungen == e.zahl && l!.emblem == e.emblem && abs(l!.anteil - e.anteil) <= 1e-6
                && Set(l!.je.keys) == Set(e.p.keys) && e.p.allSatisfy { abs(l!.je[$0.key]! - $0.value) <= 1e-6 }
            soll(gut, "Engine Brett \(i)" + (gut ? "" : ": \(l.map { "\($0.units.sorted()) \($0.loesungen) \($0.emblem ?? "-") \($0.anteil)" } ?? "keine") statt \(e.beste.sorted()) \(e.zahl) \(e.emblem ?? "-") \(e.anteil)"))
        } else {
            soll(l == nil, "Engine Brett \(i) ohne Lösung")
        }
    }
    let sortiert = zeiten.sorted()
    let mittel = zeiten.reduce(0, +) / Double(max(1, zeiten.count))
    print("Engine: \(f.faelle.count) Lagen, \(f.treffer.count) Trefferchancen, \(f.bretter.count) Bretter, \(saetze) Sätze")
    print(String(format: "Engine: Urteil im Mittel %.2fms, Median %.2fms, höchstens %.2fms; Brett im Mittel %.1fms, höchstens %.1fms",
                 mittel, sortiert.isEmpty ? 0 : sortiert[sortiert.count / 2], sortiert.last ?? 0, brettZeit / Double(max(1, f.bretter.count)), laengste))
    soll(mittel < 5, "Engine: Urteil im Mittel unter 5 ms")

    if let q = f.faelle.first {
        let st = q.lage.wert
        let letzte = engine.kompass(st).last!.name
        let fest = engine.urteil(st, comp: letzte, fest: true), frei = engine.urteil(st, comp: letzte)
        soll(fest.plan == letzte && !fest.wechsel && frei.plan != letzte && frei.wechsel, "Engine: feste Comp bleibt der Plan")
    }
    soll(Engine.untergrenze(9, 80, 80) == 0 && Engine.untergrenze(8, 80, 80) == 5 && Engine.untergrenze(7, 30, 80) == 5 && Engine.untergrenze(7, 80, 50) == 20
         && Engine.untergrenze(7, 80, 60) == 30 && Engine.untergrenze(7, 80, 7) == 0, "Engine: Goldgrenze beim Rollen")
    let zeile = [HudZeile(text: "Lvl. 8", x: 0.1, y: 0.3), HudZeile(text: "36/68", x: 0.2, y: 0.3)]
    let mit = ShopAbgleich.erkenneHud(aus: zeile), ohne = HudStand(level: mit.level, gold: mit.gold, shopNamen: mit.shopNamen)
    soll(mit.xp == 36 && mit == ohne && mit.hashValue == ohne.hashValue && mit.mitShop(["Jax"]).xp == 36, "HUD: XP gelesen, Gleichheit unverändert")
    soll(ShopAbgleich.erkenneHud(aus: ["Lvl. 6", "36/68"]).xp == nil && ShopAbgleich.erkenneHud(aus: ["Lvl. 8 36 / 68"]).xp == 36, "HUD: XP nur passend zum Level")
    let emo = TraitLeser.deute([Textzeile(text: "Emo", links: 130, mitte: 277), Textzeile(text: "1 / 1", links: 130, mitte: 297), Textzeile(text: "Superstar", links: 130, mitte: 330)], buch: Traits.buch) { _ in nil }
    soll(emo.traits == [TraitStand(name: "Emo", aktiv: true, zahl: 1), TraitStand(name: "Indie", aktiv: true, zahl: 1)] && emo.vollstaendig, "Trait-Tafel: eindeutige Traits")
}
