using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class SpieldatenTests
{
    private const string Install = "0b6a3a52-51f4-4c0e-9a55-0d7c1a2b3c4d";
    private static readonly DateTime Beginn = new(2027, 1, 2, 20, 0, 0);
    private readonly string _ordner = Directory.CreateTempSubdirectory("tft-spieldaten-").FullName;
    private readonly DataStore _store;
    private readonly PartienSpeicher _partien;
    private readonly Rekorder _rek;
    private readonly Comp _comp;

    public SpieldatenTests()
    {
        _store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(_ordner, "daten"));
        _store.Waehle(CoachStil.Engine);
        (_partien, _rek, _comp) = (new PartienSpeicher(_ordner), new Rekorder(_ordner, _store), _store.Plan.Comps[0]);
    }

    private sealed class Netz(Func<HttpRequestMessage, HttpStatusCode> antwort) : HttpMessageHandler
    {
        public List<(string Art, string Pfad, string Text, string? Kodierung)> Anfragen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var text = "";
            if (r.Content is { } c)
            {
                using var gzip = new GZipStream(await c.ReadAsStreamAsync(ct), CompressionMode.Decompress);
                using var leser = new StreamReader(gzip, Encoding.UTF8);
                text = await leser.ReadToEndAsync(ct);
            }
            Anfragen.Add((r.Method.Method, r.RequestUri!.AbsolutePath, text, r.Content?.Headers.ContentEncoding.FirstOrDefault()));
            return new HttpResponseMessage(antwort(r));
        }
    }

    private static EngineLage Lage(Runde r) => new(6, 4, 52, 74, 0, new Dictionary<string, double>(), new Dictionary<string, int>(), new Dictionary<string, int>(), new Dictionary<string, int>(), [], [], null, r, []);

    private Zugplan Plan(Runde r, int gold = 50)
    {
        var (a, b, c) = (_comp.Board[0], _comp.Board[1], _comp.Board[2]);
        var item = new ItemInfo("Geheimer Name", "da_warmogsarmor");
        return new Zugplan(r, [new ZugKauf(a, [2], 2, true)], [new ZugStellen(b, 0, 3, 4, false, c)], [new ZugVerkauf(c, 7, 1)], new ZugBau(item, [], a, 0, 1),
            new ZugGold(GoldArt.LevelRollen, gold, 7, a, 2), null!, "Hinweis mit Spielername Nordlicht", Halten: new ZugHalten(item, "x", "y", b), Naechste: "Nordlicht scouten");
    }

    private Partie Spiele(int? platz = 3)
    {
        foreach (var (text, i) in new[] { "2-1", "3-2", "3-3" }.Select((t, i) => (t, i)))
        {
            var (r, t) = (Runde.Parse(text)!, Beginn.AddMinutes(i * 3));
            _rek.NeueRunde(r, _comp, t);
            _partien.NeueRunde(r, _comp, "19.2b", 6, 74, t, CoachStil.Engine);
            _rek.Verbinde(_partien.Aktive);
            for (int n = 0; n < 2; n++) _rek.Hud(new HudStand(6, 52, []) { ShopAlle = ["Zac", "Olaf", "Vayne", "Graves", "Gnar"] }, t.AddSeconds(n));
            _rek.Hud(new HudStand(6, 52, []) { ShopAlle = ["Zac", "Vayne", "Graves", "Gnar"] }, t.AddSeconds(3));
            _rek.Hud(new HudStand(6, 50, []) { ShopAlle = ["Taric", "Ekko", "Pyke", "Ahri", "Jinx"] }, t.AddSeconds(8));
            _rek.Bestand(r, new EigenerStand(r, [new LeserFigur("zac", 2, ["da_warmogsarmor"], 0, 3, .9), new LeserFigur(null, 1, [], 1, 1, .2)], [new BankFigur("olaf", 1, [], 4, .9)]));
            _rek.Zug(r, Plan(r), .42, Lage(r), ["da_component_giantsbelt"], ["Investment Strategy+"], t.AddSeconds(5));
            _rek.Zug(r, Plan(r), .44, Lage(r), ["da_component_giantsbelt"], ["Investment Strategy+"], t.AddSeconds(6));
            _rek.Zug(r, Plan(r, 30), .44, Lage(r), [], ["Investment Strategy+"], t.AddSeconds(9));
            _rek.Gegner(r, [new LeserFigur("jinx", 2, ["da_guinsoosrageblade"], 3, 6, .9)]);
            _rek.Gegner(r, []);
            _rek.Korrektur(r, "ahri", "jinx", 2, false);
            _rek.Korrektur(r, "zac", "zac", 2, false);
            _partien.MerkePrognose(new PrognosePunkt(text, .61, .12, null, .48, i == 1 ? false : null));
        }
        var id = _partien.Aktive!.Id;
        if (platz is not null) for (int i = 0; i < 2; i++) _partien.Gelesen(platz, () => null, Beginn.AddMinutes(12));
        else _partien.Beenden();
        _rek.Schliesse();
        return _partien.Partien.First(p => p.Id == id);
    }

    private DatenPartie Satz(Partie p) => Spieldaten.Baue(p, new Rekorder(_ordner, _store).Lade(p.Id)!, _store, Install, "0.27.0", AppLanguage.En, "gold");

    [Fact]
    public void AMatchIsWrittenInTheAgreedForm()
    {
        var d = Satz(Spiele());
        Assert.Equal((1, Install, "0.27.0", "windows", "en", "gold", "19.2b", "2027-01-02", 3, "3-3"), (d.Schema, d.Install, d.App, d.Os, d.Sprache, d.Rang, d.Patch, d.Tag, d.Platz, d.LetzteRunde));
        Assert.True(Guid.TryParseExact(d.Match, "D", out _));
        Assert.Equal(["engine"], d.Coaches);
        var r = d.Runden.Single(x => x.Runde == "3-2");
        Assert.Equal(_comp.Quelle, r.Comp);
        Assert.Equal((4, 74, true, false), (r.Xp, r.Hp, r.ShopGelesen, r.Gewonnen));
        Assert.Equal(2, r.Shops.Count);
        Assert.Equal(["taric", "ekko", "pyke", "ahri", "jinx"], r.Shops[1]);
        Assert.Equal(["olaf"], r.Gekauft);
        Assert.Equal(["investment-strategy"], r.Augments);
        var zac = Assert.Single(r.Brett);
        Assert.Equal(("zac", 2, 0, 3, "da_warmogsarmor"), (zac.U, zac.S, zac.R!.Value, zac.C!.Value, zac.I.Single()));
        Assert.Equal(("olaf", 4), (r.Bank.Single().U, r.Bank.Single().P!.Value));
        Assert.Equal("jinx", Assert.Single(r.Gegner).U);
        Assert.Equal((.61, .12, .48), (r.Chancen!.Top4, r.Chancen.Sieg, r.Chancen.Kampf));
        var fix = Assert.Single(r.Korrekturen);
        Assert.Equal(("ahri", "jinx", "board"), (fix.War, fix.Ist, fix.Ort));
    }

    [Fact]
    public void EveryDifferentAdviceIsKeptOnceWithItsTime()
    {
        var r = Satz(Spiele()).Runden.Single(x => x.Runde == "3-2");
        Assert.Equal([5, 9], r.Raete.Select(a => a.T));
        var a = r.Raete[0];
        Assert.Equal(("LEVEL_ROLL", 50, 7, _comp.Board[0].Bild, 2), (a.Gold.Tun, a.Gold.N, a.Gold.Level, a.Gold.Bis, a.Gold.Sterne));
        Assert.Equal((_comp.Board[1].Bild, 0, 3, 4, _comp.Board[2].Bild), (a.Plaetze[0].U, a.Plaetze[0].R, a.Plaetze[0].C, a.Plaetze[0].Bank, a.Plaetze[0].Statt));
        Assert.Equal((_comp.Board[2].Bild, 7), (a.Verkaeufe[0].U, a.Verkaeufe[0].P));
        Assert.Equal(("da_warmogsarmor", _comp.Board[0].Bild), (a.Bau!.Item, a.Bau.U));
    }

    [Fact]
    public void NoNameTextOrPathLeavesTheComputer()
    {
        var text = Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(Satz(Spiele())));
        foreach (var geheim in new[] { "Nordlicht", "Hinweis", "Geheimer", _ordner, Environment.UserName, Environment.MachineName, ".jpg" }.Where(g => g.Length > 2))
            Assert.DoesNotContain(geheim, text, StringComparison.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(text);
        var erlaubt = new System.Text.RegularExpressions.Regex("^[A-Za-z0-9_.-]{1,64}$");
        void Pruefe(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Object) foreach (var p in e.EnumerateObject()) Pruefe(p.Value);
            else if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Pruefe(x);
            else if (e.ValueKind == JsonValueKind.String) Assert.Matches(erlaubt, e.GetString()!);
        }
        Pruefe(json.RootElement);
    }

    [Fact]
    public void EveryFieldIsListedInThePublicDescription()
    {
        var doku = Path.Combine(AppContext.BaseDirectory, "match-data.md");
        Assert.True(File.Exists(doku));
        var text = File.ReadAllText(doku);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(Satz(Spiele())));
        void Pruefe(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Pruefe(x);
            if (e.ValueKind != JsonValueKind.Object) return;
            foreach (var p in e.EnumerateObject())
            {
                Assert.Contains($"`{p.Name}`", text);
                Pruefe(p.Value);
            }
        }
        Pruefe(json.RootElement);
    }

    [Fact]
    public void ARestartDuringTheMatchLosesNothing()
    {
        var r = Runde.Parse("3-2")!;
        _rek.NeueRunde(r, _comp, Beginn);
        _partien.NeueRunde(r, _comp, "19.2b", 6, 74, Beginn, CoachStil.Engine);
        _rek.Verbinde(_partien.Aktive);
        _rek.Zug(r, Plan(r), .4, Lage(r), [], [], Beginn.AddSeconds(4));
        _rek.Korrektur(r, "ahri", "jinx", 2, true);
        _rek.Schliesse();
        var neu = new Rekorder(_ordner, _store);
        neu.NeueRunde(r, _comp, Beginn.AddSeconds(20));
        neu.Zug(r, Plan(r, 20), .4, Lage(r), [], [], Beginn.AddSeconds(26));
        neu.Verbinde(_partien.Aktive);
        neu.Schliesse();
        var d = new Rekorder(_ordner, _store).Lade(_partien.Aktive!.Id)!.Runden.Single().Daten!;
        Assert.Equal(2, d.Raete.Count);
        Assert.Equal("bench", Assert.Single(d.Korrekturen).Ort);
    }

    [Fact]
    public void OldRecordingsWithoutTheNewPartStillLoad()
    {
        var p = Spiele();
        var datei = Path.Combine(_ordner, "mitschnitte", p.Id + ".json");
        var alt = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(datei), ",\"CompKey\":\"[^\"]*\"", "");
        using var json = JsonDocument.Parse(alt);
        var knoten = System.Text.Json.Nodes.JsonNode.Parse(alt)!;
        foreach (var r in knoten["Runden"]!.AsArray()) r!.AsObject().Remove("Daten");
        File.WriteAllText(datei, knoten.ToJsonString());
        var d = Satz(p);
        Assert.Equal(3, d.Runden.Count);
        Assert.All(d.Runden, r => Assert.True(r.Comp is null && r.Raete.Count == 0 && r.Brett.Count == 0));
    }

    [Fact]
    public async Task AMatchGoesOutOnceAndAgainOnlyAfterTheResultChanged()
    {
        var p = Spiele();
        var netz = new Netz(_ => HttpStatusCode.NoContent);
        var v = new DatenVersand(_ordner, "https://daten.invalid/", netz);
        var jetzt = Beginn.AddHours(1);
        Assert.Equal(p.Id, v.Faellig(_partien.Partien, null, Beginn.AddMinutes(-1), jetzt)?.Id);
        Assert.Equal(Sendung.Gesendet, await v.SendeAsync(Satz(p), default));
        v.Merke(p);
        var a = Assert.Single(netz.Anfragen);
        Assert.Equal(("POST", "/v1/matches", "gzip"), (a.Art, a.Pfad, a.Kodierung));
        Assert.Equal(3, JsonDocument.Parse(a.Text).RootElement.GetProperty("rounds").GetArrayLength());
        Assert.Null(new DatenVersand(_ordner, "https://daten.invalid/").Faellig(_partien.Partien, null, Beginn.AddMinutes(-1), jetzt));
        _partien.SetzePlatz(5, p.Id);
        Assert.Equal(p.Id, v.Faellig(_partien.Partien, null, Beginn.AddMinutes(-1), jetzt)?.Id);
    }

    [Fact]
    public void NothingIsDueBeforeConsentDuringAMatchOrWhileTheResultIsMissing()
    {
        var p = Spiele(platz: null);
        var v = new DatenVersand(_ordner, "https://daten.invalid/");
        Assert.Null(v.Faellig(_partien.Partien, null, Beginn.AddMinutes(1), p.Ende.AddHours(1)));
        Assert.Null(v.Faellig(_partien.Partien, p.Id, Beginn, p.Ende.AddHours(1)));
        Assert.Null(v.Faellig(_partien.Partien, null, Beginn, p.Ende.AddMinutes(5)));
        Assert.NotNull(v.Faellig(_partien.Partien, null, Beginn, p.Ende.AddMinutes(25)));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, Sendung.Abgelehnt)]
    [InlineData(HttpStatusCode.Conflict, Sendung.Abgelehnt)]
    [InlineData(HttpStatusCode.TooManyRequests, Sendung.Spaeter)]
    [InlineData(HttpStatusCode.BadGateway, Sendung.Spaeter)]
    [InlineData(HttpStatusCode.Redirect, Sendung.Spaeter)]
    public async Task TheAnswerDecidesWhetherToTryAgain(HttpStatusCode code, Sendung soll) =>
        Assert.Equal(soll, await new DatenVersand(_ordner, "https://daten.invalid", new Netz(_ => code)).SendeAsync(Satz(Spiele()), default));

    [Fact]
    public async Task NoConnectionMeansLaterAndDeletionNamesTheInstallation()
    {
        var ohne = new DatenVersand(_ordner, "https://daten.invalid", new Netz(_ => throw new HttpRequestException("aus")));
        Assert.Equal(Sendung.Spaeter, await ohne.SendeAsync(Satz(Spiele()), default));
        Assert.False(await ohne.LoescheAsync(Install, default));
        var netz = new Netz(_ => HttpStatusCode.NoContent);
        Assert.True(await new DatenVersand(_ordner, "https://daten.invalid", netz).LoescheAsync(Install, default));
        Assert.Equal(("DELETE", "/v1/installs/" + Install), (netz.Anfragen[0].Art, netz.Anfragen[0].Pfad));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("http://daten.invalid", false)]
    [InlineData("https://daten.invalid", true)]
    [InlineData("http://127.0.0.1:5000", true)]
    public void OnlyAnEncryptedAddressIsUsed(string adresse, bool soll) => Assert.Equal(soll, new DatenVersand(_ordner, adresse).Moeglich);

    [Fact]
    public void ALongMatchStaysWithinTheLimit()
    {
        var p = Spiele();
        var eine = Satz(p).Runden.Single(r => r.Runde == "3-2");
        var figuren = Enumerable.Range(0, 10).Select(i => new DatenFigur { U = "missfortune", S = 2, R = i % 4, C = i % 7, I = ["da_guinsoosrageblade", "da_guinsoosrageblade", "da_guinsoosrageblade"] }).ToList();
        var voll = eine with
        {
            Shops = [.. Enumerable.Repeat(new List<string> { "missfortune", "missfortune", "missfortune", "missfortune", "missfortune" }, 8)],
            Brett = figuren, Gegner = figuren, Bank = figuren[..9], Raete = [.. Enumerable.Repeat(eine.Raete[0], 6)]
        };
        var d = Satz(p) with { Runden = [.. Enumerable.Repeat(voll, 40)] };
        var gepackt = Spieldaten.Packe(d);
        Assert.InRange(gepackt.Length, 1, 64 * 1024);
    }

    [Fact]
    public void TheMacBuildsTheSameDocument()
    {
        var d = Satz(Spiele()) with { Match = "11111111-2222-3333-4444-555555555555" };
        if (Environment.GetEnvironmentVariable("TFT_DATEN_GOLDEN") is { Length: > 0 } ziel) File.WriteAllText(ziel, Spieldaten.Text(d).ReplaceLineEndings("\n") + "\n");
        using var hier = JsonDocument.Parse(JsonSerializer.Serialize(d));
        using var vorlage = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "daten-golden.json")));
        Assert.Equal(Kanon(vorlage.RootElement), Kanon(hier.RootElement));
    }

    private static string Kanon(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(",\n", e.EnumerateObject().Where(p => p.Name is not ("match" or "os")).OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => p.Name + ":" + Kanon(p.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(",", e.EnumerateArray().Select(Kanon)) + "]",
        JsonValueKind.Number => e.GetDouble().ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => e.GetRawText()
    };

    [Fact]
    public void TheFilesCanBeLookedAtBeforeSending()
    {
        var v = new DatenVersand(_ordner, "https://daten.invalid");
        Assert.True(v.Zeige([Satz(Spiele())]));
        var datei = Assert.Single(Directory.GetFiles(v.Ordner, "match-*.json"));
        Assert.Contains("\"placement\": 3", File.ReadAllText(datei));
    }
}
