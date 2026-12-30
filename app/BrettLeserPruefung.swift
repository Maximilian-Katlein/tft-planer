import Foundation

private struct Faelle: Decodable {
    struct Stand: Decodable {
        let name: String
        let aktiv: Bool
        let zahl: Int?
        init(from d: Decoder) throws {
            var c = try d.unkeyedContainer()
            name = try c.decode(String.self)
            aktiv = try c.decode(Bool.self)
            zahl = try c.decodeIfPresent(Int.self)
        }
        var wert: TraitStand { TraitStand(name: name, aktiv: aktiv, zahl: zahl) }
    }
    struct Zeile: Decodable {
        let text: String
        let links, mitte: Double
        init(from d: Decoder) throws {
            var c = try d.unkeyedContainer()
            text = try c.decode(String.self)
            links = try c.decode(Double.self)
            mitte = try c.decode(Double.self)
        }
    }
    struct Erwartet: Decodable {
        let units: [String]
        let anteil: Double
        let loesungen: Int
        let emblem: String?
        let je: [String: Double]
        let sicher: [String]?
    }
    struct Emblemfall: Decodable {
        struct Halter: Decodable {
            let items: [String]
            let bank: Bool
        }
        let name: String
        let traeger: [Halter]
        let level: Int
        let mehr: Bool
        let traits, rein: [Stand]
        let embleme: [String: Int]
        let erwartet: Erwartet?
    }
    struct Loeser: Decodable {
        let traits: [Stand]
        let level: Int
        let mehr: Bool
        let vor: [String: Double]
        let erwartet: Erwartet?
    }
    struct Ziffer: Decodable {
        let breite, hoehe: Int
        let x, y, w, h: Double
        let pixel: String
        let erwartet: Int?
    }
    struct Leser: Decodable {
        let name: String
        let zeilen: [Zeile]
        let ziffern: [String: Int]
        let traits: [Stand]
        let mehr, vollstaendig: Bool
    }
    struct Schritt: Decodable {
        let traits: [Stand]
        let level: Int
        let runde: String
        let zeit: Double
        let eigen: Bool
        let kopien: [String: Int]
        let erwartet: [String]?
    }
    let loeser: [Loeser]
    let ziffern: [Ziffer]
    let leser: [Leser]
    let gedaechtnis: [Schritt]
    let embleme: [Emblemfall]
}

@MainActor func pruefeBrettLeser(_ soll: (Bool, String) -> Void) {
    let pfad = URL(filePath: "../windows/TFTPlaner.Tests/brettfaelle.json")
    guard let daten = try? Data(contentsOf: pfad), let f = try? JSONDecoder().decode(Faelle.self, from: daten) else {
        soll(false, "Brettleser: Fälle lesbar (aus app/ starten)")
        return
    }
    let buch = Traits.buch, kosten = StrategieBasis.basis.units.mapValues(\.kosten)
    var zeit = 0.0, laengste = 0.0
    for (n, q) in f.loeser.enumerated() {
        let start = Date()
        let l = BrettLoeser.loese(q.traits.map(\.wert), level: q.level, mehr: q.mehr, vor: q.vor, buch: buch, kosten: kosten)
        let ms = -start.timeIntervalSinceNow * 1000
        zeit += ms
        laengste = max(laengste, ms)
        if let e = q.erwartet {
            soll(l != nil && l!.units == e.units && abs(l!.anteil - e.anteil) < 1e-5 && l!.loesungen == e.loesungen && l!.emblem == e.emblem
                 && Set(l!.je.keys) == Set(e.je.keys) && e.je.allSatisfy { abs(l!.je[$0.key]! - $0.value) < 1e-5 }, "Brettlöser Fall \(n)")
        } else {
            soll(l == nil, "Brettlöser Fall \(n) ohne Lösung")
        }
    }
    print("Brettlöser: \(f.loeser.count) Fälle, im Mittel \(String(format: "%.1f", zeit / Double(f.loeser.count)))ms, höchstens \(String(format: "%.1f", laengste))ms")
    for (n, q) in f.ziffern.enumerated() {
        let t = Array(q.pixel.utf8)
        let grau = stride(from: 0, to: t.count, by: 2).map { UInt8(String(decoding: t[$0...$0 + 1], as: UTF8.self), radix: 16)! }
        soll(TraitLeser.ziffer(TraitLeser.fleck(grau, breite: q.breite, hoehe: q.hoehe, x: q.x, y: q.y, w: q.w, h: q.h)) == q.erwartet, "Trait-Ziffer Fall \(n)")
    }
    for q in f.leser {
        let l = TraitLeser.deute(q.zeilen.map { Textzeile(text: $0.text, links: $0.links, mitte: $0.mitte) }, buch: buch) { q.ziffern[String(Int((($0 - 277) / 53).rounded()))] }
        soll(l.traits == q.traits.map(\.wert) && l.mehr == q.mehr && l.vollstaendig == q.vollstaendig, "Trait-Tafel: \(q.name)")
    }
    var g = BrettGedaechtnis()
    for (n, s) in f.gedaechtnis.enumerated() {
        g.neu(TraitLesung(traits: s.traits.map(\.wert), mehr: false, vollstaendig: true), level: s.level, runde: Runde.lesen(s.runde)!, zeit: s.zeit, eigen: s.eigen, wissen: BrettWissen(kopien: s.kopien), buch: buch, kosten: kosten)
        soll(g.kenntnis?.beste == s.erwartet, "Brett-Gedächtnis Schritt \(n)")
    }
    soll(Set(f.ziffern.compactMap(\.erwartet)).isSuperset(of: [8, 9]), "Trait-Ziffern 8 und 9 sind geprüft")
    soll(f.embleme.count >= 10, "Emblem-Fälle vorhanden")
    for q in f.embleme {
        let n = BrettLoeser.embleme(q.traeger.filter { !$0.bank }.map(\.items), TraitLeser.embleme)
        let rein = BrettLoeser.ohne(n, q.traits.map(\.wert))
        soll(n == q.embleme && rein == q.rein.map(\.wert), "Emblem abgezogen: \(q.name)")
        let l = BrettLoeser.loese(rein, level: q.level, mehr: q.mehr, vor: [:], buch: buch, kosten: kosten)
        var e = BrettGedaechtnis()
        for zeit in [0.0, 5] {
            e.neu(TraitLesung(traits: q.traits.map(\.wert), mehr: q.mehr, vollstaendig: true), level: q.level, runde: Runde(stage: 4, round: 1), zeit: zeit, eigen: true, wissen: BrettWissen(embleme: n), buch: buch, kosten: kosten)
        }
        if let w = q.erwartet {
            soll(l != nil && l!.units == w.units && abs(l!.anteil - w.anteil) < 1e-5 && l!.loesungen == w.loesungen && l!.emblem == w.emblem, "Emblem-Lösung: \(q.name)")
            if let s = w.sicher { soll(e.sicher(Runde(stage: 4, round: 1)) == s, "Emblem-Besitz: \(q.name)") }
        } else {
            soll(l == nil && e.kenntnis == nil, "Emblem ohne Lösung: \(q.name)")
        }
    }
    let k = g.kenntnis
    soll(k != nil && g.sicher(k!.runde) == k!.sicher && g.sicher(Runde(stage: k!.runde.stage + 1, round: k!.runde.round)).isEmpty, "Brett-Gedächtnis: Alte Lesungen verfallen")
    soll(BrettPlaner.bestand(nil, kopien: ["sett": 2], brett: ["zoe", "sett"]) == ["sett": 2, "zoe": 1], "Gelesene Units zählen zum Besitz")
    var teuer = [TraitStand]()
    for t in buch.traits.keys.sorted().prefix(12) { teuer.append(TraitStand(name: t, aktiv: true, zahl: 2)) }
    let start = Date()
    _ = BrettLoeser.loese(teuer, level: 10, mehr: true, vor: [:], buch: buch, kosten: kosten)
    let ms = -start.timeIntervalSinceNow * 1000
    print("Brettlöser: unlösbare Tafel mit 12 Traits in \(String(format: "%.0f", ms))ms")
    soll(ms < 500, "Brettlöser bleibt begrenzt")
}
