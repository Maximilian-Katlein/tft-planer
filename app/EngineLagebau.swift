import Foundation

struct XpGedaechtnis {
    private var gelesen: (level: Int, xp: Int, zeit: Int)?
    private var aufstieg: (level: Int, zeit: Int)?

    private static func zeit(_ r: Runde) -> Int { r.stage < 2 ? r.round : 4 + (r.stage - 2) * 7 + r.round }

    mutating func stand(level: Int, gelesen neu: Int?, runde: Runde) -> Int? {
        guard (2..<Engine.xps.count).contains(level) else { return neu }
        let voll = Engine.xps[level], jetzt = Self.zeit(runde)
        if let x = neu {
            gelesen = (level, x, jetzt)
            aufstieg = nil
            return x
        }
        guard let g = gelesen, level >= g.level else { return voll / 2 }
        if level == g.level { return min(voll - 1, g.xp + 2 * max(0, jetzt - g.zeit)) }
        let a = aufstieg.flatMap { $0.level == level ? $0 : nil } ?? (level: level, zeit: jetzt)
        aufstieg = a
        return min(voll - 1, 2 * max(0, jetzt - a.zeit))
    }
}

struct EngineHud {
    private static let warten = 2.5
    private static let runter = 10
    private static let rauf = 20
    private static let bestaetigung = 10
    private(set) var stand: HudStand?
    private var vorher: HudStand?
    private var seit = Date.distantPast
    private var anwaerter: Int?
    private var goldOffen = false
    private var shopOffen = false

    mutating func lies(_ hud: HudStand) {
        let alt = stand
        if !goldOffen, let neu = hud.gold, let bisher = alt?.gold, bisher - neu > Self.runter || neu - bisher > Self.rauf {
            let bestaetigt = anwaerter.map { abs(neu - $0) <= Self.bestaetigung || ($0 < bisher ? neu < $0 : neu > $0) } ?? false
            guard bestaetigt else { return anwaerter = neu }
        }
        if hud.gold != nil {
            anwaerter = nil
            goldOffen = false
        }
        let shopAusRunde = !shopOffen
        if !hud.shopAlle.isEmpty { shopOffen = false }
        guard let alt else { return stand = hud }
        let level = hud.level ?? alt.level, gold = hud.gold ?? alt.gold
        let shopFehlt = shopAusRunde && hud.shopAlle.isEmpty && gold == alt.gold
        stand = HudStand(level: level, gold: gold, shopNamen: hud.shopNamen, shopAlle: shopFehlt ? alt.shopAlle : hud.shopAlle, xp: hud.xp,
                         plaetze: shopFehlt ? alt.plaetze : hud.plaetze)
    }

    mutating func neueRunde(_ jetzt: Date = Date()) {
        vorher = stand
        seit = jetzt
        anwaerter = nil
        goldOffen = true
        shopOffen = true
    }

    func frisch(_ jetzt: Date = Date()) -> Bool {
        guard !goldOffen else { return false }
        guard let vorher, let stand else { return true }
        return jetzt.timeIntervalSince(seit) >= Self.warten || stand.gold != vorher.gold && !stand.shopAlle.isEmpty && stand.shopAlle != vorher.shopAlle
    }
}

struct RivalenMalus {
    private static let abzug = 0.3
    private var gemieden: Set<String> = []

    mutating func wende(_ bonus: inout [String: Double], _ warnung: RivalenWarnung?, _ quelle: String?) {
        if warnung?.rat == .wechseln, let quelle { gemieden.insert(quelle) }
        for q in gemieden { bonus[q] = max(-1, (bonus[q] ?? 0) - Self.abzug) }
    }
}

struct EngineEingabe {
    var runde: Runde?
    var hud: HudStand?
    var hp: Int?
    var serie: Int?
    var brett: BrettKenntnis?
    var kopien: [String: Int] = [:]
    var gesehen: [String: Int] = [:]
    var items: ItemLage?
    var figuren: FigurenStand?
    var stand: EigenerStand? = nil
    var fertig: [String: Int] = [:]
}

enum EngineLagebau {
    static let brettSchwelle = 0.25
    static let brettAlter = 7

    static func baue(_ e: EngineEingabe, _ engine: Engine, merker: inout XpGedaechtnis, schluessel: (String) -> String) -> EngineLage? {
        guard let runde = e.runde, let hud = e.hud, let level = hud.level, let gold = hud.gold else { return nil }
        let kenntnis = e.brett.flatMap { (0...brettAlter).contains(Engine.zeit(runde) - Engine.zeit($0.runde)) ? $0 : nil }
        var brett = (kenntnis?.units ?? [:]).filter { $0.value > brettSchwelle }
        var traits: [String: Int] = [:], traitFolge: [String] = []
        for t in kenntnis?.traits ?? [] {
            guard let zahl = t.zahl else { continue }
            if traits[t.name] == nil { traitFolge.append(t.name) }
            traits[t.name] = zahl
        }
        let items = (e.items?.lager ?? []) + (e.items?.traeger ?? []).flatMap(\.items)
        var figuren: Int? = e.figuren.flatMap { f in
            let z = min(f.sterne.count, level + 1)
            return f.runde == runde && z >= level - 2 ? z : nil
        }
        var kopien = umgeschluesselt(e.kopien, schluessel)
        if let stand = e.stand, Bestand.verlaesslich(stand) {
            brett = Dictionary(stand.brett.compactMap(\.unit).filter { engine.buch.kosten($0) > 0 }.map { ($0, 1.0) }) { a, _ in a }
            kopien = Bestand.kopien(stand).filter { engine.buch.kosten($0.key) > 0 }
            figuren = min(stand.brett.count, level + 1)
        } else if let teils = e.stand {
            kopien.merge(Bestand.kopien(teils).filter { engine.buch.kosten($0.key) > 0 }) { max($0, $1) }
        }
        kopien.merge(e.fertig.filter { engine.buch.kosten($0.key) > 0 }) { max($0, $1) }
        return EngineLage(level: level, xp: merker.stand(level: level, gelesen: hud.xp, runde: runde), gold: gold,
                          hp: e.hp ?? engine.lageTabelle(runde)?.hp[1] ?? 100, serie: e.serie, brett: brett, traits: traits, traitFolge: traitFolge, kopien: kopien,
                          gesehen: umgeschluesselt(e.gesehen, schluessel), komponenten: items.filter { ItemBuch.nach[$0]?.art == .komponente },
                          fertig: items.filter { ItemBuch.nach[$0].map { $0.art != .komponente && $0.art != .werkzeug } ?? true }.map { ItemBuch.nach[$0]?.zaehltAls ?? $0 },
                          figuren: figuren, runde: runde, shop: shop(hud, schluessel), stueck: kopien)
    }

    private static func umgeschluesselt(_ werte: [String: Int], _ schluessel: (String) -> String) -> [String: Int] {
        var aus: [String: Int] = [:]
        for (k, v) in werte.sorted(by: { $0.key < $1.key }) { aus[schluessel(k), default: 0] += v }
        return aus
    }

    private static func shop(_ hud: HudStand, _ schluessel: (String) -> String) -> [String?] {
        var rest = hud.shopAlle
        var plaetze = [String?](repeating: nil, count: 5)
        for (i, k) in (hud.plaetze ?? []).prefix(5).enumerated() {
            if let k, let j = rest.firstIndex(of: k) {
                rest.remove(at: j)
                plaetze[i] = k
            }
        }
        for i in plaetze.indices where plaetze[i] == nil && !rest.isEmpty { plaetze[i] = rest.removeFirst() }
        return plaetze.map { $0.map(schluessel) }
    }

    static func schluessel(_ champion: String, _ engine: Engine, _ comp: Comp) -> String {
        if engine.buch.kosten(champion) > 0 { return champion }
        let eigene = (comp.board + comp.phasen.flatMap(\.board)).first { champKey($0.name) == champion }
        return eigene?.bild ?? Daten.unitOderStart(champion)?.bild ?? champion
    }

    static func augmentmalus(_ runde: String) -> Double {
        guard let r = Runde.lesen(runde), r.stage > 2 else { return 1 }
        return r.stage == 3 ? 0.6 : 0.3
    }

    static func bonus(_ genommen: [GewaehltesAugment], _ comps: [Comp]) -> [String: Double] {
        let sicher = genommen.filter(\.sicher)
        guard !sicher.isEmpty else { return [:] }
        var bonus: [String: Double] = [:]
        for c in comps {
            guard let q = c.quelle else { continue }
            let zuege = sicher.map { (zug: AugmentPlaner.zug($0.info, c), malus: augmentmalus($0.runde)) }
            if let malus = zuege.filter({ $0.zug < 0 }).map(\.malus).max() { bonus[q] = -malus } else if zuege.contains(where: { $0.zug > 0 }) { bonus[q] = 0.6 }
        }
        return bonus
    }
}
