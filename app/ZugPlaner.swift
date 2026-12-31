import Foundation

struct ZugFrage: Hashable {
    var rat: VerlaufRat
    var level: Int
    var gold: Int
    var runde: Runde
    var shop: [String?]
    var stueck: [String: Int]
    var comp: Comp
    var compIndex: Int
    var phaseIndex: Int
    var stand: EigenerStand?
    var brettSicher: [String]
    var lager: [String]
    var naechstes: ItemSchritt?
    var hinweis: String? = nil
}

func stabil<T>(_ l: [T], _ davor: (T, T) -> Bool) -> [T] {
    l.enumerated().sorted { davor($0.element, $1.element) || !davor($1.element, $0.element) && $0.offset < $1.offset }.map(\.element)
}

enum ZugPlaner {
    static let tauschfaktor = 2.2
    static let bankVoll = 8, notbauteile = 3
    private static let wKosten = 0.5, wZweiStern = 2.28, wKostenZweiStern = -0.88, wZiel = 0.46, wEnde = 0.95, wCarry = 0.34, wTraits = 1.23, wTiefe = 0.89, wTank = 0.68, wSchaden = 1.13

    private typealias Brettstand = [(unit: String, sterne: Int)]

    private struct Kandidat {
        var unit: String
        var sterne: Int
        var bank: Int?
        var shop: Bool
    }

    private struct Ort: Hashable { let row, col: Int }

    private struct Itemschluessel: Hashable { let item, rolle: String }

    private struct Tisch {
        let plan: Plan
        let ziel, ende: Set<String>
        let carry: String?
        let items: [Itemschluessel: Int]

        init(_ q: ZugFrage, _ plan: Plan) {
            self.plan = plan
            ziel = Set(q.comp.zielBoard(level: ZugPlaner.feldzahl(q), phaseIndex: q.phaseIndex).map(\.bild))
            ende = Set(q.comp.board.map(\.bild))
            carry = q.comp.items.first?.unit.bild
            var i: [Itemschluessel: Int] = [:]
            for c in plan.comps {
                for k in c.items {
                    for item in k.items { i[Itemschluessel(item: item.bild, rolle: BrettPlaner.rolle(k.unit.bild)), default: 0] += 1 }
                }
            }
            items = i
        }

        func kosten(_ b: String) -> Int { StrategieBasis.basis.units[b]?.kosten ?? 0 }
        func rolle(_ b: String) -> String { BrettPlaner.rolle(b) }
        func vorn(_ b: String) -> Bool { rolle(b) == "tank" || rolle(b).hasPrefix("nah") }
        func echt(_ b: String) -> Bool { kosten(b) > 0 && Traits.buch.units[b] != nil }
        func info(_ b: String) -> UnitInfo { Daten.unitOderStart(b) ?? UnitInfo(name: b, bild: b, kosten: 1) }
        func itemwert(_ item: String, _ unit: String) -> Double { Double(items[Itemschluessel(item: item, rolle: rolle(unit))] ?? 0) }
        func staerke(_ b: String, _ sterne: Int) -> Double { ZugPlaner.gewicht(kosten(b)) * (sterne == 3 ? 3.2 : sterne == 2 ? 1.8 : 1) }

        func wert(_ brett: Brettstand) -> Double {
            var p = 0.0
            for (b, s) in brett {
                let k = ZugPlaner.gewicht(kosten(b))
                var teil = k * ZugPlaner.wKosten
                teil += s >= 2 ? ZugPlaner.wZweiStern + k * ZugPlaner.wKostenZweiStern : 0
                teil += ziel.contains(b) ? ZugPlaner.wZiel : 0
                teil += ende.contains(b) ? ZugPlaner.wEnde : 0
                teil += b == carry ? ZugPlaner.wCarry : 0
                p += teil
                if s >= 3 { p += k }
            }
            var reihe: [String] = [], zahl: [String: Int] = [:]
            for (b, _) in brett {
                for t in Traits.buch.units[b] ?? [] {
                    if zahl[t] == nil { reihe.append(t) }
                    zahl[t, default: 0] += 1
                }
            }
            for t in reihe {
                let n = zahl[t]!
                if let ab = Traits.buch.traits[t], ab > 1, n >= ab { p += ZugPlaner.wTraits + Double(n - ab) * ZugPlaner.wTiefe }
            }
            let tank = brett.reduce(0.0) { $0 + (rolle($1.unit) == "tank" ? 1 : vorn($1.unit) ? 0.5 : 0) }
            let schaden = Double(brett.filter { rolle($0.unit) != "tank" }.count)
            let soll = brett.count <= 3 ? 1.0 : brett.count <= 6 ? 2 : 3
            return p - max(0, soll - tank) * ZugPlaner.wTank - max(0, 2 - schaden) * ZugPlaner.wSchaden
        }
    }

    private static func gewicht(_ kosten: Int) -> Double {
        kosten <= 1 ? 1 : kosten == 2 ? 1.5 : kosten == 3 ? 2.1 : kosten == 4 ? 3.2 : 4
    }

    private static func feldzahl(_ q: ZugFrage) -> Int {
        q.rat.zug == .level || q.rat.zug == .levelRollen ? max(q.level, q.rat.ziellevel) : q.level
    }

    private static func freie(_ q: ZugFrage, _ figuren: Int) -> Int {
        let frei = q.stand.flatMap { $0.runde == q.runde ? $0.frei : nil }
        return feldzahl(q) - q.level + (frei == false ? 0 : frei == true ? max(1, q.level - figuren) : q.level - figuren)
    }

    private static func kopien(_ sterne: Int) -> Int { sterne == 3 ? 9 : sterne == 2 ? 3 : 1 }

    static func baue(_ q: ZugFrage, plan: Plan = Daten.plan) -> Zugplan {
        let t = Tisch(q, plan)
        let brett = self.brett(q, t)
        let bank = (q.stand?.bank ?? []).filter { $0.unit.map(t.echt) ?? false }
        var kaeufe = self.kaeufe(q, t, brett, bank)
        var (stellen, bleibt) = stelle(q, t, brett, bank, kaeufe)
        while let dazu = lueckenkauf(q, t, brett, kaeufe, stellen, bleibt) {
            kaeufe.append(dazu)
            (stellen, bleibt) = stelle(q, t, brett, bank, kaeufe)
        }
        let feld = Set(bleibt)
        kaeufe = kaeufe.map { k in
            var n = k
            n.aufsFeld = feld.contains(k.unit.bild)
            return n
        }
        let gold = q.gold - q.rat.noch - 4 * q.rat.teil - ausgaben(kaeufe)
        let verkaeufe = self.verkaeufe(q, t, brett, bank, stellen, kaeufe, gold)
        let ansage = goldzug(q, t, gold)
        return Zugplan(runde: q.runde, kaeufe: kaeufe, stellen: stellen, verkaeufe: verkaeufe, bau: bau(q, t, brett, stellen), gold: ansage,
                       weg: weg(q, t, brett, bank, ansage), hinweis: q.hinweis)
    }

    private static func ausgaben(_ kaeufe: [ZugKauf]) -> Int { kaeufe.reduce(0) { $0 + $1.unit.kosten * $1.plaetze.count } }

    private static func brett(_ q: ZugFrage, _ t: Tisch) -> [LeserFigur] {
        if let s = q.stand, !s.brett.isEmpty { return s.brett.filter { $0.unit.map(t.echt) ?? true } }
        return q.brettSicher.filter(t.echt).map { LeserFigur(unit: $0, sterne: BrettPlaner.sterne(q.stueck[$0] ?? 1), items: [], row: -1, col: -1, sicher: 1) }
    }

    private static func kaeufe(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ bank: [BankFigur]) -> [ZugKauf] {
        func da(_ b: String) -> Int {
            let n = brett.filter { $0.unit == b }.reduce(0) { $0 + kopien($1.sterne) } + bank.filter { $0.unit == b }.reduce(0) { $0 + kopien($1.sterne) }
            return n > 0 ? n : q.stand == nil ? q.stueck[b] ?? 0 : 0
        }
        var rest = q.gold - q.rat.noch - 4 * q.rat.teil
        let leistbar = stabil(q.rat.karten.filter { !$0.spaeter && t.echt($0.unit) }) { $0.wert > $1.wert }.filter { k in
            let kosten = t.kosten(k.unit)
            if kosten > rest { return false }
            rest -= kosten
            return true
        }
        var reihe: [String] = [], plaetze: [String: [Int]] = [:]
        for k in leistbar {
            if plaetze[k.unit] == nil { reihe.append(k.unit) }
            plaetze[k.unit, default: []].append(k.platz)
        }
        return reihe.compactMap { u in
            let p = plaetze[u]!.sorted(), habe = da(u)
            return habe < 9 ? ZugKauf(unit: t.info(u), plaetze: p, sterne: BrettPlaner.sterne(habe + p.count), aufsFeld: false) : nil
        }
    }

    private static func lueckenkauf(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ kaeufe: [ZugKauf], _ stellen: [ZugStellen], _ feld: [String]) -> ZugKauf? {
        if brett.isEmpty || q.stand == nil || stellen.filter({ $0.statt == nil }).count >= freie(q, brett.count) { return nil }
        let rest = q.gold - q.rat.noch - 4 * q.rat.teil - ausgaben(kaeufe)
        var sterne: Brettstand = []
        for f in brett {
            guard let u = f.unit else { continue }
            if let i = sterne.firstIndex(where: { $0.unit == u }) { sterne[i].sterne = max(sterne[i].sterne, f.sterne) } else { sterne.append((u, f.sterne)) }
        }
        for u in feld where !sterne.contains(where: { $0.unit == u }) { sterne.append((u, 1)) }
        let da = Set(sterne.map(\.unit))
        var bestes: (unit: String, platz: Int, wert: Double)?
        for (platz, unit) in q.shop.enumerated() {
            guard let u = unit, t.echt(u), t.kosten(u) <= rest, !da.contains(u), kaeufe.allSatisfy({ $0.unit.bild != u }) else { continue }
            let wert = t.wert(sterne + [(u, 1)])
            if bestes.map({ wert > $0.wert }) ?? true { bestes = (u, platz, wert) }
        }
        return bestes.map { ZugKauf(unit: t.info($0.unit), plaetze: [$0.platz], sterne: 1, aufsFeld: true) }
    }

    private static func stelle(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ bank: [BankFigur], _ kaeufe: [ZugKauf]) -> ([ZugStellen], [String]) {
        var aus: [ZugStellen] = []
        var feld: Brettstand = []
        func stelleImFeld(_ u: String) -> Int? { feld.firstIndex { $0.unit == u } }
        for f in brett {
            guard let u = f.unit else { continue }
            if let i = stelleImFeld(u) { feld[i].sterne = max(feld[i].sterne, f.sterne) } else { feld.append((u, max(0, f.sterne))) }
        }
        if brett.isEmpty { return (aus, []) }
        var orte = Set(brett.filter { $0.row >= 0 }.map { Ort(row: $0.row, col: $0.col) })
        var kandidaten: [Kandidat] = []
        for b in stabil(bank, { $0.sterne > $1.sterne }) {
            let u = b.unit!
            if stelleImFeld(u) == nil && !kandidaten.contains(where: { $0.unit == u }) { kandidaten.append(Kandidat(unit: u, sterne: b.sterne, bank: b.platz, shop: false)) }
        }
        for k in kaeufe {
            let u = k.unit.bild
            if let i = stelleImFeld(u) { feld[i].sterne = max(feld[i].sterne, k.sterne) }
            else if let i = kandidaten.firstIndex(where: { $0.unit == u }) { kandidaten[i].sterne = max(kandidaten[i].sterne, k.sterne) }
            else { kandidaten.append(Kandidat(unit: u, sterne: k.sterne, bank: nil, shop: true)) }
        }
        var frei = freie(q, brett.count)
        while frei > 0 && !kandidaten.isEmpty {
            let bewertet = kandidaten.map { k in (k: k, wert: t.wert(feld + [(k.unit, k.sterne)]), staerke: t.staerke(k.unit, k.sterne)) }
            let k = bewertet.min { a, b in a.wert != b.wert ? a.wert > b.wert : a.staerke != b.staerke ? a.staerke > b.staerke : a.k.unit < b.k.unit }!.k
            let h = ort(q, t, k.unit, orte)
            aus.append(ZugStellen(unit: t.info(k.unit), row: h.row, col: h.col, vonBank: k.bank, ausShop: k.shop, statt: nil))
            feld.append((k.unit, k.sterne))
            orte.insert(h)
            kandidaten.removeAll { $0.unit == k.unit }
            frei -= 1
        }
        if q.stand?.frei == true {
            let offen = bank.filter { b in aus.allSatisfy { $0.vonBank != b.platz } && kaeufe.allSatisfy { $0.unit.bild != b.unit } }
            for b in stabil(offen, { a, b in
                let x = t.staerke(a.unit!, a.sterne), y = t.staerke(b.unit!, b.sterne)
                return x != y ? x > y : a.platz < b.platz
            }).prefix(max(0, frei)) {
                let h = ort(q, t, b.unit!, orte)
                aus.append(ZugStellen(unit: t.info(b.unit!), row: h.row, col: h.col, vonBank: b.platz, ausShop: false, statt: nil))
                orte.insert(h)
            }
        }
        let rein = kandidaten.filter { t.ziel.contains($0.unit) }.min { a, b in
            let x = t.staerke(a.unit, a.sterne), y = t.staerke(b.unit, b.sterne)
            return x != y ? x > y : a.unit < b.unit
        }
        func imFeld(_ u: String) -> Int { feld[stelleImFeld(u)!].sterne }
        let raus = brett.filter { f in f.unit.map { !t.ziel.contains($0) && !t.ende.contains($0) && f.items.isEmpty } ?? false }.min { a, b in
            let x = t.staerke(a.unit!, imFeld(a.unit!)), y = t.staerke(b.unit!, imFeld(b.unit!))
            return x != y ? x < y : a.unit! < b.unit!
        }
        if let rein, let raus, let weg = raus.unit, t.staerke(rein.unit, rein.sterne) >= tauschfaktor * t.staerke(weg, imFeld(weg)) {
            if raus.row >= 0 { orte.remove(Ort(row: raus.row, col: raus.col)) }
            let h = raus.row >= 0 && t.vorn(rein.unit) == (raus.row <= 1) ? Ort(row: raus.row, col: raus.col) : ort(q, t, rein.unit, orte)
            aus.append(ZugStellen(unit: t.info(rein.unit), row: h.row, col: h.col, vonBank: rein.bank, ausShop: rein.shop, statt: t.info(weg)))
            feld[stelleImFeld(weg)!] = (rein.unit, rein.sterne)
        }
        return (aus, feld.map(\.unit))
    }

    private static func ort(_ q: ZugFrage, _ t: Tisch, _ unit: String, _ belegt: Set<Ort>) -> Ort {
        let layouts = (q.phaseIndex..<(q.phaseIndex + max(1, q.comp.phasen.count - q.phaseIndex))).map { q.comp.aktuelleAufstellung(phaseIndex: $0) } + [q.comp.aufstellung ?? []]
        let geplant = layouts.lazy.compactMap { l in l.first { $0.bild == unit } }.first.map { Ort(row: $0.row, col: $0.col) }
        let wunsch = geplant ?? (t.rolle(unit) == "tank" ? Ort(row: 0, col: 3) : t.vorn(unit) ? Ort(row: 2, col: 1) : Ort(row: 3, col: carryspalte(q)))
        func mitte(_ p: Ort) -> Double { Double(p.col) + (p.row % 2 == 0 ? 0 : 0.5) }
        func weg(_ h: Ort) -> Double { Double(abs(h.row - wunsch.row)) * 1.6 + abs(mitte(h) - mitte(wunsch)) }
        var bester = Ort(row: 0, col: 0), kurz = Double.infinity
        for r in 0..<4 {
            for c in 0..<7 where !belegt.contains(Ort(row: r, col: c)) {
                let d = weg(Ort(row: r, col: c))
                if d < kurz { (bester, kurz) = (Ort(row: r, col: c), d) }
            }
        }
        return bester
    }

    private static func carryspalte(_ q: ZugFrage) -> Int {
        guard let c = q.comp.aktuelleAufstellung(phaseIndex: q.phaseIndex).first(where: { $0.row >= 2 })?.col else { return 5 }
        return c <= 3 ? c + 1 : c - 1
    }

    private static func verkaeufe(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ bank: [BankFigur], _ stellen: [ZugStellen], _ kaeufe: [ZugKauf], _ gold: Int) -> [ZugVerkauf] {
        var plan = t.ziel.union(t.ende)
        plan.formUnion(q.comp.phasen.dropFirst(q.phaseIndex).flatMap(\.board).map(\.bild))
        var zahl: [String: Int] = [:]
        for b in bank { zahl[b.unit!, default: 0] += kopien(b.sterne) }
        for (u, n) in zahl { zahl[u] = n + brett.filter { $0.unit == u }.reduce(0) { $0 + kopien($1.sterne) } }
        let schwaechste = brett.filter { f in f.unit.map { !plan.contains($0) } ?? false }.map { t.staerke($0.unit!, $0.sterne) }.min() ?? .infinity
        func behalten(_ b: BankFigur) -> Bool {
            let u = b.unit!
            return t.staerke(u, b.sterne) > schwaechste || plan.contains(u) || kaeufe.contains { $0.unit.bild == u } || stellen.contains { $0.unit.bild == u }
                || brett.contains { $0.unit == u } && zahl[u]! < 9 && q.runde.stage <= 3 || zahl[u]! % 3 == 2 && q.runde.stage <= 3
        }
        let uebrig = stabil(bank.filter { !behalten($0) }) { a, b in
            let x = t.staerke(a.unit!, a.sterne), y = t.staerke(b.unit!, b.sterne)
            return x != y ? x < y : a.platz < b.platz
        }
        if uebrig.isEmpty { return [] }
        let erloes = uebrig.reduce(0) { $0 + t.kosten($1.unit!) * kopien($1.sterne) }
        let braucht = q.rat.zug == .rollen || q.rat.zug == .levelRollen || q.rat.zug == .level
        let zinsen = gold < 50 && (gold + erloes) / 10 > max(0, gold) / 10
        if q.runde.stage >= 4 || q.runde.stage == 3 && (braucht || zinsen) { return uebrig.map { ZugVerkauf(unit: t.info($0.unit!), platz: $0.platz) } }
        let besetzt = q.stand!.bank.count - stellen.filter { $0.vonBank != nil }.count + kaeufe.filter { $0.sterne == 1 && !$0.aufsFeld }.count
        return zinsen || besetzt >= bankVoll ? [ZugVerkauf(unit: t.info(uebrig[0].unit!), platz: uebrig[0].platz)] : []
    }

    private static func bau(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ stellen: [ZugStellen]) -> ZugBau? {
        func mit(_ item: ItemInfo, _ teile: [String], _ unit: UnitInfo) -> ZugBau {
            let feld = brett.first { $0.unit == unit.bild && $0.row >= 0 }
            let neu = stellen.first { $0.unit.bild == unit.bild }
            return ZugBau(item: item, teile: teile, traeger: unit, row: feld?.row ?? neu?.row, col: feld?.col ?? neu?.col)
        }
        if let s = q.naechstes, s.status.jetzt {
            let teile: [String] = if case .bauen(let a, let b) = s.status { [a, b] } else { [] }
            let plan = mit(s.item, teile, s.unit)
            if q.stand == nil || plan.row != nil { return plan }
        }
        guard let (item, teile, unit) = notbau(q, t, brett) else { return nil }
        return mit(ItemInfo(name: ItemBuch.name(item), bild: item), teile, t.info(unit))
    }

    private static func notbau(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur]) -> (String, [String], String)? {
        func teil(_ i: String) -> Bool { ItemBuch.nach[i]?.art == .komponente }
        let teile = q.lager.filter(teil)
        if teile.count < notbauteile || q.stand == nil { return nil }
        let traeger = brett.filter { f in f.unit != nil && f.row >= 0 && f.items.filter { !teil($0) }.count < 3 && f.items.allSatisfy { !teil($0) } }
        var bestes: (String, [String], String)?
        var hoch = 0.0
        for item in ItemBuch.alle.filter({ $0.aus?.count == 2 }).map(\.bild) {
            let rezept = ItemBuch.rezept(item)!
            if !teile.enthaelt(rezept) { continue }
            for f in traeger {
                if f.items.contains(item) { continue }
                let u = f.unit!
                var wert = t.itemwert(item, u) * (1 + 0.25 * Double(f.items.count)) * t.staerke(u, f.sterne).squareRoot()
                wert *= t.ende.contains(u) ? 1.3 : 1
                if wert > hoch { (bestes, hoch) = ((item, rezept, u), wert) }
            }
        }
        return bestes
    }

    private static func goldzug(_ q: ZugFrage, _ t: Tisch, _ gold: Int) -> ZugGold {
        let r = q.rat
        let bis = !r.ziel.unit.isEmpty && r.ziel.habe < r.ziel.will && t.echt(r.ziel.unit) ? t.info(r.ziel.unit) : nil
        let sterne = bis == nil ? 0 : BrettPlaner.sterne(r.ziel.will)
        switch r.zug {
        case .level: return ZugGold(art: .level, zahl: r.noch, level: r.ziellevel)
        case .levelRollen: return ZugGold(art: .levelRollen, zahl: r.boden, level: r.ziellevel, bis: bis, bisSterne: sterne)
        case .rollen: return ZugGold(art: .rollen, zahl: r.boden, bis: bis, bisSterne: sterne)
        case .xpTeil where r.teil > 0: return ZugGold(art: .xp, zahl: r.teil)
        default: return ZugGold(art: .sparen, zahl: EngineRat.sparziel(r, rest: max(0, gold)))
        }
    }

    private static func art(_ aktion: String) -> GoldArt {
        aktion == "Rollen" ? .rollen : aktion == "Leveln" ? .level : .sparen
    }

    private static func weg(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ bank: [BankFigur], _ ansage: ZugGold) -> GoldenerWeg {
        var da: [String: Int] = [:]
        for (u, s) in brett.map({ ($0.unit, $0.sterne) }) + bank.map({ ($0.unit, $0.sterne) }) {
            if let u { da[u] = max(da[u] ?? 0, s) }
        }
        if q.stand == nil { for (u, n) in q.stueck where n > 0 && da[u] == nil { da[u] = BrettPlaner.sterne(n) } }
        var schritte: [WegSchritt] = []
        var vorher = Set<String>()
        let jetzt = min(max(q.phaseIndex, 0), max(0, q.comp.phasen.count - 1))
        for i in q.comp.phasen.indices {
            let layout = q.comp.aktuelleAufstellung(phaseIndex: i)
            let neu = i == jetzt ? layout : layout.filter { !vorher.contains($0.bild) }
            let units = neu.map { h in WegUnit(unit: UnitInfo(name: h.name, bild: h.bild, kosten: h.kosten), sterne: h.sterne ?? 1, da: da[h.bild] != nil) }
            schritte.append(WegSchritt(runde: q.comp.phasen[i].ab, level: i == jetzt ? ansage.level ?? layout.count : layout.count,
                                       art: i == jetzt ? ansage.art : art(q.comp.phasen[i].aktion), units: units, stand: i < jetzt ? .fertig : i == jetzt ? .jetzt : .kommt))
            vorher.formUnion(layout.map(\.bild))
        }
        return GoldenerWeg(compIndex: q.compIndex, comp: q.comp.name, carry: q.comp.items.first?.unit, schritte: schritte,
                           da: q.comp.board.filter { da[$0.bild] != nil }.count, von: q.comp.board.count, offen: q.rat.offen)
    }
}
