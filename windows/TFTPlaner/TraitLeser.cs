using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public sealed record Textzeile(string Text, double Links, double Mitte);

public sealed class TraitLeser
{
    public static readonly NormRect Zone = new(0.028, 0.235, 0.105, 0.49);
    private const double Erste = 277, Abstand = 53;
    private const int Reihen = 9;

    private sealed record Vorlage([property: JsonPropertyName("zahl")] int Zahl, [property: JsonPropertyName("werte")] double[] Werte);

    private readonly List<Vorlage> _vorlagen;

    public IReadOnlyDictionary<string, string> Embleme { get; }

    public TraitLeser(string ordner)
    {
        try
        {
            _vorlagen = (JsonSerializer.Deserialize<List<Vorlage>>(File.ReadAllText(Path.Combine(ordner, "trait_ziffern.json"))) ?? []).Where(v => v.Werte is { Length: 104 }).ToList();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { _vorlagen = []; }
        try { Embleme = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(ordner, "embleme.json"))) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Embleme = new Dictionary<string, string>(); }
    }

    public static double[] Fleck(ReadOnlySpan<byte> grau, int breite, int hoehe, double x, double y, double w, double h)
    {
        var aus = new double[216];
        double sx = w / 12, sy = h / 18;
        for (int j = 0; j < 18; j++)
        {
            double y0 = y + j * sy, y1 = y0 + sy;
            for (int i = 0; i < 12; i++)
            {
                double x0 = x + i * sx, x1 = x0 + sx, summe = 0, flaeche = 0;
                for (int py = (int)Math.Floor(y0); py < y1; py++)
                {
                    double ay = Math.Min(y1, py + 1) - Math.Max(y0, py);
                    for (int px = (int)Math.Floor(x0); px < x1; px++)
                    {
                        double a = (Math.Min(x1, px + 1) - Math.Max(x0, px)) * ay;
                        if (a > 0 && px >= 0 && py >= 0 && px < breite && py < hoehe)
                        {
                            summe += a * grau[py * breite + px];
                            flaeche += a;
                        }
                    }
                }
                aus[j * 12 + i] = flaeche > 0 ? Math.Floor(summe / flaeche + 0.5) : 0;
            }
        }
        return aus;
    }

    public int? Ziffer(double[] f)
    {
        var m = new double[180];
        for (int j = 0; j < 18; j++) Array.Copy(f, j * 12, m, j * 10, 10);
        var s = m.ToArray();
        Array.Sort(s);
        double b = (s[89] + s[90]) / 2, schwelle = Math.Max(130, b + 60);
        int hell = 0, y0 = 18, y1 = 0, x0 = 10;
        for (int j = 0; j < 18; j++)
            for (int i = 0; i < 10; i++)
                if (m[j * 10 + i] > schwelle)
                {
                    hell++;
                    y0 = Math.Min(y0, j);
                    y1 = Math.Max(y1, j);
                    x0 = Math.Min(x0, i);
                }
        if (hell < 8) return null;
        int a = Math.Max(0, y0 - 1), e = Math.Min(18, y1 + 2), links = Math.Max(0, x0 - 1);
        if (e - a is < 8 or > 13) return null;
        var v = new double[104];
        for (int j = 0; j < 13; j++)
            for (int i = 0; i < 8; i++)
                v[j * 8 + i] = (j < e - a && links + i < 10 ? m[(a + j) * 10 + links + i] : 0) - b;
        double q = 0;
        foreach (var x in v) q += x * x;
        double n = Math.Sqrt(q) + 1e-6, beste = 0.88;
        int? zahl = null;
        foreach (var t in _vorlagen)
        {
            double p = 0;
            for (int i = 0; i < 104; i++) p += t.Werte[i] * v[i] / n;
            if (p > beste) (beste, zahl) = (p, t.Zahl);
        }
        return zahl;
    }

    private static string Schluessel(string s) => new(s.ToLowerInvariant().Where(c => c == '&' || char.IsAsciiLetter(c)).ToArray());

    private static double Aehnlich(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return 0;
        var zeile = new int[b.Length + 1];
        foreach (var c in a)
        {
            int davor = 0;
            for (int j = 0; j < b.Length; j++)
            {
                int alt = zeile[j + 1];
                zeile[j + 1] = c == b[j] ? davor + 1 : Math.Max(alt, zeile[j]);
                davor = alt;
            }
        }
        return 2.0 * zeile[b.Length] / (a.Length + b.Length);
    }

    private static (string? Name, double Naehe) Finde(string name, TraitBuch buch)
    {
        var k = Schluessel(name);
        (string? Name, double Naehe) beste = (null, 0);
        foreach (var t in buch.Schwellen.Keys.Union(buch.Einzeln.Keys).Order(StringComparer.Ordinal))
        {
            var z = Schluessel(t);
            if (z == k) return (t, 1);
            double n = Aehnlich(k, z);
            if (n > beste.Naehe) beste = (t, n);
        }
        return (k.Length > 2 && beste.Naehe >= 0.8 ? beste.Name : null, beste.Naehe);
    }

    private static bool NurZahl(string s) => s.Length > 0 && s.All(c => "0123456789IlVY/|>›»«<-·•. ".Contains(c));

    private static int? Bruch(string s)
    {
        var k = new string(s.Where(c => !char.IsWhiteSpace(c) && c != 'Y').ToArray()).Replace('I', '1').Replace('l', '1');
        if (Regex.Match(k, @"\A([0-9])?/[0-9]") is { Success: true } m) return m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 1;
        return Regex.IsMatch(k, @"\A17[234]\z") ? 1 : null;
    }

    private static bool Namensspalte(Textzeile z) => z.Links >= 104 && z.Links <= 176;

    private sealed record Name(Textzeile Z, int Reihe, string? Trait, int? Davor);

    public static TraitLesung Deute(IEnumerable<Textzeile> zeilen, TraitBuch buch, Func<double, int?> ziffer)
    {
        var namen = new List<Name>();
        var rest = new List<Textzeile>();
        bool mehr = false, voll = true;
        foreach (var z in zeilen.OrderBy(z => z.Mitte).ThenBy(z => z.Links).ThenBy(z => z.Text, StringComparer.Ordinal))
        {
            var text = z.Text.Trim();
            if (Regex.IsMatch(text, @"\A[0-9]{1,2} ?\+\z"))
            {
                mehr = true;
                continue;
            }
            var kurz = text;
            int? davor = null;
            if (Regex.Match(text, @"\A([0-9]{1,2})\s+([^0-9].*)\z") is { Success: true } m)
            {
                davor = int.Parse(m.Groups[1].Value);
                kurz = m.Groups[2].Value;
            }
            int reihe = (int)Math.Round((z.Mitte - Erste) / Abstand, MidpointRounding.AwayFromZero);
            if (!Namensspalte(z) || reihe < 0 || reihe >= Reihen || Math.Abs(z.Mitte - Erste - Abstand * reihe) > 13 || NurZahl(kurz))
            {
                rest.Add(z);
                continue;
            }
            var t = Finde(kurz, buch);
            if (t.Name is null && kurz.Count(char.IsLetter) < 3)
            {
                rest.Add(z);
                continue;
            }
            if (t.Name is null && t.Naehe >= 0.66) voll = false;
            namen.Add(new Name(z, reihe, t.Name, davor));
        }
        var belegt = namen.Select(n => n.Reihe).ToHashSet();
        if (belegt.Count != (belegt.Count == 0 ? 0 : belegt.Max() + 1) || mehr && belegt.Count < Reihen) voll = false;
        foreach (var z in rest)
        {
            if (!Namensspalte(z) || Bruch(z.Text) is null || !z.Text.Contains('/')) continue;
            int reihe = (int)Math.Round((z.Mitte - 20 - Erste) / Abstand, MidpointRounding.AwayFromZero);
            if (reihe >= 0 && reihe < Reihen && !belegt.Contains(reihe)) voll = false;
        }
        var traits = new Dictionary<string, TraitStand>();
        foreach (var n in namen)
        {
            if (n.Trait is { } e && buch.Einzeln.ContainsKey(e))
            {
                var name = TraitBuch.Stufennamen.GetValueOrDefault(e, e);
                traits[name] = new TraitStand(name, true, 1);
                continue;
            }
            if (n.Trait is not { } t || traits.ContainsKey(t)) continue;
            int min = buch.Schwellen[t];
            double y = n.Z.Mitte;
            int? a = Bruch(string.Concat(rest.Where(z => z.Links >= 104 && z.Mitte - y >= 12 && z.Mitte - y <= 27).OrderBy(z => z.Links).Select(z => z.Text)));
            if (n.Davor is not null || n.Z.Links >= 125 || min <= 1)
            {
                int? spalte = rest.Where(z => z.Links >= 104 && z.Links <= 132 && z.Mitte - y >= -4 && z.Mitte - y <= 15)
                    .Select(z => Regex.Match(z.Text, @"\A[^0-9]*([0-9]{1,2})[^0-9]*\z")).Where(m => m.Success).Select(m => (int?)int.Parse(m.Groups[1].Value)).FirstOrDefault();
                int? zahl = ziffer(y) ?? n.Davor ?? spalte ?? (a >= min ? a : null);
                if (zahl < min) zahl = null;
                traits[t] = new TraitStand(t, true, zahl);
            }
            else if (a >= min) traits[t] = new TraitStand(t, true, a);
            else traits[t] = new TraitStand(t, false, (a > 0 ? a : null) ?? (min == 2 ? 1 : null));
        }
        var liste = traits.Values.OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
        return new TraitLesung(liste, mehr, voll && liste.Count > 0);
    }

    public TraitLesung? Lies(Pixelbild bild, NormRect inhalt, IReadOnlyList<Textzeile> zeilen, TraitBuch buch)
    {
        double links = inhalt.X * bild.Width, oben = inhalt.Y * bild.Height, k = inhalt.W * bild.Width / 1920;
        if (k <= 0.3 || zeilen.Count == 0) return null;
        return Deute(zeilen, buch, y =>
        {
            double x0 = links + 113 * k, y0 = oben + (y - 5) * k, w = 16 * k, h = 24 * k;
            int vonX = Math.Max(0, (int)Math.Floor(x0)), vonY = Math.Max(0, (int)Math.Floor(y0));
            int b = Math.Min(bild.Width, (int)Math.Ceiling(x0 + w)) - vonX, hoch = Math.Min(bild.Height, (int)Math.Ceiling(y0 + h)) - vonY;
            if (b <= 0 || hoch <= 0) return null;
            var grau = new byte[b * hoch];
            var punkte = bild.Punkte;
            for (int j = 0; j < hoch; j++)
                for (int i = 0; i < b; i++)
                {
                    var c = punkte[(vonY + j) * bild.Width + vonX + i];
                    grau[j * b + i] = (byte)((c.R * 77 + c.G * 150 + c.B * 29) >> 8);
                }
            return Ziffer(Fleck(grau, b, hoch, x0 - vonX, y0 - vonY, w, h));
        });
    }
}
