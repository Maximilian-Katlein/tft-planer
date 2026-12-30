import Foundation

struct TraitBuch: Codable {
    let patch: String
    let traits: [String: Int]
    let units: [String: [String]]
    var rollen: [String: String]? = nil
    var einzeln: [String: String]? = nil
    var zufaellig: [String]? = nil
    var sterne: [String]? = nil

    static let stufennamen = ["Rising Star": "Indie", "Superstar": "Indie"]

    var eindeutig: [String: String] { (einzeln ?? [:]).filter { Self.stufennamen[$0.key] == nil } }

    var brettTraits: [String: Int] {
        traits.merging(eindeutig.mapValues { _ in 1 }) { a, _ in a }.filter { zufaellig?.contains($0.key) != true }
    }

    var brettUnits: [String: [String]] {
        var aus = units.mapValues { $0.filter { zufaellig?.contains($0) != true } }
        for (t, u) in eindeutig.sorted(by: { $0.key < $1.key }) where aus[u]?.contains(t) == false { aus[u]?.append(t) }
        return aus
    }

    static let leer = TraitBuch(patch: "", traits: [:], units: [:])
}

struct TraitWeg: Hashable {
    let raus: [String]
    let rein: [String]
}

struct TraitLuecke: Hashable {
    let trait: String
    let units: [String]
}

struct TraitPlan: Hashable {
    let ziel: Int
    let aktiv: [String]
    let fast: [TraitLuecke]
    let weg: TraitWeg?
}

enum Traits {
    static let buch: TraitBuch = (try? Data(contentsOf: Daten.ordner.appending(path: "traits.json"))).flatMap { try? JSONDecoder().decode(TraitBuch.self, from: $0) } ?? .leer
    private static let sperre = NSLock()
    private static var merker: [String: [TraitWeg]] = [:]

    static func zaehle(_ board: [String]) -> [String: Int] {
        Set(board).flatMap { buch.units[$0] ?? [] }.reduce(into: [:]) { $0[$1, default: 0] += 1 }
    }

    static func aktiv(_ board: [String]) -> [String] {
        zaehle(board).filter { $0.value >= buch.traits[$0.key] ?? .max }.keys.sorted()
    }

    static func plan(_ comp: Comp, ohne unit: String, ziel: Int, plaetze: Int, gesperrt: Set<String>, gekauft: Set<String>) -> TraitPlan {
        let board = comp.board.map(\.bild).filter { $0 != unit && buch.units[$0] != nil }
        let frei = buch.units.keys.filter { $0 != unit && !board.contains($0) && (!gesperrt.contains($0) || gekauft.contains($0)) }
            .compactMap { Daten.unitOderStart($0) }.filter { $0.kosten <= 4 }
            .sorted { ($0.kosten, $0.bild) < ($1.kosten, $1.bild) }
        let zahl = zaehle(board)
        let fast = zahl.filter { $0.value == (buch.traits[$0.key] ?? .max) - 1 }.keys.sorted().compactMap { t -> TraitLuecke? in
            let u = frei.filter { buch.units[$0.bild]!.contains(t) }.prefix(3).map(\.bild)
            return u.isEmpty ? nil : TraitLuecke(trait: t, units: Array(u))
        }
        let carrys = Set((comp.aufstellung ?? []).filter { $0.rolle == "carry" }.map(\.bild))
        let traeger = Set(comp.items.map(\.unit.bild))
        let alle = wege(board, frei.map(\.bild), fest: carrys, ziel: ziel, plaetze: plaetze)
        let kosten = Dictionary(frei.map { ($0.bild, gekauft.contains($0.bild) ? 0 : $0.kosten) }) { a, _ in a }
        func rang(_ w: TraitWeg) -> (Int, Int, String) {
            (w.raus.filter(traeger.contains).count, w.rein.reduce(0) { $0 + kosten[$1, default: 9] }, (w.raus + w.rein).joined(separator: ","))
        }
        return TraitPlan(ziel: ziel, aktiv: aktiv(board), fast: fast, weg: alle.min { rang($0) < rang($1) })
    }

    static func wege(_ board: [String], _ frei: [String], fest: Set<String>, ziel: Int, plaetze: Int) -> [TraitWeg] {
        let key = "\(board)|\(frei)|\(fest.sorted())|\(ziel)|\(plaetze)"
        sperre.lock()
        defer { sperre.unlock() }
        if let da = merker[key] { return da }
        let namen = buch.traits.keys.sorted()
        let nr = Dictionary(uniqueKeysWithValues: namen.enumerated().map { ($1, $0) })
        let schwelle = namen.map { buch.traits[$0]! }
        func ids(_ u: String) -> [Int] { (buch.units[u] ?? []).compactMap { nr[$0] } }
        let freiIds = frei.map(ids)
        var aus: [TraitWeg] = []
        for raus in 0...2 where aus.isEmpty {
            for weg in auswahl(board.filter { !fest.contains($0) }, raus) {
                let rest = board.filter { !weg.contains($0) }
                let offen = plaetze - rest.count
                guard (1...3).contains(offen) else { continue }
                var zahl = [Int](repeating: 0, count: namen.count)
                var aktiv = 0
                func dazu(_ t: [Int]) { for i in t { zahl[i] += 1; if zahl[i] == schwelle[i] { aktiv += 1 } } }
                func ab(_ t: [Int]) { for i in t { if zahl[i] == schwelle[i] { aktiv -= 1 }; zahl[i] -= 1 } }
                rest.forEach { dazu(ids($0)) }
                var rein: [Int] = []
                func suche(_ ab0: Int, _ tiefe: Int) {
                    if tiefe == 0 {
                        if aktiv >= ziel { aus.append(TraitWeg(raus: weg, rein: rein.map { frei[$0] })) }
                        return
                    }
                    var i = ab0
                    while i < frei.count {
                        dazu(freiIds[i]); rein.append(i)
                        suche(i + 1, tiefe - 1)
                        rein.removeLast(); ab(freiIds[i])
                        i += 1
                    }
                }
                suche(0, offen)
            }
        }
        merker[key] = aus
        return aus
    }

    private static func auswahl(_ a: [String], _ n: Int) -> [[String]] {
        if n == 0 { return [[]] }
        return a.indices.flatMap { i in auswahl(Array(a[(i + 1)...]), n - 1).map { [a[i]] + $0 } }
    }
}
