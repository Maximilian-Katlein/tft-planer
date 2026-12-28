import Foundation

enum Rang: String, CaseIterable, Identifiable {
    case ohne, eisen, gold, platin, smaragd, diamant, meister

    var id: String { rawValue }
    var statistik: String { self == .ohne ? Rang.eisen.rawValue : rawValue }

    func titel(_ s: Sprache) -> String {
        switch self {
        case .ohne: L("Ohne Rang", "Unranked", s)
        case .eisen: L("Eisen bis Silber", "Iron to Silver", s)
        case .gold: "Gold"
        case .platin: L("Platin", "Platinum", s)
        case .smaragd: L("Smaragd", "Emerald", s)
        case .diamant: L("Diamant", "Diamond", s)
        case .meister: L("Master und höher", "Master and above", s)
        }
    }
}

struct Zweisprachig: Codable, Hashable {
    let de, en: String
    func text(_ s: Sprache) -> String { s == .en ? en : de }
}

struct ItemAlternative: Codable, Hashable {
    let unit: UnitInfo
    let items: [ItemInfo]
    let schnitt: String?
}

struct ItemPlan: Codable, Hashable {
    let reihenfolge: [ItemInfo]
    let komponenten: [ItemInfo]
    let alternativen: [ItemAlternative]
}

extension Comp {
    func schnitt(fuer rang: Rang) -> String {
        raenge?[rang.statistik].map { String(format: "%.2f", $0) } ?? schnitt
    }

    func behalten(ab phaseIndex: Int) -> Set<String> {
        let kommend = phasen.dropFirst(min(max(0, phaseIndex), phasen.count - 1))
        let traeger = items + kommend.flatMap { $0.halter ?? [] }
        return Set(kommend.flatMap(\.board).map(\.bild) + board.map(\.bild) + traeger.map(\.unit.bild))
    }

    func itemZeilen(phaseIndex: Int) -> [String] {
        func liste(_ i: [ItemInfo]) -> String { i.map(\.name).joined(separator: ", ") }
        var z: [String] = []
        if let p = itemplan, !p.reihenfolge.isEmpty {
            z.append("Item-Reihenfolge: \(p.reihenfolge.map(\.name).joined(separator: " > ")). Komponenten: \(liste(p.komponenten)).")
        }
        if phasen.indices.contains(phaseIndex) {
            let p = phasen[phaseIndex]
            if let h = p.halter, !h.isEmpty {
                z.append("Jetzt trägt: \(h.map { "\($0.unit.name) = \(liste($0.items))" }.joined(separator: "; ")).")
            }
            if let t = p.itemText { z.append("Items in dieser Phase: \(t.de)") }
        }
        if let a = itemplan?.alternativen, !a.isEmpty {
            z.append("Gute Alternativen: \(a.map { "\($0.unit.name) = \(liste($0.items))" }.joined(separator: "; ")).")
        }
        return z
    }
}

extension Plan {
    func reihenfolge(fuer rang: Rang) -> [Int] {
        guard comps.contains(where: { $0.raenge?[rang.statistik] != nil }) else { return Array(comps.indices) }
        let werte = comps.map { $0.raenge?[rang.statistik] ?? Double($0.schnitt) ?? 9 }
        return comps.indices.sorted { (werte[$0], $0) < (werte[$1], $1) }
    }
}
