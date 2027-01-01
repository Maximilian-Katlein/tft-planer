using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public sealed record DatenFigur
{
    [JsonPropertyName("u")] public required string U { get; init; }
    [JsonPropertyName("s")] public int S { get; init; }
    [JsonPropertyName("r")] public int? R { get; init; }
    [JsonPropertyName("c")] public int? C { get; init; }
    [JsonPropertyName("p")] public int? P { get; init; }
    [JsonPropertyName("i")] public List<string> I { get; init; } = [];
}

public sealed record DatenGold
{
    [JsonPropertyName("do")] public required string Tun { get; init; }
    [JsonPropertyName("n")] public int N { get; init; }
    [JsonPropertyName("level")] public int? Level { get; init; }
    [JsonPropertyName("until")] public string? Bis { get; init; }
    [JsonPropertyName("stars")] public int? Sterne { get; init; }
}

public sealed record DatenKauf([property: JsonPropertyName("u")] string U, [property: JsonPropertyName("s")] int S, [property: JsonPropertyName("field")] bool Feld);

public sealed record DatenPlatz
{
    [JsonPropertyName("u")] public required string U { get; init; }
    [JsonPropertyName("r")] public int R { get; init; }
    [JsonPropertyName("c")] public int C { get; init; }
    [JsonPropertyName("bench")] public int? Bank { get; init; }
    [JsonPropertyName("for")] public string? Statt { get; init; }
}

public sealed record DatenVerkauf([property: JsonPropertyName("u")] string U, [property: JsonPropertyName("p")] int? P);

public sealed record DatenItem([property: JsonPropertyName("item")] string Item, [property: JsonPropertyName("u")] string? U);

public sealed record DatenRat
{
    [JsonPropertyName("t")] public int T { get; init; }
    [JsonPropertyName("gold")] public required DatenGold Gold { get; init; }
    [JsonPropertyName("buy")] public List<DatenKauf> Kaeufe { get; init; } = [];
    [JsonPropertyName("place")] public List<DatenPlatz> Plaetze { get; init; } = [];
    [JsonPropertyName("sell")] public List<DatenVerkauf> Verkaeufe { get; init; } = [];
    [JsonPropertyName("build")] public DatenItem? Bau { get; init; }
    [JsonPropertyName("hold")] public DatenItem? Halten { get; init; }
    [JsonPropertyName("share")] public double? Anteil { get; init; }

    public static string Inhalt(DatenRat r) => JsonSerializer.Serialize(r with { T = 0, Anteil = null });
}

public sealed record DatenKorrektur
{
    [JsonPropertyName("was")] public string? War { get; init; }
    [JsonPropertyName("is")] public required string Ist { get; init; }
    [JsonPropertyName("s")] public int S { get; init; }
    [JsonPropertyName("at")] public required string Ort { get; init; }
}

public sealed record DatenChancen([property: JsonPropertyName("top4")] double? Top4, [property: JsonPropertyName("win")] double? Sieg, [property: JsonPropertyName("fight")] double? Kampf);

public sealed record RundenDaten
{
    public const int RatHoechstens = 12, ShopHoechstens = 40, KorrekturHoechstens = 20;

    public int? Xp { get; init; }
    public int? Hp { get; init; }
    public List<List<string>> Shops { get; init; } = [];
    public List<string> Augments { get; init; } = [];
    public List<DatenFigur> Brett { get; init; } = [];
    public List<DatenFigur> Bank { get; init; } = [];
    public List<string> Items { get; init; } = [];
    public List<DatenFigur> Gegner { get; init; } = [];
    public List<DatenRat> Raete { get; init; } = [];
    public DatenItem? Ki { get; init; }
    public List<DatenKorrektur> Korrekturen { get; init; } = [];

    public static RundenDaten? Zusammen(RundenDaten? alt, RundenDaten? neu) => alt is null ? neu : neu is null ? alt : neu with
    {
        Xp = alt.Xp ?? neu.Xp,
        Hp = alt.Hp ?? neu.Hp,
        Shops = [.. alt.Shops.Concat(neu.Shops).Take(ShopHoechstens)],
        Augments = neu.Augments.Count == 0 ? alt.Augments : neu.Augments,
        Brett = neu.Brett.Count == 0 ? alt.Brett : neu.Brett,
        Bank = neu.Brett.Count == 0 ? alt.Bank : neu.Bank,
        Items = neu.Items.Count == 0 ? alt.Items : neu.Items,
        Gegner = neu.Gegner.Count == 0 ? alt.Gegner : neu.Gegner,
        Raete = [.. alt.Raete.Concat(neu.Raete).Take(RatHoechstens)],
        Ki = neu.Ki ?? alt.Ki,
        Korrekturen = [.. alt.Korrekturen.Concat(neu.Korrekturen).Take(KorrekturHoechstens)]
    };

    public RundenDaten MitShop(IReadOnlyList<string> shop) =>
        shop.Count == 0 || Shops.Count >= ShopHoechstens || Shops.LastOrDefault() is { } letzter && (shop.SequenceEqual(letzter) || Teil(shop, letzter)) ? this : this with { Shops = [.. Shops, [.. shop]] };

    private static bool Teil(IReadOnlyList<string> shop, List<string> letzter)
    {
        var rest = letzter.ToList();
        return shop.All(rest.Remove);
    }

    public RundenDaten MitRat(DatenRat rat)
    {
        if (Raete.Count > 0 && DatenRat.Inhalt(Raete[^1]) == DatenRat.Inhalt(rat)) return this;
        return this with { Raete = Raete.Count < RatHoechstens ? [.. Raete, rat] : [.. Raete.Take(RatHoechstens - 1), rat] };
    }

    public RundenDaten MitStand(EigenerStand s) => this with
    {
        Brett = [.. s.Brett.Where(f => Spieldaten.Schluessel(f.Unit) is not null).Select(f => new DatenFigur { U = f.Unit!, S = f.Sterne, R = f.Row, C = f.Col, I = Spieldaten.Sauber(f.Items) })],
        Bank = [.. s.Bank.Where(b => Spieldaten.Schluessel(b.Unit) is not null).Select(b => new DatenFigur { U = b.Unit!, S = b.Sterne, P = b.Platz, I = Spieldaten.Sauber(b.Items) })]
    };

    public RundenDaten MitGegner(IReadOnlyList<LeserFigur> gegner)
    {
        var neu = gegner.Where(f => Spieldaten.Schluessel(f.Unit) is not null).Select(f => new DatenFigur { U = f.Unit!, S = f.Sterne, R = f.Row, C = f.Col, I = Spieldaten.Sauber(f.Items) }).ToList();
        return neu.Count > Gegner.Count ? this with { Gegner = neu } : this;
    }
}

public sealed record DatenRunde
{
    [JsonPropertyName("round")] public required string Runde { get; init; }
    [JsonPropertyName("comp")] public string? Comp { get; init; }
    [JsonPropertyName("gold")] public required int?[] Gold { get; init; }
    [JsonPropertyName("level")] public required int?[] Level { get; init; }
    [JsonPropertyName("xp")] public int? Xp { get; init; }
    [JsonPropertyName("hp")] public int? Hp { get; init; }
    [JsonPropertyName("streak")] public int? Serie { get; init; }
    [JsonPropertyName("rolls")] public int Rolls { get; init; }
    [JsonPropertyName("shopRead")] public bool ShopGelesen { get; init; }
    [JsonPropertyName("shops")] public required List<List<string>> Shops { get; init; }
    [JsonPropertyName("bought")] public required List<string> Gekauft { get; init; }
    [JsonPropertyName("augments")] public required List<string> Augments { get; init; }
    [JsonPropertyName("board")] public required List<DatenFigur> Brett { get; init; }
    [JsonPropertyName("bench")] public required List<DatenFigur> Bank { get; init; }
    [JsonPropertyName("items")] public required List<string> Items { get; init; }
    [JsonPropertyName("enemy")] public required List<DatenFigur> Gegner { get; init; }
    [JsonPropertyName("advice")] public required List<DatenRat> Raete { get; init; }
    [JsonPropertyName("ai")] public DatenItem? Ki { get; init; }
    [JsonPropertyName("odds")] public DatenChancen? Chancen { get; init; }
    [JsonPropertyName("won")] public bool? Gewonnen { get; init; }
    [JsonPropertyName("fixes")] public required List<DatenKorrektur> Korrekturen { get; init; }
}

public sealed record DatenPartie
{
    [JsonPropertyName("schema")] public int Schema { get; init; } = 1;
    [JsonPropertyName("match")] public required string Match { get; init; }
    [JsonPropertyName("install")] public required string Install { get; init; }
    [JsonPropertyName("app")] public required string App { get; init; }
    [JsonPropertyName("os")] public string Os { get; init; } = "windows";
    [JsonPropertyName("lang")] public required string Sprache { get; init; }
    [JsonPropertyName("rank")] public required string Rang { get; init; }
    [JsonPropertyName("patch")] public required string Patch { get; init; }
    [JsonPropertyName("coach")] public required List<string> Coaches { get; init; }
    [JsonPropertyName("day")] public required string Tag { get; init; }
    [JsonPropertyName("minutes")] public int Minuten { get; init; }
    [JsonPropertyName("placement")] public int? Platz { get; init; }
    [JsonPropertyName("lastRound")] public required string LetzteRunde { get; init; }
    [JsonPropertyName("level")] public int? Level { get; init; }
    [JsonPropertyName("hp")] public int? Hp { get; init; }
    [JsonPropertyName("rounds")] public required List<DatenRunde> Runden { get; init; }
}

public static partial class Spieldaten
{
    public const string Adresse = "https://tft-planer-data.tft-planer-data.workers.dev";
    public const int Hoechstens = 256 * 1024;

    private static readonly JsonSerializerOptions Knapp = new() { Encoder = JavaScriptEncoder.Default };
    private static readonly JsonSerializerOptions Lesbar = new() { WriteIndented = true };

    [GeneratedRegex(@"\A[a-z0-9_.-]{1,64}\z")]
    private static partial Regex Erlaubt();

    public static string? Schluessel(string? s) => s is not null && Erlaubt().IsMatch(s) ? s : null;

    public static string? AusName(string? s) => s is null ? null : Schluessel(Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9_.]+", "-").Trim('-'));

    public static List<string> Sauber(IEnumerable<string> keys) => [.. keys.Select(Schluessel).OfType<string>()];

    public static DatenRat? Rat(Zugplan plan, int sekunde, double? anteil)
    {
        if (plan.Warten is not null) return null;
        static string? U(UnitInfo? u) => Schluessel(u?.Bild);
        return new DatenRat
        {
            T = Math.Clamp(sekunde, 0, 600),
            Gold = new DatenGold
            {
                Tun = plan.Gold.Art switch { GoldArt.Xp => "XP", GoldArt.Level => "LEVEL", GoldArt.Rollen => "ROLL", GoldArt.LevelRollen => "LEVEL_ROLL", _ => "SAVE" },
                N = plan.Gold.Zahl, Level = plan.Gold.Level, Bis = U(plan.Gold.Bis), Sterne = U(plan.Gold.Bis) is null ? null : plan.Gold.BisSterne
            },
            Kaeufe = [.. plan.Kaeufe.Where(k => U(k.Unit) is not null).Select(k => new DatenKauf(k.Unit.Bild, k.Sterne, k.AufsFeld))],
            Plaetze = [.. plan.Stellen.Where(s => U(s.Unit) is not null).Select(s => new DatenPlatz { U = s.Unit.Bild, R = s.Row, C = s.Col, Bank = s.VonBank, Statt = U(s.Statt) })],
            Verkaeufe = [.. plan.Verkaeufe.Where(v => U(v.Unit) is not null).Select(v => new DatenVerkauf(v.Unit.Bild, v.Platz))],
            Bau = plan.Bau is { } b && Schluessel(b.Item.Bild) is { } item ? new DatenItem(item, U(b.Traeger)) : null,
            Halten = plan.Halten is { } h && Schluessel(h.Item.Bild) is { } halten ? new DatenItem(halten, U(h.Traeger)) : null,
            Anteil = anteil is double a ? Math.Round(Math.Clamp(a, 0, 1), 3) : null
        };
    }

    public static DatenPartie Baue(Partie p, Mitschnitt m, DataStore store, string install, string version, AppLanguage sprache, string rang) => new()
    {
        Match = Guid.Parse(p.Id).ToString(), Install = install, App = version, Sprache = sprache == AppLanguage.En ? "en" : "de", Rang = AusName(rang) ?? "ohne",
        Patch = AusName(p.Patch) ?? "-", Coaches = Sauber(p.Coaches), Tag = p.Beginn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Minuten = Math.Min(p.Minuten(), 180),
        Platz = p.Platz, LetzteRunde = p.Stand().Text, Level = p.Level, Hp = p.Hp,
        Runden = [.. m.Runden.Select(r => Runde(r, p, store))]
    };

    private static DatenRunde Runde(RundenNotiz r, Partie p, DataStore store)
    {
        var d = r.Daten ?? new RundenDaten();
        var punkt = p.Prognose?.LastOrDefault(x => x?.Runde == r.Id());
        static double? Anteil(double? x) => x is double v ? Math.Round(Math.Clamp(v, 0, 1), 3) : null;
        return new DatenRunde
        {
            Runde = r.Id(), Comp = Schluessel(r.CompKey), Gold = [r.GoldStart, r.GoldEnde], Level = [r.LevelStart, r.Level], Xp = d.Xp, Hp = d.Hp ?? r.Hp, Serie = r.Serie,
            Rolls = r.Rolls, ShopGelesen = r.ShopGelesen, Shops = d.Shops, Gekauft = Sauber(r.Gekauft.Select(n => store.FindUnit(n)?.Bild).OfType<string>()),
            Augments = d.Augments, Brett = d.Brett, Bank = d.Bank, Items = d.Items, Gegner = d.Gegner, Raete = d.Raete, Ki = d.Ki,
            Chancen = punkt is { } k && (k.Top4 ?? k.Sieg ?? k.Chance) is not null ? new DatenChancen(Anteil(k.Top4), Anteil(k.Sieg), Anteil(k.Chance)) : null,
            Gewonnen = punkt?.Gewonnen, Korrekturen = d.Korrekturen
        };
    }

    public static byte[] Packe(DatenPartie d)
    {
        var roh = JsonSerializer.SerializeToUtf8Bytes(d, Knapp);
        if (roh.Length > Hoechstens) return [];
        using var ziel = new MemoryStream();
        using (var gzip = new GZipStream(ziel, CompressionLevel.SmallestSize, leaveOpen: true)) gzip.Write(roh);
        return ziel.ToArray();
    }

    public static string Text(DatenPartie d) => JsonSerializer.Serialize(d, Lesbar);
}

public enum Sendung { Gesendet, Abgelehnt, Spaeter }

public sealed class DatenVersand(string ordner, string adresse, HttpMessageHandler? netz = null)
{
    private readonly HttpClient _netz = new(netz ?? new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
    private Dictionary<string, string>? _gesendet;

    public bool Moeglich => Uri.TryCreate(adresse, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.IsLoopback);
    public string Ordner => Path.Combine(ordner, "spieldaten");
    private string Merkdatei => Path.Combine(Ordner, "gesendet.json");

    private static bool Dateifehler(Exception e) => e is IOException or UnauthorizedAccessException or JsonException;

    private Dictionary<string, string> Gesendet
    {
        get
        {
            if (_gesendet is not null) return _gesendet;
            try { if (File.Exists(Merkdatei)) _gesendet = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Merkdatei)); }
            catch (Exception e) when (Dateifehler(e)) { }
            return _gesendet ??= [];
        }
    }

    public static string Stand(Partie p) => $"{p.Ende.ToUniversalTime():O}|{p.Platz}";

    public Partie? Faellig(IReadOnlyList<Partie> partien, string? aktiv, DateTime ab, DateTime jetzt) =>
        partien.Where(p => p.Id != aktiv && p.Zaehlt() && p.Beginn >= ab && Guid.TryParse(p.Id, out _) && Gesendet.GetValueOrDefault(p.Id) != Stand(p)
            && (p.Platz is not null || jetzt - p.Ende > TimeSpan.FromMinutes(20))).OrderBy(p => p.Beginn).FirstOrDefault();

    public void Merke(Partie p)
    {
        Gesendet[p.Id] = Stand(p);
        Sichere();
    }

    public void Vergiss()
    {
        _gesendet = [];
        Sichere();
    }

    private void Sichere()
    {
        try
        {
            Directory.CreateDirectory(Ordner);
            File.WriteAllText(Merkdatei + ".tmp", JsonSerializer.Serialize(Gesendet));
            File.Move(Merkdatei + ".tmp", Merkdatei, overwrite: true);
        }
        catch (Exception e) when (Dateifehler(e)) { }
    }

    public async Task<Sendung> SendeAsync(DatenPartie d, CancellationToken ct)
    {
        var daten = Spieldaten.Packe(d);
        if (daten.Length == 0) return Sendung.Abgelehnt;
        using var inhalt = new ByteArrayContent(daten);
        inhalt.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        inhalt.Headers.ContentEncoding.Add("gzip");
        try
        {
            using var antwort = await _netz.PostAsync($"{adresse.TrimEnd('/')}/v1/matches", inhalt, ct);
            return antwort.IsSuccessStatusCode ? Sendung.Gesendet
                : antwort.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.UnsupportedMediaType ? Sendung.Abgelehnt : Sendung.Spaeter;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { return Sendung.Spaeter; }
    }

    public async Task<bool> LoescheAsync(string install, CancellationToken ct)
    {
        try
        {
            using var antwort = await _netz.DeleteAsync($"{adresse.TrimEnd('/')}/v1/installs/{install}", ct);
            return antwort.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { return false; }
    }

    public bool Zeige(IEnumerable<DatenPartie> partien)
    {
        try
        {
            Directory.CreateDirectory(Ordner);
            foreach (var alt in Directory.GetFiles(Ordner, "match-*.json")) File.Delete(alt);
            foreach (var d in partien) File.WriteAllText(Path.Combine(Ordner, $"match-{d.Tag}-{d.Match[..8]}.json"), Spieldaten.Text(d));
            return true;
        }
        catch (Exception e) when (Dateifehler(e)) { return false; }
    }
}
