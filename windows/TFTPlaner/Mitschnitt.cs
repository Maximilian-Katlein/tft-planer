using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkiaSharp;

namespace TFTPlaner;

public sealed record RatNotiz(string Aktion, string? Schritt, string Empfehlung, List<string> Kaufen, string? Pivot, int? Gold, int? Level);

public sealed record ItemNotiz(string? Unit, List<string> Items);

public sealed record RundenNotiz
{
    public required int Stage { get; init; }
    public required int Round { get; init; }
    public required DateTime Zeit { get; init; }
    public required CompKopf Comp { get; init; }
    public int? GoldStart { get; init; }
    public int? GoldEnde { get; init; }
    public int? LevelStart { get; init; }
    public int? Level { get; init; }
    public int? Hp { get; init; }
    public int? Serie { get; init; }
    public int Rolls { get; init; }
    public bool ShopGelesen { get; init; }
    public List<string> Gekauft { get; init; } = [];
    public List<ItemNotiz> Traeger { get; init; } = [];
    public List<string> Lager { get; init; } = [];
    public List<string> Fehlt { get; init; } = [];
    public List<RatNotiz> Raete { get; init; } = [];
    public string? Bild { get; init; }
    public string? KampfBild { get; init; }
    public DateTime? KampfAb { get; init; }
    public DateTime? KampfBis { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CompKey { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RundenDaten? Daten { get; init; }

    public Runde Runde() => new(Stage, Round);
    public string Id() => $"{Stage}-{Round}";

    public bool? Befolgt(RundenNotiz? danach)
    {
        if (Raete.LastOrDefault() is not { } r) return null;
        int? nachher = new[] { Level, danach?.LevelStart }.Max();
        bool? gelevelt = (r.Level ?? LevelStart) is int vor && nachher is int n ? n > vor : null;
        switch (LiveAktionExtensions.Parse(r.Aktion))
        {
            case LiveAktion.Leveln: return gelevelt;
            case LiveAktion.Rollen: return ShopGelesen ? Rolls > 0 : null;
            case LiveAktion.Kaufen:
                if (!ShopGelesen || r.Kaufen.Count == 0) return null;
                var da = Gekauft.Select(TextUtil.Key).ToHashSet();
                return r.Kaufen.Any(k => da.Contains(TextUtil.Key(k)));
            case LiveAktion.Halten: return ShopGelesen && gelevelt is bool g ? Rolls == 0 && !g : null;
            default: return null;
        }
    }

    public RundenNotiz ErgaenztUm(RundenNotiz neu) => neu with
    {
        GoldStart = GoldStart ?? neu.GoldStart,
        GoldEnde = neu.GoldEnde ?? GoldEnde,
        LevelStart = LevelStart ?? neu.LevelStart,
        Level = neu.Level ?? Level,
        Hp = neu.Hp ?? Hp,
        Serie = Serie ?? neu.Serie,
        Rolls = Rolls + neu.Rolls,
        ShopGelesen = ShopGelesen || neu.ShopGelesen,
        Gekauft = [.. Gekauft.Union(neu.Gekauft)],
        Traeger = neu.Traeger.Count == 0 ? Traeger : neu.Traeger,
        Lager = neu.Lager.Count == 0 ? Lager : neu.Lager,
        Fehlt = neu.Fehlt.Count == 0 ? Fehlt : neu.Fehlt,
        Raete = [.. Raete, .. neu.Raete],
        Bild = neu.Bild ?? Bild,
        KampfBild = neu.KampfBild ?? KampfBild,
        KampfAb = KampfAb ?? neu.KampfAb,
        KampfBis = neu.KampfBis ?? KampfBis,
        CompKey = neu.CompKey ?? CompKey,
        Daten = RundenDaten.Zusammen(Daten, neu.Daten)
    };
}

public sealed record Mitschnitt(string Id, List<RundenNotiz> Runden)
{
    public List<FilmTeil> Filme { get; init; } = [];

    public bool Reicht() => Runden.Count(r => r.Stage >= 2) >= 6 && Runden[^1].Stage >= 3;

    public bool? Befolgt(int i) => Runden[i].Befolgt(i + 1 < Runden.Count ? Runden[i + 1] : null);

    public (int Ja, int Von) Gefolgt()
    {
        var alle = Enumerable.Range(0, Runden.Count).Select(Befolgt).OfType<bool>().ToList();
        return (alle.Count(b => b), alle.Count);
    }

    public List<RundenNotiz> SchluesselBilder() =>
        Runden.Where(r => r.Bild is not null && r.Stage >= 2).GroupBy(r => r.Stage).Select(g => g.MaxBy(r => r.Round)!).OrderBy(r => r.Stage).TakeLast(4).ToList();
}

public sealed class Bestaetigt
{
    private int? _kandidat;

    public int? Neu(int? wert)
    {
        if (wert is null) return null;
        bool gleich = wert == _kandidat;
        _kandidat = wert;
        return gleich ? wert : null;
    }
}

public sealed class Rekorder(string ordner, DataStore store, Action<string>? loesche = null)
{
    public const int BilderFuer = 20;
    private readonly Action<string> _loesche = loesche ?? File.Delete;
    private readonly Dictionary<string, Mitschnitt> _speicher = [];
    private List<RundenNotiz> _runden = [];
    private Bestaetigt _gold = new(), _level = new();
    private Einkauf _kauf = new();
    private List<string> _shop = [];
    private (Runde Runde, Pixelbild Bild)? _wartend, _wartendKampf;
    private List<FilmTeil> _filme = [];

    public Action? BeiSchluss { get; set; }
    public IReadOnlyList<FilmTeil> Filme => _filme;

    public IReadOnlyList<RundenNotiz> Runden => _runden;
    public string? Id { get; private set; }

    private string MitschnittOrdner => Path.Combine(ordner, "mitschnitte");
    private string BildOrdner => Path.Combine(ordner, "partien");
    private string Datei(string id) => Path.Combine(MitschnittOrdner, Path.GetFileName(id) + ".json");
    private static bool Dateifehler(Exception e) => e is IOException or UnauthorizedAccessException or OperationCanceledException;

    public void NeueRunde(Runde r, Comp comp, DateTime? jetzt = null)
    {
        if (_runden.LastOrDefault()?.Runde() is { } l)
        {
            if (r == l) return;
            if (r.CompareTo(l) < 0)
            {
                if (!((r.Stage == 1 && l.Stage >= 2) || (r.Stage <= 2 && l.Stage >= 4))) return;
                Schliesse();
            }
        }
        Sichere();
        (_gold, _level, _kauf, _shop) = (new(), new(), new(), []);
        _runden.Add(new RundenNotiz { Stage = r.Stage, Round = r.Round, Zeit = jetzt ?? DateTime.Now, Comp = CompKopf.Von(comp), CompKey = comp.Quelle });
    }

    private void Daten(Runde runde, Func<RundenDaten, RundenDaten> tu)
    {
        if (_runden.LastOrDefault()?.Runde() == runde) Aendere(r => r with { Daten = tu(r.Daten ?? new RundenDaten()) });
    }

    public void Zug(Runde runde, Zugplan plan, double anteil, EngineLage lage, IEnumerable<string> lager, IEnumerable<string> augments, DateTime? jetzt = null)
    {
        if (_runden.LastOrDefault() is not { } letzte || Spieldaten.Rat(plan, (int)((jetzt ?? DateTime.Now) - letzte.Zeit).TotalSeconds, anteil) is not { } rat) return;
        var (items, gewaehlt) = (Spieldaten.Sauber(lager), augments.Select(Spieldaten.AusName).OfType<string>().ToList());
        Daten(runde, d => d.MitRat(rat) with { Xp = d.Xp ?? lage.Xp, Hp = d.Hp ?? lage.Hp, Items = items, Augments = gewaehlt });
    }

    public void Bestand(Runde runde, EigenerStand stand) => Daten(runde, d => d.MitStand(stand));

    public void Gegner(Runde runde, IReadOnlyList<LeserFigur> gegner) => Daten(runde, d => d.MitGegner(gegner));

    public void Mitspieler(Runde runde, MitZug zug)
    {
        if (Spieldaten.Schluessel(zug.Item) is { } item) Daten(runde, d => d with { Ki = new DatenItem(item, Spieldaten.Schluessel(zug.Unit)) });
    }

    public void Korrektur(Runde runde, string? war, string ist, int sterne, bool bank)
    {
        if (Spieldaten.Schluessel(ist) is null || Spieldaten.Schluessel(war) == ist) return;
        Daten(runde, d => d.Korrekturen.Count >= RundenDaten.KorrekturHoechstens ? d
            : d with { Korrekturen = [.. d.Korrekturen, new DatenKorrektur { War = Spieldaten.Schluessel(war), Ist = ist, S = sterne, Ort = bank ? "bench" : "board" }] });
    }

    private void Aendere(Func<RundenNotiz, RundenNotiz> tu)
    {
        if (_runden.Count > 0) _runden[^1] = tu(_runden[^1]);
    }

    private string Name(string unit) => store.FindUnit(unit)?.Name ?? unit;

    public void Hud(HudStand h, DateTime? jetzt = null)
    {
        if (_runden.LastOrDefault() is not { } letzte) return;
        if (_gold.Neu(h.Gold) is int g) Aendere(r => r with { GoldStart = r.GoldStart ?? g, GoldEnde = g });
        if (_level.Neu(h.Level) is int l) Aendere(r => r with { LevelStart = r.LevelStart ?? l, Level = l });
        if (h.ShopAlle.Count == 0) return;
        _kauf.Neu(h.ShopAlle);
        var rest = _shop.ToList();
        int dazu = h.ShopAlle.Count(n => !rest.Remove(n));
        bool gerollt = _shop.Count > 0 && dazu >= 3 && ((jetzt ?? DateTime.Now) - letzte.Zeit).TotalSeconds > 4;
        _shop = [.. h.ShopAlle];
        var namen = _kauf.Gekauft.Select(Name).Order(StringComparer.Ordinal).ToList();
        var keys = Spieldaten.Sauber(h.ShopAlle.Select(n => store.FindUnit(n)?.Bild).OfType<string>());
        Daten(letzte.Runde(), d => d.MitShop(keys));
        Aendere(r => r with { ShopGelesen = true, Gekauft = [.. r.Gekauft.Union(namen)], Rolls = r.Rolls + (gerollt ? 1 : 0) });
    }

    public void Serie(Serie s)
    {
        if (_runden.LastOrDefault() is { Serie: null }) Aendere(r => r with { Serie = s.Wert });
    }

    public void Items(ItemLage? l)
    {
        if (l is null) return;
        Aendere(r => r with
        {
            Traeger = l.Traeger.Where(t => t.Items.Count > 0).Select(t => new ItemNotiz(t.Unit is { } u ? Name(u) : null, t.Items.Select(store.Items.Name).ToList())).ToList(),
            Lager = l.Lager.Select(store.Items.Name).ToList()
        });
    }

    public void Rat(LiveRat r, Runde? runde, Comp comp)
    {
        if (runde is not null && runde != _runden.LastOrDefault()?.Runde()) return;
        Aendere(n => n with
        {
            Comp = CompKopf.Von(comp),
            CompKey = comp.Quelle,
            Hp = r.Hp ?? n.Hp,
            Fehlt = [.. r.Fehlt],
            Raete = [.. n.Raete, new RatNotiz(r.Aktion.ToString().ToUpperInvariant(), r.Schritt, Bildsprache.Notiz(r, store), [.. r.Kaufen], r.Pivot.Empfohlen ? r.Pivot.Comp : null, r.Gold, r.Level)]
        });
    }

    public void Bild(Pixelbild bild, Runde? runde, bool kampf = false)
    {
        if (runde is null || runde != _runden.LastOrDefault()?.Runde())
        {
            bild.Dispose();
            return;
        }
        ref var platz = ref kampf ? ref _wartendKampf : ref _wartend;
        platz?.Bild.Dispose();
        platz = (runde, bild);
    }

    public void Kampf(bool laeuft, Runde? runde, DateTime? jetzt = null)
    {
        if (!laeuft || runde is null || runde != _runden.LastOrDefault()?.Runde()) return;
        var zeit = jetzt ?? DateTime.Now;
        Aendere(r => r with { KampfAb = r.KampfAb ?? zeit, KampfBis = zeit });
    }

    public void Film(FilmTeil t)
    {
        _filme.Add(t);
        Sichere();
    }

    public void Verbinde(Partie? partie)
    {
        if (partie is null || Id == partie.Id || _runden.Count == 0) return;
        Id = partie.Id;
        if (Lade(partie.Id) is not { } alt) return;
        var alle = alt.Runden.ToList();
        foreach (var n in _runden)
        {
            int i = alle.FindIndex(a => a.Id() == n.Id());
            if (i >= 0) alle[i] = alle[i].ErgaenztUm(n); else alle.Add(n);
        }
        _runden = alle.OrderBy(r => r.Stage).ThenBy(r => r.Round).ToList();
        _filme = [.. alt.Filme, .. _filme];
    }

    private void Sichere()
    {
        var wartend = new[] { (Da: _wartend, Kampf: false), (Da: _wartendKampf, Kampf: true) };
        (_wartend, _wartendKampf) = (null, null);
        if (Id is not { } id || _runden.Count == 0)
        {
            foreach (var w in wartend) w.Da?.Bild.Dispose();
            return;
        }
        foreach (var (da, kampf) in wartend)
        {
            if (da is not { } w) continue;
            int i = _runden.FindIndex(r => r.Runde() == w.Runde);
            var name = $"{id}-r{w.Runde.Text}{(kampf ? "-kampf" : "")}.jpg";
            if (i >= 0) _runden[i] = kampf ? _runden[i] with { KampfBild = name } : _runden[i] with { Bild = name };
            _ = Task.Run(() =>
            {
                using var bild = w.Bild;
                try
                {
                    Directory.CreateDirectory(BildOrdner);
                    File.WriteAllBytes(Path.Combine(BildOrdner, name), ScreenService.EncodeJpeg(bild, 1280, 60));
                }
                catch (Exception e) when (Dateifehler(e)) { }
            });
        }
        var m = new Mitschnitt(id, [.. _runden]) { Filme = [.. _filme] };
        _speicher[id] = m;
        try
        {
            Directory.CreateDirectory(MitschnittOrdner);
            var temp = Datei(id) + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(m));
            File.Move(temp, Datei(id), overwrite: true);
        }
        catch (Exception e) when (Dateifehler(e)) { }
    }

    public void Schliesse()
    {
        Sichere();
        BeiSchluss?.Invoke();
        _runden = [];
        _filme = [];
        Id = null;
    }

    public Mitschnitt? Lade(string id)
    {
        if (_speicher.TryGetValue(id, out var da)) return da;
        if (!File.Exists(Datei(id))) return null;
        try
        {
            if (JsonSerializer.Deserialize<Mitschnitt>(File.ReadAllText(Datei(id))) is not { Id: not null, Runden: { Count: > 0 } runden } m || runden.Any(r => r is null) || m.Filme is null || m.Filme.Any(t => t?.Datei is null)) return null;
            return _speicher[id] = m;
        }
        catch (Exception e) when (Dateifehler(e) || e is JsonException) { return null; }
    }

    public void Ersetze(Mitschnitt m) => _speicher[m.Id] = m;

    public static string VideoOrdner(string datenOrdner)
    {
        var wandernd = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var lokal = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var ort = wandernd.Length > 0 && datenOrdner.StartsWith(wandernd + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(lokal, Path.GetRelativePath(wandernd, datenOrdner)) : datenOrdner;
        return Path.Combine(ort, "videos");
    }

    public List<string> Videos(string id) => (Lade(id)?.Filme ?? [])
        .Select(t => Path.Combine(VideoOrdner(ordner), Path.GetFileName(t.Datei))).Where(File.Exists).ToList();

    private IEnumerable<string> RundenBilder(string id) =>
        Directory.Exists(BildOrdner) ? Directory.GetFiles(BildOrdner, $"{Path.GetFileName(id)}-r*.jpg") : [];

    private static void Entferne(IEnumerable<string> dateien, Action<string> weg)
    {
        foreach (var d in dateien)
            try { if (File.Exists(d)) weg(d); }
            catch (Exception e) when (Dateifehler(e)) { }
    }

    public void Loesche(string id)
    {
        Entferne([.. RundenBilder(id), .. Videos(id), Datei(id)], _loesche);
        _speicher.Remove(id);
    }

    public void RaeumeAuf(IReadOnlyList<Partie> partien, int videosFuer)
    {
        foreach (var p in partien.Where(p => Videos(p.Id).Count > 0).Skip(videosFuer).ToList()) Entferne(Videos(p.Id), File.Delete);
        foreach (var p in partien.Skip(BilderFuer)) Entferne(RundenBilder(p.Id), File.Delete);
    }

    public string BildPfad(string name) => Path.Combine(BildOrdner, Path.GetFileName(name));

    public AnalyseBilder? BildBogen(Mitschnitt m)
    {
        var teile = new List<(string Runde, SKBitmap Bild)>();
        try
        {
            foreach (var n in m.SchluesselBilder())
                if (File.Exists(BildPfad(n.Bild!)) && SKBitmap.Decode(BildPfad(n.Bild!)) is { } bild) teile.Add((n.Id(), bild));
            if (teile.Count == 0 || Bildraster.Jpeg(teile.Select(t => (SKBitmap?)t.Bild).ToList(), teile.Count == 1 ? 1 : 2, 1200, 675) is not { } jpg) return null;
            return new AnalyseBilder([jpg], $"Das Bild zeigt von links nach rechts und oben nach unten das Spielfeld in den Runden {string.Join(", ", teile.Select(t => t.Runde))}.");
        }
        finally { foreach (var t in teile) t.Bild.Dispose(); }
    }
}
