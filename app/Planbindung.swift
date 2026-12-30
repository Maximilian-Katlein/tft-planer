import Foundation

struct PlanStimmen {
    private var ziel: Int?
    private var runden: Set<String> = []

    func mit(_ z: Int, _ runde: String) -> Int { z == ziel ? runden.union([runde]).count : 1 }

    mutating func merke(_ z: Int?, _ runde: String) {
        if z != ziel { runden = [] }
        ziel = z
        if z != nil { runden.insert(runde) }
    }
}

enum Planbindung {
    static func punkte(_ i: Int, _ p: [StartPassung]) -> Double { p.first { $0.comp == i }?.punkte ?? 0 }

    static func gebunden(_ i: Int, _ p: [StartPassung]) -> Bool { (p.first { $0.comp == i }?.zeichen ?? 0) >= 2 }

    static func klarBesser(_ ziel: Int, als jetzt: Int, _ p: [StartPassung]) -> Bool { punkte(ziel, p) >= punkte(jetzt, p) + 2 }

    static func noetig(_ ziel: Int, jetzt: Int, _ p: [StartPassung], festgelegt: Bool, rivale: Bool) -> Int {
        if rivale { return 1 }
        let mehr = punkte(ziel, p) - punkte(jetzt, p), n = mehr >= 2 ? 1 : mehr > -2 ? 2 : 3
        return festgelegt ? max(2, n) : n
    }

    static func zeile(_ jetzt: Int, _ p: [StartPassung], _ comps: [Comp]) -> String? {
        guard let eigen = p.first(where: { $0.comp == jetzt }), gebunden(jetzt, p) else { return nil }
        let andere = p.filter { $0.comp != jetzt }.max { $0.punkte < $1.punkte }
        guard eigen.punkte > (andere?.punkte ?? 0) - 2 else { return nil }
        let zeichen = eigen.units.map(Daten.unitName) + eigen.komponenten.map(ItemBuch.name) + eigen.augments
        return "BINDUNG: Für \(comps[jetzt].name) sprechen schon \(zeichen.joined(separator: ", ")). Keine andere Comp passt klar besser. Bleib dabei."
    }

    static func halte(_ rat: LiveRat, jetzt: Int, ziel: Int, _ p: [StartPassung], _ comps: [Comp], _ s: Sprache, dazu: Set<String> = []) -> LiveRat {
        let comp = comps[jetzt], name = comp.fuer(s).name, neu = comps[ziel].fuer(s).name
        let units = (p.first { $0.comp == jetzt }?.units ?? []).prefix(3).map(Daten.unitName).joined(separator: ", ")
        let eigene = Set((comp.board + comp.phasen.flatMap(\.board)).map { $0.name.lowercased() } + dazu.map { Daten.unitName($0).lowercased() })
        var r = rat
        r.aktion = .halten
        r.pivot = PivotHinweis(empfohlen: false, comp: nil, grund: "")
        r.pivotCompIndex = nil
        r.kaufen = rat.kaufen.filter { eigene.contains($0.lowercased()) }
        r.itemsTipp = nil
        r.boardTipp = nil
        r.aufstellung = []
        r.fehlt = []
        r.ablauf = []
        r.schritt = L("Bleib bei \(name)", "Stay on \(name)", s)
        r.empfehlung = gebunden(jetzt, p) && !klarBesser(ziel, als: jetzt, p)
            ? L("Du hast schon \(units). Mach diese Units stärker.", "You already have \(units). Upgrade these units.", s)
            : L("\(neu) wäre möglich. Die App stellt erst um, wenn es nächste Runde immer noch besser passt.", "\(neu) is possible. The app only switches if it still fits better next round.", s)
        return r
    }
}
