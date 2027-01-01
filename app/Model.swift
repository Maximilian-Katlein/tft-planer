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

enum HexOrdnung {
    static func entzerren(_ plaetze: [HexPlatz]) -> [HexPlatz] {
        var belegt = Set<Int>()
        var erg: [HexPlatz] = []
        for p in plaetze {
            let row = min(max(p.row, 0), 3), col = min(max(p.col, 0), 6)
            guard let frei = naechsterFreier(row: row, col: col, belegt: belegt) else { break }
            belegt.insert(frei.row * 7 + frei.col)
            erg.append(HexPlatz(name: p.name, bild: p.bild, kosten: p.kosten, row: frei.row, col: frei.col, rolle: p.rolle, sterne: p.sterne, warnung: p.warnung))
        }
        return erg
    }

    private static func naechsterFreier(row: Int, col: Int, belegt: Set<Int>) -> (row: Int, col: Int)? {
        func x(_ r: Int, _ c: Int) -> Double { Double(c) + (r % 2 == 1 ? 0.5 : 0) }
        var bester: (row: Int, col: Int, abstand: Double)?
        for r in 0..<4 {
            for c in 0..<7 where !belegt.contains(r * 7 + c) {
                let dx = x(r, c) - x(row, col), dy = Double(r - row) * 1.5
                let abstand = dx * dx + dy * dy
                if bester == nil || abstand < bester!.abstand { bester = (r, c, abstand) }
            }
        }
        return bester.map { ($0.row, $0.col) }
    }
}

struct PhasenText: Codable, Hashable {
    let kurz, ziel: String?
}

struct CompText: Codable, Hashable {
    let name, stil, start, pivot, pivotKurz: String?
}

struct Phase: Codable, Hashable {
    let ab, aktion: String
    var kurz, ziel: String
    let board: [UnitInfo]
    let aufstellung: [HexPlatz]?
    var en: PhasenText? = nil
    var halter: [Kit]? = nil
    var itemText: Zweisprachig? = nil

    func fuer(_ s: Sprache) -> Phase {
        guard s == .en, let en else { return self }
        var p = self
        p.kurz = en.kurz ?? kurz
        p.ziel = en.ziel ?? ziel
        return p
    }
}

struct Comp: Codable, Hashable {
    var name, stil, start, pivot, pivotKurz: String
    let schnitt, code: String
    var pivotZu: Int
    let board: [UnitInfo]
    let aufstellung: [HexPlatz]?
    let items: [Kit]
    var phasen: [Phase]
    var en: CompText? = nil
    var raenge: [String: Double]? = nil
    var itemplan: ItemPlan? = nil
    var quelle: String? = nil

    func fuer(_ s: Sprache) -> Comp {
        guard s == .en else { return self }
        var c = self
        c.name = en?.name ?? name
        c.stil = en?.stil ?? stil
        c.start = en?.start ?? start
        c.pivot = en?.pivot ?? pivot
        c.pivotKurz = en?.pivotKurz ?? pivotKurz
        c.phasen = phasen.map { $0.fuer(s) }
        return c
    }
}

struct Plan: Codable {
    let patch, stand: String
    let comps: [Comp]
    var basis: String? = nil
    var quelle: String? = nil

    var brauchbar: Bool { !comps.isEmpty && comps.allSatisfy { !$0.phasen.isEmpty } }
}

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
        topLeft: NormPunkt(x: 0.2645, y: 0.3606),
        topRight: NormPunkt(x: 0.708, y: 0.3602),
        bottomLeft: NormPunkt(x: 0.2322, y: 0.6429),
        bottomRight: NormPunkt(x: 0.7397, y: 0.643)
    )
    static let alterStandard = BoardTrapez(
        topLeft: NormPunkt(x: 0.258, y: 0.475),
        topRight: NormPunkt(x: 0.722, y: 0.475),
        bottomLeft: NormPunkt(x: 0.205, y: 0.748),
        bottomRight: NormPunkt(x: 0.775, y: 0.748)
    )

    func punkt(u: Double, v: Double, in size: CGSize) -> CGPoint {
        let ax = topRight.x - bottomRight.x, ay = topRight.y - bottomRight.y
        let bx = bottomLeft.x - bottomRight.x, by = bottomLeft.y - bottomRight.y
        let sx = topLeft.x - topRight.x + bottomRight.x - bottomLeft.x
        let sy = topLeft.y - topRight.y + bottomRight.y - bottomLeft.y
        let det = ax * by - bx * ay
        let g = abs(det) < 1e-9 ? 0 : (sx * by - bx * sy) / det
        let h = abs(det) < 1e-9 ? 0 : (ax * sy - sx * ay) / det
        let w = max(0.05, g * u + h * v + 1)
        let x = ((topRight.x - topLeft.x + g * topRight.x) * u + (bottomLeft.x - topLeft.x + h * bottomLeft.x) * v + topLeft.x) / w
        let y = ((topRight.y - topLeft.y + g * topRight.y) * u + (bottomLeft.y - topLeft.y + h * bottomLeft.y) * v + topLeft.y) / w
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

    func folgt(_ n: Runde) -> Bool {
        n.stage == stage ? n.round == round + 1 : n.stage == stage + 1 && n.round == 1 && round >= 3
    }

    static func lesen(_ text: String) -> Runde? {
        guard let m = text.firstMatch(of: /(?:^|[^0-9])([1-9])\s?[-–—]\s?([1-7])0?(?:$|[^0-9])/),
              let s = Int(m.1), let r = Int(m.2) else { return nil }
        return Runde(stage: s, round: r)
    }

    static func ausPhase(_ text: String) -> Runde? {
        if let r = lesen(text) { return r }
        guard let m = text.firstMatch(of: /(?i)(?:stage|phase|runde|round)\s*([1-9])(?:$|[^0-9])/), let s = Int(m.1) else { return nil }
        return Runde(stage: s, round: 1)
    }
}

extension Comp {
    func index(fuer runde: Runde) -> Int {
        var bester: (idx: Int, ab: Runde)?
        for (i, p) in phasen.enumerated() {
            guard let ab = Runde.ausPhase(p.ab), ab <= runde else { continue }
            if bester == nil || ab >= bester!.ab { bester = (i, ab) }
        }
        return bester?.idx ?? 0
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
            return HexOrdnung.entzerren(p)
        }
        if let a = aufstellung, !a.isEmpty {
            return HexOrdnung.entzerren(a)
        }
        // Fallback if custom comps.json has no hex coords yet
        return HexOrdnung.entzerren((phasen.indices.contains(phaseIndex) ? phasen[phaseIndex].board : board).enumerated().map { idx, u in
            let isCarry = items.first?.unit.bild == u.bild
            let row = isCarry ? 3 : (idx < 5 ? 0 : 3)
            let col = isCarry ? 0 : (idx % 7)
            return HexPlatz(name: u.name, bild: u.bild, kosten: u.kosten, row: row, col: col, rolle: isCarry ? "carry" : "tank")
        })
    }
}

struct Bestaetigung {
    private var kandidat: Runde?
    mutating func neu(_ r: Runde?) -> Runde? {
        guard let r else { return nil }
        defer { kandidat = r }
        return r == kandidat ? r : nil
    }
    func pause(nach runde: Runde?, bestaetigt: Bool) -> Double {
        if bestaetigt { return 0.6 }
        guard let runde, let kandidat, runde.folgt(kandidat) else { return 1.5 }
        return 0.3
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
        case .claude: "Claude"
        case .codex: "ChatGPT"
        case .gemini: "Gemini"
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
        case .claude: "claude auth login"
        case .codex: "codex login"
        case .gemini: "gemini"
        case .api: ""
        }
    }
}

enum CoachModell: String, CaseIterable, Identifiable {
    case sonnet
    case haiku
    case opus
    static let live: [CoachModell] = [.sonnet, .haiku]
    static let meta: [CoachModell] = [.opus, .sonnet]
    var id: String { rawValue }
    var titel: String {
        switch self {
        case .sonnet: "Sonnet"
        case .haiku: "Haiku"
        case .opus: "Opus 5.6"
        }
    }
    var apiName: String {
        switch self {
        case .sonnet: "claude-sonnet-5-6"
        case .haiku: "claude-haiku-5-5"
        case .opus: "claude-opus-5-6"
        }
    }
    var cliName: String { self == .opus ? apiName : rawValue }
    var effort: String { self == .opus ? "medium" : "low" }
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
    var aktion: LiveAktion
    let runde: String?
    let level: Int?
    let gold: Int?
    let hp: Int?
    var kaufen: [String]
    var empfehlung: String
    var itemsTipp: String?
    var boardTipp: String?
    var aufstellung: [HexPlatz]
    var pivot: PivotHinweis
    var pivotCompIndex: Int?
    let dauerMs: Int?
    var bank: [BankPlatz?] = []
    var verkaufen: [Verkauf] = []
    var traeger: [BankPlatz?] = []
    var fehlt: [String] = []
    var schritt: String? = nil
    var gekauftVorher: Set<String> = []
    var start: StartUrteil? = nil
    var shopVorher: Set<String>? = nil
    var ablauf: [String] = []
    var rechnung: EngineAnsicht? = nil

    func ohneVerkauf() -> LiveRat {
        var r = self
        r.verkaufen = []
        return r
    }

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
            guard let u = Daten.unitOderStart(name), gesehen.insert(u.bild).inserted else { return nil }
            return u
        }
    }

    var unzugeordneteKaeufe: [String] {
        kaufen.filter { Daten.unitOderStart($0) == nil }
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
                let uInfo = Daten.unitOderStart(uName)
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
        let pivotIdx = pivotCompName.flatMap { findeCompIndex($0, in: comps) } ?? (pivotEmpfohlen ? genannteComp(empfehlung, in: comps) : nil)

        let startRaw = raw["start"] as? [String: Any]
        let start = (startRaw?["tempo"] as? String).flatMap { StartTempo(rawValue: $0.uppercased()) }.map { t in
            StartUrteil(tempo: t, comp: (startRaw?["comp"] as? String).flatMap { genannteComp($0, in: comps) })
        }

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
            aufstellung: HexOrdnung.entzerren(aufstellung),
            pivot: PivotHinweis(empfohlen: pivotEmpfohlen, comp: pivotCompName, grund: pivotGrund),
            pivotCompIndex: pivotIdx,
            dauerMs: dauerMs,
            bank: (raw["bank"] as? [Any])?.map { ($0 as? String).map(BankPlatz.init) } ?? [],
            verkaufen: ((raw["verkaufen"] as? [Any]) ?? []).compactMap { e in
                guard let v = e as? [String: Any], let platz = ganzzahl(v["platz"]), let unit = v["unit"] as? String else { return nil }
                return Verkauf(platz: platz, unit: unit.trimmingCharacters(in: .whitespacesAndNewlines), grund: (v["grund"] as? String) ?? "")
            },
            traeger: (raw["traeger"] as? [Any])?.map { ($0 as? String).map(BankPlatz.init) } ?? [],
            fehlt: ((raw["fehlt"] as? [Any]) ?? []).compactMap { $0 as? String },
            schritt: (raw["schritt"] as? String).flatMap(kurzerSchritt),
            start: start,
            ablauf: ((raw["ablauf"] as? [Any]) ?? []).compactMap { $0 as? String }
        )
    }

    private static func kurzerSchritt(_ s: String) -> String? {
        let t = s.trimmingCharacters(in: CharacterSet.whitespacesAndNewlines.union(CharacterSet(charactersIn: ".!")))
        return t.isEmpty || t.count > 48 || t.lowercased() == "null" ? nil : t
    }

    static func teilweise(aus text: String, vorher: LiveRat?) -> LiveRat? {
        let empfehlung = fertigesFeld("empfehlung", in: text) ?? "", schritt = fertigesFeld("schritt", in: text).flatMap(kurzerSchritt)
        let aktion = fertigesFeld("aktion", in: text).map { LiveAktion(aus: $0) }
        guard !empfehlung.isEmpty || (aktion != nil && aktion != .pivot && schritt != nil && treffer("\"kaufen\"\\s*:\\s*(\\[[^\\]]*\\])", in: text) != nil) else { return nil }
        return LiveRat(
            aktion: aktion ?? .halten,
            runde: fertigesFeld("runde", in: text),
            level: fertigeZahl("level", in: text),
            gold: fertigeZahl("gold", in: text),
            hp: fertigeZahl("hp", in: text),
            kaufen: fertigeListe("kaufen", in: text),
            empfehlung: empfehlung,
            itemsTipp: nil,
            boardTipp: nil,
            aufstellung: vorher?.aufstellung ?? [],
            pivot: PivotHinweis(empfohlen: false, comp: nil, grund: ""),
            pivotCompIndex: nil,
            dauerMs: nil,
            fehlt: vorher?.fehlt ?? [],
            schritt: schritt,
            gekauftVorher: vorher?.gekauftVorher ?? [],
            start: vorher?.start,
            ablauf: fertigeListe("ablauf", in: text)
        )
    }

    private static func treffer(_ muster: String, in text: String) -> String? {
        guard let regex = try? NSRegularExpression(pattern: muster),
              let m = regex.firstMatch(in: text, range: NSRange(text.startIndex..., in: text)),
              let r = Range(m.range(at: 1), in: text) else { return nil }
        return String(text[r])
    }

    private static func fertigesFeld(_ name: String, in text: String) -> String? {
        guard let roh = treffer("\"\(name)\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\")", in: text) else { return nil }
        return try? JSONDecoder().decode(String.self, from: Data(roh.utf8))
    }

    private static func fertigeZahl(_ name: String, in text: String) -> Int? {
        treffer("\"\(name)\"\\s*:\\s*(-?[0-9]{1,4})\\s*[,}]", in: text).flatMap { Int($0) }
    }

    private static func fertigeListe(_ name: String, in text: String) -> [String] {
        guard let roh = treffer("\"\(name)\"\\s*:\\s*(\\[[^\\]]*\\])", in: text) else { return [] }
        return (try? JSONDecoder().decode([String].self, from: Data(roh.utf8))) ?? []
    }

    static func ganzzahl(_ wert: Any?) -> Int? {
        if let i = wert as? Int { return i }
        if let d = wert as? Double { return Int(exactly: d.rounded(.towardZero)) }
        if let s = wert as? String { return Int(s.trimmingCharacters(in: .whitespacesAndNewlines)) }
        return nil
    }

    static func genannteComp(_ text: String, in comps: [Comp]) -> Int? {
        let t = normalisiere(text)
        let treffer = comps.indices.filter { i in
            [comps[i].name, comps[i].fuer(.en).name].contains { t.contains(normalisiere($0)) }
        }
        return treffer.count == 1 ? treffer[0] : nil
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
    var shopAlle: [String] = []
    var xp: Int? = nil
    var plaetze: [String?]? = nil

    static func == (a: HudStand, b: HudStand) -> Bool {
        (a.level, a.gold) == (b.level, b.gold) && a.shopNamen == b.shopNamen && a.shopAlle == b.shopAlle
    }

    func hash(into h: inout Hasher) {
        h.combine(level)
        h.combine(gold)
        h.combine(shopNamen)
        h.combine(shopAlle)
    }

    var vollstaendig: Bool { level != nil && gold != nil }

    func steht(vorher: HudStand?, alteRunde: HudStand?) -> Bool {
        guard vollstaendig, !shopAlle.isEmpty, self == vorher, let alteRunde else { return false }
        return gold != alteRunde.gold && shopAlle != alteRunde.shopAlle
    }

    func mitShop(_ zeilen: [String]) -> HudStand {
        let keys = zeilen.compactMap { Bank.championKey($0) ?? Bank.championKey($0.replacingOccurrences(of: #"[^A-Za-z]+\d*$"#, with: "", options: .regularExpression)) }
        let bekannt = Set(shopNamen.compactMap { Daten.unit(fuer: $0)?.bild })
        let neu = Set(keys).subtracting(bekannt).sorted().compactMap { Daten.unit(fuer: $0)?.name }
        return HudStand(level: level, gold: gold, shopNamen: shopNamen + neu, shopAlle: keys.sorted(), xp: xp, plaetze: plaetze)
    }

    func mitLeiste(_ l: (level: Int?, gold: Int?, xp: Int?)) -> HudStand {
        HudStand(level: l.level ?? level, gold: l.gold ?? gold, shopNamen: shopNamen, shopAlle: shopAlle, xp: l.xp ?? xp, plaetze: plaetze)
    }

    func mitGold(_ neu: Int?) -> HudStand {
        HudStand(level: level, gold: neu, shopNamen: shopNamen, shopAlle: shopAlle, xp: xp, plaetze: plaetze)
    }

    func mitPlaetzen(_ woerter: [HudZeile], breite: Double, hoehe: Double) -> HudStand {
        var r = self
        r.plaetze = ShopAbgleich.plaetze(woerter, breite: breite, hoehe: hoehe)
        return r
    }

    var kurz: String? {
        var teile: [String] = []
        if let l = level { teile.append("Lv \(l)") }
        if let g = gold { teile.append("\(g)g") }
        return teile.isEmpty ? nil : teile.joined(separator: " · ")
    }
}

struct HudZeile: Hashable {
    let text: String
    var x: Double?
    var y: Double?

    var imGoldFeld: Bool {
        guard let x, let y else { return false }
        return (0.38...0.56).contains(x) && (0.18...0.5).contains(y)
    }
}

enum ShopAbgleich {
    static func erkenneHud(aus zeilen: [String]) -> HudStand {
        erkenneHud(aus: zeilen.map { HudZeile(text: $0) })
    }

    private static func goldZahl(_ text: String) -> Int? {
        guard let m = text.firstMatch(of: /^([0-9]{1,3})g?$/), let g = Int(m.1), (0...250).contains(g) else { return nil }
        return g
    }

    private static func xpStand(_ zeilen: [HudZeile], level: Int) -> Int? {
        guard (2..<Engine.xps.count).contains(level) else { return nil }
        let voll = Engine.xps[level], marke = zeilen.first { $0.text.contains(/(?i)(?:lvl?|level|stufe)\.?\s*[0-9]/) }
        func stand(_ ist: Int, _ soll: Int) -> Int? {
            soll <= voll && soll >= max(2, voll - 8) && ist < soll ? min(ist + voll - soll, voll - 1) : nil
        }
        for z in zeilen {
            if let a = z.x, let b = marke?.x, a < b { continue }
            for m in z.text.matches(of: /([0-9]{1,2}) ?\/ ?([0-9]{1,2})/) {
                if let ist = Int(m.1), let soll = Int(m.2), let x = stand(ist, soll) { return x }
            }
        }
        for z in zeilen {
            let text = z.text.trimmingCharacters(in: .whitespaces)
            guard !((z.x ?? 0) >= 0.3), text.wholeMatch(of: /[0-9]{3,6}/) != nil else { continue }
            for soll in stride(from: voll, through: max(2, voll - 8), by: -1) {
                let ende = "1\(soll)"
                if text.hasSuffix(ende), (1...2).contains(text.count - ende.count), let ist = Int(text.dropLast(ende.count)), let x = stand(ist, soll) { return x }
            }
        }
        return nil
    }

    static func leiste(_ zeilen: [HudZeile]) -> (level: Int?, gold: Int?, xp: Int?) {
        let level = zeilen.lazy.compactMap { $0.text.firstMatch(of: /(?i)l?v[l1i]\.?\s*(10|[1-9])(?:$|[^0-9])/).flatMap { Int($0.1) } }.first
        let gold = zeilen.filter { (0.44...0.56).contains($0.x ?? 0) && !$0.text.contains("%") && !$0.text.contains("/") }
            .sorted { ($0.x ?? 0) < ($1.x ?? 0) }.lazy
            .compactMap { $0.text.firstMatch(of: /^[^0-9]{0,3}([0-9]{1,3})$/).flatMap { Int($0.1) } }.first { $0 <= 250 }
        return (level, gold, level.flatMap { xpStand(zeilen, level: $0) })
    }

    static func erkenneHud(aus zeilen: [HudZeile]) -> HudStand {
        var level: Int?
        var gold = zeilen.lazy.filter(\.imGoldFeld).compactMap { goldZahl($0.text.trimmingCharacters(in: .whitespacesAndNewlines)) }.first
        var gesehen = Set<String>()
        var shop: [String] = []

        for z in zeilen {
            let sauber = z.text.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !sauber.isEmpty else { continue }

            if level == nil, let m = sauber.firstMatch(of: /(?i)(?:lvl?|level|stufe)\.?\s*([1-9]|10)(?:$|[^0-9])/),
               let l = Int(m.1) {
                level = l
            }

            if gold == nil, (z.x ?? 1) > 0.3, let g = goldZahl(sauber), g == 0 || g >= 6 {
                gold = g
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
        return HudStand(level: level, gold: gold, shopNamen: shop, xp: level.flatMap { xpStand(zeilen, level: $0) })
    }

    static func plaetze(_ woerter: [HudZeile], breite: Double, hoehe: Double) -> [String?] {
        let w = breite / 0.84, h = hoehe / 0.26, k = min(w / 1920, h / 1080), links = (w - 1920 * k) / 2 + 486 * k
        var je = [[(x: Double, text: String)]](repeating: [], count: 5)
        for z in woerter {
            guard let x = z.x else { continue }
            let platz = Int((((0.08 + 0.84 * (0.19 + 0.66 * x)) * w - links) / (201 * k)).rounded(.down))
            if je.indices.contains(platz) { je[platz].append((x, z.text)) }
        }
        return je.map { gruppe in
            let teile = gruppe.sorted { $0.x < $1.x }.map(\.text)
            let zusammen = teile.joined(separator: " ").replacingOccurrences(of: #"[^A-Za-z]+\d*$"#, with: "", options: .regularExpression)
            return Bank.championKey(zusammen) ?? teile.lazy.compactMap(Bank.championKey).first
        }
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

struct Einkaufsliste: Hashable {
    let units: [UnitInfo]
    let vomCoach: Bool

    static func bilde(_ rat: LiveRat?, shop: [String], treffer: [UnitInfo], comp: Comp? = nil, dazu: Set<String> = []) -> Einkaufsliste {
        guard let rat else { return Einkaufsliste(units: Array(treffer.prefix(5)), vomCoach: false) }
        let coach = rat.kaufUnits
        guard !shop.isEmpty, let vorher = rat.shopVorher else { return Einkaufsliste(units: Array(coach.prefix(5)), vomCoach: true) }
        let jetzt = Set(shop)
        guard jetzt.subtracting(vorher).count >= 2 else {
            return Einkaufsliste(units: Array(coach.filter { jetzt.contains($0.bild) || !vorher.contains($0.bild) }.prefix(5)), vomCoach: true)
        }
        let eigene = comp.map { Set($0.alleUnits(ab: 0).map(\.bild)).union(dazu) }
        let andereComp = !coach.isEmpty && eigene.map { e in !coach.contains { e.contains($0.bild) } } == true
        var gesehen = Set<String>()
        let units = (coach.filter { jetzt.contains($0.bild) } + (andereComp ? [] : treffer)).filter { gesehen.insert($0.bild).inserted }
        return Einkaufsliste(units: Array(units.prefix(5)), vomCoach: false)
    }
}

func champKey(_ name: String) -> String {
    name.lowercased().replacingOccurrences(of: "[^a-z0-9]", with: "", options: .regularExpression)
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

    static let nurMitgeliefert = ["--fenster-pruefen", "--pruefen", "--stellung-pruefen", "--prognose-pruefen", "--prognose-leser", "--prognose-film", "--zug-vergleich", "--tafel-vergleich", "--zug-pruefen", "--zug-lesen", "--daten-pruefen"].contains { CommandLine.arguments.contains($0) }

    private struct Stand {
        let plan: Plan
        let alleUnits: [UnitInfo]
        let unitByKey: [String: UnitInfo]

        init(_ plan: Plan) {
            self.plan = plan
            alleUnits = Daten.baueAlleUnits(aus: plan)
            unitByKey = Daten.baueIndex(aus: alleUnits)
        }
    }

    private static let sperre = NSLock()
    private static var aktuell = Stand(ladePlan())
    private static var cache: [String: NSImage] = [:]
    private static var engineAktiv = false
    private static let alleStand: Stand? = (try? Data(contentsOf: ordner.appending(path: "comps_alle.json")))
        .flatMap { try? JSONDecoder().decode(Plan.self, from: $0) }
        .flatMap { $0.brauchbar ? Stand($0) : nil }

    private static var stand: Stand { sperre.withLock { engineAktiv ? alleStand ?? aktuell : aktuell } }
    private static var alterStand: Stand { sperre.withLock { aktuell } }
    static var plan: Plan { stand.plan }
    static var alleUnits: [UnitInfo] { stand.alleUnits }
    static var alterPlan: Plan { alterStand.plan }
    static var alteUnits: [UnitInfo] { alterStand.alleUnits }

    static func plan(fuer stil: CoachStil) -> Plan { stil == .engine ? alleStand?.plan ?? alterPlan : alterPlan }

    static func waehle(_ stil: CoachStil) {
        let an = stil == .engine && alleStand != nil
        sperre.withLock { engineAktiv = an }
    }

    static var benutzerCompsPfad: URL { benutzerOrdner.appending(path: "comps.json") }
    static var benutzerImgOrdner: URL { benutzerOrdner.appending(path: "img", directoryHint: .isDirectory) }

    static func ladePlan() -> Plan {
        let fm = FileManager.default
        if !nurMitgeliefert, fm.fileExists(atPath: benutzerCompsPfad.path),
           let data = try? Data(contentsOf: benutzerCompsPfad),
           let p = try? JSONDecoder().decode(Plan.self, from: data),
           p.brauchbar {
            if p.basis == standardPlan.basis { return p }
            planErneuert = true
            _ = try? fm.replaceItemAt(benutzerOrdner.appending(path: "comps.alt.json"), withItemAt: benutzerCompsPfad)
        }
        return standardPlan
    }

    static let standardPlan = try! JSONDecoder().decode(Plan.self, from: Data(contentsOf: ordner.appending(path: "comps.json")))
    private(set) static var planErneuert = false

    static func neuLaden() {
        let neu = Stand(ladePlan())
        sperre.withLock {
            aktuell = neu
            cache.removeAll()
        }
    }

    static func speichereBenutzerPlan(_ neuerPlan: Plan) throws {
        guard neuerPlan.brauchbar else { throw CocoaError(.fileWriteUnknown) }
        let fm = FileManager.default
        try fm.createDirectory(at: benutzerOrdner, withIntermediateDirectories: true)
        if fm.fileExists(atPath: benutzerCompsPfad.path) {
            let backup = benutzerOrdner.appending(path: "comps.backup.json")
            try? fm.removeItem(at: backup)
            try? fm.copyItem(at: benutzerCompsPfad, to: backup)
        }
        let enc = JSONEncoder()
        enc.outputFormatting = [.prettyPrinted, .sortedKeys]
        var plan = neuerPlan
        plan.basis = standardPlan.basis
        let data = try enc.encode(plan)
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
            for u in c.board + c.phasen.flatMap(\.board) + c.items.map(\.unit) + c.phasen.flatMap { ($0.halter ?? []).map(\.unit) } {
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
        let unitByKey = stand.unitByKey
        if let u = unitByKey[norm] { return u }
        let kompakt = norm.replacingOccurrences(of: " ", with: "")
        return unitByKey[kompakt]
    }

    static func bild(_ n: String) -> NSImage {
        if let b = sperre.withLock({ cache[n] }) { return b }
        let eigenes = benutzerImgOrdner.appending(path: "\(n).webp")
        let b = (istWebp(eigenes) ? NSImage(contentsOf: eigenes) : nil)
            ?? NSImage(contentsOf: ordner.appending(path: "img/\(n).webp"))
            ?? NSImage()
        sperre.withLock { cache[n] = b }
        return b
    }

    static func istWebp(_ d: Data) -> Bool {
        d.count > 12 && d.prefix(4).elementsEqual("RIFF".utf8) && d.dropFirst(8).prefix(4).elementsEqual("WEBP".utf8)
    }

    static func istWebp(_ url: URL) -> Bool {
        guard let h = try? FileHandle(forReadingFrom: url) else { return false }
        defer { try? h.close() }
        return istWebp((try? h.read(upToCount: 16)) ?? Data())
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
