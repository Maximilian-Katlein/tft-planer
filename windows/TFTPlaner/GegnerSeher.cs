using System.Buffers;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.ML.OnnxRuntime;

namespace TFTPlaner;

public sealed record GegnerTafel(
    [property: JsonPropertyName("klassen")] IReadOnlyList<string> Klassen,
    [property: JsonPropertyName("sicher")] double Sicher,
    [property: JsonPropertyName("sicherRot")] double SicherRot,
    [property: JsonPropertyName("nichts")] double Nichts);

public sealed class FigurenNetz : IDisposable
{
    public const int Seite = 128, SternBreite = 36, SternHoehe = 22;
    private const int Weite = 152, Flaeche = Seite * Seite;

    private static readonly (int Von, float[] Gewicht)[] Gewichte = BaueGewichte();

    private readonly InferenceSession _figuren;
    private readonly InferenceSession _sterne;

    public GegnerTafel Tafel { get; }

    public FigurenNetz(string ordner)
    {
        Tafel = JsonSerializer.Deserialize<GegnerTafel>(File.ReadAllText(Path.Combine(ordner, "figuren.json"))) is { Klassen: not null } t
            ? t : throw new InvalidDataException("figuren.json");
        using var wahl = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1 };
        wahl.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        _figuren = new InferenceSession(Path.Combine(ordner, "figuren.onnx"), wahl);
        try { _sterne = new InferenceSession(Path.Combine(ordner, "sterne.onnx"), wahl); }
        catch
        {
            _figuren.Dispose();
            throw;
        }
    }

    private static (int, float[])[] BaueGewichte()
    {
        double schritt = Weite / (double)Seite;
        var gewichte = new (int, float[])[Seite];
        for (int i = 0; i < Seite; i++)
        {
            double m = (i + 0.5) * schritt;
            int von = (int)Math.Floor(m - schritt + 0.5), bis = (int)Math.Floor(m + schritt + 0.5);
            var w = new float[bis - von];
            float summe = 0;
            for (int n = 0; n < w.Length; n++)
            {
                int p = von + n;
                w[n] = p < 0 || p >= Weite ? 0 : (float)Math.Max(0, 1 - Math.Abs((p + 0.5 - m) / schritt));
                summe += w[n];
            }
            for (int n = 0; n < w.Length; n++) w[n] /= summe;
            gewichte[i] = (von, w);
        }
        return gewichte;
    }

    public static void Ausschnitt(ItemLeser.Pixel px, GegnerFigur f, Span<float> ziel)
    {
        int x0 = f.X - 46, y0 = f.Y - 8;
        var mitte = ArrayPool<float>.Shared.Rent(Seite * Weite * 3);
        try
        {
            mitte.AsSpan(0, Seite * Weite * 3).Clear();
            for (int y = 0; y < Weite; y++)
            {
                if (y0 + y < 0 || y0 + y >= px.H) continue;
                for (int i = 0; i < Seite; i++)
                {
                    var (von, w) = Gewichte[i];
                    float r = 0, g = 0, b = 0;
                    for (int k = 0; k < w.Length; k++)
                    {
                        float a = w[k];
                        int x = x0 + von + k;
                        if (a <= 0 || x < 0 || x >= px.B) continue;
                        var c = px.Punkt(x, y0 + y);
                        r += a * c.R;
                        g += a * c.G;
                        b += a * c.B;
                    }
                    int o = (y * Seite + i) * 3;
                    (mitte[o], mitte[o + 1], mitte[o + 2]) = (r, g, b);
                }
            }
            for (int j = 0; j < Seite; j++)
            {
                var (von, w) = Gewichte[j];
                for (int i = 0; i < Seite; i++)
                    for (int c = 0; c < 3; c++)
                    {
                        float s = 0;
                        for (int k = 0; k < w.Length; k++)
                            if (w[k] > 0) s += w[k] * mitte[((von + k) * Seite + i) * 3 + c];
                        ziel[c * Flaeche + j * Seite + i] = s / 255;
                    }
            }
        }
        finally { ArrayPool<float>.Shared.Return(mitte); }
    }

    public static void Sternfeld(ItemLeser.Pixel px, GegnerFigur f, Span<float> ziel)
    {
        const int ebene = SternHoehe * SternBreite;
        for (int j = 0; j < SternHoehe; j++)
            for (int i = 0; i < SternBreite; i++)
            {
                int x = f.X - 37 + i, y = f.Y - 9 + j, o = j * SternBreite + i;
                var c = x >= 0 && y >= 0 && x < px.B && y < px.H ? px.Punkt(x, y) : new Farbpunkt(0, 0, 0);
                ziel[o] = c.R / 255f - 0.5f;
                ziel[ebene + o] = c.G / 255f - 0.5f;
                ziel[2 * ebene + o] = c.B / 255f - 0.5f;
            }
    }

    private delegate void Fuellung(int n, Span<float> ziel);

    private static float[][] Laufe(InferenceSession netz, ReadOnlySpan<int> form, int anzahl, Fuellung fuelle)
    {
        if (anzahl == 0) return [];
        int groesse = 1;
        foreach (int d in form) groesse *= d;
        var masse = new long[form.Length + 1];
        masse[0] = anzahl;
        for (int i = 0; i < form.Length; i++) masse[i + 1] = form[i];
        var eingabe = ArrayPool<float>.Shared.Rent(anzahl * groesse);
        try
        {
            for (int n = 0; n < anzahl; n++) fuelle(n, eingabe.AsSpan(n * groesse, groesse));
            using var wert = OrtValue.CreateTensorValueFromMemory(OrtMemoryInfo.DefaultInstance, eingabe.AsMemory(0, anzahl * groesse), masse);
            using var lauf = new RunOptions();
            using var aus = netz.Run(lauf, [netz.InputNames[0]], [wert], [netz.OutputNames[0]]);
            var alle = aus[0].GetTensorDataAsSpan<float>();
            int je = alle.Length / anzahl;
            var ergebnis = new float[anzahl][];
            for (int n = 0; n < anzahl; n++) ergebnis[n] = alle.Slice(n * je, je).ToArray();
            return ergebnis;
        }
        finally { ArrayPool<float>.Shared.Return(eingabe); }
    }

    public static int Pruefe(string ordner)
    {
        try
        {
            using var netz = new FigurenNetz(ordner);
            var px = new ItemLeser.Pixel(new Farbpunkt[1920 * 1080], 1920, 1080);
            GegnerFigur[] figuren = [new(900, 400, true, 0, 3, 0, 60)];
            return netz.Wer(px, figuren)[0].Length == netz.Tafel.Klassen.Count + 1 && netz.Sterne(px, figuren).Length == 1 ? 0 : 3;
        }
        catch (Exception) { return 2; }
    }

    public float[][] Wer(ItemLeser.Pixel px, IReadOnlyList<GegnerFigur> figuren) =>
        Laufe(_figuren, [3, Seite, Seite], figuren.Count, (n, ziel) => Ausschnitt(px, figuren[n], ziel));

    public int[] Sterne(ItemLeser.Pixel px, IReadOnlyList<GegnerFigur> figuren) =>
        Laufe(_sterne, [3, SternHoehe, SternBreite], figuren.Count, (n, ziel) => Sternfeld(px, figuren[n], ziel)).Select(p => Groesste(p, p.Length)).ToArray();

    public static int Groesste(ReadOnlySpan<float> werte, int anzahl)
    {
        int beste = 0;
        for (int i = 1; i < anzahl; i++)
            if (werte[i] > werte[beste]) beste = i;
        return beste;
    }

    public void Dispose()
    {
        _figuren.Dispose();
        _sterne.Dispose();
    }
}

public delegate IReadOnlyList<IReadOnlyList<Wort>> Texterkennung(Pixelbild ausschnitt);

public sealed class GegnerSeher(FigurenNetz netz, ItemLeser items, IEnumerable<string> unitnamen, Texterkennung erkenne, ZahlenLeser? zahlen = null, IReadOnlyList<(string Key, string Name)>? units = null) : IGegnerLeser
{
    private static readonly Dictionary<string, string> Doppelt = new() { ["akalikda"] = "K/DA", ["akali_truedamage"] = "True Damage" };

    private const int Breite = 1920, Hoehe = 1080, NahAmFeld = 20;

    public static readonly System.Drawing.Rectangle[] Blickfelder = [new(324, 71, 1322, 698), new(1826, 180, 24, 640), new(742, 43, 434, 11), TafelLeser.Suchfeld];

    private readonly HashSet<string> _unitnamen = unitnamen.Select(Namensabgleich.Kurz).ToHashSet();

    public static GegnerSeher? Lade(string ordner, Func<ItemLeser> items, IEnumerable<string> unitnamen, Texterkennung erkenne, ZahlenLeser? zahlen = null, IReadOnlyList<(string Key, string Name)>? units = null)
    {
        try { return new GegnerSeher(new FigurenNetz(ordner), items(), unitnamen, erkenne, zahlen, units); }
        catch (Exception) { return null; }
    }

    private static T? MitPixeln<T>(Pixelbild bild, NormRect inhalt, Func<Pixelbild, ItemLeser.Pixel, T?> arbeit)
    {
        using var teil = Bank.Schnitt(bild, inhalt, NormRect.Full, Breite, Hoehe);
        if (teil is null) return default;
        var puffer = ArrayPool<Farbpunkt>.Shared.Rent(Breite * Hoehe);
        try
        {
            teil.Punkte.CopyTo(puffer);
            return arbeit(teil, new ItemLeser.Pixel(puffer, Breite, Hoehe));
        }
        finally { ArrayPool<Farbpunkt>.Shared.Return(puffer); }
    }

    public static GegnerBlick Blick(ItemLeser.Pixel px, IReadOnlyList<GegnerFigur> figuren)
    {
        double? rest = ListenLeser.Restzeit(px);
        var lage = ListenLeser.Finde(px);
        if (rest is null && lage is null) return new GegnerBlick(GegnerPhase.Unklar, 0, false);
        int rote = figuren.Count(f => f.Rot && f.Abstand < NahAmFeld && f.Row >= 0);
        int marken = 0, punkte = 0;
        if (lage is { } l)
            for (int k = 0; k < 8; k++)
            {
                var reihe = ListenLeser.Zeile(px, l.Mitte(k));
                if (reihe.Marke) marken++;
                if (reihe.Punkte) punkte++;
            }
        if (rote >= 3 || punkte >= 2)
            return new GegnerBlick(GegnerPhase.Kampf, rote, Start: GegnerLeser.AufStart(figuren)) { Rote = figuren.Where(f => f.Rot).Select(f => new BildPunkt(f.X, f.Y)).ToList() };
        bool fenster = lage is null && rest is not null && rote == 0 && TafelLeser.Finde(px) is not null;
        if (marken == 0 && lage is null && !fenster) return new GegnerBlick(GegnerPhase.Unklar, rote);
        return new GegnerBlick((marken > 0 || fenster) && (rest ?? 1) < 0.17 ? GegnerPhase.PlanungEnde : GegnerPhase.Planung, rote);
    }

    public GegnerBlick Blick(Pixelbild bild, NormRect inhalt)
    {
        var r = inhalt.Within(new NormRect(0, 0, bild.Width, bild.Height));
        var teil = System.Drawing.Rectangle.FromLTRB((int)Math.Floor(r.X), (int)Math.Floor(r.Y), (int)Math.Ceiling(r.X + r.W), (int)Math.Ceiling(r.Y + r.H));
        teil.Intersect(bild.Bounds);
        if (teil.Width < 2 || teil.Height < 2) return new GegnerBlick(GegnerPhase.Unklar, 0, false);
        if (teil.Width == Breite && teil.Height == Hoehe)
            return MitPixeln<GegnerBlick?>(bild, inhalt, (_, px) => Blick(px, GegnerLeser.Figuren(px))) ?? new GegnerBlick(GegnerPhase.Unklar, 0, false);
        var puffer = ArrayPool<Farbpunkt>.Shared.Rent(Breite * Hoehe);
        try
        {
            bild.Felder(teil, Breite, Hoehe, Blickfelder, puffer);
            var px = new ItemLeser.Pixel(puffer, Breite, Hoehe);
            return Blick(px, GegnerLeser.Figuren(px));
        }
        finally { ArrayPool<Farbpunkt>.Shared.Return(puffer); }
    }

    public GegnerBild? Lies(Pixelbild bild, NormRect inhalt, bool eigene, bool gegner) => MitPixeln(bild, inhalt, (klar, px) =>
    {
        var alle = GegnerLeser.Figuren(px);
        var stand = Blick(px, alle);
        if (!stand.ImSpiel || Erkenne(px, alle.Where(f => f.Rot ? gegner && stand.Phase != GegnerPhase.Planung : eigene)) is not { } erkannt) return null;
        var meine = erkannt.Where(e => !e.Rot).Select(e => e.Figur).ToList();
        bool start = GegnerLeser.AufStart(alle), ruhig = GegnerLeser.Ruhig(alle);
        bool? frei = eigene && stand.Phase != GegnerPhase.Kampf ? FreiLeser.Frei(px) : null;
        var bank = eigene && stand.Phase != GegnerPhase.Kampf ? LiesBank(px) : [];
        if (!gegner) return new GegnerBild(stand.Phase, meine, [], [], Startbild: start) { Bank = bank, Ruhig = ruhig, Frei = frei };
        var liste = Spielerliste(klar, px);
        return new GegnerBild(stand.Phase, meine, erkannt.Where(e => e.Rot).Select(e => e.Figur).ToList(), liste,
            stand.Phase == GegnerPhase.Kampf ? Gegnername(klar, liste) : null, Startbild: start) { Bank = bank, Ruhig = ruhig, Frei = frei };
    });

    public string? Name(Pixelbild bild, NormRect inhalt, IReadOnlyList<ListenZeile> liste) => MitPixeln(bild, inhalt, (klar, _) => Gegnername(klar, liste));

    public IReadOnlyList<ListenZeile>? Liste(Pixelbild bild, NormRect inhalt) => MitPixeln(bild, inhalt, (klar, px) => Spielerliste(klar, px) is { Count: > 0 } l ? l : null);

    public TafelFigur? Tafel(Pixelbild bild, NormRect inhalt) => MitPixeln(bild, inhalt, (klar, px) =>
    {
        if (units is null || TafelLeser.Finde(px) is not { } lage) return null;
        int sterne = TafelLeser.Sterne(px, lage);
        if (sterne == 0) return null;
        var texte = Lese(klar, TafelLeser.Textfeld(lage), 2);
        var unit = TafelLeser.Unit(texte, lage, units, Doppelt);
        foreach (var (feld, umgekehrt) in TafelLeser.Namensfelder(lage))
        {
            if (unit is not null) break;
            unit = TafelLeser.Unit([.. texte, .. Lese(klar, feld, umgekehrt: umgekehrt)], lage, units, Doppelt);
        }
        if (unit is null) return null;
        var (tragen, unklar) = items.LiesFelder(px, TafelLeser.Itemfelder(lage));
        return new TafelFigur(unit, sterne, tragen, unklar);
    });

    private static List<UnitWert> Moeglich(FigurenNetz netz, float[] p) => Enumerable.Range(0, p.Length - 1).Where(i => p[i] >= .004f).OrderByDescending(i => p[i]).ThenBy(i => i).Take(8)
        .Select(i => new UnitWert(netz.Tafel.Klassen[i], p[i])).ToList();

    private List<BankFigur> LiesBank(ItemLeser.Pixel px)
    {
        var sitze = GegnerLeser.Bankfiguren(px);
        if (sitze.Count == 0) return [];
        var figuren = sitze.Select(s => s.Figur).ToList();
        float[][] wer;
        int[] sterne;
        try
        {
            wer = netz.Wer(px, figuren);
            sterne = netz.Sterne(px, figuren);
        }
        catch (OnnxRuntimeException) { return []; }
        var bank = new List<BankFigur>(sitze.Count);
        for (int n = 0; n < sitze.Count; n++)
        {
            var (f, p) = (figuren[n], wer[n]);
            int nichts = p.Length - 1;
            if (p[nichts] >= netz.Tafel.Nichts) continue;
            int b = FigurenNetz.Groesste(p, nichts);
            bank.Add(new BankFigur(p[b] >= netz.Tafel.Sicher ? netz.Tafel.Klassen[b] : null, sterne[n], items.LiesAusruestung(px, f.X, f.Y, false).Items, sitze[n].Platz, p[b], Moeglich(netz, p)));
        }
        return bank;
    }

    private List<(bool Rot, LeserFigur Figur)>? Erkenne(ItemLeser.Pixel px, IEnumerable<GegnerFigur> alle)
    {
        var felder = new Dictionary<(bool, int, int), GegnerFigur>();
        foreach (var f in alle)
            if (!felder.TryGetValue((f.Rot, f.Row, f.Col), out var alt) || alt.Abstand > f.Abstand) felder[(f.Rot, f.Row, f.Col)] = f;
        var figuren = felder.Values.OrderBy(f => f.Y).ThenBy(f => f.X).ToList();
        float[][] wer;
        int[] sterne;
        try
        {
            wer = netz.Wer(px, figuren);
            sterne = netz.Sterne(px, figuren);
        }
        catch (OnnxRuntimeException) { return null; }
        var erkannt = new List<(bool, LeserFigur)>(figuren.Count);
        for (int n = 0; n < figuren.Count; n++)
        {
            var (f, p) = (figuren[n], wer[n]);
            int nichts = p.Length - 1;
            if (p[nichts] >= netz.Tafel.Nichts) continue;
            int b = FigurenNetz.Groesste(p, nichts);
            var tragen = items.LiesAusruestung(px, f.X, f.Y, f.Rot).Items;
            erkannt.Add((f.Rot, new LeserFigur(p[b] >= (f.Rot ? netz.Tafel.SicherRot : netz.Tafel.Sicher) ? netz.Tafel.Klassen[b] : null, sterne[n], tragen, f.Row, f.Col, p[b], f.Rot ? null : Moeglich(netz, p))));
        }
        return erkannt;
    }

    private List<OcrStueck> Lese(Pixelbild klar, System.Drawing.Rectangle feld, int mal = 1, bool umgekehrt = false)
    {
        using var teil = klar.Ausschnitt(feld, feld.Width * mal, feld.Height * mal);
        if (umgekehrt) TafelLeser.Kehre(teil);
        var zeilen = erkenne(teil);
        if (mal > 1) zeilen = zeilen.Select(z => (IReadOnlyList<Wort>)z.Select(w => new Wort(w.Text, w.X / mal, w.Y / mal, w.Breite / mal, w.Hoehe / mal)).ToList()).ToList();
        return ListenLeser.Stuecke(zeilen, feld.X, feld.Y);
    }

    private List<ListenZeile> Spielerliste(Pixelbild klar, ItemLeser.Pixel px)
    {
        if (ListenLeser.Finde(px) is not { } lage) return [];
        return ListenLeser.Zeilen(px, lage, Lese(klar, ListenLeser.Liste), zahlen)
            .Select(z => _unitnamen.Contains(Namensabgleich.Kurz(z.Name)) ? z with { Name = "" } : z).ToList();
    }

    private string? Gegnername(Pixelbild klar, IReadOnlyList<ListenZeile> liste)
    {
        var namen = liste.Where(z => !z.Eigen && z.Hp is not 0 && Namensabgleich.Kurz(z.Name).Length >= 3).Select(z => z.Name).ToList();
        if (namen.Count == 0) return null;
        string? bester = null;
        double wert = 0;
        foreach (var stueck in Lese(klar, ListenLeser.Namensfeld))
            foreach (var name in namen)
                if (Namensabgleich.Aehnlich(stueck.Text, name) is var w && w >= 0.7 && w > wert) (bester, wert) = (stueck.Text, w);
        return bester;
    }
}
