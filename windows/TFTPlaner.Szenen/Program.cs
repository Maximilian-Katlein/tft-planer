using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TFTPlaner.Szenen;

// Draws the real overlay windows over real match pictures. Nothing is shown on screen and no coach is called.
// Usage: dotnet run --project windows/TFTPlaner.Szenen -- docs/ingame
public sealed record TraegerDaten(string? Unit, string[] Items, int Unbekannt = 0);
public sealed record VerkaufDaten(int Platz, string Unit, string Grund);
public sealed record RatDaten(string Aktion, string Schritt, string[] Ablauf, string Empfehlung, string[] Kaufen, string[] Fehlt, VerkaufDaten[]? Verkaufen = null, PlatzDaten[]? Aufstellung = null);
public sealed record PlatzDaten(string Name, int Row, int Col, string Rolle, int Sterne = 1);
public sealed record SzenenDaten(string Bild, string Runde, string Comp, int? Level, int? Gold, int Hp, int Serie, string[] Shop, string[] Gekauft,
    TraegerDaten[] Traeger, string[] Lager, RatDaten? Rat, string[]? Augments, bool Hexfelder = true, string? PlanRunde = null);
public sealed record Datei(int Breite, int Hoehe, double Skala, double[] Coach, double[] Plan, BoardTrapez Board, SzenenDaten[] Szenen);

public static class Program
{
    private const BindingFlags Alle = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [STAThread]
    public static int Main(string[] args)
    {
        var ordner = Path.GetFullPath(args.ElementAtOrDefault(0) ?? "docs/ingame");
        var arbeit = Directory.CreateTempSubdirectory("tft-szenen-").FullName;
        AppSettings.SettingsPath = Path.Combine(arbeit, "settings.json");
        CliHelper.NurOrdner = arbeit;
        _ = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown, Resources = new ResourceDictionary { Source = new Uri("/TFT-Planer;component/Stil.xaml", UriKind.Relative) } };
        var datei = JsonSerializer.Deserialize<Datei>(File.ReadAllText(Path.Combine(ordner, "scenes.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        foreach (var teil in new[] { "overlay", "layers" }) Directory.CreateDirectory(Path.Combine(ordner, teil));
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), arbeit);
        foreach (var s in datei.Szenen) Zeichne(ordner, arbeit, store, datei, s);
        return 0;
    }

    private static void Setze(object ziel, string name, object? wert)
    {
        var t = ziel.GetType();
        if (t.GetProperty(name, Alle) is { } p) p.SetValue(ziel, wert);
        else (t.GetField(name, Alle) ?? throw new MissingFieldException(t.Name, name)).SetValue(ziel, wert);
    }

    private static object Feld(object ziel, string name) => (ziel.GetType().GetField(name, Alle) ?? throw new MissingFieldException(name)).GetValue(ziel)!;

    private static void Zeichne(string ordner, string arbeit, DataStore store, Datei d, SzenenDaten s)
    {
        var comps = store.Plan.Comps;
        int nr = comps.FindIndex(c => c.For(AppLanguage.En).Name == s.Comp);
        if (nr < 0) throw new InvalidOperationException($"Unknown comp {s.Comp}");
        string Item(string name) => store.Items.Alle.FirstOrDefault(i => i.Name == name)?.Bild ?? throw new InvalidOperationException($"Unknown item {name}");
        string Unit(string name) => store.FindUnit(name)?.Bild ?? store.Strategie.Units.FirstOrDefault(u => u.Value.Name == name).Key ?? throw new InvalidOperationException($"Unknown unit {name}");
        var runde = Runde.Parse(s.Runde)!;
        var settings = new AppSettings
        {
            Sprache = "en", CompIndex = nr, BoardAktiv = true, BoardManuell = true, BoardTrapez = d.Board, SchriftNeu = true, Skala = d.Skala, Deckkraft = 1,
            OverlayLeft = d.Coach[0], OverlayTop = d.Coach[1], OverlayWidth = d.Coach[2], PlanLeft = d.Plan[0], PlanTop = d.Plan[1], PlanWidth = d.Plan[2], PlanHeight = 203
        };
        var state = new AppState(store, new ScreenService(), settings, Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, s.Bild)));
        state.PhaseIndex = state.Comp.IndexForRound(Runde.Parse(s.PlanRunde ?? s.Runde)!);
        Setze(state, "Runde", runde);
        Setze(state, "OcrStand", new HudStand(s.Level, s.Gold, []).WithShop([], store) with { ShopAlle = s.Shop.Select(Unit).ToList() });
        if (s.Serie != 0) Setze(state, "Serie", new Serie(s.Serie > 0 ? Flamme.Sieg : Flamme.Niederlage, Math.Abs(s.Serie)));
        var einkauf = Feld(state, "_einkauf");
        ((HashSet<string>)Feld(einkauf, "_gekauft")).UnionWith(s.Gekauft.Select(Unit));
        ((Einkauf)einkauf).Gesehen.UnionWith(s.Gekauft.Concat(s.Shop).Select(Unit));
        var speicher = Feld(state, "_gedaechtnis");
        Setze(speicher, "Lage", new ItemLage(s.Traeger.Select((t, i) => new Traeger(t.Unit is { } u ? Unit(u) : null, t.Unit is not null, t.Items.Select(Item).ToList(), t.Unbekannt, 100 + 100 * i, 400)).ToList(), s.Lager.Select(Item).ToList()));
        Setze(speicher, "_gelesen", true);

        if (s.Augments is { } namen)
        {
            state.PruefeStart();
            var karten = namen.Select((n, i) => new AugmentKarte(store.Strategie.Augments.FirstOrDefault(a => a.Name == n) ?? throw new InvalidOperationException($"Unknown augment {n}"), 0.27 + 0.23 * i)).ToList();
            state.MerkeAugments(runde, karten);
            foreach (var u in state.AugmentWahl) Console.WriteLine($"  {u.Karte.Info.Name}: {u.Punkte:0.0} {u.Rang}");
        }
        if (s.Rat is { } r)
        {
            var rat = new LiveRat(LiveAktionExtensions.Parse(r.Aktion), s.Runde, s.Level, s.Gold, s.Hp, [.. r.Kaufen], r.Empfehlung, null, null, (r.Aufstellung ?? []).Select(h => new HexPlatz(h.Name, Unit(h.Name), 0, h.Row, h.Col, h.Rolle, h.Sterne)).ToList(), new PivotHinweis(false, null, ""), null, null)
            {
                Schritt = r.Schritt, Ablauf = r.Ablauf, Fehlt = r.Fehlt, GekauftVorher = s.Gekauft.Select(Unit).ToHashSet(), ShopVorher = s.Shop.Select(Unit).ToHashSet()
            };
            var gelesen = Bildsprache.Lies(r.Ablauf, store).Count;
            if (gelesen != r.Ablauf.Length) throw new InvalidOperationException($"{s.Bild}: only {gelesen} of {r.Ablauf.Length} steps readable");
            Setze(state, "Rat", rat);
            if (r.Verkaufen is { Length: > 0 } v)
            {
                Setze(state, "_verkauf", v.Select(x => new Verkauf(x.Platz, x.Unit, x.Grund)).ToList());
                Setze(state, "_verkaufSichtbar", v.Select(x => x.Platz).ToHashSet());
            }
        }

        BitmapSource bild = new BitmapImage(new Uri(Path.Combine(ordner, "clean", s.Bild + ".jpg")));
        var flaeche = new Rect(0, 0, d.Breite, d.Hoehe);
        var schichten = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(schichten, BitmapScalingMode.HighQuality);
        using (var dc = schichten.RenderOpen())
        {
            if (s.Hexfelder) dc.DrawImage(Brett(state, d), flaeche);
            foreach (var (teil, ort) in new[] { (OverlayTeil.Plan, d.Plan), (OverlayTeil.Coach, d.Coach) })
            {
                var w = new OverlayWindow(state, teil) { Width = ort[2] };
                w.RenderState();
                var k = Bild(w, ort[2], w.Height, 1);
                dc.DrawImage(k, new Rect(ort[0], ort[1], ort[2], w.Height));
                w.Close();
            }
        }
        var ebene = new RenderTargetBitmap(d.Breite, d.Hoehe, 96, 96, PixelFormats.Pbgra32);
        ebene.Render(schichten);
        Schreibe(ebene, Path.Combine(ordner, "layers", s.Bild + ".png"));

        var ganz = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(ganz, BitmapScalingMode.HighQuality);
        using (var dc = ganz.RenderOpen())
        {
            dc.DrawImage(bild, flaeche);
            dc.DrawImage(ebene, flaeche);
        }
        var fertig = new RenderTargetBitmap(d.Breite, d.Hoehe, 96, 96, PixelFormats.Pbgra32);
        fertig.Render(ganz);
        Schreibe(fertig, Path.Combine(ordner, "overlay", s.Bild + ".jpg"));
        Console.WriteLine($"{s.Bild}: ok");
    }

    private static BitmapSource Brett(AppState state, Datei d)
    {
        var w = new BoardOverlayWindow(state) { Width = d.Breite, Height = d.Hoehe };
        w.RenderBoard();
        var b = Bild(w, d.Breite, d.Hoehe, 1);
        w.Close();
        return b;
    }

    private static RenderTargetBitmap Bild(Window w, double breite, double hoehe, double skala)
    {
        var inhalt = (FrameworkElement)w.Content;
        inhalt.Measure(new System.Windows.Size(breite, hoehe));
        inhalt.Arrange(new Rect(0, 0, breite, hoehe));
        inhalt.UpdateLayout();
        var b = new RenderTargetBitmap((int)Math.Ceiling(breite * skala), (int)Math.Ceiling(hoehe * skala), 96 * skala, 96 * skala, PixelFormats.Pbgra32);
        b.Render(inhalt);
        return b;
    }

    private static void Schreibe(BitmapSource bild, string pfad)
    {
        BitmapEncoder enc = pfad.EndsWith(".png", StringComparison.Ordinal) ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 90 };
        enc.Frames.Add(BitmapFrame.Create(bild));
        using var f = File.Create(pfad);
        enc.Save(f);
    }
}
