import Foundation

extension Comp {
    func zielBoard(level: Int?, phaseIndex: Int) -> [UnitInfo] {
        guard !phasen.isEmpty else { return board }
        let jetzt = min(max(0, phaseIndex), phasen.count - 1)
        guard let level else { return phasen[jetzt].board }
        let i = (0...jetzt).last { phasen[$0].board.count <= level } ?? jetzt
        var ziel = phasen[i].board
        for u in phasen.dropFirst(i + 1).flatMap(\.board) + board where ziel.count < level && !ziel.contains(where: { $0.bild == u.bild }) { ziel.append(u) }
        return ziel
    }

    func fehlend(_ namen: [String], level: Int?, phaseIndex: Int, gekauft: Set<String> = []) -> [UnitInfo] {
        let ziel = zielBoard(level: level, phaseIndex: phaseIndex)
        var gesehen = Set<String>()
        return namen.compactMap { n in
            guard let u = Daten.unit(fuer: n), !gekauft.contains(u.bild), gesehen.insert(u.bild).inserted else { return nil }
            return ziel.first { $0.bild == u.bild }
        }
    }

    func zielZeilen(level: Int?, phaseIndex: Int, fehlt: [UnitInfo]) -> [String] {
        let ziel = zielBoard(level: level, phaseIndex: phaseIndex)
        var z = ["Zielboard\(level.map { " für Level \($0)" } ?? ""): \(ziel.map { "\($0.name) (\($0.kosten))" }.joined(separator: ", "))"]
        if !fehlt.isEmpty { z.append("Fehlte zuletzt im Zielboard: \(fehlt.map(\.name).joined(separator: ", "))") }
        return z
    }
}
