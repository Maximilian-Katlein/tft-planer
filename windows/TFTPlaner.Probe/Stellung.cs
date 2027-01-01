using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TFTPlaner.Probe;

public static partial class Program
{
    private sealed class Probeleser(IReadOnlyList<LeserFigur> eigene, IReadOnlyList<LeserFigur> gegner) : IGegnerLeser
    {
        private static readonly ListenZeile[] Liste =
            [new("Nordlicht", 92, true, false), new("Kupfer", 81, true, false), new("Wolke", 66, true, false), new("Ahorn", 58, false, false), new("Du", 74, false, true)];

        public volatile GegnerPhase Phase = GegnerPhase.Kampf;
        public volatile IReadOnlyList<LeserFigur> Eigene = eigene;
        public volatile bool Bewegt;

        public string? Name(Pixelbild bild, NormRect inhalt, IReadOnlyList<ListenZeile> liste) => "Nordlicht";

        public GegnerBlick Blick(Pixelbild bild, NormRect inhalt) => Phase == GegnerPhase.Kampf
            ? new(Phase, gegner.Count, Start: true) { Rote = gegner.Select(f => new BildPunkt(500 + f.Col * 120 + (Bewegt ? 40 : 0), 400 - f.Row * 80)).ToList() }
            : new(Phase, 0);

        public GegnerBild? Lies(Pixelbild bild, NormRect inhalt, bool eigene, bool mitGegner)
        {
            bool kampf = Phase == GegnerPhase.Kampf;
            return new(Phase, eigene ? Eigene : [], kampf && mitGegner ? gegner : [], mitGegner ? Liste : [], null);
        }
    }

    private static async Task StellungAsync(string ziel, string arbeit, ScreenService ocr, System.Drawing.Rectangle schirm)
    {
        int breite = Math.Min(schirm.Width, schirm.Height * 16 / 9), hoehe = breite * 9 / 16;
        var store = Daten(Path.Combine(arbeit, "stellung-daten"));
        var comp = store.Plan.Comps[2];
        var layout = comp.CurrentLayout(comp.IndexForRound(Runde.Parse("3-2")!)).Where(p => (p.Row, p.Col) != (3, 0)).ToList();
        LeserFigur Figur(HexPlatz p) => new(p.Bild, p.Sterne ?? 2, [], p.Row, p.Col, 0.95);
        var fremde = store.Plan.Comps[0].CurrentLayout(1).Select(Figur).Select(f => f.Row >= 2 ? f with { Items = ["da_guinsoosrageblade", "da_deathblade"] } : f with { Items = ["da_warmogsarmor"] }).ToList();
        var leser = new Probeleser(layout.Select(Figur).ToList(), fremde);
        using var spiel = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"spiel {breite} {hoehe}") { RedirectStandardInput = true })!;
        var state = new AppState(store, ocr, new AppSettings { Sprache = "de", CompIndex = 2, AutoBeiRunde = false, VideoAktiv = false, OverlayLeft = 24, OverlayTop = 56 },
            Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, "stellung")))
        {
            GegnerLeser = leser, StellungOrdner = Path.Combine(AppContext.BaseDirectory, "stellung-stub")
        };
        try
        {
            Soll(await WarteAsync(() => GameWindow.FindBounds() is not null, 15), "Spielfenster für die Aufstellung gefunden");
            await Task.Delay(1500);
            state.Start();
            Soll(await WarteAsync(() => state.Runde?.Text == "3-2", 20), "Runde 3-2 für die Aufstellung gelesen");
            int kaempfe = 0;
            bool gelesen = false;
            while (!gelesen && kaempfe++ < 6)
            {
                leser.Bewegt = false;
                leser.Phase = GegnerPhase.Kampf;
                await Task.Delay(3500);
                leser.Bewegt = true;
                await Task.Delay(3000);
                leser.Phase = GegnerPhase.Planung;
                gelesen = await WarteAsync(() => state.StellungKarte is not null, 15);
            }
            Soll(gelesen, $"Gegnerkarte erscheint in der Planung, Kämpfe: {Math.Min(kaempfe, 6)}");
            var karte = state.StellungKarte;
            Soll(karte?.Rivalen.Count == 3 && karte.Rivalen[0] is { Name: "Nordlicht", Bekannt: true, Traeger: not null } && karte.Rivalen[0].Aus?.Text == "3-2" && karte.Rivalen[0].Units.Count == fremde.Count,
                $"Gemerktes Gegnerbrett auf der Karte: {string.Join(", ", karte?.Rivalen.Select(r => $"{r.Name} {r.Units.Count} {r.Aus?.Text}") ?? [])}");
            Soll(state.StellungRat is null && !state.RechnerOffen, "Simulierte Züge sind ab Werk aus, der Rechner bleibt zu");
            await StellungsbilderAsync(ziel, state, "karte", breite, hoehe, 0, "Mögliche nächste Gegner", "Possible next opponents");

            state.StellungAktiv = true;
            Soll(await WarteAsync(() => state.StellungRat?.Pfeile.Count == 2, 40),
                $"Rechner in WebView2 liefert zwei Züge: {state.StellungRat?.Pfeile.Count.ToString() ?? "kein Rat"}, {state.StellungGestoert?.ToString() ?? "nicht gestört"}, {state.Status}");
            var rat = state.StellungRat;
            Soll(rat is { GegenFeld: false }, "Gerechnet wird gegen das gemerkte Brett");
            await StellungsbilderAsync(ziel, state, "zuege", breite, hoehe, 4, "Simulierte Züge, Experiment", "Simulated moves, experiment");

            if (rat is { Pfeile.Count: > 0 })
            {
                leser.Eigene = StellungZuege.Ziel(leser.Eigene, rat.Pfeile);
                Soll(await WarteAsync(() => state.StellungRat is { Passt: true }, 15), "Nach den Zügen verschwinden die Pfeile");
                await Task.Delay(3000);
                await StellungsbilderAsync(ziel, state, "passt", breite, hoehe, 0, "Mögliche nächste Gegner", "Possible next opponents");
            }

            state.StellungAktiv = false;
            await RuheAsync();
            Soll(state.StellungRat is null && !state.RechnerOffen, "Simulierte Züge aus: kein Rat und kein Rechner");
            state.GegnerMerken = false;
            await RuheAsync();
            Soll(state.StellungKarte is null, "Gegnerbretter merken aus: keine Karte");
        }
        finally
        {
            state.Shutdown();
            spiel.StandardInput.Close();
            if (!spiel.WaitForExit(3000)) spiel.Kill();
        }
    }

    private static async Task StellungsbilderAsync(string ziel, AppState state, string name, int breite, int hoehe, int striche, string deutsch, string englisch)
    {
        foreach (var (sprache, art, erwartet) in new[] { (AppLanguage.De, "de", deutsch), (AppLanguage.En, "en", englisch) })
        {
            state.Language = sprache;
            await RuheAsync();
            var tafel = System.Windows.Application.Current.Windows.OfType<BoardOverlayWindow>().LastOrDefault(w => w.IsVisible);
            int gezeichnet = tafel is null ? 0 : Baum(tafel).OfType<System.Windows.Shapes.Path>().Count(p => Equals(p.Tag, BoardOverlayWindow.PfeilMarke));
            Soll(gezeichnet == striche, $"Board-Overlay {name} {art}: {gezeichnet} Pfeilstriche, erwartet {striche}");
            var fenster = Coachfenster();
            var texte = fenster is null ? "" : string.Join("\n", Baum(fenster).OfType<System.Windows.Controls.TextBlock>()
                .Select(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text));
            Soll(texte.Contains(erwartet) && texte.Contains("Nordlicht") && !texte.Contains(" %"), $"Karte {name} {art} zeigt «{erwartet}» und den Gegner, keine Gewinnchance");
            Soll(fenster is not null && Baum(fenster).OfType<System.Windows.Controls.Canvas>().Count(c => Equals(c.Tag, Anweisung.BrettMarke)) == 1, $"Karte {name} {art} zeichnet ein Gegnerbrett");
            if (fenster is not null) Schreibe(AufSpiel(Render(fenster, 2)), Path.Combine(ziel, $"stellung-{name}-karte-{art}.png"));
            if (tafel is null) continue;
            using var bild = Zeichner.Zeichne(state.Store, Mitte(state.Store), breite, hoehe);
            var unten = AlsWpf(bild);
            var oben = Render(tafel, 1);
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.DrawImage(unten, new Rect(0, 0, breite, hoehe));
                dc.DrawImage(oben, new Rect(0, 0, oben.PixelWidth, oben.PixelHeight));
            }
            var fertig = new RenderTargetBitmap(breite, hoehe, 96, 96, PixelFormats.Pbgra32);
            fertig.Render(v);
            Schreibe(fertig, Path.Combine(ziel, $"stellung-{name}-brett-{art}.png"));
        }
        state.Language = AppLanguage.De;
        await RuheAsync();
    }
}
