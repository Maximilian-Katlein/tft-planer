import AppKit
import ImageIO

struct RatNotiz: Codable, Hashable {
    let aktion: String
    let schritt: String?
    let empfehlung: String
    let kaufen: [String]
    let pivot: String?
    let gold: Int?
    let level: Int?
}

struct ItemNotiz: Codable, Hashable {
    let unit: String?
    let items: [String]
}

struct RundenNotiz: Codable, Hashable, Identifiable {
    let stage: Int
    let round: Int
    let zeit: Date
    var comp: CompKopf
    var goldStart: Int?
    var goldEnde: Int?
    var levelStart: Int?
    var level: Int?
    var hp: Int?
    var serie: Int?
    var rolls = 0
    var shopGelesen = false
    var gekauft: [String] = []
    var traeger: [ItemNotiz] = []
    var lager: [String] = []
    var fehlt: [String] = []
    var raete: [RatNotiz] = []
    var bild: String?
    var kampfBild: String?
    var kampfAb: Date?
    var kampfBis: Date?
    var compKey: String? = nil
    var daten: RundenDaten? = nil

    var runde: Runde { Runde(stage: stage, round: round) }
    var id: String { runde.text }

    func befolgt(danach: RundenNotiz?) -> Bool? {
        guard let r = raete.last else { return nil }
        let nachher = [level, danach?.levelStart].compactMap { $0 }.max()
        let gelevelt = (r.level ?? levelStart).flatMap { vor in nachher.map { $0 > vor } }
        switch LiveAktion(aus: r.aktion) {
        case .leveln: return gelevelt
        case .rollen: return shopGelesen ? rolls > 0 : nil
        case .kaufen:
            guard shopGelesen, !r.kaufen.isEmpty else { return nil }
            let da = Set(gekauft.map(champKey))
            return r.kaufen.contains { da.contains(champKey($0)) }
        case .halten:
            guard shopGelesen, let gelevelt else { return nil }
            return rolls == 0 && !gelevelt
        case .pivot: return nil
        }
    }

    func ergaenzt(um neu: RundenNotiz) -> RundenNotiz {
        var e = neu
        e.goldStart = goldStart ?? neu.goldStart
        e.goldEnde = neu.goldEnde ?? goldEnde
        e.levelStart = levelStart ?? neu.levelStart
        e.level = neu.level ?? level
        e.hp = neu.hp ?? hp
        e.serie = serie ?? neu.serie
        e.rolls = rolls + neu.rolls
        e.shopGelesen = shopGelesen || neu.shopGelesen
        e.gekauft = gekauft + neu.gekauft.filter { !gekauft.contains($0) }
        if neu.traeger.isEmpty { e.traeger = traeger }
        if neu.lager.isEmpty { e.lager = lager }
        if neu.fehlt.isEmpty { e.fehlt = fehlt }
        e.raete = raete + neu.raete
        e.bild = neu.bild ?? bild
        e.kampfBild = neu.kampfBild ?? kampfBild
        e.kampfAb = kampfAb ?? neu.kampfAb
        e.kampfBis = neu.kampfBis ?? kampfBis
        e.compKey = neu.compKey ?? compKey
        e.daten = RundenDaten.zusammen(daten, neu.daten)
        return e
    }
}

struct Mitschnitt: Codable, Hashable {
    let id: String
    var runden: [RundenNotiz]
    var filme: [FilmTeil] = []

    var reicht: Bool { runden.filter { $0.stage >= 2 }.count >= 6 && (runden.last?.stage ?? 0) >= 3 }

    func befolgt(_ i: Int) -> Bool? { runden[i].befolgt(danach: runden.indices.contains(i + 1) ? runden[i + 1] : nil) }

    var gefolgt: (ja: Int, von: Int) {
        let alle = runden.indices.compactMap(befolgt)
        return (alle.filter { $0 }.count, alle.count)
    }

    var schluesselBilder: [RundenNotiz] {
        let mitBild = runden.filter { $0.bild != nil && $0.stage >= 2 }
        return Array(Dictionary(grouping: mitBild, by: \.stage).values.compactMap { $0.max { $0.runde < $1.runde } }.sorted { $0.runde < $1.runde }.suffix(4))
    }
}

struct Bestaetigt {
    private(set) var wert: Int?
    private var kandidat: Int?

    mutating func neu(_ w: Int?) -> Int? {
        guard let w else { return nil }
        defer { kandidat = w }
        guard w == kandidat else { return nil }
        wert = w
        return w
    }
}

@MainActor final class Rekorder: ObservableObject {
    static let bilderFuer = 20
    var beiSchluss: (() -> Void)?
    private(set) var filme: [FilmTeil] = []
    @Published private(set) var stand = 0
    let ordner: URL
    private(set) var runden: [RundenNotiz] = []
    private(set) var id: String?
    private var gold = Bestaetigt()
    private var level = Bestaetigt()
    private var kauf = Einkauf()
    private var shop: [String] = []
    private var wartend: [Bool: (runde: Runde, bild: CGImage)] = [:]
    private var speicher: [String: Mitschnitt] = [:]

    init(ordner: URL) { self.ordner = ordner }

    private var mitschnittOrdner: URL { ordner.appending(path: "mitschnitte", directoryHint: .isDirectory) }
    var bildOrdner: URL { ordner.appending(path: "partien", directoryHint: .isDirectory) }
    private func datei(_ id: String) -> URL { mitschnittOrdner.appending(path: "\(id).json") }

    func neueRunde(_ r: Runde, comp: Comp, jetzt: Date = Date()) {
        if let l = runden.last?.runde {
            if r == l { return }
            if r < l {
                guard (r.stage == 1 && l.stage >= 2) || (r.stage <= 2 && l.stage >= 4) else { return }
                schliesse()
            }
        }
        sichere()
        gold = Bestaetigt()
        level = Bestaetigt()
        kauf = Einkauf()
        shop = []
        runden.append(RundenNotiz(stage: r.stage, round: r.round, zeit: jetzt, comp: CompKopf(comp), compKey: comp.quelle))
    }

    private func trage(_ runde: Runde, _ tu: (inout RundenDaten) -> Void) {
        guard runde == runden.last?.runde else { return }
        aendere {
            var d = $0.daten ?? RundenDaten()
            tu(&d)
            $0.daten = d
        }
    }

    func zug(_ runde: Runde, _ plan: Zugplan, anteil: Double, _ lage: EngineLage, lager: [String], augments: [String], jetzt: Date = Date()) {
        guard let zeit = runden.last?.zeit, let rat = Spieldaten.rat(plan, sekunde: Int(jetzt.timeIntervalSince(zeit)), anteil: anteil) else { return }
        trage(runde) { d in
            d.merke(rat: rat)
            d.xp = d.xp ?? lage.xp
            d.hp = d.hp ?? lage.hp
            d.items = Spieldaten.sauber(lager)
            d.augments = augments.compactMap { Spieldaten.ausName($0) }
        }
    }

    func bestand(_ runde: Runde, _ stand: EigenerStand) { trage(runde) { $0.merke(stand: stand) } }

    func gegner(_ runde: Runde, _ gegner: [LeserFigur]) { trage(runde) { $0.merke(gegner: gegner) } }

    func mitspieler(_ runde: Runde, _ zug: MitZug) {
        guard let item = Spieldaten.schluessel(zug.item) else { return }
        trage(runde) { $0.ki = DatenItem(item: item, u: Spieldaten.schluessel(zug.unit)) }
    }

    func korrektur(_ runde: Runde, war: String?, ist: String, sterne: Int, bank: Bool) {
        let bisher = Spieldaten.schluessel(war)
        guard Spieldaten.schluessel(ist) != nil, bisher != ist else { return }
        trage(runde) { d in
            guard d.korrekturen.count < RundenDaten.korrekturHoechstens else { return }
            d.korrekturen.append(DatenKorrektur(war: bisher, ist: ist, s: sterne, ort: bank ? "bench" : "board"))
        }
    }

    private func aendere(_ tu: (inout RundenNotiz) -> Void) {
        guard !runden.isEmpty else { return }
        tu(&runden[runden.count - 1])
    }

    func hud(_ h: HudStand, jetzt: Date = Date()) {
        guard let letzte = runden.last else { return }
        let zeit = letzte.zeit
        if let g = gold.neu(h.gold) { aendere { $0.goldStart = $0.goldStart ?? g; $0.goldEnde = g } }
        if let l = level.neu(h.level) { aendere { $0.levelStart = $0.levelStart ?? l; $0.level = l } }
        guard !h.shopAlle.isEmpty else { return }
        kauf.neu(h.shopAlle)
        var rest = shop
        let dazu = h.shopAlle.filter { n in rest.firstIndex(of: n).map { rest.remove(at: $0) } == nil }.count
        let gerollt = !shop.isEmpty && dazu >= 3 && jetzt.timeIntervalSince(zeit) > 4
        shop = h.shopAlle
        let namen = kauf.gekauft.map { Daten.unit(fuer: $0)?.name ?? $0 }.sorted()
        let keys = Spieldaten.sauber(h.shopAlle.compactMap { Daten.unit(fuer: $0)?.bild })
        trage(letzte.runde) { $0.merke(shop: keys) }
        aendere { r in
            r.shopGelesen = true
            for n in namen where !r.gekauft.contains(n) { r.gekauft.append(n) }
            if gerollt { r.rolls += 1 }
        }
    }

    func serie(_ s: Serie) {
        guard runden.last?.serie == nil else { return }
        aendere { $0.serie = s.wert }
    }

    func items(_ l: ItemLage?) {
        guard let l else { return }
        aendere {
            $0.traeger = l.traeger.filter { !$0.items.isEmpty }.map { t in ItemNotiz(unit: t.unit.map { Daten.unit(fuer: $0)?.name ?? $0 }, items: t.items.map(ItemBuch.name)) }
            $0.lager = l.lager.map(ItemBuch.name)
        }
    }

    func rat(_ r: LiveRat, runde: Runde?, comp: Comp) {
        guard runde == nil || runde == runden.last?.runde else { return }
        aendere {
            $0.comp = CompKopf(comp)
            $0.compKey = comp.quelle
            $0.hp = r.hp ?? $0.hp
            $0.fehlt = r.fehlt
            $0.raete.append(RatNotiz(aktion: r.aktion.rawValue, schritt: r.schritt, empfehlung: Bildsprache.notiz(r), kaufen: r.kaufen, pivot: r.pivot.empfohlen ? r.pivot.comp : nil, gold: r.gold, level: r.level))
        }
    }

    func bild(_ b: CGImage, runde: Runde?, kampf: Bool = false) {
        guard let runde, runde == runden.last?.runde else { return }
        wartend[kampf] = (runde, b)
    }

    func kampf(_ laeuft: Bool, runde: Runde?, jetzt: Date = Date()) {
        guard laeuft, let runde, runde == runden.last?.runde else { return }
        aendere {
            $0.kampfAb = $0.kampfAb ?? jetzt
            $0.kampfBis = jetzt
        }
    }

    func film(_ t: FilmTeil) {
        filme.append(t)
        sichere()
    }

    func verbinde(_ partie: Partie?) {
        guard let partie, id != partie.id, !runden.isEmpty else { return }
        id = partie.id
        if let alt = lade(partie.id) {
            var alle = alt.runden
            for n in runden {
                if let i = alle.firstIndex(where: { $0.id == n.id }) { alle[i] = alle[i].ergaenzt(um: n) } else { alle.append(n) }
            }
            runden = alle.sorted { $0.runde < $1.runde }
            filme = alt.filme + filme
        }
    }

    private func sichere() {
        guard let id, !runden.isEmpty else { return }
        for (kampf, w) in wartend {
            guard let i = runden.firstIndex(where: { $0.runde == w.runde }) else { continue }
            let name = "\(id)-r\(w.runde.text)\(kampf ? "-kampf" : "").jpg"
            let url = bildOrdner.appending(path: name)
            try? FileManager.default.createDirectory(at: bildOrdner, withIntermediateDirectories: true)
            if kampf { runden[i].kampfBild = name } else { runden[i].bild = name }
            let bild = w.bild
            Task.detached(priority: .utility) {
                try? BildKompressor.zuJpegDaten(bild, maxBreite: 1280, qualitaet: 0.6)?.write(to: url, options: .atomic)
            }
        }
        wartend = [:]
        let m = Mitschnitt(id: id, runden: runden, filme: filme)
        speicher[id] = m
        try? FileManager.default.createDirectory(at: mitschnittOrdner, withIntermediateDirectories: true)
        try? JSONEncoder().encode(m).write(to: datei(id), options: .atomic)
    }

    func schliesse() {
        sichere()
        beiSchluss?()
        runden = []
        filme = []
        id = nil
        wartend = [:]
        stand += 1
    }

    func lade(_ id: String) -> Mitschnitt? {
        if let m = speicher[id] { return m }
        guard let d = try? Data(contentsOf: datei(id)), let m = try? JSONDecoder().decode(Mitschnitt.self, from: d) else { return nil }
        speicher[id] = m
        return m
    }

    func ersetze(_ m: Mitschnitt) { speicher[m.id] = m }

    func loesche(_ id: String) {
        for u in rundenBilder(id) + videos(id) + [datei(id)] { try? FileManager.default.trashItem(at: u, resultingItemURL: nil) }
        speicher[id] = nil
        stand += 1
    }

    private func rundenBilder(_ id: String) -> [URL] {
        let alle = (try? FileManager.default.contentsOfDirectory(at: bildOrdner, includingPropertiesForKeys: nil)) ?? []
        return alle.filter { $0.lastPathComponent.hasPrefix("\(id)-r") }
    }

    func videos(_ id: String) -> [URL] {
        (lade(id)?.filme ?? []).map { ordner.appending(path: "videos/\(($0.datei as NSString).lastPathComponent)") }.filter { FileManager.default.fileExists(atPath: $0.path) }
    }

    func raeumeAuf(_ partien: [Partie], videosFuer: Int) {
        for p in partien.filter({ !videos($0.id).isEmpty }).dropFirst(videosFuer) { videos(p.id).forEach { try? FileManager.default.removeItem(at: $0) } }
        for p in partien.dropFirst(Self.bilderFuer) { rundenBilder(p.id).forEach { try? FileManager.default.removeItem(at: $0) } }
    }

    func bildBogen(_ m: Mitschnitt) -> AnalyseBilder? {
        let teile = m.schluesselBilder.compactMap { n -> (String, CGImage)? in
            guard let name = n.bild, let b = FilmBilder.foto(bildOrdner.appending(path: name)) else { return nil }
            return (n.id, b)
        }
        guard !teile.isEmpty else { return nil }
        guard let jpeg = Bildraster.jpeg(teile.map(\.1), spalten: teile.count == 1 ? 1 : 2, breite: 1200, hoehe: 675) else { return nil }
        return AnalyseBilder(jpegs: [jpeg], text: "Das Bild zeigt von links nach rechts und oben nach unten das Spielfeld in den Runden \(teile.map(\.0).joined(separator: ", ")).")
    }
}
