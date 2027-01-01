using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace TFTPlaner.Probe;

public static partial class Program
{
    private sealed class Tafelleser(GegnerSeher echt) : IGegnerLeser
    {
        private static readonly string[][] Traeger = [[], ["da_guinsoosrageblade"]];

        public string? Name(Pixelbild bild, NormRect inhalt, IReadOnlyList<ListenZeile> liste) => null;

        public GegnerBlick Blick(Pixelbild bild, NormRect inhalt) => new(GegnerPhase.Planung, 0);

        public GegnerBild? Lies(Pixelbild bild, NormRect inhalt, bool eigene, bool gegner) => new(GegnerPhase.Planung,
            [new("zoe", 2, Traeger[1], 3, 2, .8), new("taric", 1, Traeger[0], 0, 3, .97), new("gnar", 2, Traeger[0], 0, 2, .97), new("varus", 1, Traeger[0], 3, 5, .97)], [], [])
        {
            Bank = [new BankFigur("zoe", 1, Traeger[0], 4, .7)]
        };

        public TafelFigur? Tafel(Pixelbild bild, NormRect inhalt) => echt.Tafel(bild, inhalt);
    }

    private static Szene Tafelszene(DataStore store, string[] s) => Engineszene(store, Enginelagen["sparen"]) with
    {
        Tafel = s.Length < 4 ? null : (store.Strategie.Units[s[1]].Name, int.Parse(s[2]), s[3].Split(',', StringSplitOptions.RemoveEmptyEntries))
    };

    private static void RechtsklickAuf(double x, double y)
    {
        SetCursorPos((int)x, (int)y);
        Thread.Sleep(60);
        mouse_event(8, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(80);
        mouse_event(16, 0, 0, 0, UIntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte taste, byte scan, uint art, UIntPtr extra);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr fenster, out uint prozess);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr fenster);

    private static string Vorne()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName.ToLowerInvariant(); }
        catch (ArgumentException) { return ""; }
    }

    private static IntPtr Notizfenster() => Process.GetProcessesByName("notepad").Select(p => p.MainWindowHandle).FirstOrDefault(h => h != IntPtr.Zero);

    private static void TasteMitAlt(byte taste)
    {
        keybd_event(0x12, 0, 0, UIntPtr.Zero);
        keybd_event(taste, 0, 0, UIntPtr.Zero);
        Thread.Sleep(50);
        keybd_event(taste, 0, 2, UIntPtr.Zero);
        keybd_event(0x12, 0, 2, UIntPtr.Zero);
    }

    private static async Task TafelAsync(string ziel, string arbeit, ScreenService ocr, System.Drawing.Rectangle schirm)
    {
        int breite = Math.Min(schirm.Width, schirm.Height * 16 / 9), hoehe = breite * 9 / 16;
        var store = Daten(Path.Combine(arbeit, "tafel-daten"));
        var state = new AppState(store, ocr, new AppSettings { Sprache = "en", AutoBeiRunde = false, VideoAktiv = false, OverlayLeft = 24, OverlayTop = 56 },
            Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, "tafel")));
        state.CoachStil = CoachStil.Engine;
        var units = store.Strategie.Units.Select(u => (u.Key, u.Value.Name)).ToList();
        var echt = GegnerSeher.Lade(Path.Combine(store.ResourcesDir, "stellung"), () => store.ItemLeser, units.Select(u => u.Name), state.LiesWoerter, null, units);
        if (echt is null)
        {
            Soll(false, "Leser fürs Infofenster lädt");
            return;
        }
        var falsch = await Task.Run(() => units.Where(u => !u.Key.StartsWith("akali")).Where(u =>
        {
            using var bild = Zeichner.Zeichne(store, Tafelszene(store, ["tafel", u.Key, "2", ""]), 1920, 1080);
            using var px = ScreenService.ToImage(bild);
            return echt.Tafel(px, NormRect.Full) is not { Sterne: 2, Items.Count: 0 } t || t.Unit != u.Key;
        }).Select(u => u.Name).ToList());
        var gelesen = await Task.Run(() => falsch.Take(4).SelectMany(name =>
        {
            var key = units.First(u => u.Name == name).Key;
            using var bild = Zeichner.Zeichne(store, Tafelszene(store, ["tafel", key, "2", ""]), 1920, 1080);
            using var px = ScreenService.ToImage(bild);
            return TafelLeser.Namensfelder(TFTPlaner.Tests.Tafelbild.Lage).Prepend((TafelLeser.Textfeld(TFTPlaner.Tests.Tafelbild.Lage), 2)).Select(f =>
            {
                using var teil = px.Ausschnitt(f.Item1, f.Item1.Width * f.Item2, f.Item1.Height * f.Item2);
                return $"Gelesen {name} {f.Item1.Y} ×{f.Item2}: {string.Join(" / ", state.LiesWoerter(teil).Select(z => string.Join(" ", z.Select(w => w.Text))))}";
            }).ToList();
        }).ToList());
        foreach (var zeile in gelesen) Console.WriteLine(zeile);
        Soll(falsch.Count == 0, $"Infofenster: {units.Count - 2 - falsch.Count} von {units.Count - 2} Namen gelesen{(falsch.Count == 0 ? "" : ", nicht: " + string.Join(", ", falsch))}");

        using var spiel = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"spiel {breite} {hoehe}") { RedirectStandardInput = true })!;
        state.GegnerLeser = new Tafelleser(echt);
        MainWindow? haupt = null;
        try
        {
            spiel.StandardInput.WriteLine("engine sparen");
            Soll(await WarteAsync(() => GameWindow.FindBounds() is not null, 15), "Spielfenster für den Rechtsklick gefunden");
            await Task.Delay(1500);
            state.Start();
            Soll(await WarteAsync(() => state.Bestandsblick?.Brett.Count == 4, 30), $"Board gelesen: {state.Runde?.Text}, {state.Bestandsblick?.Brett.Count}");
            string? Auf(int row, int col) => state.Bestandsblick?.Brett.FirstOrDefault(f => (f.Row, f.Col) == (row, col))?.Unit;
            Soll(Auf(3, 2) == "zoe", "Vor dem Rechtsklick heißt die Figur falsch");

            var hex = BoardTrapez.Standard().HexCenter(3, 2, new System.Windows.Size(breite, hoehe));
            spiel.StandardInput.WriteLine("tafel ahri 2 da_guinsoosrageblade,da_warmogsarmor");
            await Task.Delay(600);
            var uhr = Stopwatch.StartNew();
            RechtsklickAuf(hex.X, hex.Y - 24 * hoehe / 1080.0);
            Soll(await WarteAsync(() => state.Gelesen is not null, 8), $"Rechtsklick liest den Champion: {state.Gelesen} nach {uhr.ElapsedMilliseconds} ms");
            Soll(Auf(3, 2) == "ahri" && state.Bestandsblick!.Brett.First(f => f.Unit == "ahri").Items.Count == 2, $"Der Champion heißt jetzt richtig: {Auf(3, 2)}");
            await RuheAsync();
            var tafel = System.Windows.Application.Current.Windows.OfType<BoardOverlayWindow>().LastOrDefault(w => w.IsVisible);
            Soll(tafel is not null && Baum(tafel).OfType<System.Windows.Controls.Border>().Count(b => Equals(b.Tag, BoardOverlayWindow.GelesenMarke)) == 1, "Das Board bestätigt den gelesenen Champion");
            if (tafel is not null) Schreibe(AufSpiel(Render(tafel, 1)), Path.Combine(ziel, "rechtsklick.png"));
            Soll(await WarteAsync(() => state.Gelesen is null, 8), "Die Bestätigung verschwindet");
            await Task.Delay(4000);
            Soll(Auf(3, 2) == "ahri", $"Der Name bleibt bei den nächsten Lesungen: {Auf(3, 2)}");

            var bank = Bank.Punkt(4);
            spiel.StandardInput.WriteLine("tafel jinx 1 ,");
            await Task.Delay(600);
            RechtsklickAuf(bank.X * breite, bank.Y * hoehe - 24 * hoehe / 1080.0);
            Soll(await WarteAsync(() => state.Gelesen is { Bank: 4 }, 8) && state.Bestandsblick?.Bank.FirstOrDefault()?.Unit == "jinx", $"Rechtsklick auf die Bank: {state.Gelesen}, {state.Bestandsblick?.Bank.FirstOrDefault()?.Unit}");
            await WarteAsync(() => state.Gelesen is null, 8);

            bool vorher = state.Brettmarken;
            haupt = new MainWindow(state) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0, ShowActivated = false, WindowState = WindowState.Minimized };
            haupt.Show();
            void InsSpiel() => RechtsklickAuf(breite * 0.8, hoehe * 0.5);
            InsSpiel();
            await Task.Delay(500);
            string spielVorn = Vorne();
            TasteMitAlt(0x42);
            Soll(await WarteAsync(() => state.Brettmarken != vorher, 3) && spielVorn != "notepad", $"Alt+B schaltet die Marken im Spiel, vorne: {spielVorn}");
            TasteMitAlt(0x42);
            Soll(await WarteAsync(() => state.Brettmarken == vorher, 3), "Alt+B schaltet sie wieder zurück");
            using (var fremd = Process.Start("notepad.exe"))
            {
                await WarteAsync(() => Notizfenster() != IntPtr.Zero, 10);
                await Task.Delay(1000);
                keybd_event(0x12, 0, 0, UIntPtr.Zero);
                SetForegroundWindow(Notizfenster());
                keybd_event(0x12, 0, 2, UIntPtr.Zero);
                await Task.Delay(700);
                string vorn = Vorne();
                TasteMitAlt(0x42);
                await Task.Delay(700);
                Soll(vorn == "notepad" && state.Brettmarken == vorher, $"Alt+B gehört anderen Programmen, wenn sie vorne sind: {vorn}");
                foreach (var p in Process.GetProcessesByName("notepad")) p.Kill();
            }
            InsSpiel();
            await Task.Delay(700);
            vorher = state.Brettmarken;
            TasteMitAlt(0x42);
            Soll(await WarteAsync(() => state.Brettmarken != vorher, 3), $"Zurück im Spiel geht Alt+B wieder, vorne: {Vorne()}");
            TasteMitAlt(0x42);
            await WarteAsync(() => state.Brettmarken == vorher, 3);

            state.TafelAktiv = false;
            spiel.StandardInput.WriteLine("tafel viego 2 ,");
            await Task.Delay(600);
            RechtsklickAuf(hex.X, hex.Y - 24 * hoehe / 1080.0);
            await Task.Delay(2000);
            Soll(state.Gelesen is null && Auf(3, 2) == "ahri", "Ausgeschaltet liest der Rechtsklick nichts");
        }
        finally
        {
            if (haupt is null) state.Shutdown();
            else haupt.Close();
            spiel.StandardInput.Close();
            if (!spiel.WaitForExit(3000)) spiel.Kill();
        }
    }
}
