namespace TFTPlaner;

public static class FreiLeser
{
    private const int Links = 746, Oben = 219, Schritt = 4;

    private static readonly string[] Helm =
    [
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
    ];

    public static readonly (int X, int Y, bool Helm)[] Punkte =
    [
        .. from r in Enumerable.Range(0, Helm.Length)
           from c in Enumerable.Range(0, Helm[r].Length)
           where Helm[r][c] != '.'
           from k in Enumerable.Range(0, 4)
           select (Links + c * Schritt + k % 2, Oben + r * Schritt + k / 2, Helm[r][c] == '#')
    ];

    private static readonly int Helmpunkte = Punkte.Count(p => p.Helm);

    public static bool? Frei(ItemLeser.Pixel px)
    {
        double rot = 0, gruen = 0, blau = 0;
        foreach (var (x, y, helm) in Punkte)
        {
            var p = px.Punkt(x, y);
            double anteil = helm ? 1.0 / Helmpunkte : -1.0 / (Punkte.Length - Helmpunkte);
            (rot, gruen, blau) = (rot + p.R * anteil, gruen + p.G * anteil, blau + p.B * anteil);
        }
        return Math.Max(rot, Math.Max(gruen, blau)) < -8 ? false : blau > 30 && blau - rot > 50 ? true : null;
    }
}
