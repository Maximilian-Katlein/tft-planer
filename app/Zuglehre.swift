import Foundation

struct Zuglehre: Decodable {
    struct Gewichte: Decodable { let eins, zwei, kosten, stern, satz, satzunit, ende: Double }

    static let leer = Zuglehre(gewicht: Gewichte(eins: 0, zwei: 0, kosten: 0, stern: 0, satz: 0, satzunit: 0, ende: 0), items: [:], felder: [:])
    static let buch: Zuglehre = (try? Data(contentsOf: Daten.ordner.appending(path: "zuglehre.json"))).flatMap { try? JSONDecoder().decode(Zuglehre.self, from: $0) } ?? leer

    private static let tankitems: Set<String> = [
        "da_gargoylestoneplate", "da_warmogsarmor", "da_bramblevest", "da_dragonsclaw", "da_sunfirecape", "da_protectorsvow", "da_crownguard", "da_ionicspark", "da_evenshroud", "da_spiritvisage", "da_steadfastheart"
    ]

    let gewicht: Gewichte
    let items: [String: [String: Int]]
    let felder: [String: [String: [Int]]]
    var hinter: [String: [Int]]? = nil

    func dahinter(_ rolle: String, _ row: Int) -> Int {
        guard let h = hinter?[rolle == "tank" ? "tank" : rolle.hasPrefix("nah") ? "nah" : "fern"], h.count == 4 else { return 0 }
        return h[row]
    }

    static func klasse(_ items: [String]) -> String {
        let fertig = items.filter { ItemBuch.nach[$0].map { $0.art != .komponente && $0.art != .werkzeug } ?? true }
        return fertig.isEmpty ? "ohne" : fertig.filter { tankitems.contains(ItemBuch.nach[$0]?.zaehltAls ?? $0) }.count * 2 >= fertig.count ? "tank" : "schaden"
    }

    func feld(_ unit: String, _ klasse: String) -> [Int]? { felder[unit]?[klasse].flatMap { $0.count == 28 ? $0 : nil } }

    func item(_ unit: String, _ item: String) -> Double? { items[unit]?[item].map { Double($0) / 100.0 } }

    static func reihe(_ feld: [Int], _ row: Int) -> Double { log((0..<7).reduce(0.0) { $0 + exp(Double(feld[row * 7 + $1]) / 100.0) }) }
}
