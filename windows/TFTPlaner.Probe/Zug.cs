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
        var comp = store.Plan.Comps[2];
        var whisper = store.Items.Alle.FirstOrDefault(i => i.Name == "Last Whisper")?.Bild ?? "da_lastwhisper";
        UnitInfo U(string name) => Zugunit(store, name);
        WegSchritt Schritt(string runde, int level, GoldArt art, WegStand stand, int ab, int anzahl, int da)
        {
            var layout = comp.CurrentLayout(comp.IndexForRound(Runde.Parse(runde)!));
            var units = layout.Skip(ab).Take(anzahl).Select((h, i) => new WegUnit(store.UnitOderStart(h.Bild) ?? U(h.Bild), h.Sterne ?? 2, i < da)).ToList();
            return new WegSchritt(runde, level, art, units, stand);
        }
        var weg = new GoldenerWeg(2, comp.For(sprache).Name, U("Draven"),
        [
            Schritt("2-1", 4, GoldArt.Sparen, WegStand.Fertig, 0, 2, 2),
            Schritt("2-5", 5, GoldArt.Level, WegStand.Fertig, 2, 1, 1),
            Schritt("3-2", 6, GoldArt.Sparen, WegStand.Jetzt, 0, 6, 4),
            Schritt("4-1", 7, GoldArt.LevelRollen, WegStand.Kommt, 3, 2, 0),
            Schritt("4-5", 8, GoldArt.Rollen, WegStand.Kommt, 5, 2, 0)
        ], 6, 8, false);
        return new Zugplan(Runde.Parse("3-2")!,
            [new ZugKauf(U("Olaf"), [0], 1, true), new ZugKauf(U("Taric"), [1], 1, true)],
            [new ZugStellen(U("Olaf"), 0, 3, null, true, null), new ZugStellen(U("Taric"), 1, 3, null, true, null), new ZugStellen(U("Braum"), 0, 1, 7, false, U("Ekko"))],
            [new ZugVerkauf(U("Kennen"), 3), new ZugVerkauf(U("Lillia"), 5)],
            new ZugBau(new ItemInfo("Last Whisper", whisper), ["da_component_recurvebow", "da_component_sparringgloves"], U("Gnar"), 3, 4),
            new ZugGold(GoldArt.Sparen, 50), weg);
    }

    private static Szene Zugszene(DataStore store) => Mitte(store) with { Bank = new() { [3] = "kennen", [5] = "lillia", [7] = "braum" } };

    private static ZugLage Festlage(DataStore store, bool kampf = false, bool augment = false)
    {
        var chance = new Prognose(Runde.Parse("3-2")!, false, true,
            [new PrognoseGegner(1, "Kupferkessel", 0.34), new PrognoseGegner(0, "Nordlicht", 0.44), new PrognoseGegner(3, "Ahorn", 0.58)],
            0.45, 6, 0.49, 0.13, 4.6, 0.58, 0.42, 0, [], []);
        var wahl = new AugmentUrteil(new AugmentKarte(new AugmentInfo("probe", "Dummify", 2, [], "kampf", null, null, [], null, false, new ZweiText("", "")), 0.5), 2, "A", null, null);
        var gesichter = new Dictionary<string, string> { ["Kupferkessel"] = "Camille", ["Nordlicht"] = "Draven", ["Ahorn"] = "Ahri" };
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
        Width = breite, Background = stil.Grund(), CornerRadius = new CornerRadius(11), Child = WegKarte.Karte(state, weg, 1, stil, senkrecht)
    };

    private static async Task ZugbilderAsync(string ziel, string arbeit, ScreenService ocr)
    {
        var store = Daten(Path.Combine(arbeit, "zug-daten"));
        var state = new AppState(store, ocr, new AppSettings { Sprache = "de", CompIndex = 2, AutoBeiRunde = false, VideoAktiv = false },
            Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, "zug")));
        try
        {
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
                    Soll(Zugtext(tafel).Contains("6/8") && Zugtext(tafel).Contains("3-2"), $"Weg {name} {art} zeigt Stand und Runde");
                    Schreibe(grund(bild), Path.Combine(ziel, $"zug-{name}-{art}.png"));
                }
            }

            state.Language = AppLanguage.De;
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
                    dc.DrawImage(karte, new Rect(28, 60, karte.PixelWidth, karte.PixelHeight));
                    dc.DrawImage(weg, new Rect(1372, 60, weg.PixelWidth, weg.PixelHeight));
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
