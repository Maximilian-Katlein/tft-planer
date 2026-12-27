import SwiftUI

struct UnitInfo: Codable, Hashable { let name, bild: String; let kosten: Int }
struct ItemInfo: Codable, Hashable { let name, bild: String }
struct Kit: Codable, Hashable { let unit: UnitInfo; let items: [ItemInfo] }

struct HexPlatz: Codable, Hashable {
    let name: String
    let bild: String
    let kosten: Int
    let row: Int
    let col: Int
    let rolle: String
    let sterne: Int?
    let warnung: Bool?

    init(name: String, bild: String, kosten: Int, row: Int, col: Int, rolle: String, sterne: Int? = 2, warnung: Bool? = false) {
        self.name = name
        self.bild = bild
        self.kosten = kosten
        self.row = min(max(row, 0), 3)
        self.col = min(max(col, 0), 6)
        self.rolle = rolle
        self.sterne = sterne
        self.warnung = warnung
    }

    var rollenFarbe: Color {
        if warnung == true { return Color(red: 0.86, green: 0.16, blue: 0.24) }
        switch rolle.lowercased() {
        case "carry": return Color(red: 0.11, green: 0.50, blue: 0.92)
        case "tank": return Color(red: 0.88, green: 0.40, blue: 0.04)
        default: return Color(red: 0.11, green: 0.62, blue: 0.44)
        }
    }
}

struct Phase: Codable, Hashable {
    let ab, aktion, kurz, ziel: String
    let board: [UnitInfo]
    let aufstellung: [HexPlatz]?
}

struct Comp: Codable, Hashable {
    let name, stil, start, pivot, pivotKurz, schnitt, code: String
    let pivotZu: Int
    let board: [UnitInfo]
    let aufstellung: [HexPlatz]?
    let items: [Kit]
    let phasen: [Phase]
}

struct Plan: Codable { let patch, stand: String; let comps: [Comp] }

struct NormPunkt: Codable, Equatable, Hashable {
    var x: Double
    var y: Double
}

struct BoardTrapez: Codable, Equatable, Hashable {
    var topLeft: NormPunkt
    var topRight: NormPunkt
    var bottomLeft: NormPunkt
    var bottomRight: NormPunkt

    static let standard = BoardTrapez(
        topLeft: NormPunkt(x: 0.258, y: 0.475),
        topRight: NormPunkt(x: 0.722, y: 0.475),
        bottomLeft: NormPunkt(x: 0.205, y: 0.748),
        bottomRight: NormPunkt(x: 0.775, y: 0.748)
    )

    func punkt(u: Double, v: Double, in size: CGSize) -> CGPoint {
        let tx = topLeft.x + (topRight.x - topLeft.x) * u
        let ty = topLeft.y + (topRight.y - topLeft.y) * u
        let bx = bottomLeft.x + (bottomRight.x - bottomLeft.x) * u
        let by = bottomLeft.y + (bottomRight.y - bottomLeft.y) * u
        let x = tx + (bx - tx) * v
        let y = ty + (by - ty) * v
        return CGPoint(x: x * size.width, y: y * size.height)
    }

    func hexMitte(row: Int, col: Int, in size: CGSize) -> CGPoint {
        let shift = (row % 2 == 1) ? 0.5 : 0.0
        let u = (Double(col) + 0.5 + shift) / 7.5
        let v = (Double(row) + 0.5) / 4.0
        return punkt(u: u, v: v, in: size)
    }

    func hexPolygon(row: Int, col: Int, in size: CGSize, schrumpf: Double = 0.90) -> [CGPoint] {
        let shift = (row % 2 == 1) ? 0.5 : 0.0
        let uc = (Double(col) + 0.5 + shift) / 7.5
        let vc = (Double(row) + 0.5) / 4.0
        let rx = (0.5 / 7.5) * schrumpf
        let ry = (0.56 / 4.0) * schrumpf
        // Pointy-topped hexagon in UV space projected through perspective trapezoid
        let ecken: [(Double, Double)] = [
            (0, -ry),
            (rx, -ry * 0.5),
            (rx, ry * 0.5),
            (0, ry),
            (-rx, ry * 0.5),
            (-rx, -ry * 0.5)
        ]
        return ecken.map { du, dv in punkt(u: uc + du, v: vc + dv, in: size) }
    }
}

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

    func aktuelleAufstellung(phaseIndex: Int) -> [HexPlatz] {
        if phasen.indices.contains(phaseIndex), let p = phasen[phaseIndex].aufstellung, !p.isEmpty {
            return p
        }
        if let a = aufstellung, !a.isEmpty {
            return a
        }
        // Fallback if custom comps.json has no hex coords yet
        return (phasen.indices.contains(phaseIndex) ? phasen[phaseIndex].board : board).enumerated().map { idx, u in
            let isCarry = items.first?.unit.bild == u.bild
            let row = isCarry ? 3 : (idx < 5 ? 0 : 3)
            let col = isCarry ? 0 : (idx % 7)
            return HexPlatz(name: u.name, bild: u.bild, kosten: u.kosten, row: row, col: col, rolle: isCarry ? "carry" : "tank")
        }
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

enum Sprache: String, CaseIterable, Identifiable {
    case de
    case en
    var id: String { rawValue }
    var kurz: String { self == .de ? "DE" : "EN" }
    var nameLang: String { self == .de ? "Deutsch" : "English" }
}

func L(_ de: String, _ en: String, _ s: Sprache) -> String {
    s == .en ? en : de
}

func uebersetzeAktion(_ a: String, _ s: Sprache) -> String {
    guard s == .en else { return a }
    switch a {
    case "Rollen": return "Roll"
    case "Sammeln": return "Collect"
    case "Leveln": return "Level"
    default: return a
    }
}

enum AboAnbieter: String, CaseIterable, Identifiable {
    case claude
    case codex
    case gemini
    case api

    var id: String { rawValue }
    var titel: String {
        switch self {
        case .claude: "Claude Abo"
        case .codex: "ChatGPT Abo"
        case .gemini: "Gemini Abo"
        case .api: "API-Key"
        }
    }
    var kurz: String {
        switch self {
        case .claude: "Claude"
        case .codex: "ChatGPT"
        case .gemini: "Gemini"
        case .api: "API"
        }
    }
    var loginBefehl: String {
        switch self {
        case .claude: "claude login"
        case .codex: "codex login"
        case .gemini: "gemini"
        case .api: ""
        }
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

    var titel: String { titel(fuer: .de) }

    func titel(fuer s: Sprache) -> String {
        switch self {
        case .kaufen: L("Kaufen", "Buy", s)
        case .rollen: L("Rollen", "Roll", s)
        case .leveln: L("Leveln", "Level", s)
        case .halten: L("Halten", "Hold", s)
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
    let aufstellung: [HexPlatz]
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

        var aufstellung: [HexPlatz] = []
        if let arr = raw["aufstellung"] as? [[String: Any]] {
            for item in arr {
                let uName = ((item["unit"] as? String) ?? (item["name"] as? String) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
                guard !uName.isEmpty,
                      let row = ganzzahl(item["row"]),
                      let col = ganzzahl(item["col"]) else { continue }
                let uInfo = Daten.unit(fuer: uName)
                let rolle = (item["rolle"] as? String) ?? "support"
                let warn = (item["warnung"] as? Bool) ?? false
                aufstellung.append(HexPlatz(
                    name: uInfo?.name ?? uName,
                    bild: uInfo?.bild ?? normalisiere(uName).replacingOccurrences(of: " ", with: ""),
                    kosten: uInfo?.kosten ?? 1,
                    row: row,
                    col: col,
                    rolle: rolle,
                    sterne: 2,
                    warnung: warn
                ))
            }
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
            aufstellung: aufstellung,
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

    static func extrahiereJsonObjekt(aus text: String) -> String? {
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
                if g == 0 || g >= 6 {
                    gold = g
                }
            }

            if let u = Daten.unit(fuer: sauber), gesehen.insert(u.bild).inserted {
                shop.append(u.name)
            } else {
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
    static let benutzerOrdner: URL = {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        return base.appending(path: "TFT-Planer", directoryHint: .isDirectory)
    }()

    static var plan: Plan = ladePlan()
    static var alleUnits: [UnitInfo] = baueAlleUnits(aus: plan)
    private static var unitByKey: [String: UnitInfo] = baueIndex(aus: alleUnits)
    private static var cache: [String: NSImage] = [:]

    static var benutzerCompsPfad: URL { benutzerOrdner.appending(path: "comps.json") }
    static var benutzerImgOrdner: URL { benutzerOrdner.appending(path: "img", directoryHint: .isDirectory) }

    static func ladePlan() -> Plan {
        let fm = FileManager.default
        if fm.fileExists(atPath: benutzerCompsPfad.path),
           let data = try? Data(contentsOf: benutzerCompsPfad),
           let p = try? JSONDecoder().decode(Plan.self, from: data),
           !p.comps.isEmpty {
            return p
        }
        return try! JSONDecoder().decode(Plan.self, from: Data(contentsOf: ordner.appending(path: "comps.json")))
    }

    static func neuLaden() {
        plan = ladePlan()
        alleUnits = baueAlleUnits(aus: plan)
        unitByKey = baueIndex(aus: alleUnits)
        cache.removeAll()
    }

    static func speichereBenutzerPlan(_ neuerPlan: Plan) throws {
        guard !neuerPlan.comps.isEmpty else { throw CocoaError(.fileWriteUnknown) }
        let fm = FileManager.default
        try fm.createDirectory(at: benutzerOrdner, withIntermediateDirectories: true)
        if fm.fileExists(atPath: benutzerCompsPfad.path) {
            let backup = benutzerOrdner.appending(path: "comps.backup.json")
            try? fm.removeItem(at: backup)
            try? fm.copyItem(at: benutzerCompsPfad, to: backup)
        }
        let enc = JSONEncoder()
        enc.outputFormatting = [.prettyPrinted, .sortedKeys]
        let data = try enc.encode(neuerPlan)
        try data.write(to: benutzerCompsPfad, options: .atomic)
        neuLaden()
    }

    static func ladeChampionIds() -> [String: Int] {
        let url = ordner.appending(path: "champion_ids_set19.json")
        guard let data = try? Data(contentsOf: url),
              let raw = try? JSONDecoder().decode([String: Int].self, from: data) else { return [:] }
        var out: [String: Int] = [:]
        for (k, v) in raw {
            let clean = k.lowercased()
                .replacingOccurrences(of: #"^da_(19_)?"#, with: "", options: .regularExpression)
                .replacingOccurrences(of: #"19(_indie)?$"#, with: "", options: .regularExpression)
            out[clean] = v
        }
        return out
    }

    private static func baueAlleUnits(aus plan: Plan) -> [UnitInfo] {
        var gesehen = Set<String>()
        var erg: [UnitInfo] = []
        for c in plan.comps {
            for u in c.board + c.phasen.flatMap(\.board) + c.items.map(\.unit) {
                if gesehen.insert(u.bild).inserted { erg.append(u) }
            }
        }
        return erg
    }

    private static func baueIndex(aus units: [UnitInfo]) -> [String: UnitInfo] {
        var m: [String: UnitInfo] = [:]
        for u in units {
            m[u.bild] = u
            m[normalisiere(u.name)] = u
        }
        return m
    }

    static func unit(fuer name: String) -> UnitInfo? {
        let norm = normalisiere(name)
        if let u = unitByKey[norm] { return u }
        let kompakt = norm.replacingOccurrences(of: " ", with: "")
        return unitByKey[kompakt]
    }

    static func bild(_ n: String) -> NSImage {
        if let b = cache[n] { return b }
        let userUrl = benutzerImgOrdner.appending(path: "\(n).webp")
        if FileManager.default.fileExists(atPath: userUrl.path), let b = NSImage(contentsOf: userUrl) {
            cache[n] = b
            return b
        }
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
