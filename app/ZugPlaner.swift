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
    var hp = 100
    var mitItemRat = true
    var schutz: Set<String> = []
    var gesperrt: Set<String> = []
    var mit: MitZug? = nil
}

struct Bauplan: Hashable {
    var item: String
    var teile: [String]
    var unit: String
    var wert: Double
    var vergeben: Bool
}

func stabil<T>(_ l: [T], _ davor: (T, T) -> Bool) -> [T] {
    l.enumerated().sorted { davor($0.element, $1.element) || !davor($1.element, $0.element) && $0.offset < $1.offset }.map(\.element)
}

enum ZugPlaner {
    static let tauschfaktor = 2.2, fehlstellung = 2.5, baureif = -0.26, senkungswert = 0.6, senkungspflicht = 1.5, fremditem = 0.7, zinskarte = 0.4, carryteil = 1 / 3.0, tankteil = 0.2, reserve = 0.25
    static let umzuege = 3, umstellungen = 2, teilefuelle = 4, notlage = 40, spaetspiel = 5, bankVoll = 8, notbauteile = 3, paarluecke = 2, zinsdeckel = 50, drittsternlos = 4, rollchance = 10
    private static let wKosten = 0.5, wZweiStern = 2.28, wKostenZweiStern = -0.88, wZiel = 0.46, wEnde = 0.95, wCarry = 0.34, wTraits = 1.23, wTiefe = 0.89, wTank = 0.68, wSchaden = 1.13

    private typealias Brettstand = [(unit: String, sterne: Int)]

    private enum Abgabe { case nie, notfalls, immer }

    private struct Kandidat {
        var unit: String
        var sterne: Int
        var bank: Int?
        var shop: Bool
    }

    private struct Tisch {
        let ziel, ende: Set<String>
        let carry: String?
        let gargoyle: Bool

        init(_ q: ZugFrage) {
            gargoyle = q.stand?.brett.contains { $0.row >= 0 && Stellung.traegtGargoyle($0.items) } ?? false
            ziel = Set(q.comp.zielBoard(level: ZugPlaner.feldzahl(q), phaseIndex: q.phaseIndex).map(\.bild))
            ende = Set(q.comp.board.map(\.bild))
            carry = q.comp.items.first?.unit.bild
        }

        func kosten(_ b: String) -> Int { StrategieBasis.basis.units[b]?.kosten ?? 0 }
        func rolle(_ b: String) -> String { BrettPlaner.rolle(b) }
        func vorn(_ b: String) -> Bool { rolle(b) == "tank" || rolle(b).hasPrefix("nah") }
        func echt(_ b: String) -> Bool { kosten(b) > 0 && Traits.buch.units[b] != nil }
        func info(_ b: String) -> UnitInfo { Daten.unitOderStart(b) ?? UnitInfo(name: b, bild: b, kosten: 1) }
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

    static func baue(_ q: ZugFrage) -> Zugplan {
        let t = Tisch(q)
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
        let danach = max(0, gold) + verkaeufe.reduce(0) { $0 + $1.gold }
        let ansage = goldzug(q, t, max(0, gold), danach)
        stellen = ordne(q, t, brett, bank, stellen)
        let bau = self.bau(q, t, brett, stellen)
        let naechste = q.mit.flatMap { m in m.wartet || bau.map { $0.item.bild == m.item && $0.traeger.bild == m.unit } ?? true ? m.naechste : nil }
        return Zugplan(runde: q.runde, kaeufe: kaeufe, stellen: stellen, verkaeufe: verkaeufe, bau: bau, gold: ansage,
                       weg: weg(q.comp, q.compIndex, q.phaseIndex, besitz(brett, bank, q.stand == nil ? q.stueck : [:]), q.rat.offen, ansage), hinweis: q.hinweis,
                       nachVerkauf: verkaeufe.isEmpty ? nil : danach, halten: bau == nil ? halten(q, brett) : nil, naechste: naechste)
    }

    static func zielfelder(_ plaetze: [HexPlatz]) -> [ZugStellen] {
        plaetze.map { h in
            let name = h.name + ((h.sterne ?? 2) >= 3 ? " 3★" : "") + (h.warnung == true ? " !" : "")
            return ZugStellen(unit: UnitInfo(name: name, bild: h.bild, kosten: h.kosten), row: h.row, col: h.col, vonBank: nil, ausShop: false, statt: nil)
        }
    }

    static func zielbild(_ felder: [ZugStellen], _ verkauf: [Verkauf]) -> Zugplan {
        Zugplan(runde: Runde(stage: 2, round: 1), kaeufe: [], stellen: felder, verkaeufe: verkauf.map { ZugVerkauf(unit: UnitInfo(name: $0.unit, bild: "", kosten: 0), platz: $0.platz) }, bau: nil,
                gold: ZugGold(art: .sparen, zahl: 0), weg: GoldenerWeg(compIndex: 0, comp: "", carry: nil, schritte: [], da: 0, von: 0, offen: false), warten: ZugWarten(titel: "", text: ""))
    }

    static func warte(_ comp: Comp, _ compIndex: Int, _ phaseIndex: Int, _ runde: Runde, _ stand: EigenerStand?, offen: Bool, vorschau: Bool, _ warten: ZugWarten, _ hinweis: String?) -> Zugplan {
        let ansage = ZugGold(art: comp.phasen.isEmpty ? .sparen : art(comp.phasen[min(max(phaseIndex, 0), comp.phasen.count - 1)].aktion), zahl: 0)
        let stellen = vorschau ? comp.aktuelleAufstellung(phaseIndex: phaseIndex).map { h in
            ZugStellen(unit: UnitInfo(name: h.name, bild: h.bild, kosten: h.kosten), row: h.row, col: h.col, vonBank: nil, ausShop: false, statt: nil)
        } : []
        return Zugplan(runde: runde, kaeufe: [], stellen: stellen, verkaeufe: [], bau: nil, gold: ansage,
                       weg: weg(comp, compIndex, phaseIndex, besitz(stand?.brett ?? [], stand?.bank ?? [], [:]), offen, ansage), hinweis: hinweis, warten: warten)
    }

    private static func besitz(_ brett: [LeserFigur], _ bank: [BankFigur], _ stueck: [String: Int]) -> [String: Int] {
        var da: [String: Int] = [:]
        for (u, s) in brett.map({ ($0.unit, $0.sterne) }) + bank.map({ ($0.unit, $0.sterne) }) {
            if let u { da[u] = max(da[u] ?? 0, s) }
        }
        for (u, n) in stueck where n > 0 && da[u] == nil { da[u] = BrettPlaner.sterne(n) }
        return da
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
            if kosten > rest || q.rat.zug == .sparen && k.wert < zinskarte && rest - kosten < zinsdeckel && rest / 10 > (rest - kosten) / 10 { return false }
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
        var orte = Set(brett.filter { $0.row >= 0 }.map { Hexfeld(row: $0.row, col: $0.col) })
        func getragen(_ platz: Int?) -> [String] { platz.flatMap { p in bank.first { $0.platz == p }?.items } ?? [] }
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
            let h = ort(q, t, k.unit, getragen(k.bank), orte)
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
                let h = ort(q, t, b.unit!, b.items, orte)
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
            if raus.row >= 0 { orte.remove(Hexfeld(row: raus.row, col: raus.col)) }
            let h = ort(q, t, rein.unit, getragen(rein.bank), orte)
            aus.append(ZugStellen(unit: t.info(rein.unit), row: h.row, col: h.col, vonBank: rein.bank, ausShop: rein.shop, statt: t.info(weg)))
            feld[stelleImFeld(weg)!] = (rein.unit, rein.sterne)
        }
        return (aus, feld.map(\.unit))
    }

    private static func ort(_ q: ZugFrage, _ t: Tisch, _ unit: String, _ items: [String], _ belegt: Set<Hexfeld>) -> Hexfeld {
        let vorn = Stellung.traegtGargoyle(items), hinten = !vorn && t.gargoyle
        let alle = (0..<4).flatMap { r in (0..<7).map { Hexfeld(row: r, col: $0) } }.filter { !belegt.contains($0) }
        let passend = alle.filter { vorn ? $0.row == 0 : !hinten || $0.row > 0 }
        let frei = passend.isEmpty ? alle : passend
        if let feld = Zuglehre.buch.feld(unit, Zuglehre.klasse(items)) {
            func wert(_ h: Hexfeld) -> Int { feld[h.row * 7 + h.col] + (hinten ? Zuglehre.buch.dahinter(t.rolle(unit), h.row) : 0) }
            var bester = frei.first ?? Hexfeld(row: 0, col: 0)
            for h in frei where wert(h) > wert(bester) { bester = h }
            return bester
        }
        let layouts = (q.phaseIndex..<(q.phaseIndex + max(1, q.comp.phasen.count - q.phaseIndex))).map { q.comp.aktuelleAufstellung(phaseIndex: $0) } + [q.comp.aufstellung ?? []]
        let geplant = layouts.lazy.compactMap { l in l.first { $0.bild == unit } }.first.map { Hexfeld(row: $0.row, col: $0.col) }
        let wunsch = geplant ?? (t.rolle(unit) == "tank" ? Hexfeld(row: 0, col: 3) : t.vorn(unit) ? Hexfeld(row: 2, col: 1) : Hexfeld(row: 3, col: carryspalte(q)))
        func mitte(_ p: Hexfeld) -> Double { Double(p.col) + (p.row % 2 == 0 ? 0 : 0.5) }
        func weg(_ h: Hexfeld) -> Double { Double(abs(h.row - wunsch.row)) * 1.6 + abs(mitte(h) - mitte(wunsch)) }
        var bester = Hexfeld(row: 0, col: 0), kurz = Double.infinity
        for h in frei {
            let d = weg(h)
            if d < kurz { (bester, kurz) = (h, d) }
        }
        return bester
    }

    private static func ordne(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ bank: [BankFigur], _ stellen: [ZugStellen]) -> [ZugStellen] {
        if q.stand == nil { return stellen }
        func unit(_ u: String, _ items: [String], _ von: Hexfeld?) -> PlatzUnit {
            let klasse = Zuglehre.klasse(items)
            return PlatzUnit(unit: u, rolle: klasse == "tank" ? "tank" : t.rolle(u), carry: klasse == "schaden", gargoyle: Stellung.traegtGargoyle(items), feld: Zuglehre.buch.feld(u, klasse), von: von)
        }
        let bleibend = stabil(brett.filter { f in f.unit != nil && f.row >= 0 && stellen.allSatisfy { $0.statt?.bild != f.unit } }) { ($0.row, $0.col) < ($1.row, $1.col) }
        let units = bleibend.map { unit($0.unit!, $0.items, Hexfeld(row: $0.row, col: $0.col)) } + stellen.map { s in unit(s.unit.bild, s.vonBank.flatMap { p in bank.first { $0.platz == p }?.items } ?? [], nil) }
        let gesperrt = Set(brett.filter { $0.unit == nil && $0.row >= 0 }.map { Hexfeld(row: $0.row, col: $0.col) })
        let layouts = (q.phaseIndex..<(q.phaseIndex + max(1, q.comp.phasen.count - q.phaseIndex))).map { q.comp.aktuelleAufstellung(phaseIndex: $0) } + [q.comp.aufstellung ?? []]
        let layout = Dictionary((layouts.first { !$0.isEmpty } ?? []).map { ($0.bild, Hexfeld(row: $0.row, col: $0.col)) }) { a, _ in a }
        let platz = umzuege - stellen.filter { !$0.ausShop }.count
        let orte = Platzierung.ordne(units, gesperrt, layout, max(0, t.gargoyle ? platz : q.runde.stage < 3 ? 0 : min(platz, umstellungen)))
        let gestellt = stellen.enumerated().map { i, s in
            var n = s
            (n.row, n.col) = (orte[bleibend.count + i].row, orte[bleibend.count + i].col)
            return n
        }
        let umgestellt = zip(bleibend, orte).filter { f, ort in ort != Hexfeld(row: f.row, col: f.col) }
        return gestellt + (umgestellt.filter { Stellung.traegtGargoyle($0.0.items) } + umgestellt.filter { !Stellung.traegtGargoyle($0.0.items) }).map { f, ort in
            ZugStellen(unit: t.info(f.unit!), row: ort.row, col: ort.col, vonBank: nil, ausShop: false, statt: nil, vonFeld: Hexfeld(row: f.row, col: f.col))
        }
    }

    private static func carryspalte(_ q: ZugFrage) -> Int {
        guard let c = q.comp.aktuelleAufstellung(phaseIndex: q.phaseIndex).first(where: { $0.row >= 2 })?.col else { return 5 }
        return c <= 3 ? c + 1 : c - 1
    }

    private static func preis(_ kosten: Int, _ sterne: Int) -> Int { sterne <= 1 ? kosten : kosten * kopien(sterne) - (kosten > 1 ? 1 : 0) }

    private static func verkaeufe(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ bank: [BankFigur], _ stellen: [ZugStellen], _ kaeufe: [ZugKauf], _ gold: Int) -> [ZugVerkauf] {
        var plan = t.ziel.union(t.ende)
        plan.formUnion(q.comp.phasen.dropFirst(q.phaseIndex).flatMap(\.board).map(\.bild))
        var zahl: [String: Int] = [:], feld: [String: Int] = [:]
        for b in bank { zahl[b.unit!, default: 0] += kopien(b.sterne) }
        for (u, n) in zahl { zahl[u] = n + brett.filter { $0.unit == u }.reduce(0) { $0 + kopien($1.sterne) } }
        for f in brett { if let u = f.unit { feld[u] = max(feld[u] ?? f.sterne, f.sterne) } }
        let schwaechste = brett.filter { f in f.unit.map { !plan.contains($0) } ?? false }.map { t.staerke($0.unit!, $0.sterne) }.min() ?? .infinity
        func sortiert(_ l: [BankFigur], _ staerkste: Bool = false) -> [BankFigur] {
            stabil(l) { a, b in
                let x = t.staerke(a.unit!, a.sterne), y = t.staerke(b.unit!, b.sterne)
                return x != y ? (staerkste ? x > y : x < y) : a.platz < b.platz
            }
        }
        let ersatz = sortiert(bank.filter { !plan.contains($0.unit!) && feld[$0.unit!] == nil && t.staerke($0.unit!, $0.sterne) > schwaechste }, true).first
        func urteil(_ b: BankFigur) -> Abgabe {
            let u = b.unit!, da = feld[u] ?? 0
            if kaeufe.contains(where: { $0.unit.bild == u }) || stellen.contains(where: { $0.unit.bild == u }) { return .nie }
            if da >= 3 { return .immer }
            if da >= 2 && b.sterne <= 1 { return !plan.contains(u) || t.kosten(u) >= drittsternlos ? .immer : q.rat.ziel.unit == u ? .nie : .notfalls }
            if plan.contains(u) || da > 0 || b.platz == ersatz?.platz { return .nie }
            return zahl[u]! % 3 == 2 && zahl[u]! < 9 || q.schutz.contains(u) ? .notfalls : .immer
        }
        func weg(_ b: BankFigur) -> ZugVerkauf { ZugVerkauf(unit: t.info(b.unit!), platz: b.platz, gold: preis(t.kosten(b.unit!), b.sterne)) }
        func bis(_ wahl: [BankFigur], _ ziel: Int) -> [ZugVerkauf]? {
            let preise = wahl.map(weg)
            var bestes: (wahl: [ZugVerkauf], summe: Int)?
            for m in 1..<(1 << min(preise.count, 9)) {
                let l = preise.enumerated().filter { m >> $0.offset & 1 == 1 }.map(\.element)
                let summe = l.reduce(0) { $0 + $1.gold }
                guard l.count <= 3, summe >= ziel else { continue }
                if bestes.map({ l.count < $0.wahl.count || l.count == $0.wahl.count && summe < $0.summe }) ?? true { bestes = (l, summe) }
            }
            return bestes?.wahl
        }
        let aus = sortiert(bank.filter { urteil($0) == .immer }).map(weg)
        let notfalls = sortiert(bank.filter { urteil($0) == .notfalls })
        let danach = gold + aus.reduce(0) { $0 + $1.gold }
        let fehlt = danach >= 0 && danach < 50 ? 10 - danach % 10 : 0
        let einzel = notfalls.filter { $0.sterne <= 1 && !q.schutz.contains($0.unit!) }
        if fehlt > 0 && fehlt <= paarluecke && !einzel.isEmpty, let mitPaar = bis(einzel, fehlt) { return aus + mitPaar }
        let besetzt = q.stand.map { s in s.bank.count - aus.count - stellen.filter { $0.vonBank != nil }.count + kaeufe.filter { $0.sterne == 1 && !$0.aufsFeld }.count } ?? 0
        return aus + notfalls.prefix(max(0, besetzt - bankVoll + 1)).map(weg)
    }

    private static func bau(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur], _ stellen: [ZugStellen]) -> ZugBau? {
        func mit(_ item: ItemInfo, _ teile: [String], _ unit: UnitInfo) -> ZugBau {
            let feld = brett.first { $0.unit == unit.bild && $0.row >= 0 }
            let neu = stellen.first { $0.unit.bild == unit.bild }
            return ZugBau(item: item, teile: teile, traeger: unit, row: neu?.row ?? feld?.row, col: neu?.col ?? feld?.col)
        }
        var plan: ZugBau?
        if let s = q.naechstes, s.status.jetzt {
            let teile: [String] = if case .bauen(let a, let b) = s.status { [a, b] } else { [] }
            plan = mit(s.item, teile, s.unit)
        }
        if q.stand == nil { return plan }
        if plan?.row == nil { plan = nil }
        if let p = plan, p.teile.isEmpty, ItemBuch.rezept(ItemBuch.nach[p.item.bild]?.zaehltAls ?? p.item.bild)?.count != 2 { return p }
        guard let b = besterbau(q, t, brett) else { return nil }
        if let m = q.mit, m.wartet, !b.teile.isEmpty, m.lager.sorted() == q.lager.sorted() { return nil }
        return mit(ItemInfo(name: ItemBuch.name(b.item), bild: b.item), b.teile, t.info(b.unit))
    }

    static func bauwahl(_ q: ZugFrage) -> [Bauplan] {
        let t = Tisch(q)
        return bauplaene(q, t, brett(q, t))
    }

    private static func komponente(_ i: String) -> Bool { ItemBuch.nach[i]?.art == .komponente }
    private static func stamm(_ i: String) -> String { ItemBuch.nach[i]?.zaehltAls ?? i }

    private static func besterbau(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur]) -> Bauplan? {
        let plaene = bauplaene(q, t, brett)
        if let fertig = plaene.first(where: { $0.teile.isEmpty }) { return fertig }
        let teile = q.lager.filter(komponente).count
        guard let bau = plaene.first(where: { !$0.vergeben }), teile >= notbauteile || q.runde.stage >= 4 || bau.wert >= baureif else { return nil }
        return bau
    }

    private static func bauplaene(_ q: ZugFrage, _ t: Tisch, _ brett: [LeserFigur]) -> [Bauplan] {
        let lehre = Zuglehre.buch
        let teile = q.lager.filter(komponente)
        let senkung = Set(Senkung.passend(q.comp))
        let heilstopp = brett.contains { $0.items.contains(where: Antiheal.ist) }
        let senkt = q.runde.stage < 3 || brett.contains { $0.items.contains { senkung.contains(stamm($0)) } }
        let traeger = brett.filter { f in f.unit != nil && f.row >= 0 && f.items.filter { !komponente($0) }.count < 3 && f.items.allSatisfy { !komponente($0) } }
        let amTeam = Set(brett.flatMap(\.items).map(stamm))
        let offen = q.comp.items.prefix(2).enumerated()
            .flatMap { n, k in k.items.map { (item: $0.bild, gewicht: n == 0 ? carryteil : tankteil) } }
            .filter { !amTeam.contains($0.item) && !q.lager.contains($0.item) }
        let reserviert = teile.count < teilefuelle && q.hp >= notlage && q.runde.stage < spaetspiel
        func vergeben(_ item: String, _ rezept: [String]) -> Bool {
            if !reserviert || offen.contains(where: { $0.item == item }) { return false }
            var rest = teile
            for teil in rezept { _ = rest.nimm(teil) }
            return offen.filter { o in
                guard let plan = ItemBuch.rezept(o.item) else { return false }
                return plan.contains { a in rezept.contains(a) && rest.filter { $0 == a }.count < plan.filter { $0 == a }.count }
            }.reduce(0.0) { $0 + $1.gewicht } >= reserve
        }
        func wert(_ f: LeserFigur, _ item: String, _ bauen: Bool) -> Double? {
            let u = f.unit!
            if f.items.contains(where: { stamm($0) == item }) || bauen && heilstopp && Antiheal.ist(item) { return nil }
            guard let w = lehre.item(u, item) else { return nil }
            let g = lehre.gewicht
            let satz = q.comp.items.filter { $0.unit.bild == u }.map { $0.items.map(\.bild) }
            var x = w + (f.items.count == 0 ? 0 : f.items.count == 1 ? g.eins : g.zwei)
            x += g.kosten * Double(t.kosten(u))
            x += g.stern * Double(max(1, f.sterne) - 1)
            x += satz.contains { $0.contains(item) } ? g.satz : 0
            x += satz.isEmpty ? 0 : g.satzunit
            x += t.ende.contains(u) ? g.ende : 0
            x += !senkt && senkung.contains(item) ? (q.runde.stage >= 4 ? senkungspflicht : senkungswert) : 0
            x -= ItemSperre.erlaubt(u, item, q.comp) ? 0 : fremditem
            return x
        }
        var gesehen = Set<String>()
        var wahl: [(item: String, teile: [String], fest: Bool)] = q.lager.filter { !komponente($0) && ItemBuch.rezept(stamm($0))?.count == 2 && gesehen.insert($0).inserted }.map { ($0, [], false) }
        if teile.count >= 2 {
            wahl += ItemBuch.alle.compactMap { e in e.aus.flatMap { $0.count == 2 && teile.enthaelt($0) ? (e.bild, $0, vergeben(e.bild, $0)) : nil } }
        }
        let plaene = wahl.flatMap { w in
            traeger.compactMap { f in wert(f, stamm(w.item), !w.teile.isEmpty).map { Bauplan(item: w.item, teile: w.teile, unit: f.unit!, wert: $0, vergeben: w.fest) } }
        }
        return stabil(plaene) { a, b in a.wert != b.wert ? a.wert > b.wert : a.item != b.item ? a.item < b.item : a.unit < b.unit }
    }

    private static func halten(_ q: ZugFrage, _ brett: [LeserFigur]) -> ZugHalten? {
        if q.stand == nil || !q.mitItemRat { return nil }
        let da = Set((brett.flatMap(\.items) + q.lager).map(stamm))
        for kit in q.comp.items.prefix(2) {
            for item in kit.items {
                guard let rezept = ItemBuch.rezept(item.bild), rezept.count == 2, !da.contains(item.bild), let habe = rezept.first(where: q.lager.contains) else { continue }
                return ZugHalten(item: item, habe: habe, fehlt: rezept[0] == habe ? rezept[1] : rezept[0], traeger: kit.unit)
            }
        }
        return nil
    }

    private static func goldzug(_ q: ZugFrage, _ t: Tisch, _ gold: Int, _ danach: Int) -> ZugGold {
        let r = q.rat
        let feld = feldzahl(q)
        var ziel: String?
        if !r.ziel.unit.isEmpty {
            let ende = stabil(t.ende.sorted()) { t.kosten($0) > t.kosten($1) }
            let fehlt = r.ziel.habe < r.ziel.will && t.echt(r.ziel.unit)
            ziel = fehlt && !q.gesperrt.contains(r.ziel.unit) ? r.ziel.unit
                : (q.comp.items.map(\.unit.bild) + ende).first { t.echt($0) && !q.gesperrt.contains($0) && (q.stueck[$0] ?? 0) < 3 && Engine.chance(feld, t.kosten($0)) >= rollchance } ?? (fehlt ? r.ziel.unit : nil)
        }
        let bis = ziel.map(t.info)
        let sterne = ziel == nil ? 0 : ziel == r.ziel.unit ? BrettPlaner.sterne(r.ziel.will) : 2
        switch r.zug == .rollen && ziel == nil && !r.ziel.unit.isEmpty && !Engine.notfall(q.runde.stage, q.hp) ? .sparen : r.zug {
        case .level: return ZugGold(art: .level, zahl: r.noch, level: r.ziellevel)
        case .levelRollen: return ZugGold(art: .levelRollen, zahl: r.boden, level: r.ziellevel, bis: bis, bisSterne: sterne)
        case .rollen: return ZugGold(art: .rollen, zahl: r.boden, bis: bis, bisSterne: sterne)
        case .xpTeil where r.teil > 0: return ZugGold(art: .xp, zahl: r.teil)
        default: return ZugGold(art: .sparen, zahl: danach / 10 > gold / 10 && gold < 50 ? min(50, danach / 10 * 10) : EngineRat.sparziel(r, rest: danach), dann: r.fahrplan)
        }
    }

    private static func art(_ aktion: String) -> GoldArt {
        aktion == "Rollen" ? .rollen : aktion == "Leveln" ? .level : .sparen
    }

    private static func weg(_ comp: Comp, _ compIndex: Int, _ phaseIndex: Int, _ da: [String: Int], _ offen: Bool, _ ansage: ZugGold) -> GoldenerWeg {
        var schritte: [WegSchritt] = []
        var vorher = Set<String>()
        let jetzt = min(max(phaseIndex, 0), max(0, comp.phasen.count - 1))
        for i in comp.phasen.indices {
            let layout = comp.aktuelleAufstellung(phaseIndex: i)
            let neu = i == jetzt ? layout : layout.filter { !vorher.contains($0.bild) }
            let units = neu.map { h in WegUnit(unit: UnitInfo(name: h.name, bild: h.bild, kosten: h.kosten), sterne: h.sterne ?? 1, da: da[h.bild] != nil) }
            schritte.append(WegSchritt(runde: comp.phasen[i].ab, level: i == jetzt ? ansage.level ?? layout.count : layout.count,
                                       art: i == jetzt ? ansage.art : art(comp.phasen[i].aktion), units: units, stand: i < jetzt ? .fertig : i == jetzt ? .jetzt : .kommt))
            vorher.formUnion(layout.map(\.bild))
        }
        return GoldenerWeg(compIndex: compIndex, comp: comp.name, carry: comp.items.first?.unit, schritte: schritte,
                           da: comp.board.filter { da[$0.bild] != nil }.count, von: comp.board.count, offen: offen)
    }
}
