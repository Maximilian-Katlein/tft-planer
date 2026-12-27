import Foundation

struct Wechsel: Codable, Hashable {
    let anfang, von, zu: Int
    let runde: String
    let zeit: Date

    var stage: Int { Runde.lesen(runde)?.stage ?? 0 }

    func gilt(comps: Int, jetzt: Date = Date()) -> Bool {
        jetzt.timeIntervalSince(zeit) < 3600 && [anfang, von, zu].allSatisfy { (0..<comps).contains($0) } && von != zu
    }

    func zeile(_ comps: [Comp]) -> String {
        """
        PLANWECHSEL: Auf \(runde) von \(comps[von].name) auf \(comps[zu].name) gewechselt. Der Wechsel ist entschieden und gilt bis zum Ende der Partie.
        Führe ihn jede Runde ein Stück weiter: Units, Items, Level und Rollen für \(comps[zu].name). Alte Units sind nur Übergang: erst ersetzen, dann verkaufen. Eine alte Unit mit drei Sternen bleibt auf dem Board. Rolle und kaufe nicht mehr für \(comps[von].name).
        """
    }

    func hinweis(_ comps: [Comp], _ s: Sprache) -> String {
        L("Gewechselt auf \(runde), vorher \(comps[von].fuer(s).name) · ⌃⌥P zurück", "Pivoted at \(runde) from \(comps[von].fuer(s).name) · ⌃⌥P to undo", s)
    }
}
