import SwiftUI

struct ZweiText: Codable, Hashable {
    let de, en: String
    func fuer(_ s: Sprache) -> String { s == .en ? en : de }
}

struct AugmentInfo: Codable, Hashable {
    let key, name: String
    let stufe: Int
    let rang: [String: String]
    let art: String
    let richtung, meiden: String?
    let comps: [String]
    let braucht: ZweiText?
    let schlecht: Bool
    let text: ZweiText

    func rang(fuer r: Runde?) -> String? { r.flatMap { rang[$0.text] } ?? rang["All"] }
}

struct Eroeffnung: Codable, Hashable {
    let units: [String]
    let halter: [String: [String]]
    let comps: [String]
    let stufe: String
}

struct CompKurz: Codable, Hashable {
    let titel, stufe, stil: String
    let board: [String]
}

struct UnitKurz: Codable, Hashable {
    let name: String
    let kosten: Int
}

struct StrategieBasis: Codable {
    let patch: String
    let augments: [AugmentInfo]
    let openers: [Eroeffnung]
    let comps: [String: CompKurz]
    let items: [String: [String]]
    let units: [String: UnitKurz]

    static let basis: StrategieBasis = (try? JSONDecoder().decode(StrategieBasis.self, from: Data(contentsOf: Daten.ordner.appending(path: "strategie.json"))))
        ?? StrategieBasis(patch: "", augments: [], openers: [], comps: [:], items: [:], units: [:])

    static let nachName = Dictionary(basis.units.map { (champKey($0.value.name), $0.key) }) { min($0, $1) }

    func stil(_ c: Comp) -> String {
        if let q = c.quelle, let k = comps[q] { return k.stil }
        return c.stil.lowercased().contains("reroll") ? "reroll" : c.stil.contains("9") ? "fast9" : "fast8"
    }

    static func stilName(_ s: String) -> String { s == "reroll" ? "Reroll" : s == "fast9" ? "Fast 9" : "Fast 8" }
}

extension Daten {
    static func unitName(_ key: String) -> String { unit(fuer: key)?.name ?? StrategieBasis.basis.units[key]?.name ?? key }

    static func unitOderStart(_ key: String) -> UnitInfo? {
        if let u = unit(fuer: key) { return u }
        let k = StrategieBasis.basis.units[key] == nil ? StrategieBasis.nachName[champKey(key)] ?? champKey(key) : key
        return StrategieBasis.basis.units[k].map { UnitInfo(name: $0.name, bild: k, kosten: $0.kosten) }
    }
}

struct AugmentKarte: Hashable {
    let info: AugmentInfo
    let x: Double
}

enum AugmentLeser {
    static let feld = CGRect(x: 0.1, y: 0.18, width: 0.8, height: 0.56)

    private struct Eintrag {
        let stamm: String
        let zahl: Int
        let info: AugmentInfo
    }

    private static let verzeichnis: [Eintrag] = StrategieBasis.basis.augments.map { a in
        let t = teile(a.name)
        return Eintrag(stamm: t.stamm, zahl: t.zahl, info: a)
    }

    static func istRunde(_ r: Runde?) -> Bool { r.map { ["2-1", "3-2", "4-2"].contains($0.text) } ?? false }

    static func teile(_ text: String) -> (stamm: String, zahl: Int) {
        var t = text.trimmingCharacters(in: .whitespaces), zahl = 0
        if let m = t.firstMatch(of: /\s+([iIl1|!]{1,3})$/) {
            zahl = m.1.count
            t = String(t[..<m.range.lowerBound])
        }
        let stamm = t.replacingOccurrences(of: "+", with: " plus ").lowercased().filter { $0.isLetter || $0.isNumber }
        return (stamm, zahl == 1 ? 0 : zahl)
    }

    static func abstand(_ a: String, _ b: String, max: Int) -> Int {
        let a = Array(a), b = Array(b)
        if abs(a.count - b.count) > max { return max + 1 }
        var vor = Array(0...b.count)
        for i in 0..<a.count {
            var neu = [i + 1]
            for j in 0..<b.count { neu.append(Swift.min(neu[j] + 1, vor[j + 1] + 1, vor[j] + (a[i] == b[j] ? 0 : 1))) }
            vor = neu
        }
        return vor[b.count]
    }

    private static func finde(_ text: String) -> [AugmentInfo] {
        let t = teile(text)
        guard t.stamm.count >= 3 else { return [] }
        let passend = verzeichnis.filter { $0.zahl == t.zahl }
        let genau = passend.filter { $0.stamm == t.stamm }
        if !genau.isEmpty { return genau.map(\.info) }
        let grenze = t.stamm.count / 8
        guard grenze > 0 else { return [] }
        let nah = passend.map { ($0, abstand(t.stamm, $0.stamm, max: grenze)) }.filter { $0.1 <= grenze }
        guard let klein = nah.map(\.1).min() else { return [] }
        let beste = nah.filter { $0.1 == klein }.map(\.0)
        return Set(beste.map(\.stamm)).count == 1 ? beste.map(\.info) : []
    }

    static func lies(_ zeilen: [HudZeile]) -> [AugmentKarte] {
        let orte = zeilen.compactMap { z in z.x.flatMap { x in z.y.map { (text: z.text, x: x, y: $0) } } }
        var funde: [(infos: [AugmentInfo], x: Double, laenge: Int)] = []
        for z in orte {
            let darunter = orte.filter { $0.y > z.y && $0.y - z.y < 0.12 && abs($0.x - z.x) < 0.07 }.min { $0.y < $1.y }
            for text in (darunter.map { ["\(z.text) \($0.text)"] } ?? []) + [z.text] {
                let infos = finde(text)
                if infos.isEmpty { continue }
                funde.append((infos, feld.minX + feld.width * z.x, text.count))
                break
            }
        }
        var karten: [(infos: [AugmentInfo], x: Double)] = []
        for f in funde.sorted(by: { $0.laenge > $1.laenge }) where karten.allSatisfy({ abs($0.x - f.x) > 0.12 }) { karten.append((f.infos, f.x)) }
        guard (2...4).contains(karten.count) else { return [] }
        let klar = karten.filter { Set($0.infos.map(\.stufe)).count == 1 }.map { $0.infos[0].stufe }
        let stufe = Dictionary(grouping: klar) { $0 }.max { ($0.value.count, -$0.key) < ($1.value.count, -$1.key) }?.key
        return karten.sorted { $0.x < $1.x }.map { k in AugmentKarte(info: k.infos.first { $0.stufe == stufe } ?? k.infos[0], x: k.x) }
    }
}

struct GewaehltesAugment: Hashable {
    let runde: String
    let info: AugmentInfo
    let sicher: Bool
}

struct AugmentUrteil: Hashable {
    let karte: AugmentKarte
    let punkte: Double
    let rang: String?
    let comp: Int?
    let ausserhalb: String?

    func grund(_ comps: [Comp], _ s: Sprache) -> String {
        let a = karte.info
        if a.schlecht { return a.text.fuer(s) }
        let ziel = comp.map { "→ " + comps[$0].fuer(s).name } ?? ausserhalb.map { "→ " + $0 } ?? a.richtung.map { "→ " + StrategieBasis.stilName($0) }
        let text = a.text.fuer(s)
        let satz = a.braucht.map { L("Nur mit: ", "Only with: ", s) + $0.fuer(s) } ?? (text.hasSuffix(".") ? String(text.dropLast()) : text)
        return [ziel, satz].compactMap { $0 }.joined(separator: ". ")
    }
}

enum AugmentPlaner {
    private static func wert(_ rang: String?) -> Double { ["S": 4, "A": 3, "B": 2, "C": 1][rang ?? ""] ?? 1.5 }

    static func zug(_ a: AugmentInfo, _ c: Comp) -> Double {
        let stil = StrategieBasis.basis.stil(c)
        var z = c.quelle.map(a.comps.contains) == true ? 2.5 : 0
        if a.richtung == stil { z += 1.5 }
        if a.meiden == stil { z -= 2.5 }
        if a.richtung == "reroll", stil != "reroll" { z -= 1.5 }
        return z
    }

    private static func starke(_ wahl: [Int], _ comps: [Comp]) -> [Int] {
        let stark = wahl.filter { i in comps[i].quelle.flatMap { StrategieBasis.basis.comps[$0] }.map { ["S", "A"].contains($0.stufe) } ?? true }
        return stark.isEmpty ? wahl : stark
    }

    static func ziel(_ a: AugmentInfo, _ comps: [Comp], _ passung: [StartPassung], aktuell: Int) -> Int? {
        let b = StrategieBasis.basis
        let genannt = comps.indices.filter { i in comps[i].quelle.map(a.comps.contains) == true && a.meiden != b.stil(comps[i]) }
        let wahl = starke(genannt.isEmpty ? comps.indices.filter { a.richtung != nil && b.stil(comps[$0]) == a.richtung } : genannt, comps)
        if passung.isEmpty, wahl.contains(aktuell) { return aktuell }
        func punkte(_ i: Int) -> Double { passung.first { $0.comp == i }?.punkte ?? 0 }
        return wahl.max { x, y in (punkte(x), x == aktuell ? 1 : 0, -x) < (punkte(y), y == aktuell ? 1 : 0, -y) }
    }

    static func bewerte(_ karten: [AugmentKarte], runde: Runde?, comps: [Comp], passung: [StartPassung], aktuell: Int, fest: Bool) -> [AugmentUrteil] {
        let b = StrategieBasis.basis
        let ziele = fest || passung.isEmpty ? [aktuell] : passung.prefix(2).filter { $0.zeichen > 0 }.map(\.comp)
        return karten.map { k in
            let a = k.info, rang = a.rang(fuer: runde)
            let zug = ziele.map { Self.zug(a, comps[$0]) }.max() ?? 0
            let comp = ziel(a, comps, passung, aktuell: aktuell)
            let fremd = a.comps.first { s in b.comps[s] != nil && comps.allSatisfy { $0.quelle != s } }
            return AugmentUrteil(karte: k, punkte: a.schlecht ? -5 : wert(rang) + zug * 0.6, rang: rang, comp: comp, ausserhalb: comp == nil ? fremd.flatMap { b.comps[$0]?.titel } : nil)
        }.sorted { ($0.punkte, -$0.karte.x) > ($1.punkte, -$1.karte.x) }
    }

    static func folge(_ genommen: [GewaehltesAugment], _ comps: [Comp], _ passung: [StartPassung], aktuell: Int) -> Int? {
        guard let letztes = genommen.last, letztes.sicher else { return nil }
        let a = letztes.info, stil = StrategieBasis.basis.stil(comps[aktuell])
        guard a.meiden == stil || (a.richtung == "reroll" && stil != "reroll") else { return nil }
        return ziel(a, comps, passung, aktuell: aktuell).flatMap { $0 == aktuell ? nil : $0 }
    }

    static func gesperrt(_ genommen: [GewaehltesAugment], _ comps: [Comp], aktuell: Int) -> [Int] {
        comps.indices.filter { i in i != aktuell && genommen.contains { $0.sicher && zug($0.info, comps[i]) < 0 && zug($0.info, comps[aktuell]) >= 0 } }
    }

    static func ausweg(_ genommen: [GewaehltesAugment], _ comps: [Comp], aktuell: Int, dazu: [Int] = []) -> Int {
        let standard = min(comps[aktuell].pivotZu, comps.count - 1), zu = gesperrt(genommen, comps, aktuell: aktuell) + dazu
        guard zu.contains(standard) else { return standard }
        func punkte(_ i: Int) -> Double { genommen.reduce(0) { $0 + zug($1.info, comps[i]) } }
        return starke(comps.indices.filter { $0 != aktuell && !zu.contains($0) }, comps).max { (punkte($0), -$0) < (punkte($1), -$1) } ?? standard
    }

    static func ohneWiderspruch(_ rat: LiveRat, _ genommen: [GewaehltesAugment], _ comps: [Comp], aktuell: Int, runde: Runde?, _ s: Sprache) -> LiveRat {
        guard rat.pivot.empfohlen, let ziel = rat.pivotCompIndex, (runde?.stage ?? 0) < 5, gesperrt(genommen, comps, aktuell: aktuell).contains(ziel),
              let a = genommen.last(where: { $0.sicher && zug($0.info, comps[ziel]) < 0 })?.info else { return rat }
        var r = rat
        r.aktion = .halten
        r.pivot = PivotHinweis(empfohlen: false, comp: nil, grund: "")
        r.pivotCompIndex = nil
        r.ablauf = []
        r.schritt = L("Bleib bei deiner Comp", "Stay on your comp", s)
        r.empfehlung = L("\(a.name) passt nicht zu \(comps[ziel].name). \(a.text.de)", "\(a.name) does not fit \(comps[ziel].fuer(.en).name). \(a.text.en)", s)
        return r
    }

    static func schritt(_ angebot: [AugmentUrteil], _ s: Sprache) -> String? {
        guard let beste = angebot.first else { return nil }
        return beste.punkte >= 1.5 ? L("Nimm ", "Take ", s) + beste.karte.info.name : L("Augments neu rollen", "Reroll the augments", s)
    }

    static func zeilen(_ genommen: [GewaehltesAugment], _ angebot: [AugmentUrteil], comp: Comp, comps: [Comp]) -> [String] {
        let b = StrategieBasis.basis
        var z = genommen.map { g -> String in
            let a = g.info
            var teile = ["AUGMENT \(g.runde)\(g.sicher ? "" : " (vermutet)"): \(a.name). \(a.text.de)"]
            if let r = a.richtung { teile.append("Verlangt \(StrategieBasis.stilName(r)).") }
            if let m = a.meiden { teile.append("Schadet \(StrategieBasis.stilName(m)).") }
            let ziele = a.comps.filter { b.comps[$0] != nil }.prefix(3).map { s -> String in
                if let c = comps.first(where: { $0.quelle == s }) { return c.name }
                return "\(b.comps[s]!.titel) (\(b.comps[s]!.board.prefix(8).joined(separator: ", ")))"
            }
            if !ziele.isEmpty { teile.append("Führt zu: \(ziele.joined(separator: "; ")).") }
            if zug(a, comp) < 0 { teile.append("Widerspruch zur gewählten Comp (\(comp.name)).") }
            return teile.joined(separator: " ")
        }
        if let i = comps.firstIndex(of: comp) {
            let zu = gesperrt(genommen, comps, aktuell: i)
            if !zu.isEmpty { z.append("Kein PIVOT zu \(zu.map { comps[$0].name }.joined(separator: ", ")): Das genommene Augment schadet dort.") }
        }
        if !angebot.isEmpty {
            z.append("AUGMENT-WAHL offen, Urteil der App, bestes zuerst: " + angebot.map { "\($0.karte.info.name) (\($0.rang ?? "ohne Rang"), \($0.grund(comps, .de)))" }.joined(separator: " | ") + ". Der schritt ist \"\(schritt(angebot, .de)!)\".")
        }
        return z
    }
}

struct AugmentGedaechtnis: Equatable {
    private(set) var genommen: [GewaehltesAugment] = []
    private(set) var angebot: [AugmentKarte] = []
    private var letzte: [AugmentKarte] = []
    private var runde: String?
    private var geklickt: Double?
    private var leer = 0

    mutating func klick(x: Double, y: Double) {
        guard y > 0.15, y < 0.74, let k = angebot.min(by: { abs($0.x - x) < abs($1.x - x) }), abs(k.x - x) < 0.12 else { return }
        geklickt = x
    }

    mutating func neu(_ r: Runde, _ karten: [AugmentKarte], beste: ([AugmentKarte]) -> AugmentInfo?) -> Bool {
        if !karten.isEmpty {
            leer = 0
            let gleich = angebot.map(\.info.key) == karten.map(\.info.key)
            if !gleich { geklickt = nil }
            runde = r.text
            genommen.removeAll { $0.runde == r.text }
            angebot = karten
            letzte = karten
            return !gleich
        }
        guard !angebot.isEmpty, let runde else { return false }
        leer += 1
        if leer < 2 { return false }
        let getroffen = geklickt.flatMap { x in angebot.min { abs($0.x - x) < abs($1.x - x) }?.info }
        if let info = getroffen ?? beste(angebot) { genommen.append(GewaehltesAugment(runde: runde, info: info, sicher: getroffen != nil)) }
        angebot = []
        geklickt = nil
        leer = 0
        return true
    }

    mutating func weiter() -> Bool {
        guard !letzte.isEmpty, let i = genommen.firstIndex(where: { $0.runde == runde }) else { return false }
        let j = letzte.firstIndex { $0.info.key == genommen[i].info.key } ?? -1
        genommen[i] = GewaehltesAugment(runde: genommen[i].runde, info: letzte[(j + 1) % letzte.count].info, sicher: true)
        return true
    }
}

struct EroeffnungsRat: Hashable {
    let board: Eroeffnung
    let da, fehlt: [String]
    let comps: [Int]
}

enum EroeffnungsPlaner {
    private static func ziele(_ o: Eroeffnung, _ comps: [Comp]) -> [Int] { comps.indices.filter { comps[$0].quelle.map(o.comps.contains) == true } }

    private static func punkte(_ o: Eroeffnung, _ comps: [Comp], _ gekauft: Set<String>, _ shop: [String], _ komponenten: [String]) -> Double {
        let baubar = o.halter.values.flatMap { $0 }.filter { i in ItemBuch.rezept(i).map { $0.count == 2 && komponenten.enthaelt($0) } ?? false }.count
        let da = Double(o.units.filter(gekauft.contains).count) * 2
        let kaufbar = Double(o.units.filter { !gekauft.contains($0) && shop.contains($0) }.count) * 0.8
        let stufen: [String: Double] = ["S": 0.6, "A": 0.4, "B": 0.2]
        let stufe: Double = stufen[o.stufe] ?? 0
        let ausItems = Double(min(2, baubar)) * 0.7
        let imPlan: Double = ziele(o, comps).isEmpty ? 0 : 0.5
        return da + kaufbar + ausItems + stufe + imPlan
    }

    static func finde(_ comps: [Comp], gekauft: Set<String>, shop: [String], komponenten: [String]) -> EroeffnungsRat? {
        var beste: (Double, Eroeffnung)?
        for o in StrategieBasis.basis.openers where o.units.contains(where: gekauft.contains) && o.units.filter({ gekauft.contains($0) || shop.contains($0) }).count >= 2 {
            let p = punkte(o, comps, gekauft, shop, komponenten)
            if p > beste?.0 ?? -1 { beste = (p, o) }
        }
        return beste.map { b in EroeffnungsRat(board: b.1, da: b.1.units.filter(gekauft.contains), fehlt: b.1.units.filter { !gekauft.contains($0) }, comps: ziele(b.1, comps)) }
    }

    static func zeile(_ r: EroeffnungsRat, _ comps: [Comp]) -> String {
        func liste(_ u: [String]) -> String { u.isEmpty ? "nichts" : u.map(Daten.unitName).joined(separator: ", ") }
        let halter = r.board.halter.sorted { $0.key < $1.key }.map { "\(Daten.unitName($0.key)) trägt \($0.value.map(ItemBuch.name).joined(separator: ", "))" }
        return "ERÖFFNUNG, die am besten passt: \(liste(r.board.units)). Vorhanden: \(liste(r.da)). Es fehlt: \(liste(r.fehlt))."
            + (halter.isEmpty ? "" : " \(halter.joined(separator: "; ")).")
            + (r.comps.isEmpty ? "" : " Führt zu \(r.comps.map { comps[$0].name }.joined(separator: ", ")).")
    }
}

enum ItemSperre {
    static func erlaubt(_ unit: String, _ item: String, _ comp: Comp) -> Bool {
        let b = StrategieBasis.basis
        guard let liste = b.items[unit], !liste.contains(item) else { return true }
        let kits = comp.items + comp.phasen.flatMap { $0.halter ?? [] }
        if kits.contains(where: { $0.unit.bild == unit && $0.items.contains { $0.bild == item } }) { return true }
        if (comp.itemplan?.alternativen ?? []).contains(where: { $0.unit.bild == unit && $0.items.contains { $0.bild == item } }) { return true }
        return b.openers.contains { $0.halter[unit]?.contains(item) == true }
    }

    static func orte(_ text: String, _ namen: [(name: String, was: String)]) -> [(was: String, ort: Range<String.Index>)] {
        namen.flatMap { n -> [(was: String, ort: Range<String.Index>)] in
            var aus: [(was: String, ort: Range<String.Index>)] = [], ab = text.startIndex
            while let r = text.range(of: n.name, options: .caseInsensitive, range: ab..<text.endIndex) {
                let davor = r.lowerBound == text.startIndex ? " " : text[text.index(before: r.lowerBound)]
                let danach = r.upperBound == text.endIndex ? " " : text[r.upperBound]
                if !davor.isLetter, !davor.isNumber, !danach.isLetter, !danach.isNumber { aus.append((n.was, r)) }
                ab = r.upperBound
            }
            return aus
        }
    }

    private static let itemNamen = ItemBuch.alle.filter { $0.art == .fertig }.map { (name: $0.name, was: $0.bild) }

    private static let verneint = try! NSRegularExpression(pattern: #"\b(kein\w*|nicht|statt\w*|reicht|no|not|don't|never|instead|skip|enough|without|ohne)\b"#, options: .caseInsensitive)

    private static func zuViel(_ item: String, _ satz: Substring, _ lage: ItemLage?, _ comp: Comp) -> Bool {
        guard let lage, Antiheal.ist(item), Antiheal.da(lage, comp) else { return false }
        let vorhanden = (lage.traeger.flatMap(\.items) + lage.lager).contains { (ItemBuch.nach[$0]?.zaehltAls ?? $0) == item }
        let s = String(satz)
        return !vorhanden && verneint.firstMatch(in: s, range: NSRange(s.startIndex..., in: s)) == nil
    }

    static func verstoss(_ text: String?, _ comp: Comp, _ lage: ItemLage? = nil) -> (unit: String, item: String)? {
        guard let text, !text.isEmpty else { return nil }
        let ende: Set<Character> = [".", ";", "!"]
        let units = orte(text, StrategieBasis.basis.items.keys.map { (name: Daten.unitName($0), was: $0) }).sorted { $0.ort.lowerBound < $1.ort.lowerBound }
        for i in orte(text, itemNamen) {
            let satz = text[i.ort.upperBound...].firstIndex(where: ende.contains) ?? text.endIndex
            let danach = units.first { $0.ort.lowerBound >= i.ort.upperBound && $0.ort.lowerBound < satz }
            let davor = units.last { $0.ort.upperBound <= i.ort.lowerBound && !text[$0.ort.upperBound..<i.ort.lowerBound].contains(where: ende.contains) }
            let anfang = text[..<i.ort.lowerBound].lastIndex(where: ende.contains).map(text.index(after:)) ?? text.startIndex
            if zuViel(i.was, text[anfang..<satz], lage, comp) { return ((danach ?? davor)?.was ?? "", i.was) }
            if let t = danach ?? davor, !erlaubt(t.was, ItemBuch.nach[i.was]?.zaehltAls ?? i.was, comp) { return (t.was, i.was) }
        }
        return nil
    }

    private static func ersatz(_ unit: String, _ comp: Comp, _ lage: ItemLage?, _ s: Sprache) -> String? {
        guard let lage else { return nil }
        let teile = lage.lager.filter { ItemBuch.nach[$0]?.art == .komponente }
        for item in StrategieBasis.basis.items[unit] ?? [] {
            if Antiheal.ist(item), Antiheal.da(lage, comp) { continue }
            if lage.traeger.contains(where: { t in t.unit == unit && (t.items.contains { ItemBuch.nach[$0]?.zaehltAls == item } || t.items.count + t.unbekannt >= 3) }) { continue }
            guard let r = ItemBuch.rezept(item), r.count == 2, teile.enthaelt(r) else { continue }
            let namen = r.map(ItemBuch.name).joined(separator: ", ")
            return L("\(ItemBuch.name(item)) auf \(Daten.unitName(unit)): \(namen).", "\(ItemBuch.name(item)) on \(Daten.unitName(unit)): \(namen).", s)
        }
        return nil
    }

    static func saeubere(_ rat: LiveRat, _ comp: Comp, _ lage: ItemLage?, _ s: Sprache) -> LiveRat {
        var r = rat
        if let v = verstoss(rat.itemsTipp, comp, lage) { r.itemsTipp = ersatz(v.unit, comp, lage, s) }
        r.aufstellung = Stellung.richte(r.aufstellung, lage)
        if let v = verstoss(rat.empfehlung, comp, lage) {
            var saetze: [String] = [], satz = ""
            for (i, z) in rat.empfehlung.enumerated() {
                satz.append(z)
                let naechstes = rat.empfehlung.dropFirst(i + 1).first
                if ".!;".contains(z), naechstes == nil || naechstes == " " { saetze.append(satz); satz = "" }
            }
            saetze.append(satz)
            let rest = saetze.filter { verstoss($0, comp, lage) == nil }.map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.joined(separator: " ")
            r.empfehlung = rest.isEmpty ? ersatz(v.unit, comp, lage, s) ?? L("Behalte die Komponenten für die Items aus dem Plan.", "Keep the components for the items in your plan.", s) : rest
        }
        if verstoss(rat.schritt, comp, lage) != nil { r.schritt = nil }
        return r
    }

    static func block(_ comps: [Comp]) -> String {
        let b = StrategieBasis.basis
        var gesehen = Set<String>()
        let units = comps.flatMap { c in (c.board + c.phasen.flatMap(\.board)).map(\.bild) }
            + b.openers.filter { "SAB".contains($0.stufe) }.flatMap { $0.halter.keys.sorted() }
        return units.filter { b.items[$0] != nil && gesehen.insert($0).inserted }
            .map { "- \(Daten.unitName($0)): \(b.items[$0]!.prefix(7).map(ItemBuch.name).joined(separator: ", "))" }.joined(separator: "\n")
            + Freischalt.block(comps.flatMap { $0.board + $0.phasen.flatMap(\.board) }.map(\.bild), patch: Daten.plan.patch)
    }
}

struct AugmentPunkt: View {
    let wahl: [AugmentUrteil]
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    var body: some View {
        Punkt(symbol: "star.fill", titel: "Augment", farbe: stil.violett, f: f) {
            VStack(alignment: .leading, spacing: 4 * f) {
                ForEach(Array(wahl.enumerated()), id: \.element) { i, u in
                    zeile(u, nehmen: i == 0 && u.punkte >= 1.5, weg: u.punkte < 1.5)
                        .fixedSize(horizontal: false, vertical: true).modifier(Lesbar(stil: stil))
                }
            }
        }
    }

    private func zeile(_ u: AugmentUrteil, nehmen: Bool, weg: Bool) -> Text {
        let rat = nehmen ? L("Nehmen: ", "Take: ", sprache) : weg ? L("Neu rollen: ", "Reroll: ", sprache) : ""
        let name = u.karte.info.name + (u.rang.map { " (\($0))" } ?? "") + "  "
        return Text(rat).font(.system(size: 14.5 * f, weight: .bold)).foregroundStyle(stil.schrift(nehmen ? stil.gruen : stil.rot))
            + Text(name).font(.system(size: 14.5 * f, weight: .bold))
            + Text(u.grund(Daten.plan.comps, sprache)).font(.system(size: 13 * f)).foregroundStyle(stil.zweit)
    }
}

struct EroeffnungsPunkt: View {
    let rat: EroeffnungsRat
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    var body: some View {
        Punkt(symbol: "bolt.fill", titel: L("Startboard", "Opening board", sprache), farbe: stil.gruen, f: f) {
            FlowLayout(spacing: 12 * f, lineSpacing: 6 * f) {
                ForEach(rat.board.units.compactMap(Daten.unitOderStart), id: \.self) { u in
                    UnitMarke(unit: u, zusatz: zusatz(u), f: f).opacity(rat.da.contains(u.bild) ? 0.65 : 1)
                }
            }
        }
    }

    private func zusatz(_ u: UnitInfo) -> String {
        if rat.da.contains(u.bild) { return L("Hast du", "You have it", sprache) }
        if let h = rat.board.halter[u.bild] { return h.prefix(2).map(ItemBuch.name).joined(separator: ", ") }
        return "\(u.kosten) \(L("Gold", "gold", sprache))"
    }
}
