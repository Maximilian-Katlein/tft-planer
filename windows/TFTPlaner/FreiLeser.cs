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

    public static bool? Frei(ItemLeser.Pixel px)
    {
        double hr = 0, hg = 0, hb = 0, ur = 0, ug = 0, ub = 0;
        int helm = 0, rand = 0;
        for (int r = 0; r < Helm.Length; r++)
            for (int c = 0; c < Helm[r].Length; c++)
            {
                if (Helm[r][c] == '.') continue;
                bool innen = Helm[r][c] == '#';
                if (innen) helm += 4;
                else rand += 4;
                for (int k = 0; k < 4; k++)
                {
                    var p = px.Punkt(Links + c * Schritt + k % 2, Oben + r * Schritt + k / 2);
                    if (innen) (hr, hg, hb) = (hr + p.R, hg + p.G, hb + p.B);
                    else (ur, ug, ub) = (ur + p.R, ug + p.G, ub + p.B);
                }
            }
        double rot = hr / helm - ur / rand, gruen = hg / helm - ug / rand, blau = hb / helm - ub / rand;
        return Math.Max(rot, Math.Max(gruen, blau)) < -8 ? false : blau > 30 && blau - rot > 50 ? true : null;
    }
}
