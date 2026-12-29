import Foundation

struct Bereich: Codable, Hashable {
    let von: Int?
    let bis: Int?

    func enthaelt(_ wert: Int) -> Bool { wert >= (von ?? Int.min) && wert <= (bis ?? Int.max) }
}

struct Regel: Codable, Hashable {
    let id: String
    let thema: String
    let ab: String?
    let bis: String?
    let level: Bereich?
    let gold: Bereich?
    let hp: Bereich?
    let stil: [String]?
    let units: [String]?
    let prio: Int
    let sofort: Bool?
    let de: String
    let en: String
    let quelle: String?
    let patch: String?
    var rang: [String]? = nil
    var zeitlos: Bool? = nil
    var serie: Flamme? = nil

    func text(_ s: Sprache) -> String { s == .en ? en : de }
}

struct WissensBasis: Codable {
    let patch: String
    let stand: String
    let grundlagen: [GrundlagenText]
    let regeln: [Regel]
    var starter: [Starter]? = nil
    var denkweise: [GrundlagenText]? = nil

    static let leer = WissensBasis(patch: "", stand: "", grundlagen: [], regeln: [])

    var zeitlos: WissensBasis {
        WissensBasis(patch: patch, stand: stand, grundlagen: grundlagen.filter { $0.zeitlos == true }, regeln: regeln.filter { $0.zeitlos == true }, denkweise: denkweise)
    }

    func passend(zu planPatch: String) -> WissensBasis {
        func set(_ p: String) -> Substring? { p.split(separator: ".").first }
        guard let a = set(planPatch), let b = set(patch), a != b else { return self }
        return zeitlos
    }

    func grundlagen(fuer rang: Rang) -> [GrundlagenText] {
        grundlagen.filter { $0.rang?.contains(rang.rawValue) ?? true }
    }
}

struct GrundlagenText: Codable, Hashable {
    let de: String
    let en: String
    var rang: [String]? = nil
    var zeitlos: Bool? = nil
    var id: String? = nil
}

struct SpielLage: Hashable {
    var runde: Runde?
    var level: Int?
    var gold: Int?
    var hp: Int?
    var stil: String
    var units: Set<String>
    var rang: Rang
    var serie: Serie?

    init(runde: Runde?, level: Int?, gold: Int?, hp: Int?, comp: Comp, rang: Rang = .ohne, serie: Serie? = nil) {
        self.rang = rang
        self.serie = serie
        self.runde = runde
        self.level = level
        self.gold = gold
        self.hp = hp
        stil = Self.stilSchluessel(comp.stil)
        units = Set(comp.board.map(\.bild))
    }

    static func stilSchluessel(_ text: String) -> String {
        let t = text.lowercased()
        let ziffer = t.last(where: \.isNumber).map(String.init) ?? ""
        if t.contains("reroll") { return "reroll" + ziffer }
        if t.contains("fast") { return "fast" + ziffer }
        return t
    }
}

enum Wissen {
    static let basis: WissensBasis = {
        guard let data = try? Data(contentsOf: Daten.ordner.appending(path: "wissen.json")),
              let b = try? JSONDecoder().decode(WissensBasis.self, from: data) else { return .leer }
        return b
    }()

    private static func pruefe(_ bereich: Bereich?, _ wert: Int?) -> Bool? {
        guard let bereich else { return true }
        guard let wert else { return nil }
        return bereich.enthaelt(wert)
    }

    static func punkte(_ r: Regel, _ l: SpielLage, nurSicher: Bool) -> Int? {
        if let rang = r.rang, !rang.contains(l.rang.rawValue) { return nil }
        var punkte = r.prio * 10
        if r.ab != nil || r.bis != nil {
            if let runde = l.runde {
                if let ab = r.ab.flatMap(Runde.lesen), runde < ab { return nil }
                if let bis = r.bis.flatMap(Runde.lesen), runde > bis { return nil }
                punkte += 6
            } else if nurSicher { return nil }
        }
        for (bereich, wert) in [(r.level, l.level), (r.gold, l.gold), (r.hp, l.hp)] {
            switch pruefe(bereich, wert) {
            case .some(false): return nil
            case .none: if nurSicher { return nil }; punkte -= 4
            case .some(true): if bereich != nil { punkte += 5 }
            }
        }
        if let art = r.serie {
            if let s = l.serie {
                guard s.laeuft, s.flamme == art else { return nil }
                punkte += 10
            } else if nurSicher { return nil }
        }
        if let stil = r.stil, !stil.isEmpty {
            guard stil.contains(where: { $0 == l.stil || (l.stil.hasPrefix($0) && !$0.isEmpty) }) else { return nil }
            punkte += 7
        }
        if let units = r.units, !units.isEmpty {
            guard units.contains(where: l.units.contains) else { return nil }
            punkte += 7
        }
        return punkte
    }

    static func auswahl(_ lage: SpielLage, aus basis: WissensBasis = Wissen.basis, maximal: Int = 10, jeThema: Int = 3) -> [Regel] {
        let gewertet = basis.regeln.enumerated().compactMap { idx, r in
            punkte(r, lage, nurSicher: false).map { (idx: idx, regel: r, punkte: $0) }
        }.sorted { ($0.punkte, -$0.idx) > ($1.punkte, -$1.idx) }
        var anzahl: [String: Int] = [:]
        var erg: [Regel] = []
        for g in gewertet {
            guard anzahl[g.regel.thema, default: 0] < jeThema else { continue }
            anzahl[g.regel.thema, default: 0] += 1
            erg.append(g.regel)
            if erg.count >= maximal { break }
        }
        return erg
    }

    static func sofortRegel(_ lage: SpielLage, aus basis: WissensBasis = Wissen.basis) -> Regel? {
        var beste: (regel: Regel, punkte: Int)?
        for r in basis.regeln where r.sofort == true {
            guard let p = punkte(r, lage, nurSicher: true) else { continue }
            if beste == nil || p > beste!.punkte { beste = (r, p) }
        }
        return beste?.regel
    }
}
