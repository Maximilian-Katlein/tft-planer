using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public sealed record CompKopf(string Name, string NameEn, UnitInfo? Carry)
{
    public static CompKopf Von(Comp c) => new(c.Name, c.For(AppLanguage.En).Name, c.Items.FirstOrDefault()?.Unit ?? c.Board.FirstOrDefault());
    public string Title(AppLanguage lang) => lang == AppLanguage.En ? NameEn : Name;
}

public sealed record Aufnahme(CompKopf Comp, string Runde, string Datei);

public sealed record Partie
{
    public required string Id { get; init; }
    public required DateTime Beginn { get; init; }
    public required DateTime Ende { get; init; }
    public required string Patch { get; init; }
    public required int Stage { get; init; }
    public required int Round { get; init; }
    public required List<CompKopf> Comps { get; init; }
    public int? Level { get; init; }
    public int? Hp { get; init; }
    public int? Platz { get; init; }
    public bool PlatzVonHand { get; init; }
    public List<Aufnahme> Aufnahmen { get; init; } = [];
    public string? Endbild { get; init; }
    public List<string> Coaches { get; init; } = [];
    [JsonPropertyName("prognose"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<PrognosePunkt>? Prognose { get; init; }

    public Runde Stand() => new(Stage, Round);
    public bool Zaehlt() => Stage >= 2;
    public CoachStil? Coach() => Coaches is { Count: 1 } ? CoachStilExtensions.Parse(Coaches[0]) : null;
    public int Minuten() => Math.Max(1, (int)(Ende - Beginn).TotalMinutes);
}

public sealed record PartienBilanz(int Spiele, int Gewertet, int Siege, int Top4, double? Schnitt)
{
    public static PartienBilanz Von(IReadOnlyCollection<Partie> partien)
    {
        var p = partien.Where(x => x.Platz is not null).Select(x => x.Platz!.Value).ToList();
        return new(partien.Count, p.Count, p.Count(x => x == 1), p.Count(x => x <= 4), p.Count == 0 ? null : p.Average());
    }
}

public sealed record CoachVergleich(CoachStil Stil, PartienBilanz Bilanz)
{
    public static List<CoachVergleich> Von(IEnumerable<Partie> partien)
    {
        var je = partien.Where(p => p.Coach() is not null && p.Platz is not null).GroupBy(p => p.Coach()!.Value).OrderBy(g => g.Key)
            .Select(g => new CoachVergleich(g.Key, PartienBilanz.Von(g.ToList()))).ToList();
        return je.Exists(v => v.Stil != CoachStil.Normal) ? je : [];
    }
}

public static class PlatzLeser
{
    private static readonly Regex[] Muster =
    [
        new(@"\b([1-8])\s?(?:st|nd|rd|th)\s+place\b", RegexOptions.Compiled),
        new(@"\bfinished\s+([1-8])\s?(?:st|nd|rd|th)\b", RegexOptions.Compiled),
        new(@"(?:^|[^0-9])([1-8])\.\s?platz\b", RegexOptions.Compiled),
        new(@"\bplatz\s+([1-8])(?:$|[^0-9])", RegexOptions.Compiled)
    ];
    private static readonly Regex Allein = new(@"^([1-8])\s?(?:st|nd|rd|th)$", RegexOptions.Compiled);

    public static int? Platz(IEnumerable<HudZeile> zeilen)
    {
        foreach (var z in zeilen.Where(z => !z.NurPosition))
        {
            var t = z.Text.Trim().ToLowerInvariant();
            foreach (var m in Muster.Select(m => m.Match(t)))
                if (m.Success) return int.Parse(m.Groups[1].Value);
            if (z.Hoehe >= 0.045 && Allein.Match(t) is { Success: true } a) return int.Parse(a.Groups[1].Value);
        }
        return null;
    }
}

public sealed class PartienSpeicher
{
    private readonly string _ordner;
    private readonly Action<string> _loesche;
    private readonly List<Partie> _partien = [];
    private Partie? _entwurf;
    private int? _kandidat;

    public event Action? Geaendert;
    public IReadOnlyList<Partie> Partien => _partien;
    public Partie? Aktive => _entwurf;
    public bool Laeuft => _entwurf is not null;

    private string Datei => Path.Combine(_ordner, "partien.json");
    public string Ordner => _ordner;
    public Action<string> Entferner => _loesche;
    public string BildPfad(string name) => Path.Combine(_ordner, "partien", Path.GetFileName(name));

    public PartienSpeicher(string ordner, Action<string>? loesche = null)
    {
        _ordner = ordner;
        _loesche = loesche ?? File.Delete;
        if (!File.Exists(Datei)) return;
        try
        {
            var alle = JsonSerializer.Deserialize<List<Partie>>(File.ReadAllText(Datei)) ?? [];
            if (alle.Any(p => p?.Id is null || p.Comps is not { Count: > 0 } || p.Aufnahmen is null || p.Coaches is null)) throw new JsonException();
            _partien.AddRange(alle);
        }
        catch (JsonException)
        {
            File.Move(Datei, Path.Combine(_ordner, $"partien-defekt-{DateTime.Now:yyyyMMddHHmmssfff}-{Guid.NewGuid().ToString("N")[..6]}.json"));
        }
        catch (IOException) { }
    }

    public void NeueRunde(Runde r, Comp comp, string patch, int? level, int? hp, DateTime? zeit = null, CoachStil? stil = null)
    {
        var jetzt = zeit ?? DateTime.Now;
        if (_entwurf is { } p)
        {
            bool vonVorn = (r.Stage == 1 && p.Zaehlt()) || (r.Stage <= 2 && p.Stage >= 4);
            if (vonVorn)
            {
                Beenden();
                Beginne(r, comp, patch, jetzt);
            }
            else if (r.CompareTo(p.Stand()) > 0) _entwurf = p with { Stage = r.Stage, Round = r.Round };
            else return;
        }
        else if (_partien.FirstOrDefault() is { } letzte && r.CompareTo(letzte.Stand()) >= 0)
        {
            var pause = jetzt - letzte.Ende;
            if (letzte.Platz is null && pause.TotalMinutes < 15) _entwurf = letzte with { Stage = r.Stage, Round = r.Round };
            else if (letzte.Platz is not null && pause.TotalMinutes < 40) return;
            else Beginne(r, comp, patch, jetzt);
        }
        else Beginne(r, comp, patch, jetzt);

        _entwurf = _entwurf! with { Ende = jetzt, Level = level ?? _entwurf.Level, Hp = hp ?? _entwurf.Hp };
        if (stil?.Key() is { } coach && r.Stage >= 2 && !_entwurf.Coaches.Contains(coach)) _entwurf = _entwurf with { Coaches = [.. _entwurf.Coaches, coach] };
        MerkeComp(comp);
        Uebernehmen();
    }

    public void Gesehen(DateTime? zeit = null)
    {
        if (_entwurf is not null) _entwurf = _entwurf with { Ende = zeit ?? DateTime.Now };
    }

    public bool PlatzErwartet => _kandidat is not null;

    public bool BildFaellig(Comp comp)
    {
        if (_entwurf is not { } p || !p.Zaehlt()) return false;
        var alt = p.Aufnahmen.FirstOrDefault(a => a.Comp.Name == comp.Name);
        return alt is null || (alt.Runde != p.Stand().Text && p.Round != 4);
    }

    public void MerkeBild(byte[] jpg, Comp comp)
    {
        if (_entwurf is not { } p || !p.Zaehlt()) return;
        int i = p.Aufnahmen.FindIndex(a => a.Comp.Name == comp.Name);
        var name = $"{p.Id}-{(i < 0 ? p.Aufnahmen.Count : i)}.jpg";
        if (!Schreibe(jpg, name)) return;
        var neu = new Aufnahme(CompKopf.Von(comp), p.Stand().Text, name);
        var alle = p.Aufnahmen.ToList();
        if (i < 0) alle.Add(neu); else alle[i] = neu;
        _entwurf = p with { Aufnahmen = alle };
        MerkeComp(comp);
        Uebernehmen();
    }

    public void Gelesen(int? platz, Func<byte[]?> jpg, DateTime? zeit = null)
    {
        bool bestaetigt = platz is not null && platz == _kandidat;
        _kandidat = platz;
        if (!bestaetigt || _entwurf is not { } p || !p.Zaehlt()) return;
        var name = $"{p.Id}-ende.jpg";
        var bild = jpg() is { } d && Schreibe(d, name) ? name : p.Endbild;
        _entwurf = p with { Platz = platz, Ende = zeit ?? DateTime.Now, Endbild = bild };
        Beenden();
    }

    public void MerkePrognose(PrognosePunkt? punkt, Func<Runde, bool?>? ergebnis = null)
    {
        if (_entwurf is not { } p) return;
        var alle = p.Prognose?.Where(x => x?.Runde is not null).ToList() ?? [];
        bool neu = false;
        if (punkt is not null && Runde.Parse(punkt.Runde) is { } r && StellungRegeln.Abstand(r, p.Stand()) <= 2 && StellungRegeln.Abstand(p.Stand(), r) <= 7)
        {
            int i = alle.FindIndex(x => x.Runde == punkt.Runde);
            var zusammen = i < 0 ? punkt : alle[i].Mit(punkt);
            neu = i < 0 || zusammen != alle[i];
            if (i < 0) alle.Add(zusammen);
            else alle[i] = zusammen;
        }
        if (ergebnis is not null)
            for (int i = 0; i < alle.Count; i++)
                if (Runde.Parse(alle[i].Runde) is { } wann && ergebnis(wann) is bool gewonnen && alle[i].Gewonnen != gewonnen)
                {
                    alle[i] = alle[i] with { Gewonnen = gewonnen };
                    neu = true;
                }
        if (!neu) return;
        _entwurf = p with { Prognose = alle };
        Uebernehmen();
    }

    public void Beenden()
    {
        Uebernehmen();
        _entwurf = null;
        _kandidat = null;
        Geaendert?.Invoke();
    }

    public void SetzePlatz(int? platz, string id)
    {
        int i = _partien.FindIndex(p => p.Id == id);
        if (i < 0) return;
        _partien[i] = _partien[i] with { Platz = platz, PlatzVonHand = platz is not null };
        if (_entwurf?.Id == id) _entwurf = null;
        Sichern();
    }

    public void Loesche(string id)
    {
        if (_partien.Find(p => p.Id == id) is not { } p) return;
        foreach (var name in p.Aufnahmen.Select(a => a.Datei).Append(p.Endbild).OfType<string>())
        {
            try { if (File.Exists(BildPfad(name))) _loesche(BildPfad(name)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { }
        }
        if (_entwurf?.Id == id) _entwurf = null;
        _partien.RemoveAll(x => x.Id == id);
        Sichern();
    }

    private void Beginne(Runde r, Comp comp, string patch, DateTime jetzt) => _entwurf = new Partie
    {
        Id = Guid.NewGuid().ToString("N"), Beginn = jetzt, Ende = jetzt, Patch = patch, Stage = r.Stage, Round = r.Round, Comps = [CompKopf.Von(comp)]
    };

    private void MerkeComp(Comp comp)
    {
        if (_entwurf is not { } p) return;
        var k = CompKopf.Von(comp);
        if (_partien.TrueForAll(x => x.Id != p.Id)) _entwurf = p with { Comps = [k] };
        else if (p.Comps[^1].Name != k.Name) _entwurf = p with { Comps = [.. p.Comps, k] };
    }

    private void Uebernehmen()
    {
        if (_entwurf is not { } p || !p.Zaehlt()) return;
        int i = _partien.FindIndex(x => x.Id == p.Id);
        if (i < 0) _partien.Insert(0, p); else _partien[i] = p;
        Sichern();
    }

    private bool Schreibe(byte[] daten, string name)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_ordner, "partien"));
            File.WriteAllBytes(BildPfad(name), daten);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private void Sichern()
    {
        try
        {
            Directory.CreateDirectory(_ordner);
            var temp = Datei + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_partien));
            File.Move(temp, Datei, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Geaendert?.Invoke();
    }
}
