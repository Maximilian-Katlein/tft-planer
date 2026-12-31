using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;

namespace TFTPlaner.Probe;

public static partial class Program
{
    private static readonly string[] Lobbynamen = ["Nordlicht", "Kupferkessel", "Wolke", "Birke", "Falter", "Kiesel", "Laterne"];

    private static bool ZeigtAusgaenge(string text, AppLanguage sprache) => sprache == AppLanguage.De
        ? text.Contains("Nach Sieg: ") && text.Contains("Nach Niederlage: ") && text.Contains(" HP weniger")
        : text.Contains("After a win: ") && text.Contains("After a loss: ") && text.Contains(" HP less");

    private static List<ListenZeile> Lobbyliste(int ich, int level, params int[] hp) =>
        [new("Du", ich, false, true, level), .. hp.Select((h, i) => new ListenZeile(Lobbynamen[i], h, i < 4, false, level - i % 2))];

    private sealed class Chancenleser(IReadOnlyList<LeserFigur> eigene, IReadOnlyList<LeserFigur> gegner) : IGegnerLeser
    {
        public volatile GegnerPhase Phase = GegnerPhase.Planung;
        public volatile IReadOnlyList<ListenZeile> Zeilen = [];
        public volatile bool Bewegt;

        public string? Name(Pixelbild bild, NormRect inhalt, IReadOnlyList<ListenZeile> liste) => "Nordlicht";

        public IReadOnlyList<ListenZeile>? Liste(Pixelbild bild, NormRect inhalt) => Zeilen;

        public GegnerBlick Blick(Pixelbild bild, NormRect inhalt) => Phase == GegnerPhase.Kampf
            ? new(Phase, gegner.Count, Start: true) { Rote = gegner.Select(f => new BildPunkt(500 + f.Col * 120 + (Bewegt ? 40 : 0), 400 - f.Row * 80)).ToList() }
            : new(Phase, 0);

        public GegnerBild? Lies(Pixelbild bild, NormRect inhalt, bool mitEigenen, bool mitGegner) =>
            new(Phase, mitEigenen ? eigene : [], Phase == GegnerPhase.Kampf && mitGegner ? gegner : [], mitGegner ? Zeilen : [], null);
    }

    private static string Fenstertext(DependencyObject? wurzel) => wurzel is null ? "" : string.Join("\n", Baum(wurzel).OfType<System.Windows.Controls.TextBlock>()
        .Select(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text));

    private static int Marken(DependencyObject? wurzel, string marke) => wurzel is null ? 0 : Baum(wurzel).OfType<FrameworkElement>().Count(e => Equals(e.Tag, marke));

    private static async Task ChancenbildAsync(AppState state, AppLanguage sprache, Func<Window?> fenster, string pfad, double skala, bool aufSpiel, Func<Window, bool> pruefung, string was)
    {
        state.Language = sprache;
        await RuheAsync();
        var w = fenster();
        var art = sprache == AppLanguage.De ? "de" : "en";
        Soll(w is not null && pruefung(w), $"{was} {art}: {Fenstertext(w).ReplaceLineEndings(" | ")}");
        if (w is null) return;
        var bild = Render(w, skala);
        Schreibe(aufSpiel ? AufSpiel(bild) : bild, $"{pfad}-{art}.png");
    }

    private static async Task ChancenAsync(string ziel, string arbeit, ScreenService ocr, System.Drawing.Rectangle schirm)
    {
        int breite = Math.Min(schirm.Width, schirm.Height * 16 / 9), hoehe = breite * 9 / 16;
        var store = Daten(Path.Combine(arbeit, "chancen-daten"));
        var comp = store.Plan.Comps[2];
        LeserFigur Figur(HexPlatz p) => new(p.Bild, p.Sterne ?? 2, [], p.Row, p.Col, 0.95);
        var meine = comp.CurrentLayout(comp.IndexForRound(Runde.Parse("3-2")!)).Select(Figur).ToList();
        var fremde = store.Plan.Comps[0].CurrentLayout(1).Select(Figur).ToList();
        var leser = new Chancenleser(meine, fremde);
        using var spiel = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"spiel {breite} {hoehe}") { RedirectStandardInput = true })!;
        var state = new AppState(store, ocr, new AppSettings { Sprache = "de", CompIndex = 2, AutoBeiRunde = false, VideoAktiv = false, OverlayLeft = 24, OverlayTop = 56 },
            Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, "chancen")))
        {
            GegnerLeser = leser, StellungOrdner = Path.Combine(AppContext.BaseDirectory, "stellung-stub")
        };
        Soll(state.Prognosemodell is not null, "prognose.json liegt neben der App und lädt");
        MainWindow? haupt = null;
        try
        {
            Soll(await WarteAsync(() => GameWindow.FindBounds() is not null, 15), "Spielfenster für die Gewinnchancen gefunden");
            leser.Zeilen = Lobbyliste(96, 5, 100, 92, 94, 100, 88, 100, 96);
            spiel.StandardInput.WriteLine("2-3");
            await Task.Delay(1500);
            state.Start();
            Soll(await WarteAsync(() => state.Gewinnchance?.Lobby[0].Hp == 96, 30), $"Spielerliste 2-3 gelesen: {state.Runde?.Text}");
            Soll(state.Gewinnchance is { Top4: null, Gesamt: null }, "In 2-3 noch keine Chancen");
            foreach (var (runde, ich, level, hp) in new (string, int, int, int[])[]
                     {
                         ("2-5", 92, 5, [92, 84, 94, 93, 88, 90, 96]), ("3-1", 81, 6, [92, 76, 84, 93, 80, 90, 87]), ("3-2", 74, 6, [83, 76, 70, 93, 71, 84, 87])
                     })
            {
                spiel.StandardInput.WriteLine(runde);
                Soll(await WarteAsync(() => state.Runde?.Text == runde, 20), $"Runde {runde} gelesen: {state.Runde?.Text}");
                leser.Zeilen = Lobbyliste(ich, level, hp);
                Soll(await WarteAsync(() => state.Gewinnchance is { } p && p.Runde.Text == runde && p.Lobby[0].Hp == ich && p.Lobby.Any(z => z.Name == "Wolke" && z.Hp == hp[2]), 30),
                    $"Spielerliste {runde} im Lobbybuch");
                await Task.Delay(3000);
            }
            Soll(state.Gewinnchance is { Top4: not null, Gesamt: not null, Markiert: true } g && g.Gegner.Count == 4, $"Chancen in 3-2: Top 4 {state.Gewinnchance?.Top4}, Gegner {state.Gewinnchance?.Gegner.Count}");
            Soll(state.Prognoseverlauf.Where(p => p.Top4 is not null).Select(p => p.Runde).SequenceEqual(["3-1", "3-2"]), $"Verlauf hält 3-1 und 3-2: {string.Join(", ", state.Prognoseverlauf.Select(p => p.Runde))}");
            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
                await ChancenbildAsync(state, sprache, Coachfenster, Path.Combine(ziel, "chancen-karte"), 2, true,
                    w => Fenstertext(w) is var t && t.Contains(PrognoseTexte.Titel(sprache)) && t.Contains("Top 4") && Lobbynamen.Take(4).Count(t.Contains) >= 3 && Marken(w, PrognoseAnsicht.BalkenMarke) == 4 && ZeigtAusgaenge(t, sprache),
                    "Karte mit Balken, drei Gegnern und beiden Ausgängen");

            state.Language = AppLanguage.De;
            haupt = new MainWindow(state) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
            haupt.Show();
            state.Seite = Seite.Chancen;
            await RuheAsync();
            var gesichter = Lobbynamen.Zip(["camille", "jinx", "ahri", "graves", "olaf", "kayle", "taric", "ekko"]).ToDictionary(p => p.First, p => p.Second);
            var ansicht = Nachfahren<ChancenView>(haupt).Single();
            ansicht.Gesicht = g => gesichter.TryGetValue(g.Name, out var u) ? Zugunit(state.Store, u) : null;
            ansicht.Render();
            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
                await ChancenbildAsync(state, sprache, () => haupt, Path.Combine(ziel, "chancen-reiter-live"), 1, false,
                    w => Marken(w, PrognoseAnsicht.TabellenMarke) == 1 && Marken(w, PrognoseAnsicht.KurvenMarke) == 1 && Fenstertext(w).Contains("Kupferkessel"),
                    "Reiter mit Kurve und Lobbytabelle");

            state.Language = AppLanguage.De;
            leser.Phase = GegnerPhase.Kampf;
            Soll(await WarteAsync(() => state.Kampfchance is { Name: "Nordlicht" }, 20), $"Kampfchance gegen den erkannten Gegner: {state.Kampfchance?.Name}");
            await Task.Delay(3000);
            leser.Bewegt = true;
            Soll(await WarteAsync(() => state.Kampfchance is { Brett: true }, 20), "Kampfchance nimmt die beiden Bretter dazu");
            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
                await ChancenbildAsync(state, sprache, Coachfenster, Path.Combine(ziel, "chancen-kampf"), 2, true,
                    w => Fenstertext(w) is var t && t.Contains(sprache == AppLanguage.De ? "Kampf gegen Nordlicht:" : "Fight against Nordlicht:") && ZeigtAusgaenge(t, sprache), "Karte im Kampf");

            state.Schmal = true;
            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
                await ChancenbildAsync(state, sprache, Coachfenster, Path.Combine(ziel, "chancen-schmal"), 2, true,
                    w => Fenstertext(w) is var t && t.Contains("Top 4 ") && t.Contains("Nordlicht"), "Schmale Leiste");
            state.Schmal = false;

            state.Gewinnchancen = false;
            await RuheAsync();
            Soll(state.Gewinnchance is null && state.Kampfchance is null && state.Seite == Seite.Comps && !Fenstertext(Coachfenster()).Contains("Top 4") && Marken(Coachfenster(), PrognoseAnsicht.BalkenMarke) == 0,
                "Gewinnchancen aus: nichts wird gezeigt, der Reiter schließt");
            state.Gewinnchancen = true;
        }
        finally
        {
            haupt?.Close();
            state.Shutdown();
            spiel.StandardInput.Close();
            if (!spiel.WaitForExit(3000)) spiel.Kill();
        }
        await ChancenverlaufAsync(ziel, arbeit, store, ocr);
    }

    private static async Task ChancenverlaufAsync(string ziel, string arbeit, DataStore store, ScreenService ocr)
    {
        var ordner = Path.Combine(arbeit, "chancen-verlauf");
        DemoVerlauf(store, ordner).Beenden();
        var datei = Path.Combine(ordner, "partien.json");
        var liste = JsonNode.Parse(File.ReadAllText(datei))!.AsArray();
        string[] runden = ["3-1", "3-2", "3-3", "3-5", "3-6", "4-1", "4-2", "4-3", "4-5", "4-6", "5-1", "5-2"];
        double[] top4 = [.55, .61, .58, .63, .66, .61, .44, .47, .59, .72, .86, .93];
        foreach (var partie in liste)
            partie!["prognose"] = new JsonArray(runden.Select((r, i) => (JsonNode)new JsonObject
            {
                ["runde"] = r, ["top4"] = top4[i], ["sieg"] = top4[i] / 4, ["chance"] = .62, ["gewonnen"] = i is not (2 or 5 or 6)
            }).ToArray());
        File.WriteAllText(datei, liste.ToJsonString());
        var partien = new PartienSpeicher(ordner);
        var state = new AppState(store, ocr, new AppSettings { Sprache = "de" }, Dispatcher.CurrentDispatcher, partien) { Seite = Seite.Chancen };
        var haupt = new MainWindow(state) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
        haupt.Show();
        try
        {
            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
                await ChancenbildAsync(state, sprache, () => haupt, Path.Combine(ziel, "chancen-reiter"), 1, false,
                    w => Marken(w, PrognoseAnsicht.KurvenMarke) == 1 && Fenstertext(w).Contains(sprache == AppLanguage.De ? "Trefferquote in deinen Partien: 45 von 60" : "Called right in your matches: 45 of 60"),
                    "Reiter ohne laufende Partie");
            state.Seite = Seite.Partien;
            await RuheAsync();
            Schreibe(Render(haupt, 1), Path.Combine(ziel, "chancen-verlauf-liste.png"));
            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
            {
                state.Language = sprache;
                var fenster = new PartieFenster(state, partien.Partien[0]) { Owner = haupt };
                fenster.Show();
                await ChancenbildAsync(state, sprache, () => fenster, Path.Combine(ziel, "chancen-partie"), 1, false,
                    w => Marken(w, PrognoseAnsicht.KurvenMarke) == 1 && Fenstertext(w).Contains(sprache == AppLanguage.De ? "4-1: Niederlage, Top 4 von 61 % auf 44 %" : "4-1: loss, top 4 from 61% to 44%"),
                    "Partiedetail mit Kurve und Wendepunkten");
                fenster.Close();
            }
        }
        finally
        {
            haupt.Close();
            state.Shutdown();
        }
    }
}
