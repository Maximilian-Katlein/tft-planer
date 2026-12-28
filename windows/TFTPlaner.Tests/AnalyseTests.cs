using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class AnalyseTests : IDisposable
{
    private readonly string _platz = Path.Combine(Path.GetTempPath(), "tft-analyse-" + Guid.NewGuid().ToString("N"));
    private readonly DataStore _store;
    private readonly PartienSpeicher _partien;
    private readonly Rekorder _rek;
    private readonly List<string> _ids = [];

    public AnalyseTests()
    {
        _store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(_platz, "daten"));
        _partien = new PartienSpeicher(_platz);
        _rek = new Rekorder(_platz, _store);
        for (int i = 0; i < 5; i++)
            _ids.Add(Uebungspartie.Spiele(_store, _partien, _rek, Comp, DateTime.Now.AddSeconds((i - 6) * 5400), i == 4, new[] { 6, 5, 3, 7, 6 }[i]).Id);
        Assert.True(SpinWait.SpinUntil(() => new Rekorder(_platz, _store).Lade(_ids[4])!.SchluesselBilder().All(n => File.Exists(_rek.BildPfad(n.Bild!))), 5000));
    }

    private Comp Comp => _store.Plan.Comps[2];
    private Mitschnitt Letzter => new Rekorder(_platz, _store).Lade(_ids[4])!;

    public void Dispose()
    {
        try { Directory.Delete(_platz, true); }
        catch (IOException) { }
    }

    [Fact]
    public void MitschnittUebersteht()
    {
        var m = Letzter;
        var r = m.Runden.First(x => x.Id() == "4-2");
        Assert.Equal(Uebungspartie.Verlauf.Length, m.Runden.Count);
        Assert.Equal((6, 7, 70, 58, 41, 1), (r.LevelStart, r.Level, r.GoldStart, r.GoldEnde, r.Hp, r.Rolls));
        Assert.Equal(4, r.Lager.Count);
        Assert.Equal("Vayne", r.Traeger[0].Unit);
        Assert.Equal(["Zac", "Olaf"], r.Fehlt);
        bool? Folge(string id) => m.Befolgt(m.Runden.FindIndex(x => x.Id() == id));
        Assert.Equal(new bool?[] { true, true, false, true, false, true }, new[] { "2-1", "2-5", "4-1", "4-2", "4-5", "2-3" }.Select(Folge));
        Assert.True(m.Reicht());
        Assert.Equal(["2-5", "3-5", "4-5", "5-3"], m.SchluesselBilder().Select(x => x.Id()));
        var bogen = _rek.BildBogen(m)!;
        Assert.Single(bogen.Jpegs);
        Assert.Contains("2-5, 3-5, 4-5, 5-3", bogen.Text);
    }

    [Fact]
    public void EinzelnerLesefehlerZaehltNicht()
    {
        var ruhe = new Bestaetigt();
        Assert.Null(ruhe.Neu(54));
        Assert.Null(ruhe.Neu(5));
        Assert.Null(ruhe.Neu(54));
        Assert.Equal(54, ruhe.Neu(54));
    }

    [Fact]
    public void NeustartSetztFortUndNeuePartieBeginntNeu()
    {
        var ordner = Path.Combine(_platz, "b");
        var lauf = new PartienSpeicher(ordner);
        var rb = new Rekorder(ordner, _store);
        void Spiel(string t, Rekorder r)
        {
            r.NeueRunde(Runde.Parse(t)!, Comp);
            lauf.NeueRunde(Runde.Parse(t)!, Comp, "19.2", 5, 80);
            r.Verbinde(lauf.Aktive);
        }
        Spiel("2-1", rb);
        Spiel("2-2", rb);
        lauf.Beenden();
        rb.Schliesse();
        var rc = new Rekorder(ordner, _store);
        Spiel("2-3", rc);
        Spiel("2-2", rc);
        Assert.Equal(["2-1", "2-2", "2-3"], rc.Runden.Select(x => x.Id()));
        Spiel("1-1", rc);
        Spiel("2-1", rc);
        Assert.Equal(["1-1", "2-1"], rc.Runden.Select(x => x.Id()));
        Assert.Equal(2, lauf.Partien.Count);
        Assert.Equal(lauf.Partien[0].Id, rc.Id);
        Assert.Null(new AnalyseSpeicher(ordner).Faellig(lauf, rc));
    }

    [Fact]
    public void AnalyseUndTraining()
    {
        var an = new AnalyseSpeicher(_platz);
        var m = Letzter;
        Assert.Equal(_ids[0], an.Faellig(_partien, _rek)?.Id);
        var enden = _partien.Partien.Select(p => p.Ende).Order().ToList();
        Assert.Equal(_ids[1], an.Faellig(_partien, _rek, ab: enden[0])?.Id);
        Assert.Null(an.Faellig(_partien, _rek, ab: enden[^1]));
        an.Gescheitert(_ids[0], "x");
        Assert.Equal(_ids[1], an.Faellig(_partien, _rek)?.Id);
        var a = Auswertung.LiesPartie(Uebungspartie.Antwort, _ids[0], m, _store.Wissen)!;
        Assert.Equal(["4-5", "3-2", "4-1"], a.Fehler.Select(f => f.Runde));
        Assert.Null(a.Fehler[0].Regel);
        Assert.Equal("lv6", a.Fehler[1].Regel);
        Assert.Equal(Urheber.Coach, a.Fehler[2].Urheber);
        Assert.Null(Auswertung.LiesPartie("Sorry, no", "x", m, _store.Wissen));
        Assert.Null(Auswertung.LiesTraining("{}", []));

        foreach (var id in _ids)
        {
            Assert.False(an.TrainingFaellig);
            an.Merke(Auswertung.LiesPartie(Uebungspartie.Antwort, id, m, _store.Wissen)!);
        }
        Assert.True(an.TrainingFaellig);
        Assert.Null(an.Faellig(_partien, _rek));
        var alle = an.Akte.Analysen;
        var neu = Auswertung.LiesTraining(Uebungspartie.Training, alle)!;
        Assert.Equal(["rollen-unter-50", "level-6", "komponenten"], neu.Select(x => x.Id));
        an.Merke(neu, alle);
        Assert.False(an.TrainingFaellig);
        Assert.Equal(neu.Select(x => x.Id), new AnalyseSpeicher(_platz).Anweisungen.Select(x => x.Id));
        var lage = SpielLage.For(new Runde(4, 2), 7, 66, 38, Comp);
        Assert.Equal(["rollen-unter-50", "komponenten"], Auswertung.Passend(neu, lage).Select(x => x.Id));
        Assert.Equal(["komponenten"], Auswertung.Passend(neu, SpielLage.For(new Runde(4, 2), 7, null, null, Comp)).Select(x => x.Id));
        var ohne = ClaudeCoach.BuildSessionPrompt(_store.Plan, AppLanguage.De, null);
        var mit = ClaudeCoach.BuildSessionPrompt(_store.Plan, AppLanguage.De, null, persoenlich: neu);
        Assert.DoesNotContain("SPIELERPROFIL", ohne);
        Assert.Contains("SPIELERPROFIL", mit);
        Assert.True(mit.Length - ohne.Length < 1600, $"{mit.Length - ohne.Length}");
        an.Schalte("level-6", false);
        an.Merke(neu, alle);
        Assert.False(an.Anweisungen.First(x => x.Id == "level-6").Aktiv);
        Assert.Contains("high", string.Join(" ", CliHelper.ClaudeArgs(CoachModell.Opus, "s.txt", false, true)));
        Assert.DoesNotContain("high", CliHelper.ClaudeArgs(CoachModell.Sonnet, "s.txt", true));
    }

    [Fact]
    public void LoeschenUndAufraeumen()
    {
        var an = new AnalyseSpeicher(_platz);
        an.Merke(Auswertung.LiesPartie(Uebungspartie.Antwort, _ids[4], Letzter, _store.Wissen)!);
        var videos = Rekorder.VideoOrdner(_platz);
        Directory.CreateDirectory(videos);
        Partie Alt(int i)
        {
            var id = $"alt{i}";
            File.WriteAllBytes(Path.Combine(_platz, "partien", $"{id}-r3-2.jpg"), [1]);
            File.WriteAllBytes(Path.Combine(videos, $"{id}.mp4"), [1]);
            _rek.Ersetze(new Mitschnitt(id, [.. Letzter.Runden.Take(1)]) { Filme = [new FilmTeil($"{id}.mp4", DateTime.Now)] });
            return new Partie { Id = id, Beginn = DateTime.Now, Ende = DateTime.Now, Patch = "", Stage = 3, Round = 2, Comps = [] };
        }
        var viele = Enumerable.Range(0, 21).Select(Alt).ToList();
        _rek.RaeumeAuf(viele, 5);
        Assert.Equal(20, Directory.GetFiles(Path.Combine(_platz, "partien"), "alt*").Length);
        Assert.Equal(5, Directory.GetFiles(videos, "alt*").Length);

        _rek.Ersetze(Letzter with { Filme = [new FilmTeil("letzter.mp4", DateTime.Now)] });
        File.WriteAllBytes(Path.Combine(videos, "letzter.mp4"), [1]);
        _partien.Loesche(_ids[4]);
        _rek.Loesche(_ids[4]);
        an.Loesche(_ids[4]);
        Assert.Null(_rek.Lade(_ids[4]));
        Assert.Null(an.Analyse(_ids[4]));
        Assert.Equal(4, _partien.Partien.Count);
        Assert.False(File.Exists(Path.Combine(videos, "letzter.mp4")));
    }
}
