import SwiftUI

struct BrettUnit: Hashable {
    let bild: String
    let sterne: Int
}

struct FigurenStand: Hashable {
    let sterne: [Int]
    let runde: Runde
}

enum BrettUrteil: String {
    case schwach = "SCHWACH", ok = "OK", stark = "STARK"
}

struct BrettZahl: Hashable {
    let units, upgrades, upgradesSoll, itemsSoll: Int
    let items: Int?
    let serie: Int
}

struct Ersatz: Hashable {
    let fuer: UnitInfo
    let units: [UnitInfo]
    let items: [String]
}

struct BrettLage: Hashable {
    var urteil: BrettUrteil? = nil
    var zahl: BrettZahl? = nil
    var uebergang = false
    var fehlt: [UnitInfo] = []
    var jetzt: [BrettUnit] = []
    var besitz: Set<String> = []
    var ersatz: [Ersatz] = []
    var shop: Set<String> = []

    var kaeufe: [UnitInfo] {
        var gesehen = Set<String>()
        return uebergang ? ersatz.flatMap(\.units).filter { shop.contains($0.bild) && gesehen.insert($0.bild).inserted } : []
    }
    var erlaubt: Set<String> { uebergang ? Set(ersatz.flatMap(\.units).map(\.bild) + jetzt.map(\.bild)) : [] }
    var schutz: Set<String> { erlaubt.intersection(besitz) }

    func statt(_ bild: String) -> UnitInfo? { ersatz.first { $0.units.contains { $0.bild == bild } }?.fuer }
    func zeigtBoard(offen: Bool) -> Bool { !offen && jetzt.count >= 3 && (uebergang || urteil == .schwach) }
}

struct BrettFrage: Hashable {
    let comp: Comp
    let phaseIndex: Int
    let runde: Runde
    let level: Int
    let gold: Int?
    let bestand: [String: Int]
    let figuren: [Int]
    let shop: [String]
    let gesehen: Set<String>
    let items: ItemLage?
    let serie: Serie?
}

enum BrettPlaner {
    private static let sperre = NSLock()
    private static var merker: (BrettFrage, BrettLage)?
    private static let gewicht: [Int: Double] = [1: 1, 2: 1.5, 3: 2.1, 4: 3.2]

    static func rolle(_ bild: String) -> String { Traits.buch.rollen?[bild] ?? "" }
    static func nah(_ bild: String) -> Bool { rolle(bild).hasPrefix("nah") }
    static func sterne(_ kopien: Int) -> Int { kopien >= 9 ? 3 : kopien >= 3 ? 2 : 1 }

    static func frisch(_ f: FigurenStand, _ runde: Runde) -> [Int]? {
        f.runde <= runde && f.runde.stage * 7 + f.runde.round + 2 >= runde.stage * 7 + runde.round ? f.sterne : nil
    }

    static func bestand(_ items: ItemLage?, kopien: [String: Int], brett: [String] = []) -> [String: Int] {
        ((items?.traeger ?? []).filter(\.sicher).compactMap(\.unit) + brett).reduce(into: kopien) { $0[$1] = max($0[$1] ?? 0, 1) }
    }

    static func lage(_ q: BrettFrage) -> BrettLage? {
        guard q.runde >= Runde(stage: 2, round: 1), !q.bestand.isEmpty || !q.figuren.isEmpty else { return nil }
        sperre.lock()
        defer { sperre.unlock() }
        if let m = merker, m.0 == q { return m.1 }
        let l = rechne(q)
        merker = (q, l)
        return l
    }

    private static func rechne(_ q: BrettFrage) -> BrettLage {
        let ziel = q.comp.zielBoard(level: q.level, phaseIndex: q.phaseIndex)
        let fehlt = ziel.filter { q.bestand[$0.bild] == nil }
        let carry = q.comp.items.first?.unit
        let carryFehlt = carry.map { q.bestand[$0.bild] == nil } ?? false
        var l = BrettLage(besitz: Set(q.bestand.keys), shop: Set(q.shop))
        let bekannt = q.figuren.isEmpty ? !q.bestand.isEmpty : q.bestand.count + 2 >= q.figuren.count
        l.uebergang = bekannt && (carryFehlt || fehlt.count * 3 > ziel.count)
        l.fehlt = (carryFehlt ? [carry!] : []) + fehlt.filter { $0.bild != carry?.bild }
        l.jetzt = bekannt ? staerkstes(q, ziel: Set(ziel.map(\.bild))) : []
        if q.runde >= Runde(stage: 2, round: 3), q.figuren.count >= max(3, q.level - 2) {
            let z = zaehle(q)
            l.zahl = z
            l.urteil = urteil(z)
        }
        if l.uebergang { l.ersatz = ersatz(q, ziel: ziel, fehlt: fehlt) }
        return l
    }

    static func zaehle(_ q: BrettFrage) -> BrettZahl {
        let stufe = min(max(q.runde.stage, 2), 5) - 2
        let items = q.items.map { l in
            l.traeger.filter { $0.bankplatz == nil }.reduce(0) { $0 + $1.unbekannt + $1.items.filter { ItemBuch.nach[$0]?.art != .komponente }.count }
        }
        return BrettZahl(units: q.figuren.count, upgrades: q.figuren.reduce(0) { $0 + $1 - 1 }, upgradesSoll: [2, 4, 6, 8][stufe], itemsSoll: [1, 2, 4, 6][stufe],
                         items: items, serie: q.serie?.laeuft == true ? q.serie!.wert : 0)
    }

    static func urteil(_ z: BrettZahl) -> BrettUrteil {
        var p = z.upgrades * 4 >= z.upgradesSoll * 5 ? 1 : z.upgrades * 2 < z.upgradesSoll ? -2 : z.upgrades * 4 < z.upgradesSoll * 3 ? -1 : 0
        if let i = z.items { p += i > z.itemsSoll ? 1 : i < z.itemsSoll ? -1 : 0 }
        p += z.serie >= 5 ? 2 : z.serie >= 3 ? 1 : z.serie <= -4 ? -2 : z.serie <= -2 ? -1 : 0
        if p <= -2 { return z.serie >= 3 ? .ok : .schwach }
        return p >= 2 && z.serie > -2 ? .stark : .ok
    }

    private static func staerkstes(_ q: BrettFrage, ziel: Set<String>) -> [BrettUnit] {
        var kopien = q.bestand
        for b in q.shop where (Daten.unitOderStart(b)?.kosten ?? 9) <= q.gold ?? 9 { kopien[b, default: 0] += 1 }
        let traeger = Dictionary((q.items?.traeger ?? []).compactMap { t in t.unit.map { ($0, Double(t.items.count + t.unbekannt)) } }) { max($0, $1) }
        func wert(_ b: String) -> Double {
            let k = Daten.unitOderStart(b)?.kosten ?? 1, s = sterne(kopien[b]!)
            return gewicht[k, default: 4] * (s == 3 ? 3.2 : s == 2 ? 1.8 : 1) + (ziel.contains(b) ? 0.3 : 0) + traeger[b, default: 0] * 0.8
        }
        let werte = Dictionary(uniqueKeysWithValues: kopien.keys.filter { Traits.buch.units[$0] != nil }.map { ($0, wert($0)) })
        let wahl = Array(werte.keys.sorted { (werte[$1]!, $0) < (werte[$0]!, $1) }.prefix(12))
        let n = min(q.level, wahl.count), tanksSoll = q.level <= 3 ? 1.0 : q.level <= 6 ? 2.0 : 3.0
        let vorn = wahl.map { rolle($0) == "tank" ? 1.0 : nah($0) ? 0.5 : 0 }, hinten = wahl.map { rolle($0) == "tank" ? 0.0 : 1 }
        var bestes: (Double, [Int]) = (-.infinity, []), jetzt: [Int] = []
        func suche(_ ab: Int, _ summe: Double) {
            if jetzt.count == n {
                let tanks = jetzt.reduce(0) { $0 + vorn[$1] }, schaden = jetzt.reduce(0) { $0 + hinten[$1] }
                let p = summe + Double(Traits.aktiv(jetzt.map { wahl[$0] }).count) * 0.7 - max(0, tanksSoll - tanks) * 1.2 - max(0, 2 - schaden) * 1.2
                if p > bestes.0 + 1e-9 { bestes = (p, jetzt) }
                return
            }
            guard ab < wahl.count, wahl.count - ab >= n - jetzt.count else { return }
            jetzt.append(ab)
            suche(ab + 1, summe + werte[wahl[ab]]!)
            jetzt.removeLast()
            suche(ab + 1, summe)
        }
        suche(0, 0)
        return bestes.1.map { BrettUnit(bild: wahl[$0], sterne: sterne(kopien[wahl[$0]]!)) }
    }

    private static func ersatz(_ q: BrettFrage, ziel: [UnitInfo], fehlt: [UnitInfo]) -> [Ersatz] {
        let halter = q.comp.phasen.indices.contains(q.phaseIndex) ? q.comp.phasen[q.phaseIndex].halter ?? [] : []
        func rang(_ u: UnitInfo) -> Int { halter.firstIndex { $0.unit.bild == u.bild } ?? (rolle(u.bild) == "tank" ? 10 : 20) }
        let luecken = fehlt.enumerated().sorted { (rang($0.element), $0.offset) < (rang($1.element), $1.offset) }.map(\.element)
        let zu = Set(Freischalt.alle.keys), zielIds = Set(ziel.map(\.bild)), b = StrategieBasis.basis
        let starter = Dictionary((Wissen.basis.starter ?? []).map { ($0.unit, $0.wert) }) { a, _ in a }
        let hoch = min(max(q.runde.stage, 2), 4)
        var vergeben = Set<String>(), aus: [Ersatz] = []
        for u in luecken where aus.count < 2 && !(q.shop.contains(u.bild) && (q.gold ?? 99) >= u.kosten) {
            let kit = halter.first { $0.unit.bild == u.bild }?.items.map(\.bild) ?? []
            let vorlage = kit.isEmpty ? b.items[u.bild] ?? [] : kit
            let traits = Traits.zaehle(ziel.map(\.bild).filter { $0 != u.bild })
            var liste: [(Double, UnitInfo, [String])] = []
            for c in Traits.buch.units.keys where !zielIds.contains(c) && !vergeben.contains(c) {
                let da = q.bestand[c] ?? 0, imShop = q.shop.contains(c)
                guard rolle(c) == rolle(u.bild) || nah(c) && nah(u.bild), let info = Daten.unitOderStart(c), da > 0 || imShop || info.kosten <= hoch && (!zu.contains(c) || q.gesehen.contains(c)) else { continue }
                let passt = Array(NSOrderedSet(array: vorlage.filter { b.items[c]?.contains($0) == true })) as! [String]
                if !kit.isEmpty, passt.isEmpty { continue }
                var p = (da > 0 ? 3.0 : 0) + (da >= 3 ? 2 : da == 2 ? 1 : 0) + (imShop ? 1.5 : 0)
                p += vorlage.isEmpty ? 0 : Double(passt.count) / Double(Set(vorlage).count) * (kit.isEmpty ? 1 : 3)
                p += Double((Traits.buch.units[c] ?? []).filter { traits[$0] != nil }.count) * 0.5
                p += q.runde.stage <= 3 ? Double(starter[c] ?? 0) * 0.25 : Double(info.kosten) * 0.4
                liste.append((p, info, kit.isEmpty ? [] : passt))
            }
            let beste = liste.sorted { ($1.0, $0.1.bild) < ($0.0, $1.1.bild) }.prefix(3)
            guard !beste.isEmpty else { continue }
            vergeben.formUnion(beste.map(\.1.bild))
            aus.append(Ersatz(fuer: u, units: beste.map(\.1), items: beste.first!.2))
        }
        return aus
    }

    static func zeilen(_ l: BrettLage, comp: Comp, level: Int, offen: Bool) -> [String] {
        var z: [String] = []
        if let u = l.urteil, let n = l.zahl {
            let items = n.items.map { ", fertige Items auf dem Board \($0) (üblich \(n.itemsSoll))" } ?? ""
            z.append("BRETT: \(u.rawValue). \(n.units) Units auf dem Board, Upgrades \(n.upgrades) (üblich \(n.upgradesSoll))\(items).")
        }
        if !offen, l.uebergang { z.append("ÜBERGANG: \(comp.name) steht noch nicht, es fehlen \(l.fehlt.prefix(4).map(\.name).joined(separator: ", ")).") }
        if l.jetzt.count >= 3 {
            z.append("STÄRKSTES BOARD jetzt aus Besitz und Shop für Level \(level): " + l.jetzt.map { "\(Daten.unitName($0.bild)) \(String(repeating: "★", count: $0.sterne))\(l.besitz.contains($0.bild) ? "" : " (Shop)")" }.joined(separator: ", "))
        }
        if !offen, !l.ersatz.isEmpty {
            z.append("ERSATZ: " + l.ersatz.map { e in
                "statt \(e.fuer.name): " + e.units.map { u in "\(u.name)\(l.besitz.contains(u.bild) ? " (gekauft)" : l.shop.contains(u.bild) ? " (im Shop)" : "")" }.joined(separator: ", ")
                    + (e.items.isEmpty ? "" : " (\(e.units[0].name) trägt \(e.items.map(ItemBuch.name).joined(separator: ", ")))")
            }.joined(separator: "; "))
        }
        return z
    }
}

struct BrettPunkt: View {
    let lage: BrettLage
    let sprache: Sprache
    let f: CGFloat
    var engineKaeufe: Set<String>? = nil
    @Environment(\.overlayStil) private var stil

    var units: [BrettUnit] {
        guard let kaufen = engineKaeufe, lage.jetzt.count > 6 else { return lage.jetzt }
        return lage.jetzt.filter { lage.besitz.contains($0.bild) || kaufen.contains($0.bild) }
    }

    func wort(_ b: BrettUnit) -> String? {
        if lage.besitz.contains(b.bild) { return String(repeating: "★", count: b.sterne) }
        if let kaufen = engineKaeufe, !kaufen.contains(b.bild) { return nil }
        return L("Kaufen", "Buy", sprache)
    }

    var body: some View {
        if !units.isEmpty { inhalt }
    }

    private var inhalt: some View {
        let schwach = lage.urteil == .schwach
        return Punkt(symbol: schwach ? "exclamationmark.triangle.fill" : "bolt.fill", titel: schwach ? L("Schwaches Board, so stärker", "Weak board, play this", sprache) : L("Stärkstes Board jetzt", "Strongest board now", sprache), farbe: schwach ? stil.rot : stil.gruen, f: f) {
            FlowLayout(spacing: 7 * f, lineSpacing: 6 * f) {
                ForEach(units, id: \.self) { b in
                    if let u = Daten.unitOderStart(b.bild) {
                        VStack(spacing: 1 * f) {
                            UnitBild(unit: u, groesse: 34 * f)
                            Text(wort(b) ?? " ")
                                .font(.system(size: 11 * f, weight: .bold)).foregroundStyle(lage.besitz.contains(b.bild) ? stil.zweit : stil.schrift(stil.gruen))
                        }.modifier(Lesbar(stil: stil)).help(u.name).accessibilityLabel(u.name)
                    }
                }
            }
        }
    }
}

struct ErsatzPunkt: View {
    let lage: BrettLage
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    var body: some View {
        Punkt(symbol: "arrow.left.arrow.right", titel: L("Ersatz", "Stand-ins", sprache), farbe: stil.blau, f: f) {
            VStack(alignment: .leading, spacing: 6 * f) {
                ForEach(lage.ersatz, id: \.self) { e in
                    HStack(alignment: .top, spacing: 7 * f) {
                        UnitBild(unit: e.fuer, groesse: 34 * f).opacity(0.5).help(e.fuer.name).accessibilityLabel(e.fuer.name)
                        Image(systemName: "arrow.right").font(.system(size: 14 * f, weight: .bold)).foregroundStyle(stil.zweit).frame(height: 34 * f)
                        FlowLayout(spacing: 12 * f, lineSpacing: 6 * f) {
                            ForEach(e.units, id: \.self) { u in UnitMarke(unit: u, zusatz: zusatz(u), f: f) }
                        }
                    }
                }
            }
        }
    }

    private func zusatz(_ u: UnitInfo) -> String {
        lage.besitz.contains(u.bild) ? L("Gekauft", "Bought", sprache) : lage.shop.contains(u.bild) ? L("Im Shop", "In shop", sprache) : "\(u.kosten) \(L("Gold", "gold", sprache))"
    }
}
