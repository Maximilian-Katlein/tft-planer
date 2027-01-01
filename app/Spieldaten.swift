import Foundation
import Network
import zlib

struct DatenFigur: Codable, Hashable {
    var u: String
    var s = 0
    var r: Int? = nil
    var c: Int? = nil
    var p: Int? = nil
    var i: [String] = []

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(u, forKey: .u)
        try k.encode(s, forKey: .s)
        try k.encode(r, forKey: .r)
        try k.encode(c, forKey: .c)
        try k.encode(p, forKey: .p)
        try k.encode(i, forKey: .i)
    }
}

struct DatenGold: Codable, Hashable {
    var tun: String
    var n = 0
    var level: Int? = nil
    var bis: String? = nil
    var sterne: Int? = nil

    enum CodingKeys: String, CodingKey { case tun = "do", n, level, bis = "until", sterne = "stars" }

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(tun, forKey: .tun)
        try k.encode(n, forKey: .n)
        try k.encode(level, forKey: .level)
        try k.encode(bis, forKey: .bis)
        try k.encode(sterne, forKey: .sterne)
    }
}

struct DatenKauf: Codable, Hashable {
    var u: String
    var s: Int
    var feld: Bool

    enum CodingKeys: String, CodingKey { case u, s, feld = "field" }
}

struct DatenPlatz: Codable, Hashable {
    var u: String
    var r = 0
    var c = 0
    var bank: Int? = nil
    var statt: String? = nil

    enum CodingKeys: String, CodingKey { case u, r, c, bank = "bench", statt = "for" }

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(u, forKey: .u)
        try k.encode(r, forKey: .r)
        try k.encode(c, forKey: .c)
        try k.encode(bank, forKey: .bank)
        try k.encode(statt, forKey: .statt)
    }
}

struct DatenVerkauf: Codable, Hashable {
    var u: String
    var p: Int?

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(u, forKey: .u)
        try k.encode(p, forKey: .p)
    }
}

struct DatenItem: Codable, Hashable {
    var item: String
    var u: String?

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(item, forKey: .item)
        try k.encode(u, forKey: .u)
    }
}

struct DatenRat: Codable, Hashable {
    var t = 0
    var gold: DatenGold
    var kaeufe: [DatenKauf] = []
    var plaetze: [DatenPlatz] = []
    var verkaeufe: [DatenVerkauf] = []
    var bau: DatenItem? = nil
    var halten: DatenItem? = nil
    var anteil: Double? = nil

    enum CodingKeys: String, CodingKey { case t, gold, kaeufe = "buy", plaetze = "place", verkaeufe = "sell", bau = "build", halten = "hold", anteil = "share" }

    var inhalt: DatenRat {
        var r = self
        r.t = 0
        r.anteil = nil
        return r
    }

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(t, forKey: .t)
        try k.encode(gold, forKey: .gold)
        try k.encode(kaeufe, forKey: .kaeufe)
        try k.encode(plaetze, forKey: .plaetze)
        try k.encode(verkaeufe, forKey: .verkaeufe)
        try k.encode(bau, forKey: .bau)
        try k.encode(halten, forKey: .halten)
        try k.encode(anteil, forKey: .anteil)
    }
}

struct DatenKorrektur: Codable, Hashable {
    var war: String? = nil
    var ist: String
    var s = 0
    var ort: String

    enum CodingKeys: String, CodingKey { case war = "was", ist = "is", s, ort = "at" }

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(war, forKey: .war)
        try k.encode(ist, forKey: .ist)
        try k.encode(s, forKey: .s)
        try k.encode(ort, forKey: .ort)
    }
}

struct DatenChancen: Codable, Hashable {
    var top4: Double?
    var sieg: Double?
    var kampf: Double?

    enum CodingKeys: String, CodingKey { case top4, sieg = "win", kampf = "fight" }

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(top4, forKey: .top4)
        try k.encode(sieg, forKey: .sieg)
        try k.encode(kampf, forKey: .kampf)
    }
}

struct RundenDaten: Codable, Hashable {
    static let ratHoechstens = 12, shopHoechstens = 40, korrekturHoechstens = 20

    var xp: Int? = nil
    var hp: Int? = nil
    var shops: [[String]] = []
    var augments: [String] = []
    var brett: [DatenFigur] = []
    var bank: [DatenFigur] = []
    var items: [String] = []
    var gegner: [DatenFigur] = []
    var raete: [DatenRat] = []
    var ki: DatenItem? = nil
    var korrekturen: [DatenKorrektur] = []

    static func zusammen(_ alt: RundenDaten?, _ neu: RundenDaten?) -> RundenDaten? {
        guard let alt else { return neu }
        guard var e = neu else { return alt }
        e.xp = alt.xp ?? e.xp
        e.hp = alt.hp ?? e.hp
        e.shops = Array((alt.shops + e.shops).prefix(shopHoechstens))
        if e.augments.isEmpty { e.augments = alt.augments }
        if e.brett.isEmpty { (e.brett, e.bank) = (alt.brett, alt.bank) }
        if e.items.isEmpty { e.items = alt.items }
        if e.gegner.isEmpty { e.gegner = alt.gegner }
        e.raete = Array((alt.raete + e.raete).prefix(ratHoechstens))
        e.ki = e.ki ?? alt.ki
        e.korrekturen = Array((alt.korrekturen + e.korrekturen).prefix(korrekturHoechstens))
        return e
    }

    mutating func merke(shop: [String]) {
        guard !shop.isEmpty, shops.count < Self.shopHoechstens else { return }
        if let letzter = shops.last {
            var rest = letzter
            if shop.allSatisfy({ n in rest.firstIndex(of: n).map { rest.remove(at: $0) } != nil }) { return }
        }
        shops.append(shop)
    }

    mutating func merke(rat: DatenRat) {
        if raete.last?.inhalt == rat.inhalt { return }
        if raete.count < Self.ratHoechstens { raete.append(rat) } else { raete = raete.prefix(Self.ratHoechstens - 1) + [rat] }
    }

    mutating func merke(stand: EigenerStand) {
        brett = stand.brett.compactMap { f in Spieldaten.schluessel(f.unit).map { DatenFigur(u: $0, s: f.sterne, r: f.row, c: f.col, i: Spieldaten.sauber(f.items)) } }
        bank = stand.bank.compactMap { b in Spieldaten.schluessel(b.unit).map { DatenFigur(u: $0, s: b.sterne, p: b.platz, i: Spieldaten.sauber(b.items)) } }
    }

    mutating func merke(gegner figuren: [LeserFigur]) {
        let neu = figuren.compactMap { f in Spieldaten.schluessel(f.unit).map { DatenFigur(u: $0, s: f.sterne, r: f.row, c: f.col, i: Spieldaten.sauber(f.items)) } }
        if neu.count > gegner.count { gegner = neu }
    }
}

struct DatenRunde: Codable, Hashable {
    var runde: String
    var comp: String?
    var gold: [Int?]
    var level: [Int?]
    var xp: Int?
    var hp: Int?
    var serie: Int?
    var rolls: Int
    var shopGelesen: Bool
    var shops: [[String]]
    var gekauft: [String]
    var augments: [String]
    var brett: [DatenFigur]
    var bank: [DatenFigur]
    var items: [String]
    var gegner: [DatenFigur]
    var raete: [DatenRat]
    var ki: DatenItem?
    var chancen: DatenChancen?
    var gewonnen: Bool?
    var korrekturen: [DatenKorrektur]

    enum CodingKeys: String, CodingKey {
        case runde = "round", comp, gold, level, xp, hp, serie = "streak", rolls, shopGelesen = "shopRead", shops, gekauft = "bought", augments, brett = "board", bank = "bench", items, gegner = "enemy", raete = "advice", ki = "ai", chancen = "odds", gewonnen = "won", korrekturen = "fixes"
    }

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(runde, forKey: .runde)
        try k.encode(comp, forKey: .comp)
        try k.encode(gold, forKey: .gold)
        try k.encode(level, forKey: .level)
        try k.encode(xp, forKey: .xp)
        try k.encode(hp, forKey: .hp)
        try k.encode(serie, forKey: .serie)
        try k.encode(rolls, forKey: .rolls)
        try k.encode(shopGelesen, forKey: .shopGelesen)
        try k.encode(shops, forKey: .shops)
        try k.encode(gekauft, forKey: .gekauft)
        try k.encode(augments, forKey: .augments)
        try k.encode(brett, forKey: .brett)
        try k.encode(bank, forKey: .bank)
        try k.encode(items, forKey: .items)
        try k.encode(gegner, forKey: .gegner)
        try k.encode(raete, forKey: .raete)
        try k.encode(ki, forKey: .ki)
        try k.encode(chancen, forKey: .chancen)
        try k.encode(gewonnen, forKey: .gewonnen)
        try k.encode(korrekturen, forKey: .korrekturen)
    }
}

struct DatenPartie: Codable, Hashable {
    var schema = 1
    var match: String
    var install: String
    var app: String
    var os = "mac"
    var sprache: String
    var rang: String
    var patch: String
    var coaches: [String]
    var tag: String
    var minuten: Int
    var platz: Int?
    var letzteRunde: String
    var level: Int?
    var hp: Int?
    var runden: [DatenRunde]

    enum CodingKeys: String, CodingKey {
        case schema, match, install, app, os, sprache = "lang", rang = "rank", patch, coaches = "coach", tag = "day", minuten = "minutes", platz = "placement", letzteRunde = "lastRound", level, hp, runden = "rounds"
    }

    func encode(to e: Encoder) throws {
        var k = e.container(keyedBy: CodingKeys.self)
        try k.encode(schema, forKey: .schema)
        try k.encode(match, forKey: .match)
        try k.encode(install, forKey: .install)
        try k.encode(app, forKey: .app)
        try k.encode(os, forKey: .os)
        try k.encode(sprache, forKey: .sprache)
        try k.encode(rang, forKey: .rang)
        try k.encode(patch, forKey: .patch)
        try k.encode(coaches, forKey: .coaches)
        try k.encode(tag, forKey: .tag)
        try k.encode(minuten, forKey: .minuten)
        try k.encode(platz, forKey: .platz)
        try k.encode(letzteRunde, forKey: .letzteRunde)
        try k.encode(level, forKey: .level)
        try k.encode(hp, forKey: .hp)
        try k.encode(runden, forKey: .runden)
    }
}

enum Spieldaten {
    static let adresse = "https://tft-planer-data.tft-planer-data.workers.dev"
    static let hoechstens = 256 * 1024

    private static func erlaubt(_ z: Unicode.Scalar) -> Bool {
        ("a"..."z").contains(z) || ("0"..."9").contains(z) || z == "_" || z == "." || z == "-"
    }

    static func schluessel(_ s: String?) -> String? {
        guard let s, (1...64).contains(s.unicodeScalars.count), s.unicodeScalars.allSatisfy(erlaubt) else { return nil }
        return s
    }

    static func ausName(_ s: String?) -> String? {
        guard let s else { return nil }
        var aus = "", luecke = false
        for z in s.lowercased().unicodeScalars {
            if erlaubt(z) && z != "-" {
                if luecke { aus += "-" }
                aus.unicodeScalars.append(z)
                luecke = false
            } else { luecke = true }
        }
        if luecke { aus += "-" }
        return schluessel(aus.trimmingCharacters(in: CharacterSet(charactersIn: "-")))
    }

    static func sauber(_ keys: [String]) -> [String] { keys.compactMap { schluessel($0) } }

    private static func anteil(_ x: Double?) -> Double? {
        x.flatMap { $0.isFinite ? (min(1, max(0, $0)) * 1000).rounded(.toNearestOrEven) / 1000 : nil }
    }

    static func rat(_ plan: Zugplan, sekunde: Int, anteil wert: Double?) -> DatenRat? {
        guard plan.warten == nil else { return nil }
        func u(_ x: UnitInfo?) -> String? { schluessel(x?.bild) }
        let art = switch plan.gold.art {
        case .xp: "XP"
        case .level: "LEVEL"
        case .rollen: "ROLL"
        case .levelRollen: "LEVEL_ROLL"
        case .sparen: "SAVE"
        }
        return DatenRat(
            t: min(600, max(0, sekunde)),
            gold: DatenGold(tun: art, n: plan.gold.zahl, level: plan.gold.level, bis: u(plan.gold.bis), sterne: u(plan.gold.bis) == nil ? nil : plan.gold.bisSterne),
            kaeufe: plan.kaeufe.compactMap { k in u(k.unit).map { DatenKauf(u: $0, s: k.sterne, feld: k.aufsFeld) } },
            plaetze: plan.stellen.compactMap { s in u(s.unit).map { DatenPlatz(u: $0, r: s.row, c: s.col, bank: s.vonBank, statt: u(s.statt)) } },
            verkaeufe: plan.verkaeufe.compactMap { v in u(v.unit).map { DatenVerkauf(u: $0, p: v.platz) } },
            bau: plan.bau.flatMap { b in schluessel(b.item.bild).map { DatenItem(item: $0, u: u(b.traeger)) } },
            halten: plan.halten.flatMap { h in schluessel(h.item.bild).map { DatenItem(item: $0, u: u(h.traeger)) } },
            anteil: anteil(wert))
    }

    static func baue(_ p: Partie, _ m: Mitschnitt, install: String, version: String, sprache: Sprache, rang: String) -> DatenPartie {
        let tag = DateFormatter()
        tag.locale = Locale(identifier: "en_US_POSIX")
        tag.calendar = Calendar(identifier: .gregorian)
        tag.dateFormat = "yyyy-MM-dd"
        return DatenPartie(
            match: UUID(uuidString: p.id)?.uuidString.lowercased() ?? p.id, install: install, app: version, sprache: sprache == .en ? "en" : "de", rang: ausName(rang) ?? "ohne",
            patch: ausName(p.patch) ?? "-", coaches: sauber(p.coaches ?? []), tag: tag.string(from: p.beginn), minuten: min(p.minuten, 180),
            platz: p.platz, letzteRunde: p.runde.text, level: p.level, hp: p.hp,
            runden: m.runden.map { runde($0, p) })
    }

    private static func runde(_ r: RundenNotiz, _ p: Partie) -> DatenRunde {
        let d = r.daten ?? RundenDaten()
        let punkt = p.prognose?.last { $0.runde == r.id }
        let chancen = punkt.flatMap { k in (k.top4 ?? k.sieg ?? k.chance) == nil ? nil : DatenChancen(top4: anteil(k.top4), sieg: anteil(k.sieg), kampf: anteil(k.chance)) }
        return DatenRunde(
            runde: r.id, comp: schluessel(r.compKey), gold: [r.goldStart, r.goldEnde], level: [r.levelStart, r.level], xp: d.xp, hp: d.hp ?? r.hp, serie: r.serie,
            rolls: r.rolls, shopGelesen: r.shopGelesen, shops: d.shops, gekauft: sauber(r.gekauft.compactMap { Daten.unit(fuer: $0)?.bild }),
            augments: d.augments, brett: d.brett, bank: d.bank, items: d.items, gegner: d.gegner, raete: d.raete, ki: d.ki,
            chancen: chancen, gewonnen: punkt?.gewonnen, korrekturen: d.korrekturen)
    }

    static func packe(_ d: DatenPartie) -> Data {
        guard let roh = try? JSONEncoder().encode(d), roh.count <= hoechstens else { return Data() }
        return gzip(roh)
    }

    static func gzip(_ roh: Data) -> Data {
        var strom = z_stream()
        guard deflateInit2_(&strom, Z_BEST_COMPRESSION, Z_DEFLATED, MAX_WBITS + 16, 8, Z_DEFAULT_STRATEGY, ZLIB_VERSION, Int32(MemoryLayout<z_stream>.size)) == Z_OK else { return Data() }
        defer { deflateEnd(&strom) }
        var aus = Data(count: Int(deflateBound(&strom, uLong(roh.count))))
        let fertig = roh.withUnsafeBytes { quelle in
            aus.withUnsafeMutableBytes { ziel in
                strom.next_in = UnsafeMutablePointer(mutating: quelle.bindMemory(to: Bytef.self).baseAddress)
                strom.avail_in = uInt(quelle.count)
                strom.next_out = ziel.bindMemory(to: Bytef.self).baseAddress
                strom.avail_out = uInt(ziel.count)
                return deflate(&strom, Z_FINISH) == Z_STREAM_END
            }
        }
        return fertig ? Data(aus.prefix(Int(strom.total_out))) : Data()
    }

    static func text(_ d: DatenPartie) -> Data {
        let e = JSONEncoder()
        e.outputFormatting = [.prettyPrinted, .sortedKeys]
        return (try? e.encode(d)) ?? Data()
    }
}

enum Sendung { case gesendet, abgelehnt, spaeter }

private final class KeineUmleitung: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

@MainActor final class DatenVersand {
    private static let netz: URLSession = {
        let k = URLSessionConfiguration.ephemeral
        k.timeoutIntervalForRequest = 30
        k.timeoutIntervalForResource = 30
        k.httpShouldSetCookies = false
        k.httpAdditionalHeaders = ["User-Agent": "TFT-Planer"]
        return URLSession(configuration: k, delegate: KeineUmleitung(), delegateQueue: nil)
    }()

    private let wurzel: URL
    private let adresse: String
    private var gemerkt: [String: String]?

    init(ordner: URL, adresse: String = Spieldaten.adresse) {
        wurzel = ordner
        self.adresse = adresse
    }

    var moeglich: Bool {
        guard let u = URL(string: adresse), let art = u.scheme?.lowercased(), let wirt = u.host()?.lowercased(), !wirt.isEmpty else { return false }
        return art == "https" || art == "http" && (wirt == "localhost" || IPv4Address(wirt)?.isLoopback == true || IPv6Address(wirt)?.isLoopback == true)
    }

    var ordner: URL { wurzel.appending(path: "spieldaten", directoryHint: .isDirectory) }
    private var merkdatei: URL { ordner.appending(path: "gesendet.json") }

    private var gesendet: [String: String] {
        get {
            if let gemerkt { return gemerkt }
            let l = (try? Data(contentsOf: merkdatei)).flatMap { try? JSONDecoder().decode([String: String].self, from: $0) } ?? [:]
            gemerkt = l
            return l
        }
        set {
            gemerkt = newValue
            try? FileManager.default.createDirectory(at: ordner, withIntermediateDirectories: true)
            try? JSONEncoder().encode(newValue).write(to: merkdatei, options: .atomic)
        }
    }

    static func stand(_ p: Partie) -> String { "\(p.ende.timeIntervalSinceReferenceDate)|\(p.platz.map(String.init) ?? "")" }

    func faellig(_ partien: [Partie], aktiv: String?, ab: Date, jetzt: Date) -> Partie? {
        partien.filter { p in
            p.id != aktiv && p.zaehlt && p.beginn >= ab && UUID(uuidString: p.id) != nil && gesendet[p.id] != Self.stand(p)
                && (p.platz != nil || jetzt.timeIntervalSince(p.ende) > 20 * 60)
        }.min { $0.beginn < $1.beginn }
    }

    func merke(_ p: Partie) { gesendet[p.id] = Self.stand(p) }

    func vergiss() { gesendet = [:] }

    private func anfrage(_ pfad: String, _ art: String) -> URLRequest? {
        var basis = adresse
        while basis.hasSuffix("/") { basis.removeLast() }
        guard let url = URL(string: "\(basis)/\(pfad)") else { return nil }
        var a = URLRequest(url: url)
        a.httpMethod = art
        return a
    }

    func sende(_ d: DatenPartie) async -> Sendung {
        let daten = Spieldaten.packe(d)
        if daten.isEmpty { return .abgelehnt }
        guard var a = anfrage("v1/matches", "POST") else { return .spaeter }
        a.setValue("application/json", forHTTPHeaderField: "Content-Type")
        a.setValue("gzip", forHTTPHeaderField: "Content-Encoding")
        a.httpBody = daten
        guard let code = await code(a) else { return .spaeter }
        return (200..<300).contains(code) ? .gesendet : [400, 409, 413, 415].contains(code) ? .abgelehnt : .spaeter
    }

    func loesche(_ install: String) async -> Bool {
        guard let a = anfrage("v1/installs/\(install)", "DELETE"), let code = await code(a) else { return false }
        return (200..<300).contains(code)
    }

    private func code(_ a: URLRequest) async -> Int? {
        guard let (_, antwort) = try? await Self.netz.data(for: a) else { return nil }
        return (antwort as? HTTPURLResponse)?.statusCode
    }

    func zeige(_ partien: [DatenPartie]) -> Bool {
        let fm = FileManager.default
        do {
            try fm.createDirectory(at: ordner, withIntermediateDirectories: true)
            for alt in try fm.contentsOfDirectory(at: ordner, includingPropertiesForKeys: nil) where alt.lastPathComponent.hasPrefix("match-") && alt.pathExtension == "json" {
                try fm.removeItem(at: alt)
            }
            for d in partien { try Spieldaten.text(d).write(to: ordner.appending(path: "match-\(d.tag)-\(d.match.prefix(8)).json")) }
            return true
        } catch { return false }
    }
}

enum TeilenTexte {
    static let seite = URL(string: "https://github.com/Maximilian-Katlein/tft-planer/blob/main/docs/match-data.md")!

    static func titel(_ s: Sprache) -> String { L("Spieldaten", "Match data", s) }
    static func frage(_ s: Sprache) -> String { L("Hilfst du mit, den Coach besser zu machen?", "Will you help make the coach better?", s) }
    static func schalter(_ s: Sprache) -> String { L("Spieldaten mit dem Entwickler teilen", "Share match data with the developer", s) }
    static func erklaerung(_ s: Sprache) -> String {
        L("Nach jeder Partie gehen Boards, Gold, Ratschläge und Ergebnis an den Entwickler. Namen, Bilder und Videos bleiben auf deinem Rechner.",
          "After each match, boards, gold, advice and the result go to the developer. Names, pictures and videos stay on your computer.", s)
    }
    static func mehr(_ s: Sprache) -> String { L("Was genau gesendet wird", "What exactly is sent", s) }
    static func ja(_ s: Sprache) -> String { L("Ja, teilen", "Yes, share", s) }
    static func nein(_ s: Sprache) -> String { L("Nein", "No", s) }
    static func zeigen(_ s: Sprache) -> String { L("Meine Daten ansehen", "Show my data", s) }
    static func loeschen(_ s: Sprache) -> String { L("Meine Daten löschen", "Delete my data", s) }
}

extension Zustand {
    var teilenMoeglich: Bool { versand.moeglich }
    var teilenFragen: Bool { teilenMoeglich && teilenWahl == nil }

    var teilen: Bool {
        get { teilenMoeglich && teilenWahl == true }
        set {
            guard teilenWahl != newValue else { return }
            teilenWahl = newValue
            if newValue {
                teilenAb = Date()
                installation = installation ?? UUID().uuidString.lowercased()
            }
            teilenMeldung = nil
        }
    }

    private func datensatz(_ p: Partie) -> DatenPartie? {
        guard let m = rekorder.lade(p.id), UUID(uuidString: p.id) != nil else { return nil }
        let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0.0.0"
        return Spieldaten.baue(p, m, install: installation ?? "00000000-0000-0000-0000-000000000000", version: version, sprache: sprache, rang: rang.rawValue)
    }

    func bewacheVersand(takt: Double = 30) async {
        var fehler = 0
        while !Task.isCancelled {
            var pause = takt
            if teilen, !loeschtDaten, let ab = teilenAb, let p = versand.faellig(partien.partien, aktiv: partien.aktive?.id, ab: ab, jetzt: Date()) {
                let bisher = installation
                let satz = datensatz(p), v = versand
                let lauf = Task { if let satz { await v.sende(satz) } else { Sendung.abgelehnt } }
                sendung = lauf
                let ergebnis = await lauf.value
                if ergebnis == .spaeter {
                    pause *= Double(min(60, 1 << min(6, fehler)))
                    fehler += 1
                } else {
                    fehler = 0
                    if bisher == installation { versand.merke(p) }
                }
            }
            try? await Task.sleep(for: .seconds(pause))
        }
    }

    func loescheGesendetes() async {
        guard !loeschtDaten, let install = installation else { return }
        loeschtDaten = true
        teilenMeldung = L("Deine Daten werden gelöscht…", "Deleting your data…", sprache)
        _ = await sendung?.value
        let weg = await versand.loesche(install)
        loeschtDaten = false
        if weg {
            teilenWahl = false
            installation = nil
            teilenAb = nil
            versand.vergiss()
        }
        teilenMeldung = weg ? L("Alles gelöscht, es wird nichts mehr gesendet", "Everything deleted, nothing is sent any more", sprache)
            : L("Löschen hat nicht geklappt, bitte später noch einmal", "Deleting did not work, please try again later", sprache)
    }

    func zeigeSpieldaten() -> URL? {
        let saetze = partien.partien.filter(\.zaehlt).prefix(20).compactMap(datensatz)
        if !saetze.isEmpty, versand.zeige(saetze) { return versand.ordner }
        teilenMeldung = L("Noch keine aufgezeichnete Partie", "No recorded match yet", sprache)
        return nil
    }
}
