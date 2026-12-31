import Foundation

struct Traeger: Hashable {
    var unit: String?
    var sicher = false
    let items: [String]
    let unbekannt: Int
    let balken: CGPoint
    let bankplatz: Int?
}

struct ItemLage: Hashable {
    var traeger: [Traeger] = []
    var lager: [String] = []
}

enum ItemStatus: Hashable {
    case da
    case anderswo(String?)
    case anlegen
    case bauen(String, String)
    case fehlt([String])
    case ersetzt

    var erledigt: Bool {
        switch self {
        case .da, .anderswo: true
        default: false
        }
    }
    var jetzt: Bool {
        switch self {
        case .anlegen, .bauen: true
        default: false
        }
    }
}

struct ItemSchritt: Hashable {
    let unit: UnitInfo
    let item: ItemInfo
    let status: ItemStatus
}

struct WerkzeugTipp: Hashable {
    let bild, text: String
}

enum Antiheal {
    static let items: Set<String> = ["da_redbuff", "da_morellonomicon", "da_sunfirecape"]
    static func ist(_ bild: String) -> Bool { items.contains(zaehlt(bild)) }

    static func traeger(_ lage: ItemLage, _ comp: Comp) -> (item: String, unit: String?)? { imTeam(lage, comp, ist) }

    static func imTeam(_ lage: ItemLage, _ comp: Comp, _ gesucht: (String) -> Bool) -> (item: String, unit: String?)? {
        let ziel = Set((comp.board + comp.items.map(\.unit)).map(\.bild))
        for t in lage.traeger where t.bankplatz == nil && t.unit.map(ziel.contains) ?? true {
            if let i = t.items.first(where: gesucht) { return (zaehlt(i), t.unit) }
        }
        return nil
    }

    static func da(_ lage: ItemLage, _ comp: Comp) -> Bool { traeger(lage, comp) != nil || lage.lager.contains(where: ist) }
}

enum Senkung {
    static let ruestung = ["da_lastwhisper", "da_evenshroud"], magie = ["da_voidstaff", "da_ionicspark"]
    private static let ad: Set<String> = ["da_infinityedge", "da_deathblade", "da_edgeofnight", "da_giantslayer", "da_krakensfury", "da_bloodthirster"]
    private static let ap: Set<String> = ["da_jeweledgauntlet", "da_rabadonsdeathcap", "da_nashorstooth", "da_archangelsstaff"]

    static func passend(_ comp: Comp) -> [String] {
        let items = comp.items.flatMap(\.items).map(\.bild)
        let geplant = (items.contains(where: ruestung.contains) ? ruestung : []) + (items.contains(where: magie.contains) ? magie : [])
        if !geplant.isEmpty { return geplant }
        let schaden = (items.contains(where: ad.contains) ? ruestung : []) + (items.contains(where: ap.contains) ? magie : [])
        return schaden.isEmpty ? ruestung + magie : schaden
    }

    private static func mitRezept(_ item: String) -> String {
        "\(ItemBuch.name(item)) (\((ItemBuch.rezept(item) ?? []).map(ItemBuch.name).joined(separator: " + ")))"
    }

    static func zeile(_ lage: ItemLage, _ comp: Comp) -> String {
        let p = passend(comp)
        if let s = Antiheal.imTeam(lage, comp, { p.contains(zaehlt($0)) }) { return "Resistenz-Senkung ist im Team: \(ItemBuch.name(s.item))\(s.unit.map { " auf \(Daten.unitName($0))" } ?? "")." }
        if let l = lage.lager.first(where: { p.contains(zaehlt($0)) }) { return "Resistenz-Senkung liegt fertig auf der Item-Bank: \(ItemBuch.name(zaehlt(l))). Jetzt anlegen." }
        let falsch = (ruestung + magie).filter { !p.contains($0) }
        return "Resistenz-Senkung fehlt noch. Zu dieser Comp passt: \(p.map(mitRezept).joined(separator: " oder "))." + (falsch.isEmpty ? "" : " Falsche Schadensart, nicht dafür bauen: \(falsch.map(ItemBuch.name).joined(separator: " und ")).")
    }
}

struct ItemRat: Hashable {
    let kits: [Kit]
    let status: [[ItemStatus]]
    let schritte: [ItemSchritt]
    let naechstes: ItemSchritt?
    var fertig: Bool { status.allSatisfy { $0.allSatisfy { $0.erledigt || $0 == .ersetzt } } }
}

private func zaehlt(_ bild: String) -> String { ItemBuch.nach[bild]?.zaehltAls ?? bild }
private func istWerkzeug(_ bild: String) -> Bool { ItemBuch.nach[bild]?.art == .werkzeug }
private func istKomponente(_ bild: String) -> Bool { ItemBuch.nach[bild]?.art == .komponente }

extension Array where Element == String {
    mutating func nimm(_ e: String) -> Bool {
        guard let i = firstIndex(of: e) else { return false }
        remove(at: i)
        return true
    }

    func enthaelt(_ teil: [String]) -> Bool {
        var rest = self
        return teil.allSatisfy { rest.nimm($0) }
    }
}

enum Stellung {
    static let gargoyle = "da_gargoylestoneplate"

    static func traegtGargoyle(_ items: [String]) -> Bool { items.contains { $0.hasPrefix(gargoyle) } }

    static func stoertGargoyle(_ pfeile: [StellungPfeil], _ brett: [LeserFigur]) -> Bool {
        let vorn = Set(brett.filter { $0.row == 0 && traegtGargoyle($0.items) }.map { Hexfeld(row: $0.row, col: $0.col) })
        return !vorn.isEmpty && pfeile.contains { p in
            vorn.contains(Hexfeld(row: p.row, col: p.col)) ? p.zielRow > 0 : p.row > 0 && (p.zielRow == 0 || p.tausch && vorn.contains(Hexfeld(row: p.zielRow, col: p.zielCol)))
        }
    }

    static func richte(_ plaetze: [HexPlatz], _ lage: ItemLage?) -> [HexPlatz] {
        guard let lage else { return plaetze }
        let traeger = Set(lage.traeger.filter { $0.sicher && $0.bankplatz == nil && $0.items.contains { zaehlt($0) == gargoyle } }.compactMap(\.unit))
        var p = plaetze
        func setze(_ i: Int, _ row: Int, _ col: Int) {
            let h = p[i]
            p[i] = HexPlatz(name: h.name, bild: h.bild, kosten: h.kosten, row: row, col: col, rolle: h.rolle, sterne: h.sterne, warnung: h.warnung)
        }
        for i in p.indices where traeger.contains(p[i].bild) && p[i].row > 0 {
            let row = p[i].row, col = p[i].col
            let frei = [3, 2, 4].first { c in !p.contains { $0.row == 0 && $0.col == c } }
            if let frei {
                setze(i, 0, frei)
            } else if let j = [3, 2, 4].compactMap({ c in p.firstIndex { $0.row == 0 && $0.col == c && !traeger.contains($0.bild) } }).first {
                let c = p[j].col
                setze(j, row, col)
                setze(i, 0, c)
            }
        }
        return p
    }
}

enum ItemPlaner {
    private struct Ziel {
        let kit, platz: Int
        let item: ItemInfo
    }

    private static func ziele(_ kits: [Kit], _ reihenfolge: [ItemInfo]) -> [Ziel] {
        var offen = reihenfolge.map(\.bild)
        var mitRang: [(Int, Ziel)] = []
        for (k, kit) in kits.enumerated() {
            for (p, item) in kit.items.enumerated() {
                let stelle = offen.firstIndex(of: item.bild)
                if let stelle { offen[stelle] = "" }
                mitRang.append((stelle ?? 100 + mitRang.count, Ziel(kit: k, platz: p, item: item)))
            }
        }
        return mitRang.sorted { $0.0 < $1.0 }.map(\.1)
    }

    static func rat(kits: [Kit], reihenfolge: [ItemInfo], alternativen: [ItemAlternative] = [], lage: ItemLage, antiheal: Bool = false, senkung: (items: [String], units: [UnitInfo]) = ([], [])) -> ItemRat {
        var status = kits.map { $0.items.map { _ in ItemStatus.fehlt([]) } }
        var frei = [Int](repeating: 3, count: kits.count)
        var teile = [[String]](repeating: [], count: kits.count)
        var uebrig: [(item: String, unit: String?)] = []
        var vergeben = Set<Int>()
        var ziel = kits.map(\.unit)

        for (k, kit) in kits.enumerated() {
            let eigene = lage.traeger.indices.filter { !vergeben.contains($0) && lage.traeger[$0].unit == kit.unit.bild }
            guard let t = eigene.max(by: { lage.traeger[$0].items.count < lage.traeger[$1].items.count }) else { continue }
            vergeben.insert(t)
            var fertige = lage.traeger[t].items.filter { !istKomponente($0) }.map(zaehlt)
            teile[k] = lage.traeger[t].items.filter(istKomponente)
            frei[k] = max(0, 3 - fertige.count - lage.traeger[t].unbekannt)
            for (p, item) in kit.items.enumerated() where fertige.nimm(item.bild) { status[k][p] = .da }
            uebrig += fertige.map { ($0, kit.unit.name) }
        }
        let geplant = Set(kits.map(\.unit.bild))
        for (k, kit) in kits.enumerated() where !lage.traeger.contains(where: { $0.unit == kit.unit.bild }) {
            func treffer(_ i: Int) -> Int {
                var plan = kit.items.map(\.bild)
                return lage.traeger[i].items.filter { plan.nimm(zaehlt($0)) }.count
            }
            let vertreter = lage.traeger.indices.filter { !vergeben.contains($0) && !(lage.traeger[$0].unit.map(geplant.contains) ?? false) && treffer($0) > 0 }
            guard let t = vertreter.max(by: { treffer($0) < treffer($1) }) else { continue }
            let unit = lage.traeger[t].unit.flatMap { Daten.unit(fuer: $0) }
            vergeben.insert(t)
            var fertige = lage.traeger[t].items.filter { !istKomponente($0) }.map(zaehlt)
            teile[k] = lage.traeger[t].items.filter(istKomponente)
            frei[k] = max(0, 3 - fertige.count - lage.traeger[t].unbekannt)
            if let unit { ziel[k] = unit }
            for (p, item) in kit.items.enumerated() where fertige.nimm(item.bild) { status[k][p] = .anderswo(unit?.name) }
            uebrig += fertige.map { ($0, unit?.name) }
        }
        for (i, t) in lage.traeger.enumerated() where !vergeben.contains(i) {
            uebrig += t.items.filter { !istKomponente($0) }.map { (zaehlt($0), t.unit.flatMap { Daten.unit(fuer: $0)?.name }) }
        }

        let alle = ziele(kits, reihenfolge)
        var fertigImLager = lage.lager.filter { !istKomponente($0) }.map(zaehlt)
        var komponenten = lage.lager.filter(istKomponente)

        for z in alle where !status[z.kit][z.platz].erledigt {
            if let i = uebrig.firstIndex(where: { $0.item == z.item.bild }) {
                status[z.kit][z.platz] = .anderswo(uebrig[i].unit)
                uebrig.remove(at: i)
            }
        }
        for z in alle where !status[z.kit][z.platz].erledigt {
            guard frei[z.kit] > teile[z.kit].count, fertigImLager.nimm(z.item.bild) else { continue }
            status[z.kit][z.platz] = .anlegen
            frei[z.kit] -= 1
        }
        var quelle = antiheal || alle.contains { Antiheal.ist($0.item.bild) && status[$0.kit][$0.platz].erledigt || Antiheal.ist($0.item.bild) && status[$0.kit][$0.platz] == .anlegen }
        var gesperrt: [Ziel] = []
        func offen(_ z: Ziel) -> Bool { status[z.kit][z.platz] == .fehlt([]) }
        for z in alle where offen(z) {
            if quelle, Antiheal.ist(z.item.bild) {
                status[z.kit][z.platz] = .ersetzt
                gesperrt.append(z)
                continue
            }
            guard frei[z.kit] > 0, let r = ItemBuch.rezept(z.item.bild), r.count == 2 else { continue }
            if let dran = r.first(where: { teile[z.kit].contains($0) }) {
                let zweites = r[0] == dran ? r[1] : r[0]
                guard komponenten.nimm(zweites) else { continue }
                _ = teile[z.kit].nimm(dran)
                status[z.kit][z.platz] = .bauen(zweites, dran)
            } else {
                guard frei[z.kit] > teile[z.kit].count, komponenten.enthaelt(r) else { continue }
                _ = komponenten.nimm(r[0])
                _ = komponenten.nimm(r[1])
                status[z.kit][z.platz] = .bauen(r[0], r[1])
            }
            frei[z.kit] -= 1
            if Antiheal.ist(z.item.bild) { quelle = true }
        }
        for z in alle where offen(z) && Antiheal.ist(z.item.bild) {
            if quelle {
                status[z.kit][z.platz] = .ersetzt
                gesperrt.append(z)
            }
            quelle = true
        }
        var extra: [ItemSchritt] = []
        for a in alternativen {
            guard let k = kits.firstIndex(where: { $0.unit.bild == a.unit.bild }) else { continue }
            for item in a.items where frei[k] > teile[k].count && fertigImLager.nimm(item.bild) {
                extra.append(ItemSchritt(unit: ziel[k], item: item, status: .anlegen))
                frei[k] -= 1
            }
        }
        for z in alle where offen(z) {
            let r = ItemBuch.rezept(z.item.bild) ?? []
            let dran = r.first { teile[z.kit].contains($0) }
            guard frei[z.kit] > 0, dran != nil || frei[z.kit] > teile[z.kit].count else {
                status[z.kit][z.platz] = .ersetzt
                continue
            }
            frei[z.kit] -= 1
            var fehlend = r
            if let dran { _ = teile[z.kit].nimm(dran); _ = fehlend.nimm(dran) }
            fehlend = fehlend.filter { !komponenten.nimm($0) }
            status[z.kit][z.platz] = .fehlt(fehlend)
        }
        for z in gesperrt where frei[z.kit] > teile[z.kit].count {
            let kit = kits[z.kit], hat = Set(kit.items.map(\.bild) + lage.traeger.filter { $0.unit == kit.unit.bild }.flatMap(\.items).map(zaehlt) + extra.filter { $0.unit.bild == ziel[z.kit].bild }.map(\.item.bild))
            for item in StrategieBasis.basis.items[kit.unit.bild] ?? [] where !hat.contains(item) && !Antiheal.ist(item) {
                guard let r = ItemBuch.rezept(item), r.count == 2, komponenten.enthaelt(r) else { continue }
                r.forEach { _ = komponenten.nimm($0) }
                extra.append(ItemSchritt(unit: ziel[z.kit], item: ItemInfo(name: ItemBuch.name(item), bild: item), status: .bauen(r[0], r[1])))
                frei[z.kit] -= 1
                break
            }
        }

        if !alle.contains(where: { senkung.items.contains($0.item.bild) }) {
            suche: for item in senkung.items {
                guard let r = ItemBuch.rezept(item), r.count == 2, komponenten.enthaelt(r) else { continue }
                for unit in senkung.units where StrategieBasis.basis.items[unit.bild]?.contains(item) == true {
                    if let k = ziel.firstIndex(where: { $0.bild == unit.bild }) { guard frei[k] > teile[k].count else { continue } }
                    if let t = lage.traeger.first(where: { $0.unit == unit.bild }), t.items.count + t.unbekannt >= 3 { continue }
                    extra.append(ItemSchritt(unit: unit, item: ItemInfo(name: ItemBuch.name(item), bild: item), status: .bauen(r[0], r[1])))
                    break suche
                }
            }
        }

        func schritt(_ z: Ziel) -> ItemSchritt { ItemSchritt(unit: ziel[z.kit], item: z.item, status: status[z.kit][z.platz]) }
        let schritte = alle.filter { status[$0.kit][$0.platz].jetzt }.map(schritt) + extra
        let naechstes = alle.first { if case .fehlt = status[$0.kit][$0.platz] { true } else { false } }.map(schritt)
        return ItemRat(kits: kits, status: status, schritte: schritte, naechstes: naechstes)
    }

    static func rat(comp: Comp, phaseIndex: Int, lage: ItemLage) -> ItemRat {
        let p = comp.phasen[min(max(0, phaseIndex), comp.phasen.count - 1)]
        let senkung = Senkung.passend(comp)
        let fehlt = Antiheal.imTeam(lage, comp, { senkung.contains(zaehlt($0)) }) == nil && !lage.lager.map(zaehlt).contains(where: senkung.contains)
        return rat(kits: p.halter ?? comp.items, reihenfolge: comp.itemplan?.reihenfolge ?? [], alternativen: comp.itemplan?.alternativen ?? [], lage: lage, antiheal: Antiheal.traeger(lage, comp) != nil, senkung: (fehlt ? senkung : [], p.board))
    }

    static func benenne(_ neu: [ItemTraeger], vorher: [Traeger], comp: Comp, phaseIndex: Int) -> [Traeger] {
        var out = neu.map { Traeger(unit: nil, items: $0.items, unbekannt: $0.unbekannt, balken: $0.balken, bankplatz: $0.bankplatz) }
        var alt = vorher.filter { $0.sicher }.sorted { $0.items.count > $1.items.count }
        for i in out.indices.sorted(by: { out[$0].items.count > out[$1].items.count }) {
            func passt(_ a: Traeger) -> Bool {
                guard !a.items.isEmpty else { return false }
                let fertige = a.items.filter { !istKomponente($0) }
                return out[i].items == a.items || (!fertige.isEmpty && out[i].items.enthaelt(fertige))
            }
            let gleich = alt.firstIndex { $0.items == out[i].items && hypot($0.balken.x - out[i].balken.x, $0.balken.y - out[i].balken.y) < 12 }
            guard let j = gleich ?? alt.firstIndex(where: passt) else { continue }
            out[i].unit = alt[j].unit
            out[i].sicher = true
            alt.remove(at: j)
        }

        let phase = comp.phasen[min(max(0, phaseIndex), comp.phasen.count - 1)]
        var plan: [Kit] = []
        for k in (phase.halter ?? []) + comp.items + (comp.itemplan?.alternativen.map { Kit(unit: $0.unit, items: $0.items) } ?? []) {
            plan.append(k)
        }
        while true {
            let vergeben = Set(out.compactMap(\.unit))
            var bester: (punkte: Int, i: Int, unit: String)?
            for i in out.indices where out[i].unit == nil {
                for k in plan where !vergeben.contains(k.unit.bild) {
                    var rest = k.items.map(\.bild)
                    let n = out[i].items.filter { rest.nimm(zaehlt($0)) }.count
                    if n > (bester?.punkte ?? 0) { bester = (n, i, k.unit.bild) }
                }
            }
            guard let b = bester else { return out }
            out[b.i].unit = b.unit
        }
    }

    static func bestaetige(_ lage: ItemLage, gefragt: [Traeger], namen: [BankPlatz?], bekannt: (String) -> String? = Bank.championKey) -> ItemLage {
        var l = lage
        for (g, n) in zip(gefragt, namen) {
            guard let n, n.sicher >= 60, let k = bekannt(n.unit),
                  let i = l.traeger.firstIndex(where: { !$0.sicher && $0.items == g.items && $0.balken == g.balken }) ?? l.traeger.firstIndex(where: { !$0.sicher && $0.items == g.items }) else { continue }
            for j in l.traeger.indices where j != i && !l.traeger[j].sicher && l.traeger[j].unit == k { l.traeger[j].unit = nil }
            l.traeger[i].unit = k
            l.traeger[i].sicher = true
        }
        return l
    }

    static func werkzeuge(_ lage: ItemLage, rat: ItemRat, comp: Comp, gekauft: Set<String>, _ s: Sprache) -> [WerkzeugTipp] {
        var tipps: [WerkzeugTipp] = []
        let carries = Set(comp.items.map(\.unit.bild))
        if let remover = ["da_consumable_goldenitemremover", "da_consumable_itemremover"].first(where: lage.lager.contains) {
            for (k, kit) in rat.kits.enumerated() where carries.contains(kit.unit.bild) && (gekauft.contains(kit.unit.bild) || lage.traeger.contains { $0.unit == kit.unit.bild }) {
                var je: [String: [String]] = [:]
                for (p, status) in rat.status[k].enumerated() {
                    if case .anderswo(let wer?) = status, wer != kit.unit.name { je[wer, default: []].append(kit.items[p].name) }
                }
                guard let (wer, items) = je.max(by: { ($0.value.count, $1.key) < ($1.value.count, $0.key) }) else { continue }
                let was = items.joined(separator: ", ")
                tipps.append(WerkzeugTipp(bild: remover, text: L("Auf \(wer), dann \(was) auf \(kit.unit.name). Brauchst du \(wer) nicht mehr, verkaufe die Unit.", "Use it on \(wer), then put \(was) on \(kit.unit.name). If you no longer need \(wer), sell the unit instead.", s)))
                break
            }
        }
        if lage.lager.contains("da_reforger") {
            let plan = Set((comp.items + comp.phasen.flatMap { $0.halter ?? [] }).flatMap(\.items).map(\.bild) + (comp.itemplan?.alternativen ?? []).flatMap(\.items).map(\.bild))
            for t in lage.traeger where t.sicher && t.unbekannt == 0 {
                let fertige = t.items.filter { !istKomponente($0) }
                guard let unit = t.unit, !fertige.isEmpty, fertige.allSatisfy({ !plan.contains(zaehlt($0)) && !ItemSperre.erlaubt(unit, zaehlt($0), comp) }) else { continue }
                let was = t.items.map(ItemBuch.name).joined(separator: ", ")
                tipps.append(WerkzeugTipp(bild: "da_reforger", text: L("Auf \(Daten.unitName(unit)): \(was) hilft deinem Plan nicht. Du bekommst dafür zufällig andere Items gleicher Art.", "Use it on \(Daten.unitName(unit)): \(was) does not help your plan. You get random other items of the same kind.", s)))
                break
            }
        }
        return tipps
    }

    static func zeilen(_ lage: ItemLage, rat: ItemRat, comp: Comp) -> [String] {
        func namen(_ i: [String]) -> String { i.map(ItemBuch.name).joined(separator: ", ") }
        var z: [String] = []
        let teile = lage.lager.filter { !istWerkzeug($0) }, geraete = lage.lager.filter(istWerkzeug)
        if !lage.traeger.isEmpty {
            z.append("Von der App gelesen, schon getragen: " + lage.traeger.map { t in
                let wer = t.unit.flatMap { Daten.unit(fuer: $0)?.name ?? $0 } ?? "andere Unit"
                return "\(wer)\(t.sicher || t.unit == nil ? "" : " (vermutet)")\(t.bankplatz.map { " auf Bankplatz \($0)" } ?? "") = \(namen(t.items))\(t.unbekannt > 0 ? " und \(t.unbekannt) weiteres" : "")"
            }.joined(separator: "; ") + ". Diese Items sind fertig, fordere sie nicht noch einmal.")
        }
        z.append("Von der App gelesen, Item-Bank: \(teile.isEmpty ? "leer" : namen(teile)).")
        z.append(Senkung.zeile(lage, comp))
        if let a = Antiheal.traeger(lage, comp) { z.append("Antiheal ist im Team: \(ItemBuch.name(a.item))\(a.unit.map { " auf \(Daten.unitName($0))" } ?? ""). Kein zweites Red Buff, Morellonomicon oder Sunfire Cape bauen.") }
        let vorne = lage.traeger.filter { $0.bankplatz == nil && $0.items.contains { zaehlt($0) == Stellung.gargoyle } }.compactMap(\.unit).map(Daten.unitName)
        if !vorne.isEmpty { z.append("Gargoyle Stoneplate trägt: \(vorne.joined(separator: ", ")). Positionierungsregel 8 beachten.") }
        if !geraete.isEmpty { z.append("Werkzeuge auf der Item-Bank: \(namen(geraete)).") }
        if !rat.schritte.isEmpty {
            z.append("Die App zeigt schon als nächste Bauschritte: \(rat.schritte.prefix(3).map { "\($0.item.name) auf \($0.unit.name)" }.joined(separator: "; ")).")
        } else if let n = rat.naechstes, case .fehlt(let f) = n.status {
            z.append("Laut Plan ist jetzt nichts baubar. Nächstes Item: \(n.item.name) auf \(n.unit.name), es fehlt \(namen(f)).")
        }
        return z
    }

    static func ueberholt(_ tipp: String, rat: ItemRat, lage: ItemLage) -> Bool {
        let t = tipp.lowercased()
        let genannt = ItemBuch.alle.filter { $0.art == .fertig && t.contains($0.name.lowercased()) }.map(\.bild)
        guard !genannt.isEmpty else { return false }
        let getragen = lage.traeger.flatMap(\.items).map(zaehlt)
        let offen = Set(zip(rat.kits, rat.status).flatMap { k, s in zip(k.items, s).filter { !$0.1.erledigt && $0.1 != .ersetzt }.map(\.0.bild) })
        return genannt.allSatisfy { getragen.contains($0) && !offen.contains($0) }
    }
}

struct ItemGedaechtnis {
    private(set) var lage = ItemLage()
    private var wartend: [ItemTraeger]?
    private var gelesen = false

    var bekannt: ItemLage? { gelesen ? lage : nil }

    var fraglich: [Traeger] {
        Array(lage.traeger.filter { t in
            !t.sicher && t.bankplatz == nil && wartend?.contains { $0.items == t.items && abs($0.balken.x - t.balken.x) < 4 && abs($0.balken.y - t.balken.y) < 4 } == true
        }.prefix(8))
    }

    private static func ruht(_ a: [ItemTraeger], _ b: [ItemTraeger]) -> Bool {
        a.count == b.count && zip(a, b).allSatisfy { $0.items == $1.items && abs($0.balken.x - $1.balken.x) < 4 && abs($0.balken.y - $1.balken.y) < 4 }
    }

    mutating func neu(_ s: ItemStand, comp: Comp, phaseIndex: Int) {
        guard s.imSpiel else { wartend = nil; return }
        gelesen = true
        lage.lager = s.lager
        guard !s.kampf else { wartend = nil; return }
        func summe(_ t: [ItemTraeger]) -> Int { t.reduce(0) { $0 + $1.anzahl } }
        let bisher = lage.traeger.reduce(0) { $0 + $1.items.count + $1.unbekannt }
        let mehr = summe(s.traeger) >= bisher
        let bestaetigt = s.balken >= 3 && wartend.map { Self.ruht($0, s.traeger) } == true
        wartend = s.traeger
        guard mehr || bestaetigt else { return }
        lage.traeger = ItemPlaner.benenne(s.traeger, vorher: lage.traeger, comp: comp, phaseIndex: phaseIndex)
    }

    mutating func benannt(_ gefragt: [Traeger], _ namen: [BankPlatz?]) {
        lage = ItemPlaner.bestaetige(lage, gefragt: gefragt, namen: namen)
    }
}
