using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TFTPlaner.Probe;

public static partial class Program
{
    private sealed record Enginelage(string Runde, string Comp, int Level, int Gold, int Hp, string Xp, int Serie, string[] Shop);

    private const string Draven = "set-19-draven-kaisa", Qiyana = "set-19-samira-qiyana";
    private static readonly string[] Laden = ["Olaf", "Taric", "Ekko", "Kayle", "Graves"];
    private static readonly string[] Wechselladen = ["Qiyana", "Samira", "Qiyana", "Samira", "Akali"];

    private static readonly Dictionary<string, Enginelage> Enginelagen = new()
    {
        ["offen"] = new("2-1", Draven, 4, 12, 100, "2/10", 2, ["Kennen", "Draven", "Gnar", "Taric", "Ekko"]),
        ["sparen"] = new("3-3", Draven, 6, 34, 82, "4/36", 4, Laden),
        ["level"] = new("3-5", Draven, 6, 82, 74, "10/36", 4, Laden),
        ["rollen"] = new("4-2", Draven, 7, 62, 74, "10/60", 4, Laden),
        ["wechsel"] = new("5-1", Qiyana, 7, 52, 18, "4/60", -4, Wechselladen),
        ["weiter"] = new("5-2", Qiyana, 7, 40, 14, "8/60", -5, Wechselladen)
    };

    private static Szene Engineszene(DataStore store, Enginelage l)
    {
        var comp = store.Plan.Comps.First(c => c.Quelle == l.Comp);
        return new Szene(l.Runde, comp, comp.IndexForRound(Runde.Parse(l.Runde)!), [], l.Shop, l.Level, l.Gold, Serie: l.Serie, Xp: l.Xp, Hp: l.Hp);
    }

    private static async Task EngineAsync(string ziel, string arbeit, ScreenService ocr, System.Drawing.Rectangle schirm)
    {
        int breite = Math.Min(schirm.Width, schirm.Height * 16 / 9), hoehe = breite * 9 / 16;
        var store = Daten(Path.Combine(arbeit, "engine-daten"));
        var normal = store.Plan.Comps.FindIndex(c => c.Quelle == Draven);
        using var spiel = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"spiel {breite} {hoehe}") { RedirectStandardInput = true })!;
        var state = new AppState(store, ocr, new AppSettings { Sprache = "de", CompIndex = normal, AutoBeiRunde = false, VideoAktiv = false, OverlayLeft = 24, OverlayTop = 56 },
            Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, "engine")));
        try
        {
            state.CoachStil = CoachStil.Engine;
            Soll(state.MitEngine && state.Comp.Quelle == Draven && state.Store.Plan.Comps.Count == 50, $"Engine gewählt, Comp bleibt: {state.Comp.Name}");
            state.CoachStil = CoachStil.Normal;
            Soll(!state.MitEngine && state.CompIndex == normal && state.Comp.Quelle == Draven, $"Zurück auf Normal, Comp bleibt: {state.Comp.Name}");
            state.CoachStil = CoachStil.Engine;

            spiel.StandardInput.WriteLine("engine offen");
            Soll(await WarteAsync(() => GameWindow.FindBounds() is not null, 15), "Spielfenster für die Engine gefunden");
            await Task.Delay(1500);
            state.Start();
            var wache = new Kartenwache(state);
            await EnginerundeAsync(state, "offen", "SPAREN");
            Soll(state.Rat?.Rechnung?.Offen == true, "Stage 2: die Engine hält die Richtung offen");
            await KartenAsync(ziel, state, "offen", "Offen für", "Open for");

            spiel.StandardInput.WriteLine("engine sparen");
            await EnginerundeAsync(state, "sparen", "SPAREN");
            state.HandleHotkey(1);
            await RuheAsync();
            Soll(state.VonHand && state.Zuganzeige is { Warten: not null } && Zugtext(Coachfenster()!).Contains(state.CurrentPhase.Ab), $"Blättern von Hand zeigt den neuen Weg: {Zugtext(Coachfenster()!).ReplaceLineEndings(" | ")}");
            Schreibe(AufSpiel(Render(Coachfenster()!, 2)), Path.Combine(ziel, "engine-blaettern.png"));
            state.HandleHotkey(3);
            await RuheAsync();
            Soll(!state.VonHand && state.Zugplan is not null, "Zurück zur laufenden Runde");
            await KartenAsync(ziel, state, "sparen", "Richtungen", "Directions");
            state.CoachStil = CoachStil.Normal;
            await RuheAsync();
            Soll(!state.MitEngine && state.Comp.Quelle == Draven, $"Mitten im Spiel auf Normal: {state.Comp.Name}");
            state.CoachStil = CoachStil.Engine;
            Soll(state.Comp.Quelle == Draven, $"Und zurück auf Engine: {state.Comp.Name}");
            await EnginerundeAsync(state, "sparen", "SPAREN");

            spiel.StandardInput.WriteLine("engine level");
            await EnginerundeAsync(state, "level", "LEVEL");
            var log = Path.Combine(arbeit, "claude.log");
            Soll(!File.ReadAllText(log).Contains("VORGABE DER APP"), "Bis hier hat die Engine ohne KI-Anfrage geurteilt");
            await Task.Delay(1000);
            var vorher = Zug(state);
            state.TriggerLiveAnalysis("Probe");
            Soll(await WarteAsync(() => state.Rat?.BoardTipp == "Draven in the corner, Braum in front.", 30), $"KI-Details kommen an: {state.Rat?.BoardTipp ?? "nichts"}, {state.EngineKiFehler ?? "ohne Fehler"}");
            Soll(File.ReadAllText(log).Contains("VORGABE DER APP (entschieden"), "Die KI bekommt das Urteil als Vorgabe");
            await Task.Delay(1000);
            Soll(Zug(state) == vorher, $"KI-Details ändern den Zug nicht: {vorher} / {Zug(state)}");
            await KartenAsync(ziel, state, "level", "Richtungen", "Directions");

            spiel.StandardInput.WriteLine("engine rollen");
            await EnginerundeAsync(state, "rollen", "SPAREN");
            await BretttafelAsync(state, "rollen");
            await EnginerundeAsync(state, "rollen", "ROLLEN");
            await KartenAsync(ziel, state, "rollen", "Richtungen", "Directions");

            spiel.StandardInput.WriteLine("engine wechsel");
            await EnginerundeAsync(state, "wechsel", "SPAREN");
            await BretttafelAsync(state, "wechsel");
            await WarteAsync(() => state.Comp.Quelle == Qiyana && state.EngineRechnung?.Comp == Qiyana, 15);
            await EnginerundeAsync(state, "wechsel", "SPAREN");
            Soll(state.Comp.Quelle == Qiyana && state.Rat?.Pivot.Empfohlen == true, $"Die Engine wechselt mit Tafel: {state.Comp.Name}, {state.Rat?.Pivot.Grund}");
            await KartenAsync(ziel, state, "wechsel", $"Pivot → {state.Comp.For(AppLanguage.De).Name}", $"Pivot → {state.Comp.For(AppLanguage.En).Name}");

            var richtung = state.Rat?.Rechnung?.Richtungen.FirstOrDefault(r => r.Index != state.CompIndex);
            await RuheAsync();
            var knopf = richtung is null ? null : System.Windows.Application.Current.Windows.OfType<OverlayWindow>().Where(w => w.IsVisible).SelectMany(w => Baum(w))
                .OfType<System.Windows.Controls.Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == richtung.Name);
            Soll(knopf is not null, $"Richtung zum Anklicken gefunden: {richtung?.Name ?? "keine"}");
            if (knopf is null) return;
            knopf.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            bool Fest() => state.CompIndex == richtung!.Index && state.Rat?.Rechnung?.Richtungen.Any(r => r.Index == richtung.Index && r.Fest) == true
                && state.EngineRechnung?.Comp == state.Comp.Quelle;
            Soll(await WarteAsync(Fest, 10), $"Klick legt die Richtung fest: {state.Comp.Name}");
            spiel.StandardInput.WriteLine("engine weiter");
            var weiter = Enginelagen["weiter"];
            Soll(wache.Ende() is var (blicke, wartend, alte) && blicke > 50 && wartend > 0 && alte == 0, $"Mit der Engine nie die alte Karte: {blicke} Blicke, {wartend} beim Rundenwechsel, {alte} alte Karten");
            Soll(await WarteAsync(() => state.Rat?.Runde == weiter.Runde && state.Rat.Gold == weiter.Gold && Fest(), 15), $"Neue Runde, neuer Rat, Richtung bleibt: {Stand(state)}, {state.Comp.Name}");
        }
        finally
        {
            state.Shutdown();
            spiel.StandardInput.Close();
            if (!spiel.WaitForExit(3000)) spiel.Kill();
        }
    }

    private static async Task MitspielerAsync(string ziel, string arbeit, ScreenService ocr, System.Drawing.Rectangle schirm)
    {
        int breite = Math.Min(schirm.Width, schirm.Height * 16 / 9), hoehe = breite * 9 / 16;
        var store = Daten(Path.Combine(arbeit, "mitspieler-daten"));
        var comp = store.Plan.Comps.FindIndex(c => c.Quelle == Draven);
        var eigene = store.Plan.Comps[comp].CurrentLayout(store.Plan.Comps[comp].IndexForRound(Runde.Parse("3-5")!)).Take(6)
            .Select(p => new LeserFigur(p.Bild, 2, [], p.Row, p.Col, .95)).ToList();
        using var spiel = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"spiel {breite} {hoehe}") { RedirectStandardInput = true })!;
        spiel.StandardInput.WriteLine("engine level");
        var state = new AppState(store, ocr, new AppSettings { Sprache = "en", CompIndex = comp, AutoBeiRunde = false, VideoAktiv = false, OverlayLeft = 24, OverlayTop = 56 },
            Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, "mitspieler")))
        {
            GegnerLeser = new Probeleser(eigene, []) { Phase = GegnerPhase.Planung }
        };
        try
        {
            state.CoachStil = CoachStil.Engine;
            Soll(await WarteAsync(() => GameWindow.FindBounds() is not null, 15), "Spielfenster für den Mitspieler gefunden");
            await Task.Delay(1500);
            state.Start();
            Soll(await WarteAsync(() => state.MitZug is not null, 60), $"Mitspieler antwortet: Brett {state.EigenerStand?.Brett.Count.ToString() ?? "fehlt"}, {state.EngineKiFehler ?? "ohne Fehler"}, {state.Status}");
            await RuheAsync();
            var fragen = File.ReadLines(Path.Combine(arbeit, "claude.log")).Where(z => z.Contains("\"art\":\"MITSPIELER\"")).ToList();
            Soll(fragen.Count >= 1 && fragen[^1].Contains("RUNDE 3-5: Level 6") && fragen[^1].Contains("RECHNER: Gold"), $"Der Mitspieler bekommt Brett und Goldzug, Fragen: {fragen.Count}");
            var text = Coachfenster() is { } fenster ? Zugtext(fenster) : "";
            Soll(text.Contains("Look for Draven, he takes the items from Gnar."), $"Karte zeigt den Plan für die nächste Runde: {text.ReplaceLineEndings(" | ")}");
            if (Coachfenster() is { } karte) Schreibe(AufSpiel(Render(karte, 2)), Path.Combine(ziel, "mitspieler-karte.png"));
            state.TriggerLiveAnalysis("Probe");
            await Task.Delay(8000);
            var danach = File.ReadLines(Path.Combine(arbeit, "claude.log")).Count(z => z.Contains("\"art\":\"MITSPIELER\""));
            Soll(danach == fragen.Count, $"Gleiche Lage, keine zweite Frage: {fragen.Count} und {danach}");
            await SendeprobeAsync(state, ziel);
        }
        finally
        {
            state.Shutdown();
            spiel.StandardInput.Close();
            if (!spiel.WaitForExit(3000)) spiel.Kill();
        }
    }

    private static string Stand(AppState state) => state.Rat is not { } r ? $"kein Rat ({state.Runde?.Text ?? "keine Runde"}, {state.OcrStand?.Level}, {state.OcrStand?.Gold})"
        : $"{r.Runde} Level {r.Level} Gold {r.Gold} HP {r.Hp} XP {state.OcrStand?.Xp} {state.EngineRechnung?.Zug} «{r.Rechnung?.Titel}»";

    private static string Zug(AppState state) => $"{state.EngineRechnung?.Zug} «{state.Rat?.Rechnung?.Titel}» {state.Rat?.Schritt} | " +
        string.Join(", ", state.Rat?.Rechnung?.Kaeufe.Select(k => $"{k.Zusatz}{k.Unit.Name} {k.Jetzt}") ?? []) + $" | {state.Comp.Name}";

    private static async Task EnginerundeAsync(AppState state, string name, string zug)
    {
        var l = Enginelagen[name];
        bool passt = await WarteAsync(() => state.Runde?.Text == l.Runde && state.Rat is { Rechnung: not null } r && r.Runde == l.Runde
            && r.Level == l.Level && r.Gold == l.Gold && r.Hp == l.Hp && state.EngineRechnung?.Zug == zug, 30);
        Soll(passt, $"Engine {name}: Soll {l.Runde} Level {l.Level} Gold {l.Gold} HP {l.Hp} {zug}, Ist {Stand(state)}");
        if (state.Rat?.Rechnung is not { } ansicht) return;
        var shop = l.Shop.Select(n => state.Store.FindUnit(n)?.Bild).ToList();
        var kaeufe = ansicht.Kaeufe.Where(k => k.Jetzt).Select(k => (k.Unit, Zahl: int.TryParse(k.Zusatz?.TrimEnd('×'), out int n) ? n : 1)).ToList();
        Soll(state.OcrStand?.Xp == int.Parse(l.Xp.Split('/')[0]) && kaeufe.All(k => k.Zahl <= shop.Count(b => b == k.Unit.Bild)) && kaeufe.Sum(k => k.Zahl * k.Unit.Kosten) <= l.Gold,
            $"Engine {name}: XP {state.OcrStand?.Xp} gelesen, Käufe passen zu Shop und Gold: {string.Join(", ", kaeufe.Select(k => $"{k.Zahl}× {k.Unit.Name}"))}");
    }

    private static async Task BretttafelAsync(AppState state, string name)
    {
        var l = Enginelagen[name];
        var comp = state.Store.Plan.Comps.First(c => c.Quelle == l.Comp);
        var buch = state.Store.Traits;
        var traits = comp.CurrentLayout(comp.IndexForRound(Runde.Parse(l.Runde)!)).Take(l.Level).SelectMany(h => buch.BrettUnits.GetValueOrDefault(h.Bild) ?? [])
            .GroupBy(t => t).Select(g => new TraitStand(g.Key, g.Count() >= buch.BrettSchwellen[g.Key], g.Count())).ToList();
        var lesung = new TraitLesung(traits, false, true);
        state.MerkeBrett(lesung, true);
        await Task.Delay(3500);
        state.MerkeBrett(lesung, true);
    }

    private sealed class Kartenwache
    {
        private readonly DispatcherTimer _takt = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        private int _blicke, _wartend, _alte;

        public Kartenwache(AppState state)
        {
            _takt.Tick += (_, _) =>
            {
                if (!state.MitEngine) return;
                foreach (var w in System.Windows.Application.Current.Windows.OfType<OverlayWindow>().Where(w => w.IsVisible))
                {
                    _blicke++;
                    if (!Baum(w).OfType<FrameworkElement>().Any(e => Equals(e.Tag, w.Teil == OverlayTeil.Coach ? ZugKarte.Marke : WegKarte.Marke))) _alte++;
                }
                if (state.Zuganzeige?.Warten is not null) _wartend++;
            };
            _takt.Start();
        }

        public (int Blicke, int Wartend, int Alte) Ende()
        {
            _takt.Stop();
            return (_blicke, _wartend, _alte);
        }
    }

    private static OverlayWindow? Coachfenster() =>
        System.Windows.Application.Current.Windows.OfType<OverlayWindow>().LastOrDefault(w => w.Teil == OverlayTeil.Coach && w.IsVisible);

    private static IEnumerable<DependencyObject> Baum(DependencyObject wurzel)
    {
        var offen = new Stack<DependencyObject>([wurzel]);
        while (offen.TryPop(out var d))
        {
            yield return d;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) offen.Push(VisualTreeHelper.GetChild(d, i));
        }
    }

    private static async Task KartenAsync(string ziel, AppState state, string name, string deutsch, string englisch)
    {
        var deck = state.Deckkraft;
        foreach (var (sprache, deckkraft, art, erwartet) in new[] { (AppLanguage.De, 0.95, "hell-de", deutsch), (AppLanguage.En, 0.3, "dunkel-en", englisch) })
        {
            (state.Language, state.Deckkraft) = (sprache, deckkraft);
            await RuheAsync();
            var fenster = Coachfenster();
            var texte = fenster is null ? "" : string.Join("\n", Baum(fenster).OfType<System.Windows.Controls.TextBlock>()
                .Select(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text));
            var titel = state.Rat?.Rechnung?.Titel;
            if (state.Zugplan is { } zug)
            {
                var gold = ZugTexte.Gold(zug.Gold, sprache).Wort;
                Soll(fenster is not null && Baum(fenster).OfType<FrameworkElement>().Any(e => Equals(e.Tag, ZugKarte.Marke)) && texte.Contains(gold) && (zug.Hinweis is null || texte.Contains(zug.Hinweis)),
                    $"Zugkarte {name} {art} zeigt «{gold}» und «{zug.Hinweis}»: {texte.ReplaceLineEndings(" | ")}");
                var weg = System.Windows.Application.Current.Windows.OfType<OverlayWindow>().LastOrDefault(w => w.Teil == OverlayTeil.Plan && w.IsVisible);
                if (weg is not null && Baum(weg).OfType<FrameworkElement>().Any(e => Equals(e.Tag, WegKarte.Marke)))
                    Schreibe(deckkraft < 0.6 ? AufDunkel(Render(weg, 2)) : AufSpiel(Render(weg, 2)), Path.Combine(ziel, $"engine-{name}-weg-{art}.png"));
            }
            else Soll(titel is not null && texte.Contains(titel) && texte.Contains(erwartet), $"Karte {name} {art} zeigt «{titel}» und «{erwartet}»");
            if (fenster is null) continue;
            var bild = Render(fenster, 2);
            Schreibe(deckkraft < 0.6 ? AufDunkel(bild) : AufSpiel(bild), Path.Combine(ziel, $"engine-{name}-{art}.png"));
        }
        (state.Language, state.Deckkraft) = (AppLanguage.De, deck);
        await RuheAsync();
    }

    private static RenderTargetBitmap AufDunkel(BitmapSource bild)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(System.Windows.Media.Color.FromRgb(52, 66, 104), System.Windows.Media.Color.FromRgb(30, 33, 62), 90), null, new Rect(0, 0, bild.PixelWidth, bild.PixelHeight));
            dc.DrawImage(bild, new Rect(0, 0, bild.PixelWidth, bild.PixelHeight));
        }
        var fertig = new RenderTargetBitmap(bild.PixelWidth, bild.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        fertig.Render(v);
        return fertig;
    }
}
