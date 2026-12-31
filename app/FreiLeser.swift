import Foundation

enum FreiLeser {
    private static let links = 746, oben = 219, schritt = 4

    private static let helm = [
        "oooooooooooooooooooooooooooooooooo",
        "oooooooooooooo.........ooooooooooo",
        "ooooooooooo.....######....oooooooo",
        "oooooooooo...###########....oooooo",
        "ooooooo.....#############.....oooo",
        "oooooo....#################....ooo",
        "ooooo.....##################....oo",
        "oooo....#################..#....oo",
        "oooo..###################..##...oo",
        "oooo..#......##########......#..oo",
        "oooo.##..oo....#####.....oo..#..oo",
        "oooo.##.oooooo..###...oooooo.#..oo",
        "oooo.##.ooooooo..#..ooooooo..#..oo",
        "oooo.##..oooooo..#..oooooo...#..oo",
        "oooo.##.....ooo.....oooo....##..oo",
        "ooo..####...oooo...ooooo....##..oo",
        "ooo..####..ooooo...oooooo.......oo",
        "ooo.#####..oooo....oooooo.......oo",
        "ooo.####..ooooo....oooooo.......oo",
        "ooo.......ooooooooooooooo.......oo",
        "ooo.......ooooooooooooooo......ooo",
        "oooo.....oooooooooooooooo....ooooo",
        "ooooooo..oooooooooooooooo...oooooo",
        "oooooooooooooooooooooooooooooooooo"
    ]

    static let punkte: [(x: Int, y: Int, helm: Bool)] = helm.enumerated().flatMap { r, zeile in
        zeile.enumerated().flatMap { c, z -> [(x: Int, y: Int, helm: Bool)] in
            z == "." ? [] : (0..<4).map { k in (links + c * schritt + k % 2, oben + r * schritt + k / 2, z == "#") }
        }
    }

    private static let helmpunkte = punkte.filter(\.helm).count

    static func frei(_ px: ItemLeser.Pixel) -> Bool? {
        var rot = 0.0, gruen = 0.0, blau = 0.0
        for (x, y, helm) in punkte {
            let o = (y * px.b + x) * 4
            let anteil = helm ? 1.0 / Double(helmpunkte) : -1.0 / Double(punkte.count - helmpunkte)
            rot += Double(px.roh[o]) * anteil
            gruen += Double(px.roh[o + 1]) * anteil
            blau += Double(px.roh[o + 2]) * anteil
        }
        return max(rot, gruen, blau) < -8 ? false : blau > 30 && blau - rot > 50 ? true : nil
    }
}
