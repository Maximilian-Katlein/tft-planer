import SwiftUI

struct UnitInfo: Codable, Hashable { let name, bild: String; let kosten: Int }
struct ItemInfo: Codable, Hashable { let name, bild: String }
struct Kit: Codable, Hashable { let unit: UnitInfo; let items: [ItemInfo] }
struct Phase: Codable, Hashable { let ab, aktion, kurz, ziel: String; let board: [UnitInfo] }
struct Comp: Codable, Hashable {
    let name, stil, start, pivot, pivotKurz, schnitt, code: String
    let pivotZu: Int
    let board: [UnitInfo]; let items: [Kit]; let phasen: [Phase]
}
struct Plan: Codable { let patch, stand: String; let comps: [Comp] }

struct Runde: Comparable, Hashable {
    let stage, round: Int
    var text: String { "\(stage)-\(round)" }
    static func < (a: Runde, b: Runde) -> Bool { (a.stage, a.round) < (b.stage, b.round) }

    static func lesen(_ text: String) -> Runde? {
        guard let m = text.firstMatch(of: /(?:^|[^0-9])([1-9])\s?[-–—]\s?([1-7])0?(?:$|[^0-9])/),
              let s = Int(m.1), let r = Int(m.2) else { return nil }
        return Runde(stage: s, round: r)
    }
}

extension Comp {
    func index(fuer runde: Runde) -> Int {
        phasen.lastIndex { Runde.lesen($0.ab)! <= runde } ?? 0
    }

    func alleUnits(ab phaseIndex: Int) -> [UnitInfo] {
        var gesehen = Set<String>()
        var erg: [UnitInfo] = []
        let quellen = (phasen.indices.contains(phaseIndex) ? phasen[phaseIndex].board : []) + board + phasen.flatMap(\.board)
        for u in quellen where gesehen.insert(u.bild).inserted {
            erg.append(u)
        }
        return erg
    }
}

struct Bestaetigung {
    private var kandidat: Runde?
    mutating func neu(_ r: Runde?) -> Runde? {
        guard let r else { return nil }
        defer { kandidat = r }
        return r == kandidat ? r : nil
    }
}

enum CoachModell: String, CaseIterable, Identifiable {
    case sonnet
    case haiku
    var id: String { rawValue }
    var titel: String {
        switch self {
        case .sonnet: "Sonnet"
        case .haiku: "Haiku"
        }
    }
    var hinweis: String {
        switch self {
        case .sonnet: "Sonnet (~4s)"
        case .haiku: "Haiku (~3s)"
        }
    }
}

enum LiveAktion: String, Codable, Hashable {
    case kaufen = "KAUFEN"
    case rollen = "ROLLEN"
    case leveln = "LEVELN"
    case halten = "HALTEN"
    case pivot = "PIVOT"

    init(aus text: String) {
        switch text.trimmingCharacters(in: .whitespacesAndNewlines).uppercased() {
        case "KAUFEN", "BUY": self = .kaufen
        case "ROLLEN", "REROLL", "ROLL": self = .rollen
        case "LEVELN", "LEVEL", "LEVEL UP": self = .leveln
        case "PIVOT", "PIVOTEN", "WECHSELN": self = .pivot
        default: self = .halten
        }
    }

    var titel: String {
        switch self {
        case .kaufen: "Kaufen"
        case .rollen: "Rollen"
        case .leveln: "Leveln"
        case .halten: "Halten"
        case .pivot: "Pivot!"
        }
    }

    var farbe: Color {
        switch self {
        case .kaufen: Color(red: 0.10, green: 0.48, blue: 0.26)
        case .rollen: Color(red: 0.72, green: 0.29, blue: 0)
        case .leveln: Color(red: 0.11, green: 0.37, blue: 0.82)
        case .halten: Color(red: 0.27, green: 0.33, blue: 0.41)
        case .pivot: Color(red: 0.76, green: 0.14, blue: 0.22)
        }
    }
}

struct PivotHinweis: Codable, Hashable {
    let empfohlen: Bool
    let comp: String?
    let grund: String
}

struct LiveRat: Hashable {
    let aktion: LiveAktion
    let runde: String?
    let level: Int?
    let gold: Int?
    let hp: Int?
    let kaufen: [String]
    let empfehlung: String
    let itemsTipp: String?
    let boardTipp: String?
    let pivot: PivotHinweis
    let pivotCompIndex: Int?
    let dauerMs: Int?

    var standKurz: String? {
        var teile: [String] = []
        if let l = level { teile.append("Lv \(l)") }
        if let g = gold { teile.append("\(g)g") }
        if let h = hp { teile.append("\(h) HP") }
        return teile.isEmpty ? nil : teile.joined(separator: " · ")
    }

    var kaufUnits: [UnitInfo] {
        var gesehen = Set<String>()
        return kaufen.compactMap { name in
            guard let u = Daten.unit(fuer: name), gesehen.insert(u.bild).inserted else { return nil }
            return u
        }
    }

    var unzugeordneteKaeufe: [String] {
        kaufen.filter { Daten.unit(fuer: $0) == nil }
    }

    static func parsen(aus rohtext: String, comps: [Comp], dauerMs: Int? = nil) -> LiveRat? {
        guard let jsonText = extrahiereJsonObjekt(aus: rohtext),
              let data = jsonText.data(using: .utf8),
              let raw = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return nil
        }

        let aktionStr = (raw["aktion"] as? String) ?? "HALTEN"
        let aktion = LiveAktion(aus: aktionStr)
        let runde = (raw["runde"] as? String).flatMap { $0.isEmpty ? nil : $0 }
        let level = ganzzahl(raw["level"])
        let gold = ganzzahl(raw["gold"])
        let hp = ganzzahl(raw["hp"])
        let kaufen = (raw["kaufen"] as? [String])?.map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty } ?? []
        let empfehlung = ((raw["empfehlung"] as? String) ?? (raw["text"] as? String) ?? "")
            .trimmingCharacters(in: .whitespacesAndNewlines)
        guard !empfehlung.isEmpty else { return nil }
        let itemsTipp = (raw["items"] as? String).flatMap { s -> String? in
            let t = s.trimmingCharacters(in: .whitespacesAndNewlines)
            return t.isEmpty || t.lowercased() == "null" ? nil : t
        }
        let boardTipp = (raw["board"] as? String).flatMap { s -> String? in
            let t = s.trimmingCharacters(in: .whitespacesAndNewlines)
            return t.isEmpty || t.lowercased() == "null" ? nil : t
        }

        let pivotRaw = raw["pivot"] as? [String: Any]
        let pivotEmpfohlen = (pivotRaw?["empfohlen"] as? Bool) ?? (aktion == .pivot)
        let pivotCompName = (pivotRaw?["comp"] as? String).flatMap { s -> String? in
            let t = s.trimmingCharacters(in: .whitespacesAndNewlines)
            return t.isEmpty || t.lowercased() == "null" || t.lowercased() == "keine" ? nil : t
        }
        let pivotGrund = ((pivotRaw?["grund"] as? String) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let pivotIdx = pivotCompName.flatMap { findeCompIndex($0, in: comps) }

        return LiveRat(
            aktion: pivotEmpfohlen && aktion == .halten ? .pivot : aktion,
            runde: runde,
            level: level,
            gold: gold,
            hp: hp,
            kaufen: kaufen,
            empfehlung: empfehlung,
            itemsTipp: itemsTipp,
            boardTipp: boardTipp,
            pivot: PivotHinweis(empfohlen: pivotEmpfohlen, comp: pivotCompName, grund: pivotGrund),
            pivotCompIndex: pivotIdx,
            dauerMs: dauerMs
        )
    }

    private static func ganzzahl(_ wert: Any?) -> Int? {
        if let i = wert as? Int { return i }
        if let d = wert as? Double { return Int(d) }
        if let s = wert as? String { return Int(s.trimmingCharacters(in: .whitespacesAndNewlines)) }
        return nil
    }

    static func findeCompIndex(_ name: String, in comps: [Comp]) -> Int? {
        let norm = normalisiere(name)
        guard !norm.isEmpty else { return nil }
        if let exakt = comps.firstIndex(where: { normalisiere($0.name) == norm }) { return exakt }
        if let teil = comps.firstIndex(where: { normalisiere($0.name).contains(norm) || norm.contains(normalisiere($0.name)) }) { return teil }
        let woerter = norm.split(separator: " ").map(String.init).filter { $0.count >= 3 }
        var bester: (idx: Int, treffer: Int)?
        for (i, c) in comps.enumerated() {
            let cn = normalisiere(c.name)
            let t = woerter.filter { cn.contains($0) }.count
            if t > 0 && (bester == nil || t > bester!.treffer) { bester = (i, t) }
        }
        return bester?.idx
    }

    private static func extrahiereJsonObjekt(aus text: String) -> String? {
        let bereinigt = text
            .replacingOccurrences(of: "```json", with: "")
            .replacingOccurrences(of: "```", with: "")
            .trimmingCharacters(in: .whitespacesAndNewlines)
        guard let start = bereinigt.firstIndex(of: "{"),
              let ende = bereinigt.lastIndex(of: "}") else { return nil }
        guard start <= ende else { return nil }
        return String(bereinigt[start...ende])
    }
}

struct HudStand: Hashable {
    let level: Int?
    let gold: Int?
    let shopNamen: [String]

    var kurz: String? {
        var teile: [String] = []
        if let l = level { teile.append("Lv \(l)") }
        if let g = gold { teile.append("\(g)g") }
        return teile.isEmpty ? nil : teile.joined(separator: " · ")
    }
}

enum ShopAbgleich {
    static func erkenneHud(aus zeilen: [String]) -> HudStand {
        var level: Int?
        var gold: Int?
        var gesehen = Set<String>()
        var shop: [String] = []

        for z in zeilen {
            let sauber = z.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !sauber.isEmpty else { continue }

            if level == nil, let m = sauber.firstMatch(of: /(?i)(?:lvl?|level|stufe)\.?\s*([1-9]|10)(?:$|[^0-9])/),
               let l = Int(m.1) {
                level = l
            }

            if gold == nil, let m = sauber.firstMatch(of: /^([0-9]{1,3})g?$/),
               let g = Int(m.1), (0...250).contains(g) {
                // Reine Kosten-Ziffern 1..5 in Shop-Karten nicht als Gold werten, außer 0 oder >=6
                if g == 0 || g >= 6 {
                    gold = g
                }
            }

            if let u = Daten.unit(fuer: sauber), gesehen.insert(u.bild).inserted {
                shop.append(u.name)
            } else {
                // Manchmal liest OCR "Qiyana 2" in einer Zeile
                for u in Daten.alleUnits {
                    let normZeile = normalisiere(sauber)
                    let normUnit = normalisiere(u.name)
                    guard normUnit.count >= 3 else { continue }
                    if normZeile == normUnit || normZeile.hasPrefix(normUnit + " ") {
                        if gesehen.insert(u.bild).inserted { shop.append(u.name) }
                    }
                }
            }
        }
        return HudStand(level: level, gold: gold, shopNamen: shop)
    }

    static func treffer(im hud: HudStand, fuer comp: Comp, phaseIndex: Int) -> [UnitInfo] {
        let zielUnits = comp.alleUnits(ab: phaseIndex)
        let zielByKey = Dictionary(uniqueKeysWithValues: zielUnits.map { ($0.bild, $0) })
        let prioritaet = Set(comp.phasen.indices.contains(phaseIndex) ? comp.phasen[phaseIndex].board.map(\.bild) : [])
        var gesehen = Set<String>()
        var erg: [UnitInfo] = []
        for name in hud.shopNamen {
            guard let u = Daten.unit(fuer: name), let treffer = zielByKey[u.bild], gesehen.insert(treffer.bild).inserted else { continue }
            erg.append(treffer)
        }
        return erg.sorted { (prioritaet.contains($0.bild) ? 0 : 1) < (prioritaet.contains($1.bild) ? 0 : 1) }
    }
}

func normalisiere(_ text: String) -> String {
    text.lowercased()
        .replacingOccurrences(of: "'", with: "")
        .replacingOccurrences(of: "’", with: "")
        .replacingOccurrences(of: "-", with: " ")
        .replacingOccurrences(of: ".", with: "")
        .trimmingCharacters(in: .whitespacesAndNewlines)
}

enum Daten {
    static let ordner = Bundle.main.resourceURL!
    static let plan: Plan = try! JSONDecoder().decode(Plan.self, from: Data(contentsOf: ordner.appending(path: "comps.json")))
    static let alleUnits: [UnitInfo] = {
        var gesehen = Set<String>()
        var erg: [UnitInfo] = []
        for c in plan.comps {
            for u in c.board + c.phasen.flatMap(\.board) + c.items.map(\.unit) {
                if gesehen.insert(u.bild).inserted { erg.append(u) }
            }
        }
        return erg
    }()
    private static let unitByKey: [String: UnitInfo] = {
        var m: [String: UnitInfo] = [:]
        for u in alleUnits {
            m[u.bild] = u
            m[normalisiere(u.name)] = u
        }
        return m
    }()
    private static var cache: [String: NSImage] = [:]

    static func unit(fuer name: String) -> UnitInfo? {
        let norm = normalisiere(name)
        if let u = unitByKey[norm] { return u }
        let kompakt = norm.replacingOccurrences(of: " ", with: "")
        return unitByKey[kompakt]
    }

    static func bild(_ n: String) -> NSImage {
        if let b = cache[n] { return b }
        let b = NSImage(contentsOf: ordner.appending(path: "img/\(n).webp")) ?? NSImage()
        cache[n] = b
        return b
    }
}

func aktionsfarbe(_ a: String) -> Color {
    switch a {
    case "Rollen": Color(red: 0.72, green: 0.29, blue: 0)
    case "Sammeln": Color(red: 0.10, green: 0.48, blue: 0.26)
    default: Color(red: 0.11, green: 0.37, blue: 0.82)
    }
}

func kostenfarbe(_ k: Int) -> Color {
    switch k {
    case 1: Color(red: 0.54, green: 0.57, blue: 0.61)
    case 2: Color(red: 0.12, green: 0.64, blue: 0.35)
    case 3: Color(red: 0.17, green: 0.48, blue: 0.88)
    case 4: Color(red: 0.69, green: 0.23, blue: 0.84)
    default: Color(red: 0.88, green: 0.62, blue: 0.05)
    }
}
