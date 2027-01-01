using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TFTPlaner.Probe;

public static partial class Program
{
    private static UnitInfo Zugunit(DataStore store, string name) => store.FindUnit(name) ?? new UnitInfo(name, name.ToLowerInvariant(), 1);

    private static Zugplan Festplan(DataStore store, AppLanguage sprache)
    {
        var comp = store.Plan.Comps[2].For(sprache);
        var runde = Runde.Parse("3-2")!;
        LeserFigur F(string unit, int row, int col, params string[] items) => new(unit, 1, items, row, col, .9);
        BankFigur B(string unit, int platz) => new(unit, 1, [], platz, .9);
        var stand = new EigenerStand(runde, [F("varus", 3, 6), F("olaf", 1, 3), F("gnar", 0, 2, "da_guinsoosrageblade", "da_krakensfury"), F("gragas", 0, 4)],
            [B("kennen", 3), B("lillia", 5), B("camille", 7)], true);
        var rat = new VerlaufRat("SPAREN", comp.Quelle ?? comp.Name, false, null, 50, 0, 0, 0, [new VerlaufKarte(0, "olaf", 1, "", false), new VerlaufKarte(1, "taric", 1, "", false)],
            false, [], null!, [], new EngineZiel("", 0, 0), false, 0);
        var lage = new EngineLage(6, 8, 50, 74, 0, new Dictionary<string, double>(), new Dictionary<string, int>(), new Dictionary<string, int>(), new Dictionary<string, int>(), [], [], null, runde,
            ["olaf", "taric", "ekko", "kayle", "graves"], Bestand.Kopien(stand));
        var plan = ZugPlaner.Baue(new ZugFrage(rat, lage, comp, 2, comp.IndexForRound(runde), stand, [], null, null), store);
        var whisper = store.Items.Alle.FirstOrDefault(i => i.Name == "Last Whisper")?.Bild ?? "da_lastwhisper";
        Soll(plan.Kaeufe.Count == 2 && plan.Stellen.Count == 3 && plan.Stellen.Count(s => s.VonFeld is not null) == 1 && plan.Verkaeufe.Count == 2 && plan.NachVerkauf == 50 && plan.Gold.Art == GoldArt.Sparen,
            $"Planer nennt Kauf, Platz, Verkauf und Sparen: {plan.Kaeufe.Count} {plan.Stellen.Count} {plan.Verkaeufe.Count} {plan.Gold}");
        return plan with { Bau = new ZugBau(new ItemInfo("Last Whisper", whisper), ["da_component_recurvebow", "da_component_sparringgloves"], Zugunit(store, "Gnar"), 0, 2) };
    }

    private static Zugplan Gargoyleplan(DataStore store, AppLanguage sprache)
    {
        var comp = store.Plan.Comps[2].For(sprache);
        var runde = Runde.Parse("3-2")!;
        LeserFigur F(string unit, int row, int col, params string[] items) => new(unit, 2, items, row, col, .9);
        var stand = new EigenerStand(runde, [F("varus", 3, 6), F("olaf", 0, 3), F("gnar", 1, 2, "da_gargoylestoneplate"), F("gragas", 0, 4), F("taric", 0, 2), F("kennen", 3, 1)], [], true);
        var rat = new VerlaufRat("SPAREN", comp.Quelle ?? comp.Name, false, null, 50, 0, 0, 0, [], false, [], null!, [], new EngineZiel("", 0, 0), false, 0);
        var lage = new EngineLage(6, 8, 50, 74, 0, new Dictionary<string, double>(), new Dictionary<string, int>(), new Dictionary<string, int>(), new Dictionary<string, int>(), [], [], null, runde,
            [null, null, null, null, null], Bestand.Kopien(stand));
        var plan = ZugPlaner.Baue(new ZugFrage(rat, lage, comp, 2, comp.IndexForRound(runde), stand, [], null, null), store);
        Soll(plan.Stellen.Count == ZugPlaner.Umzuege && plan.Stellen[0] is { Unit.Bild: "gnar", Row: 0 } && plan.Stellen.Skip(1).All(s => s.Row > 0),
            $"Gargoyle nach vorn, die anderen dahinter: {string.Join(", ", plan.Stellen.Select(s => $"{s.Unit.Bild} {s.Row}/{s.Col}"))}");
        var ziel = comp.Items[0].Items.First(i => store.Items.Rezept(i.Bild) is { Count: 2 });
        var teile = store.Items.Rezept(ziel.Bild)!;
        return plan with { Halten = new ZugHalten(ziel, teile[0], teile[1], comp.Items[0].Unit), Naechste = Lang.T("Shen suchen, er ersetzt Gragas hinter Gnar.", "Look for Shen, he replaces Gragas behind Gnar.", sprache) };
    }

    private static List<EngineRichtung> Festrichtungen(DataStore store, AppLanguage sprache) =>
        new[] { (2, .41), (0, .24), (1, .15) }.Select(x => (x.Item1, x.Item2, Comp: store.Plan.Comps[x.Item1].For(sprache)))
            .Select(x => new EngineRichtung(x.Item1, x.Comp.Items[0].Unit, x.Comp.Name, x.Item2, false)).ToList();

    private static Szene Zugszene(DataStore store) => Mitte(store) with
    {
        Gold = 50, Bank = new() { [3] = "kennen", [5] = "lillia", [7] = "camille" }, Ohne = ["taric", "camille"]
    };

    private static ZugLage Festlage(DataStore store, bool kampf = false, bool augment = false)
    {
        var chance = new Prognose(Runde.Parse("3-2")!, false, true,
            [new PrognoseGegner(1, "Kupferkessel", 0.34), new PrognoseGegner(0, "Nordlicht", 0.44), new PrognoseGegner(3, "Ahorn", 0.58)],
            0.45, 6, 0.49, 0.13, 4.6, 0.58, 0.42, 0, [], []);
        var wahl = new AugmentUrteil(new AugmentKarte(new AugmentInfo("probe", "Dummify", 2, [], "kampf", null, null, [], null, false, new ZweiText("", "")), 0.5), 2, "A", null, null);
        var gesichter = new Dictionary<string, string> { ["Kupferkessel"] = "Camille", ["Nordlicht"] = "Jinx", ["Ahorn"] = "Ahri" };
        return new ZugLage(chance, kampf ? new PrognoseKampf(Runde.Parse("3-2")!, 2, "Wolke", 0.34, true) : null, augment ? [wahl] : null,
            g => gesichter.TryGetValue(g.Name, out var n) ? Zugunit(store, n) : null);
    }

    private static RenderTargetBitmap Zeichne(FrameworkElement e, double breite, double skala)
    {
        var groesse = new System.Windows.Size(breite, double.PositiveInfinity);
        e.Measure(groesse);
        double hoehe = Math.Max(1, e.DesiredSize.Height);
        e.Arrange(new Rect(0, 0, breite, hoehe));
        e.UpdateLayout();
        var b = new RenderTargetBitmap((int)Math.Ceiling(breite * skala), (int)Math.Ceiling(hoehe * skala), 96 * skala, 96 * skala, PixelFormats.Pbgra32);
        b.Render(e);
        return b;
    }

    private static string Zugtext(FrameworkElement e) => string.Join("\n", Baum(e).OfType<TextBlock>()
        .Select(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text));

    private static Border Wegtafel(AppState state, GoldenerWeg weg, OverlayStil stil, double breite, bool senkrecht) => new()
    {
        Width = breite, Background = stil.Grund(), CornerRadius = new CornerRadius(11), Child = WegKarte.Karte(state, weg, 1, stil, senkrecht, Festrichtungen(state.Store, state.Language))
    };

    private static async Task ZugbilderAsync(string ziel, string arbeit, ScreenService ocr)
    {
        var store = Daten(Path.Combine(arbeit, "zug-daten"));
        var state = new AppState(store, ocr, new AppSettings { Sprache = "de", CompIndex = 2, AutoBeiRunde = false, VideoAktiv = false },
            Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, "zug")));
        try
        {
            state.CoachStil = CoachStil.Engine;
            var zielfelder = state.Comp.CurrentLayout(state.Comp.Phasen.Count - 1);
            Soll(state.Brettansicht is { Warten: not null } vorher && vorher.Stellen.Count == zielfelder.Count && zielfelder.Count >= 7, $"Vor dem Spiel zeigt die Engine das fertige Board: {state.Brettansicht?.Stellen.Count} Units");
            Zielbild("zielbrett-engine.png");
            state.CoachStil = CoachStil.Normal;
            Soll(state.Brettansicht is null, "Normal ohne Board-Felder zeigt nichts");
            state.BoardAktiv = true;
            Soll(state.Brettansicht?.Stellen.Count == state.CurrentBoardLayout.Count, "Normal nutzt dieselben Marken");
            Zielbild("zielbrett-normal.png");
            state.BoardAktiv = false;

            void Zielbild(string datei)
            {
                var flaeche = new System.Windows.Controls.Canvas { Width = 1440, Height = 810, Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(64, 92, 97)) };
                ZugBrett.Zeichne(flaeche, state, state.Brettansicht!, BoardTrapez.Standard(), NormRect.Full, new System.Windows.Size(1440, 810));
                Soll(flaeche.Children.OfType<System.Windows.Shapes.Polygon>().Count() == state.Brettansicht!.Stellen.Count, $"{datei}: jedes Feld gezeichnet");
                Schreibe(Zeichne(flaeche, 1440, 1), Path.Combine(ziel, datei));
            }

            foreach (var (sprache, deckkraft, art, gold) in new[] { (AppLanguage.De, 0.95, "hell-de", "Sparen"), (AppLanguage.En, 0.95, "hell-en", "Save"), (AppLanguage.En, 0.3, "dunkel-en", "Save") })
            {
                state.Language = sprache;
                await RuheAsync();
                var stil = new OverlayStil(deckkraft);
                var plan = Festplan(store, sprache);
                Func<BitmapSource, RenderTargetBitmap> grund = deckkraft < 0.6 ? AufDunkel : AufSpiel;
                foreach (var (name, lage) in new[] { ("karte", Festlage(store)), ("kampf", Festlage(store, kampf: true)), ("augment", Festlage(store, augment: true)) })
                {
                    double breite = ZugKarte.Breite(lage, 1);
                    var karte = ZugKarte.Karte(state, plan, lage, breite, 1, stil);
                    var bild = Zeichne(karte, breite, 2);
                    var text = Zugtext(karte);
                    Soll(text.Contains(gold) && text.Contains("Olaf") && text.Contains(name == "kampf" ? "Wolke" : "Top 4"), $"Zugkarte {name} {art}: {text.ReplaceLineEndings(" | ")}");
                    Schreibe(grund(bild), Path.Combine(ziel, $"zug-{name}-{art}.png"));
                }
                foreach (var (name, breite, senkrecht) in new[] { ("weg", 640.0, false), ("weg-schmal", 300.0, true) })
                {
                    var tafel = Wegtafel(state, plan.Weg, stil, breite, senkrecht);
                    var bild = Zeichne(tafel, breite, 2);
                    var wege = Baum(tafel).OfType<System.Windows.Controls.Button>().ToList();
                    Soll(wege.Count == 3, $"Weg {name} {art}: drei Richtungen zum Anklicken, {wege.Count} gefunden");
                    Soll(Zugtext(tafel).Contains($"{plan.Weg.Da}/{plan.Weg.Von}") && Zugtext(tafel).Contains("3-2"), $"Weg {name} {art} zeigt Stand und Runde");
                    Schreibe(grund(bild), Path.Combine(ziel, $"zug-{name}-{art}.png"));
                }
            }

            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
            {
                state.Language = sprache;
                await RuheAsync();
                var plan = Gargoyleplan(store, sprache);
                var lage = Festlage(store);
                double breite = ZugKarte.Breite(lage, 1);
                var karte = ZugKarte.Karte(state, plan, lage, breite, 1, new OverlayStil(0.95));
                var bild = Zeichne(karte, breite, 2);
                var text = Zugtext(karte);
                Soll(text.Contains(sprache == AppLanguage.De ? "Aufheben" : "Hold") && text.Contains(plan.Naechste!), $"Gargoyle, Aufheben und nächste Runde: {text.ReplaceLineEndings(" | ")}");
                Schreibe(AufSpiel(bild), Path.Combine(ziel, $"zug-gargoyle-{(sprache == AppLanguage.De ? "de" : "en")}.png"));
            }

            state.Language = AppLanguage.De;
            await RuheAsync();
            foreach (var (name, namen) in new[] { ("wenig", new[] { "Kennen", "Lillia", "Kennen", "Gragas" }), ("viel", new[] { "Kennen", "Lillia", "Gnar", "Gragas", "Taric", "Olaf", "Varus", "Camille" }) })
            {
                var plan = Festplan(store, AppLanguage.De) with { Verkaeufe = namen.Select((n, i) => new ZugVerkauf(Zugunit(store, n), i, 1)).ToList() };
                double breite = ZugKarte.Breite(Festlage(store), 1);
                var karte = ZugKarte.Karte(state, plan, Festlage(store), breite, 1, new OverlayStil(0.95));
                var bild = Zeichne(karte, breite, 2);
                Soll(name == "viel" || Zugtext(karte).Contains("Kennen 2×"), $"Verkaufszeile {name}: {Zugtext(karte).ReplaceLineEndings(" | ")}");
                Schreibe(AufSpiel(bild), Path.Combine(ziel, $"zug-verkauf-{name}.png"));
            }
            state.Schmal = true;
            await RuheAsync();
            var leiste = ZugKarte.Karte(state, Festplan(store, AppLanguage.De), Festlage(store), 520, 1, new OverlayStil(0.95));
            Schreibe(AufSpiel(Zeichne(leiste, 520, 2)), Path.Combine(ziel, "zug-schmal.png"));
            state.Schmal = false;

            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
            {
                state.Language = sprache;
                await RuheAsync();
                var stil = new OverlayStil(0.95);
                var plan = Festplan(store, sprache);
                var brett = new Canvas { Width = 1920, Height = 1080 };
                ZugBrett.Zeichne(brett, state, plan, BoardTrapez.Standard(), NormRect.Full, new System.Windows.Size(1920, 1080));
                brett.Measure(new System.Windows.Size(1920, 1080));
                brett.Arrange(new Rect(0, 0, 1920, 1080));
                brett.UpdateLayout();
                var ebene = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
                ebene.Render(brett);
                var lage = Festlage(store);
                double breite = ZugKarte.Breite(lage, 1);
                var karte = Zeichne(ZugKarte.Karte(state, plan, lage, breite, 1, stil), breite, 1);
                var weg = Zeichne(Wegtafel(state, plan.Weg, stil, 520, false), 520, 1);
                using var spiel = Zeichner.Zeichne(store, Zugszene(store), 1920, 1080);
                var v = new DrawingVisual();
                using (var dc = v.RenderOpen())
                {
                    dc.DrawImage(AlsWpf(spiel), new Rect(0, 0, 1920, 1080));
                    dc.DrawImage(ebene, new Rect(0, 0, 1920, 1080));
                    dc.DrawImage(karte, new Rect(70, 60, karte.PixelWidth, karte.PixelHeight));
                    dc.DrawImage(weg, new Rect(1170, 60, weg.PixelWidth, weg.PixelHeight));
                }
                var fertig = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
                fertig.Render(v);
                Schreibe(fertig, Path.Combine(ziel, $"zug-in-game-{(sprache == AppLanguage.De ? "de" : "en")}.jpg"));
                Soll(brett.Children.OfType<FrameworkElement>().Count(e => Equals(e.Tag, ZugBrett.Marke)) > 10, "Brett zeigt Stellen, Verkäufe, Bau, Käufe und Gold");
            }
        }
        finally
        {
            state.Shutdown();
        }
    }
}
