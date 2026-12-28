namespace TFTPlaner;

public sealed record GrauBild(byte[] Grau, int Breite, int Hoehe);

public sealed class Abdruck
{
    private readonly byte[][] _felder;

    public Abdruck(GrauBild bild, IReadOnlyList<NormRect> stellen) => _felder = stellen.Select(s => Feld(bild, s)).ToArray();

    private static byte[] Feld(GrauBild b, NormRect s)
    {
        int x0 = Math.Max(0, (int)Math.Floor(s.X * b.Breite)), y0 = Math.Max(0, (int)Math.Floor(s.Y * b.Hoehe));
        int x1 = Math.Min(b.Breite, (int)Math.Ceiling((s.X + s.W) * b.Breite)), y1 = Math.Min(b.Hoehe, (int)Math.Ceiling((s.Y + s.H) * b.Hoehe));
        if (x1 <= x0 || y1 <= y0) return [];
        var feld = new byte[(x1 - x0) * (y1 - y0)];
        for (int y = y0; y < y1; y++) Array.Copy(b.Grau, y * b.Breite + x0, feld, (y - y0) * (x1 - x0), x1 - x0);
        return feld;
    }

    public bool Gleicht(Abdruck b) => _felder.Length == b._felder.Length && _felder.Zip(b._felder).All(p => Gleich(p.First, p.Second));

    private static bool Gleich(byte[] x, byte[] y)
    {
        if (x.Length == 0 || x.Length != y.Length) return false;
        int anders = 0;
        for (int i = 0; i < x.Length; i++)
            if (Math.Abs(x[i] - y[i]) > 40 && ++anders >= 6) return false;
        return true;
    }
}

public sealed record Lesung<T>(T Wert, IReadOnlyList<NormRect> Stellen, bool Sicher)
{
    public static Lesung<T> Unsicher(T wert) => new(wert, [NormRect.Full], false);
}

public sealed class Lesespeicher<T>
{
    private (Lesung<T> Lesung, Abdruck Abdruck, int Breite, int Hoehe, DateTime Zeit)? _letzte;
    public int Gelesen { get; private set; }

    public async Task<T> LiesAsync(GrauBild bild, DateTime jetzt, Func<Task<Lesung<T>>> lese)
    {
        if (_letzte is { } l && l.Breite == bild.Breite && l.Hoehe == bild.Hoehe && (jetzt - l.Zeit).TotalSeconds < (l.Lesung.Sicher ? 6 : 3)
            && new Abdruck(bild, l.Lesung.Stellen).Gleicht(l.Abdruck)) return l.Lesung.Wert;
        var neu = await lese();
        Gelesen++;
        _letzte = (neu, new Abdruck(bild, neu.Stellen), bild.Breite, bild.Hoehe, jetzt);
        return neu.Wert;
    }
}

public sealed class PlatzTakt
{
    private int _runden;

    public bool Faellig(bool? imSpiel, bool erwartet)
    {
        if (imSpiel != true || erwartet) { _runden = 0; return true; }
        return ++_runden % 4 == 0;
    }
}
