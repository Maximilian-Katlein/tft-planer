import Foundation

enum CoachStil: String, CaseIterable, Identifiable, Codable {
    case normal, sologesang, engine

    var id: String { rawValue }
    var titel: String {
        switch self {
        case .normal: "Normal"
        case .sologesang: "Sologesang"
        case .engine: "Engine"
        }
    }

    func hinweis(_ s: Sprache) -> String {
        switch self {
        case .sologesang:
            L("Denkt und entscheidet nach dem Spielstil von Sologesang, ausgewertet aus seinen öffentlichen Videos, dazu Tipps aus einer Coaching-Partie. Kein offizielles Angebot von Sologesang.",
              "Thinks and decides in Sologesang's play style, based on his public videos, plus tips from a coached game. Not an official Sologesang product.", s)
        case .normal:
            L("Der bisherige Coach mit dem Standardplan.", "The regular coach with the standard plan.", s)
        case .engine:
            L("Rechnet jede Lage selbst durch: Tempo, Käufe und Richtung über alle 50 Comps, gelernt aus gemessenen Partien sehr starker Spieler. Die KI ergänzt nur Details.",
              "Calculates every spot itself: tempo, buys and direction across all 50 comps, learned from measured games of very strong players. The AI only adds details.", s)
        }
    }
}

struct StilWissen: Codable {
    let denkweise: [GrundlagenText]
    let regeln: [Regel]
    let ohne: [String]

    static func lade(_ stil: CoachStil) -> StilWissen? {
        guard stil == .sologesang, let data = try? Data(contentsOf: Daten.ordner.appending(path: "coach_\(stil.rawValue).json")) else { return nil }
        return try? JSONDecoder().decode(StilWissen.self, from: data)
    }

    func auf(_ basis: WissensBasis) -> WissensBasis {
        WissensBasis(patch: basis.patch, stand: basis.stand,
                     grundlagen: basis.grundlagen.filter { g in g.id.map { !ohne.contains($0) } ?? true },
                     regeln: regeln + basis.regeln.filter { !ohne.contains($0.id) },
                     starter: basis.starter, denkweise: denkweise)
    }
}

extension Wissen {
    private static let stile: [CoachStil: WissensBasis] = Dictionary(uniqueKeysWithValues: CoachStil.allCases.map { ($0, StilWissen.lade($0)?.auf(basis) ?? basis) })
    static func basis(fuer stil: CoachStil) -> WissensBasis { stile[stil] ?? basis }
}

struct CoachVergleich: Hashable, Identifiable {
    let stil: CoachStil
    let schnitt: Double
    let gewertet: Int
    var id: CoachStil { stil }

    static func von(_ partien: [Partie]) -> [CoachVergleich] {
        let je = CoachStil.allCases.compactMap { stil -> CoachVergleich? in
            let b = PartienBilanz(partien.filter { $0.coach == stil && $0.platz != nil })
            return b.schnitt.map { CoachVergleich(stil: stil, schnitt: $0, gewertet: b.gewertet) }
        }
        return je.contains { $0.stil != .normal } ? je : []
    }

    func text(_ s: Sprache) -> String {
        let z = String(format: "%.1f", schnitt).replacingOccurrences(of: ".", with: s == .de ? "," : ".")
        return L("Coach \(stil.titel): Schnitt \(z) aus \(gewertet) \(gewertet == 1 ? "Partie" : "Partien")",
                 "\(stil.titel) coach: average \(z) over \(gewertet) \(gewertet == 1 ? "game" : "games")", s)
    }
}
