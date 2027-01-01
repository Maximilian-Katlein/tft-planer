import Foundation
import CoreGraphics
import ImageIO

private struct Lesestand: Decodable {
    let phase: String?
    let ruhig: Bool?
    let r: String?
    let frei: Bool?
    let brett: [[Json]]
    let bank: [[Json]]
    let gemerkt: [Bool]?
    let unsicher: Bool?
    let fertig: [String: Int]?

    var felder: [LeserFigur] {
        brett.map { f in LeserFigur(unit: f[0].wort, sterne: f[1].ganz, items: f[2].woerter, row: f[3].ganz, col: f[4].ganz, sicher: f[5].kommazahl) }
    }

    var sitze: [BankFigur] {
        bank.map { f in BankFigur(unit: f[0].wort, sterne: f[1].ganz, items: f[2].woerter, platz: f[3].ganz, sicher: f[4].kommazahl) }
    }

    var stand: EigenerStand? { r.flatMap(Runde.lesen).map { EigenerStand(runde: $0, brett: felder, bank: sitze, frei: frei) } }

    var bild: GegnerBild? {
        guard let phase else { return nil }
        var b = GegnerBild(phase: phase == "Planung" ? .planung : phase == "PlanungEnde" ? .planungEnde : phase == "Kampf" ? .kampf : .unklar, eigene: felder)
        (b.bank, b.ruhig, b.frei) = (sitze, ruhig ?? true, frei)
        return b
    }
}

extension Json {
    var wort: String? { if case .text(let t) = self { t } else { nil } }
    var ganz: Int { if case .zahl(let z) = self { Int(z) } else { 0 } }
    var kommazahl: Double { if case .zahl(let z) = self { z } else { 0 } }
    var woerter: [String] { if case .liste(let l) = self { l.compactMap(\.wort) } else { [] } }

    static func von(_ t: String?) -> Json { t.map { .text($0) } ?? .nichts }
    static func von(_ u: UnitInfo?) -> Json { u.map { .liste([.text($0.name), .text($0.bild), .von($0.kosten)]) } ?? .liste([]) }
}

private struct Zugfall: Decodable {
    struct Rat: Decodable {
        let zug: String
        let Ziellevel, Noch, Teil, Boden: Int
        let Offen: Bool
        let ziel: [Json]
        let karten: [[Json]]
        let goldziel: Int?
        let fahrplan: [Json]?

        func wert(_ kompass: [[Json]]) -> VerlaufRat {
            let marker = goldziel.map { [EngineMarker(id: "gold_ziel", staerke: 0, richtung: "", werte: $0 < 0 ? [:] : ["ziel": .zahl($0)])] } ?? []
            return VerlaufRat(zug: EngineZug(rawValue: zug) ?? .sparen, comp: "", wechsel: false, von: nil, boden: Boden, teil: Teil, noch: Noch, ziellevel: Ziellevel,
                              karten: karten.map { k in
                                  VerlaufKarte(platz: k[1].ganz, unit: k[0].wort ?? "", wert: k[3].kommazahl, grund: "", spaeter: k[2] == .ja(true))
                              },
                              erledigt: false, marker: marker, faelle: EngineFaelle(n: 0, xp: 0, roll: 0, sparen: 0), kompass: kompass.map { EngineAnteil(comp: $0[0].wort ?? "", wert: $0[1].kommazahl) },
                              ziel: EngineZiel(unit: ziel[0].wort ?? "", habe: ziel[1].ganz, will: ziel[2].ganz), offen: Offen, anteil: 0, fahrplan: fahrplan.map { ZugDann(level: $0[0].ganz, bei: Runde.lesen($0[1].wort ?? "")!) })
        }
    }

    struct Naechstes: Decodable {
        let item: [String]
        let unit: [Json]
        let jetzt: Bool
        let teile: [String]?

        var wert: ItemSchritt {
            let t = teile ?? []
            return ItemSchritt(unit: UnitInfo(name: unit[0].wort ?? "", bild: unit[1].wort ?? "", kosten: unit[2].ganz), item: ItemInfo(name: item[0], bild: item[1]),
                               status: !jetzt ? .fehlt(t) : t.count == 2 ? .bauen(t[0], t[1]) : .anlegen)
        }
    }

    struct Mz: Decodable {
        let r: String
        let item, unit: String?
        let lager: [String]
        let naechste, warum: String?

        var wert: MitZug { MitZug(runde: Runde.lesen(r)!, item: item, unit: unit, lager: lager, naechste: naechste, warum: warum) }
    }

    struct Variante: Decodable {
        let mit: Mz
        let bau, halten: Json?
        let naechste: String?
    }

    struct Rundentext: Decodable {
        let xp, serie: Int?
        let hp: Int
        let traits: [[Json]]
        let zusatz: [String]
        let letzter: Mz?
        let soll, schluessel: String
    }

    struct Antwort: Decodable {
        let text: String
        let soll: Mz?

        init(from d: Decoder) throws {
            var c = try d.unkeyedContainer()
            text = try c.decode(String.self)
            soll = try c.decodeNil() ? nil : c.decode(Mz.self)
        }
    }

    let i: Int
    let spiel: String
    let art: Int
    let en: Bool
    let lv: Int
    let lesung: Lesestand?
    let gemerkt: Lesestand?
    let rat: Rat
    let level, gold: Int
    let runde: String
    let shop: [String?]
    let stueck: [String: Int]
    let comp, phase: Int
    let stand: Lesestand?
    let sicher: [String]
    let lager: [String]?
    let nx: Naechstes?
    let hinweis: String?
    let vorschau: Bool?
    let plan: Json
    let hp: Int?
    let mitItemRat: Bool?
    let kompass: [[Json]]?
    let varianten: [Variante]?
    let text: Rundentext?
    let antworten: [Antwort]?
    let system: String?

    var frage: ZugFrage {
        let c = Daten.plan.comps[min(comp, Daten.plan.comps.count - 1)].fuer(en ? .en : .de)
        return ZugFrage(rat: rat.wert(kompass ?? []), level: level, gold: gold, runde: Runde.lesen(runde)!, shop: shop, stueck: stueck, comp: c, compIndex: comp, phaseIndex: phase,
                        stand: stand?.stand, brettSicher: sicher, lager: lager ?? [], naechstes: nx?.wert, hinweis: hinweis, hp: hp ?? 100, mitItemRat: mitItemRat ?? (nx != nil))
    }

    func lage(_ t: Rundentext) -> EngineLage {
        let traits = t.traits.map { ($0[0].wort ?? "", $0[1].ganz) }
        return EngineLage(level: level, xp: t.xp, gold: gold, hp: t.hp, serie: t.serie, traits: Dictionary(traits) { _, b in b }, traitFolge: traits.map(\.0),
                          kopien: stueck, runde: Runde.lesen(runde)!, shop: shop, stueck: stueck)
    }

    var gebaut: Zugplan {
        let q = frage
        guard art == 4 else { return ZugPlaner.baue(q) }
        return ZugPlaner.warte(q.comp, q.compIndex, q.phaseIndex, q.runde, q.stand, offen: q.rat.offen, vorschau: vorschau ?? false, ZugWarten(titel: q.runde.text, text: "liest"), nil)
    }
}

extension Zugplan {
    var json: Json {
        .satz([
            "r": .text(runde.text),
            "kaeufe": .liste(kaeufe.map { .liste([.von($0.unit), .liste($0.plaetze.map { .von($0) }), .von($0.sterne), .ja($0.aufsFeld)]) }),
            "stellen": .liste(stellen.map { .liste([.von($0.unit), .von($0.row), .von($0.col), $0.vonBank.map { .von($0) } ?? .nichts, .ja($0.ausShop), .von($0.statt), $0.vonFeld.map { .liste([.von($0.row), .von($0.col)]) } ?? .nichts]) }),
            "verkauf": .liste(verkaeufe.map { .liste([.von($0.unit), $0.platz.map { .von($0) } ?? .nichts, .von($0.gold)]) }),
            "bau": bau.map { b in .liste([.text(b.item.bild), .text(b.item.name), .liste(b.teile.map { .text($0) }), .von(b.traeger), b.row.map { .von($0) } ?? .nichts, b.col.map { .von($0) } ?? .nichts]) } ?? .nichts,
            "gold": .liste([.text(gold.art.rawValue), .von(gold.zahl), gold.level.map { .von($0) } ?? .nichts, .von(gold.bis), .von(gold.bisSterne), gold.dann.map { .liste([.von($0.level), .text($0.bei.text)]) } ?? .nichts]),
            "weg": .liste([.von(weg.compIndex), .text(weg.comp), .von(weg.carry), .von(weg.da), .von(weg.von), .ja(weg.offen), .liste(weg.schritte.map { s in
                .liste([.text(s.runde), .von(s.level), .text(s.art.rawValue), .text(s.stand.rawValue), .liste(s.units.map { .liste([.von($0.unit), .von($0.sterne), .ja($0.da)]) })])
            })]),
            "hinweis": .von(hinweis),
            "nachVerkauf": nachVerkauf.map { .von($0) } ?? .nichts,
            "warten": warten.map { .liste([.text($0.titel), .text($0.text)]) } ?? .nichts,
            "halten": halten.map { h in .liste([.text(h.item.bild), .text(h.item.name), .text(h.habe), .text(h.fehlt), .von(h.traeger)]) } ?? .nichts,
            "naechste": .von(naechste)
        ])
    }
}

struct Zugvergleich {
    var faelle = 0, lesungen = 0, varianten = 0, texte = 0, antworten = 0, systeme = 0
    var plaene: [String] = []
    var bestand: [String] = []
    var mitspieler: [String] = []

    private mutating func pruefeMitspieler(_ f: Zugfall, _ ort: String, _ kern: Engine?) {
        let q = f.frage
        for v in f.varianten ?? [] {
            varianten += 1
            var frage = q
            frage.mit = v.mit.wert
            guard case .satz(let ist) = ZugPlaner.baue(frage).json else { continue }
            let soll: [String: Json] = ["bau": v.bau ?? .nichts, "halten": v.halten ?? .nichts, "naechste": .von(v.naechste)]
            for k in soll.keys.sorted() where !ist[k]!.gleicht(soll[k]!, 0) { mitspieler.append("\(ort): \(v.mit.item ?? "wartet") \(k) \(ist[k]!.kurz) statt \(soll[k]!.kurz)") }
        }
        if let t = f.text, let kern {
            texte += 1
            let ist = Mitspieler.lage(q, f.lage(t), ZugPlaner.baue(q), kern, zusatz: t.zusatz, letzter: t.letzter?.wert)
            if Data(ist.utf8) != Data(t.soll.utf8) { mitspieler.append("\(ort): Rundentext \(Self.unterschied(ist, t.soll))") }
            if Mitspieler.schluessel(q) != t.schluessel { mitspieler.append("\(ort): Schlüssel \(Mitspieler.schluessel(q)) statt \(t.schluessel)") }
        }
        for a in f.antworten ?? [] {
            antworten += 1
            let ist = Mitspieler.lies(a.text, q.runde, q.lager)
            if ist != a.soll?.wert { mitspieler.append("\(ort): Antwort \(a.text.prefix(80)) ergibt \(String(describing: ist))") }
        }
        if let soll = f.system {
            systeme += 1
            let ist = Mitspieler.system(f.en ? .en : .de)
            if Data(ist.utf8) != Data(soll.utf8) { mitspieler.append("\(ort): Systemtext \(Self.unterschied(ist, soll))") }
        }
    }

    private static func unterschied(_ ist: String, _ soll: String) -> String {
        let a = ist.components(separatedBy: "\n"), b = soll.components(separatedBy: "\n")
        let i = (0..<max(a.count, b.count)).first { !(a.indices.contains($0) && b.indices.contains($0) && a[$0].utf8.elementsEqual(b[$0].utf8)) } ?? 0
        return "Zeile \(i + 1): \(a.indices.contains(i) ? a[i] : "-") statt \(b.indices.contains(i) ? b[i] : "-")"
    }

    static func pruefe(_ pfad: String) -> Zugvergleich {
        var aus = Zugvergleich()
        guard let text = try? String(contentsOfFile: pfad, encoding: .utf8) else { return aus }
        let kern = Engine(ordner: Daten.ordner)
        var spiel = "", merker = Bestand()
        for zeile in text.split(separator: "\n") {
            let f: Zugfall
            do { f = try JSONDecoder().decode(Zugfall.self, from: Data(zeile.utf8)) } catch {
                aus.plaene.append("unlesbar: \(error)")
                continue
            }
            aus.faelle += 1
            let ort = "\(f.spiel) \(f.i) \(f.runde) Art \(f.art)"
            if f.art == 0 {
                if f.spiel != spiel { (spiel, merker) = (f.spiel, Bestand()) }
                let runde = Runde.lesen(f.runde)!
                if let bild = f.lesung?.bild {
                    aus.lesungen += 1
                    let a = merker.merke(bild, runde, level: f.lv, gekauft: [])
                    let b = merker.merke(bild, runde, level: f.lv, gekauft: [])
                    if [a, b] != f.lesung?.gemerkt || merker.unsicher != f.lesung?.unsicher { aus.bestand.append("\(ort): gemerkt \([a, b]) unsicher \(merker.unsicher)") }
                    if let soll = f.lesung?.fertig, soll != merker.fertig { aus.bestand.append("\(ort): fertig \(merker.fertig) statt \(soll)") }
                }
                let ist = merker.gueltig(runde), soll = f.gemerkt?.stand
                if ist != soll { aus.bestand.append("\(ort): \(ist.map(Bestand.schluessel) ?? "-") statt \(soll.map(Bestand.schluessel) ?? "-")") }
            }
            aus.pruefeMitspieler(f, ort, kern)
            let ist = f.gebaut.json
            if !ist.gleicht(f.plan, 0), case .satz(let a) = ist, case .satz(let b) = f.plan {
                let teile = a.keys.sorted().filter { !(a[$0]!.gleicht(b[$0] ?? .nichts, 0)) }
                aus.plaene.append("\(ort): \(teile.map { "\($0) \(a[$0]!.kurz) statt \((b[$0] ?? .nichts).kurz)" }.joined(separator: " | "))")
            }
        }
        return aus
    }
}

extension Json {
    var kurz: String {
        switch self {
        case .nichts: "-"
        case .ja(let b): "\(b)"
        case .zahl(let z): z == z.rounded() ? "\(Int(z))" : "\(z)"
        case .text(let t): t
        case .liste(let l): "[\(l.map(\.kurz).joined(separator: ","))]"
        case .satz(let s): s.keys.sorted().map { "\($0):\(s[$0]!.kurz)" }.joined(separator: " ")
        }
    }
}

func zugVergleich(_ pfade: [String]) -> Never {
    Daten.waehle(.engine)
    var faelle = 0, lesungen = 0, plaene: [String] = [], bestand: [String] = []
    var varianten = 0, texte = 0, antworten = 0, systeme = 0, mitspieler: [String] = []
    for p in pfade {
        let v = Zugvergleich.pruefe(p)
        faelle += v.faelle
        lesungen += v.lesungen
        plaene += v.plaene
        bestand += v.bestand
        varianten += v.varianten
        texte += v.texte
        antworten += v.antworten
        systeme += v.systeme
        mitspieler += v.mitspieler
    }
    print("Fälle \(faelle), Abweichungen Zugplan \(plaene.count), Lesungen \(lesungen), Abweichungen Bestand \(bestand.count)")
    print("Mit KI-Wunsch \(varianten), Rundentexte \(texte), Antworten \(antworten), Systemtexte \(systeme), Abweichungen Mitspieler \(mitspieler.count)")
    for z in plaene.prefix(15) + bestand.prefix(10) + mitspieler.prefix(15) { print(z) }
    exit(faelle > 0 && plaene.isEmpty && bestand.isEmpty && mitspieler.isEmpty ? 0 : 1)
}

func zugLesen(_ argumente: [String]) -> Never {
    let ordner = URL(filePath: argumente[0]), teil = Int(argumente[3]) ?? 0, von = max(1, Int(argumente[4]) ?? 1)
    guard let liste = try? String(contentsOfFile: argumente[1], encoding: .utf8), let seher = GegnerSeher(unitnamen: (Daten.alleUnits + Daten.alteUnits).map(\.name)) else { exit(2) }
    var aus = ""
    for (i, zeile) in liste.split(separator: "\n").enumerated() where i % von == teil {
        let z = zeile.split(separator: "\t").map(String.init)
        guard let quelle = CGImageSourceCreateWithURL(ordner.appending(path: z[0]).appending(path: z[1] + ".jpg") as CFURL, nil),
              let bild = CGImageSourceCreateImageAtIndex(quelle, 0, nil) else { continue }
        let g = autoreleasepool { seher.lies(bild, inhalt: SpielFeld.vollbild, eigene: true, gegner: false) }
        var satz: [String: Any] = ["v": z[0], "f": z[1]]
        if let g {
            let feld: [[Any]] = g.eigene.map { [$0.unit as Any? ?? NSNull(), $0.sterne, $0.row, $0.col, $0.items, ($0.sicher * 100).rounded() / 100] }
            let bank: [[Any]] = g.bank.map { [$0.unit as Any? ?? NSNull(), $0.sterne, $0.platz, $0.items, ($0.sicher * 100).rounded() / 100] }
            satz["phase"] = g.phase == .planung ? "Planung" : g.phase == .planungEnde ? "PlanungEnde" : g.phase == .kampf ? "Kampf" : "Unklar"
            (satz["ruhig"], satz["frei"], satz["feld"], satz["bank"]) = (g.ruhig, g.frei as Any? ?? NSNull(), feld, bank)
        } else {
            satz["phase"] = NSNull()
        }
        if let d = try? JSONSerialization.data(withJSONObject: satz) { aus += String(decoding: d, as: UTF8.self) + "\n" }
    }
    try? aus.write(toFile: argumente[2] + "\(teil).jsonl", atomically: true, encoding: .utf8)
    exit(0)
}
