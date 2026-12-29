import SwiftUI

struct Starter: Codable, Hashable {
    let unit, name: String
    let wert: Int
    let quelle: String
}

enum StartTempo: String, Codable {
    case stark = "STARK", sparen = "SPAREN", offen = "OFFEN"

    func titel(_ s: Sprache) -> String {
        switch self {
        case .stark: L("Starkes Board spielen", "Play your strongest board", s)
        case .sparen: L("Sparen und warten", "Save and wait", s)
        case .offen: L("Noch offen bleiben", "Stay flexible", s)
        }
    }

    var symbol: String {
        switch self {
        case .stark: "bolt.fill"
        case .sparen: "banknote.fill"
        case .offen: "eye.fill"
        }
    }
}

struct StartUrteil: Hashable {
    let tempo: StartTempo
    let comp: Int?
}

struct StartPassung: Hashable {
    let comp: Int
    let punkte: Double
    let units: [String]
    let komponenten: [String]
    var augments: [String] = []
    var zeichen: Int { units.count + komponenten.count + augments.count * 2 }
}

struct StartOption: Hashable {
    let unit: UnitInfo
    let comps: [Int]

    func text(_ alle: [Comp], _ s: Sprache) -> String {
        comps.isEmpty ? L("Stark am Start", "Strong early", s) : comps.count > 1 ? L("Passt zu beiden", "Fits both", s) : alle[comps[0]].fuer(s).name
    }
}

struct StartLage: Hashable {
    var passung: [StartPassung] = []
    var starter: [String] = []
    var kaeufe: [UnitInfo] = []
    var komponenten: [String] = []
    var festgelegt = false
    var eroeffnung: EroeffnungsRat? = nil
}

enum StartPlaner {
    static func frueh(_ r: Runde?, festgelegt: Bool) -> Bool { r.map { $0 <= Runde(stage: 2, round: festgelegt ? 3 : 5) } ?? false }

    static func gewicht(_ bild: String, _ c: Comp) -> Double {
        if c.items.first?.unit.bild == bild { return 3 }
        if c.phasen.first?.board.contains(where: { $0.bild == bild }) == true || c.items.contains(where: { $0.unit.bild == bild }) { return 2 }
        if c.phasen.dropFirst().first?.board.contains(where: { $0.bild == bild }) == true { return 1.5 }
        return c.board.contains { $0.bild == bild } ? 1 : 0
    }

    static func komponenten(_ l: ItemLage?) -> [String] {
        guard let l else { return [] }
        return (l.lager + l.traeger.flatMap(\.items)).flatMap { i in ItemBuch.nach[i]?.art == .komponente ? [i] : ItemBuch.rezept(i) ?? [] }
    }

    static func passung(_ comps: [Comp], gekauft: Set<String>, shop: [String], komponenten: [String], augments: [GewaehltesAugment] = []) -> [StartPassung] {
        comps.enumerated().map { i, c in
            var rest = (c.itemplan?.komponenten ?? []).map(\.bild), treffer: [String] = []
            for k in komponenten { if let j = rest.firstIndex(of: k) { rest.remove(at: j); treffer.append(k) } }
            let da = gekauft.filter { gewicht($0, c) > 0 }.sorted { (gewicht($0, c), $1) > (gewicht($1, c), $0) }
            let imShop = Set(shop).subtracting(gekauft).reduce(0.0) { $0 + gewicht($1, c) * 0.4 }
            let zug = augments.map { ($0.info.name, AugmentPlaner.zug($0.info, c)) }
            let ausAugments = zug.reduce(0.0) { $0 + $1.1 } * 1.5
            let ausUnits = da.reduce(0.0) { $0 + gewicht($1, c) } + imShop
            return StartPassung(comp: i, punkte: ausUnits + Double(treffer.count) * 0.8 + ausAugments, units: da, komponenten: treffer, augments: zug.filter { $0.1 > 0 }.map(\.0))
        }.sorted { ($0.punkte, -$0.comp) > ($1.punkte, -$1.comp) }
    }

    static func lage(_ comps: [Comp], starter: [Starter], gekauft: Set<String>, shop: [String], items: ItemLage?, festgelegt: Int?, augments: [GewaehltesAugment] = []) -> StartLage {
        let teile = komponenten(items), p = passung(comps, gekauft: gekauft, shop: shop, komponenten: teile, augments: augments)
        let er = EroeffnungsPlaner.finde(comps, gekauft: gekauft, shop: shop, komponenten: teile)
        let brett = er.map { $0.da.count >= 2 ? $0.fehlt : [] } ?? []
        let gute = starter.filter { shop.contains($0.unit) }.sorted { $0.wert > $1.wert }
        let ziele = festgelegt.map { [$0] } ?? p.prefix(2).filter { $0.zeichen > 0 }.map(\.comp)
        var gesehen = Set<String>()
        let kaeufe = shop.filter { b in ziele.contains { gewicht(b, comps[$0]) >= 1.5 } || gute.contains { $0.unit == b && $0.wert >= 3 } || brett.contains(b) }
            .compactMap { b in gesehen.insert(b).inserted ? Daten.unitOderStart(b) : nil }
        return StartLage(passung: p, starter: gute.map(\.name), kaeufe: kaeufe, komponenten: teile, festgelegt: festgelegt != nil, eroeffnung: er)
    }

    static func schutz(_ l: StartLage, comps: [Comp]) -> Set<String> {
        l.festgelegt ? [] : Set(l.passung.prefix(2).filter { $0.zeichen > 0 }.flatMap { comps[$0.comp].behalten(ab: 0) } + (l.eroeffnung?.board.units ?? []))
    }

    static func optionen(_ l: StartLage?, _ rat: LiveRat?, ohne: [UnitInfo], comps: [Comp]) -> [StartOption] {
        guard let l, !l.festgelegt, let rat, let urteil = rat.start, urteil.comp == nil, !rat.kaufen.isEmpty else { return [] }
        let ziele = l.passung.prefix(2).filter { $0.zeichen > 0 }.map(\.comp)
        let schon = Set(ohne.map(\.bild))
        return Array(l.kaeufe.filter { !schon.contains($0.bild) }.map { u in StartOption(unit: u, comps: ziele.filter { gewicht(u.bild, comps[$0]) >= 1.5 }) }.prefix(3))
    }

    static func traegt(_ ziel: Int, _ l: StartLage) -> Bool {
        l.passung.prefix(2).contains { $0.comp == ziel && $0.zeichen >= 2 }
    }

    private static func gezaehlt(_ x: StartPassung, _ comps: [Comp]) -> String {
        var teile: [String] = []
        if !x.units.isEmpty { teile.append("gekauft " + x.units.map(Daten.unitName).joined(separator: ", ")) }
        if !x.augments.isEmpty { teile.append("Augment " + x.augments.joined(separator: ", ")) }
        if !x.komponenten.isEmpty { teile.append("Komponenten " + x.komponenten.map(ItemBuch.name).joined(separator: ", ")) }
        let klammer = teile.isEmpty ? "" : " (\(teile.joined(separator: "; ")))"
        return "\(comps[x.comp].name) \(String(format: "%.1f", x.punkte))\(klammer)"
    }

    static func zeilen(_ l: StartLage, comps: [Comp]) -> [String] {
        var z = [l.festgelegt ? "FRÜHPHASE: Die Comp hat der Spieler festgelegt, start.comp ist null." : "FRÜHPHASE: Die gewählte Comp ist nur ein Platzhalter. Finde die passende."]
        let p = l.passung.filter { $0.punkte > 0 }.prefix(3)
        if !p.isEmpty {
            z.append("Von der App gezählt (Käufe, Shop, Komponenten): " + p.map { gezaehlt($0, comps) }.joined(separator: " | "))
        }
        if !l.komponenten.isEmpty { z.append("Komponenten, die du hast (fertige Items zerlegt): \(l.komponenten.map(ItemBuch.name).joined(separator: ", "))") }
        if let e = l.eroeffnung { z.append(EroeffnungsPlaner.zeile(e, comps)) }
        if !l.starter.isEmpty { z.append("Starke frühe Units im Shop: \(l.starter.joined(separator: ", "))") }
        return z
    }
}

struct StartPunkt: View {
    let lage: StartLage
    let tempo: StartTempo?
    var gewaehlt: Int? = nil
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    var body: some View {
        let passt = gewaehlt.map { g in lage.passung.filter { $0.comp == g } } ?? Array(lage.passung.filter { $0.zeichen > 0 }.prefix(2))
        if tempo != nil || !passt.isEmpty {
            Punkt(symbol: (tempo ?? .offen).symbol, titel: tempo?.titel(sprache) ?? L("Passt bisher", "Fits so far", sprache), farbe: tempo == .stark ? stil.gruen : tempo == .sparen ? stil.orange : stil.blau, f: f) {
                if !lage.festgelegt, !passt.isEmpty {
                    ForEach(passt, id: \.comp) { p in
                        (Text(Daten.plan.comps[p.comp].fuer(sprache).name).font(.system(size: 14.5 * f, weight: .bold))
                            + Text(zahl(p).isEmpty ? "" : "  \(zahl(p))").font(.system(size: 12.5 * f, weight: .medium)).foregroundStyle(stil.zweit))
                            .fixedSize(horizontal: false, vertical: true).modifier(Lesbar(stil: stil))
                    }
                }
            }
        }
    }

    private func zahl(_ p: StartPassung) -> String {
        [p.augments.isEmpty ? nil : p.augments.joined(separator: ", "),
         p.units.isEmpty ? nil : "\(p.units.count) \(p.units.count == 1 ? "Unit" : L("Units", "units", sprache))",
         p.komponenten.isEmpty ? nil : L(p.komponenten.count == 1 ? "1 Komponente" : "\(p.komponenten.count) Komponenten", p.komponenten.count == 1 ? "1 component" : "\(p.komponenten.count) components", sprache)]
            .compactMap { $0 }.joined(separator: ", ")
    }
}
