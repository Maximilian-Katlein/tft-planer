using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace TFTPlaner.Probe;

public static class Program
{
    private static readonly string Ressourcen = Path.Combine(AppContext.BaseDirectory, "Resources");
    private static int _fehler;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "spiel") return Spiel(int.Parse(args[1]), int.Parse(args[2]));
        if (args.FirstOrDefault() == "ocr") { OcrAsync().GetAwaiter().GetResult(); return 0; }
        var ziel = Path.GetFullPath(args.ElementAtOrDefault(0) ?? "bilder");
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Directory.CreateDirectory(ziel);
        var arbeit = Directory.CreateTempSubdirectory("tft-probe-").FullName;
        AppSettings.SettingsPath = Path.Combine(arbeit, "settings.json");
        Environment.SetEnvironmentVariable("PROBE_LOG", Path.Combine(arbeit, "claude.log"));
        Environment.SetEnvironmentVariable("PATH", AppContext.BaseDirectory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));

        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try { await LaufAsync(ziel, arbeit); }
            catch (Exception e) { Soll(false, e.ToString()); }
            app.Shutdown();
        };
        app.Run();
        Console.WriteLine(_fehler == 0 ? "ALLES OK" : $"{_fehler} FEHLER");
        return _fehler == 0 ? 0 : 1;
    }

    private static void Soll(bool ok, string was)
    {
        if (!ok) _fehler++;
        Console.WriteLine($"{(ok ? "OK    " : "FEHLER")} {was}");
    }

    private static DataStore Daten(string? ordner = null) => new(Ressourcen, ordner ?? Path.Combine(Path.GetTempPath(), "tft-probe-daten"));

    private static Szene Mitte(DataStore store, string runde = "3-2", bool ohneLillia = false)
    {
        var comp = store.Plan.Comps[2];
        var bank = new Dictionary<int, string> { [1] = "olaf", [3] = "kennen", [5] = "lillia" };
        if (ohneLillia) bank.Remove(5);
        return new Szene(runde, comp, comp.IndexForRound(Runde.Parse(runde)!), bank, ["Olaf", "Taric", "Ekko", "Kayle", "Graves"], 6, 54);
    }

    private static int Spiel(int breite, int hoehe)
    {
        var store = Daten();
        var fenster = new Forms.Form { FormBorderStyle = Forms.FormBorderStyle.None, StartPosition = Forms.FormStartPosition.Manual, Bounds = new Rectangle(0, 0, breite, hoehe), ShowInTaskbar = false };
        var bild = new Forms.PictureBox { Dock = Forms.DockStyle.Fill, Image = Zeichner.Zeichne(store, Mitte(store), breite, hoehe) };
        fenster.Controls.Add(bild);
        fenster.Shown += (_, _) => _ = Task.Run(() =>
        {
            while (Console.ReadLine() is { } zeile)
            {
                var s = zeile switch { "verkauft" => Mitte(store, ohneLillia: true), "ende" => Mitte(store) with { Ende = 4 }, _ => Mitte(store, zeile) };
                fenster.Invoke(() => bild.Image = Zeichner.Zeichne(store, s, breite, hoehe));
            }
            fenster.Invoke(fenster.Close);
        });
        Forms.Application.Run(fenster);
        return 0;
    }

    private static async Task OcrAsync()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var store = Daten();
        var ocr = new ScreenService();
        var bilder = new List<(Bitmap Bild, Szene S, double F)>();
        foreach (var schrift in new[] { "Cambria", "Times New Roman", "Segoe UI" })
            foreach (var hoehe in new[] { 900, 1080, 1440 })
                foreach (var (r, l, gold) in new[] { ("2-1", 4, 8), ("3-2", 6, 54), ("4-7", 8, 31), ("5-1", 9, 0), ("1-3", 3, 17) })
                {
                    var s = Mitte(store, r) with { Level = l, Gold = gold, Schrift = schrift };
                    bilder.Add((Zeichner.Zeichne(store, s, hoehe * 16 / 9, hoehe), s, hoehe / 1080.0));
                }
        Rectangle F(double f, int x, int y, int w, int h) => new((int)(x * f), (int)(y * f), (int)(w * f), (int)(h * f));
        int alt = 0;
        foreach (var (b, s, f) in bilder)
            using (var t = b.Clone(F(f, 680, 0, 360, 60), b.PixelFormat)) if ((await ocr.RecognizeRoundAsync(t))?.Text == s.Runde) alt++;
        Console.WriteLine($"OCR bisher Runde {alt}/{bilder.Count}");
        Directory.CreateDirectory("probe");
        foreach (var art in new[] { 0, 1, 2 })
            foreach (var skala in new[] { 2.0, 4.0 })
                foreach (var (kopien, davor) in new[] { (1, ""), (3, ""), (1, "Round"), (2, "Round") })
                {
                    int runde = 0, level = 0, gold = 0;
                    var fehl = new List<string>();
                    foreach (var (b, s, f) in bilder)
                    {
                        if (s.Runde == "3-2" && f == 1 && s.Schrift == "Georgia") using (var d = ScreenService.Feldbild(b, F(f, 762, 12, 56, 32), skala / f, kopien, art, davor)) d.Save($"probe/feld-{art}-{skala}-{kopien}{davor}.png");
                        var tr = await ocr.FeldtextAsync(b, F(f, 762, 12, 56, 32), skala / f, kopien, art, davor);
                        var tl = await ocr.FeldtextAsync(b, F(f, 270, 884, 80, 36), skala / f, kopien, art, davor);
                        var tg = await ocr.FeldtextAsync(b, F(f, 945, 890, 50, 34), skala / f, kopien, art, davor);
                        if (tr.Replace(" ", "").Contains(s.Runde)) runde++; else fehl.Add($"{s.Runde}:{tr}");
                        if (tl.Contains($"{s.Level}")) level++; else fehl.Add($"L{s.Level}:{tl}");
                        if (tg.Split(' ').Contains($"{s.Gold}")) gold++; else fehl.Add($"G{s.Gold}:{tg}");
                    }
                    Console.WriteLine($"OCR Art {art} x{skala} {kopien} {davor}: Runde {runde}, Level {level}, Gold {gold} von {bilder.Count} | {string.Join(" ; ", fehl.Take(12))}");
                }
    }

    private static async Task<bool> WarteAsync(Func<bool> fertig, double sekunden)
    {
        var uhr = Stopwatch.StartNew();
        while (!fertig())
        {
            if (uhr.Elapsed.TotalSeconds > sekunden) return false;
            await Task.Delay(100);
        }
        return true;
    }

    private static async Task RuheAsync()
    {
        await Task.Delay(250);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static RenderTargetBitmap Render(Window w, double skala)
    {
        w.UpdateLayout();
        var inhalt = (FrameworkElement)VisualTreeHelper.GetChild(w, 0);
        var b = new RenderTargetBitmap((int)(inhalt.ActualWidth * skala), (int)(inhalt.ActualHeight * skala), 96 * skala, 96 * skala, PixelFormats.Pbgra32);
        b.Render(inhalt);
        return b;
    }

    private static void Schreibe(BitmapSource bild, string pfad)
    {
        BitmapEncoder enc = pfad.EndsWith(".png", StringComparison.Ordinal) ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 88 };
        enc.Frames.Add(BitmapFrame.Create(bild));
        using var f = File.Create(pfad);
        enc.Save(f);
    }

    private static BitmapSource AlsWpf(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        ms.Position = 0;
        return BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }

    private static void SchreibeBildschirm(string pfad)
    {
        using var bmp = ScreenService.CaptureRegion(Forms.Screen.PrimaryScreen!.Bounds);
        bmp.Save(pfad, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static byte[] Jpg(DataStore store, Szene s)
    {
        using var bmp = Zeichner.Zeichne(store, s, 1440, 810);
        using var img = ScreenService.ToImage(bmp);
        return ScreenService.EncodeJpeg(img);
    }

    private static PartienSpeicher DemoVerlauf(DataStore store, string ordner)
    {
        var sp = new PartienSpeicher(ordner);
        var c = store.Plan.Comps;
        var spiele = new (int Comp, int? Danach, int Platz, string Ende, int Level, int Vor, int Dauer)[]
        {
            (4, null, 6, "5-3", 8, 98, 31), (0, null, 2, "6-5", 9, 75, 37), (1, null, 5, "5-5", 7, 51, 33), (2, 3, 3, "6-2", 8, 27, 35), (2, null, 1, "6-6", 9, 3, 38)
        };
        foreach (var s in spiele)
        {
            var start = new DateTime(2026, 12, 27, 21, 10, 0).AddHours(-s.Vor);
            void Runde(int comp, string r, int level, int minute, bool bild)
            {
                var runde = TFTPlaner.Runde.Parse(r)!;
                sp.NeueRunde(runde, c[comp], store.Plan.Patch, level, 50, start.AddMinutes(minute));
                if (bild) sp.MerkeBild(Jpg(store, new Szene(r, c[comp], c[comp].IndexForRound(runde), new() { [2] = "olaf", [4] = "taric" }, ["Olaf", "Taric", "Ekko", "Kayle", "Graves"], level, 32)), c[comp]);
            }
            Runde(s.Comp, "2-1", 4, 4, s.Danach is not null);
            if (s.Danach is int d) Runde(d, "4-2", 7, 20, false);
            int zuletzt = s.Danach ?? s.Comp;
            Runde(zuletzt, s.Ende, s.Level, s.Dauer - 1, true);
            var ende = Jpg(store, new Szene(s.Ende, c[zuletzt], 0, [], [], s.Level, 0, s.Platz));
            sp.Gelesen(s.Platz, () => ende, start.AddMinutes(s.Dauer));
            sp.Gelesen(s.Platz, () => ende, start.AddMinutes(s.Dauer));
        }
        return sp;
    }

    private static async Task LaufAsync(string ziel, string arbeit)
    {
        var store = Daten(arbeit);
        var ocr = new ScreenService();
        Soll(ocr.OcrReady, "Windows-Texterkennung vorhanden");
        var schirm = Forms.Screen.PrimaryScreen!.Bounds;
        Console.WriteLine($"Bildschirm {schirm.Width}x{schirm.Height}, Windows {Environment.OSVersion.Version}");

        var einstellungen = new AppSettings { Sprache = "en", CompIndex = 2, BoardAktiv = true, Skala = 1.0 };
        var demo = DemoVerlauf(store, Path.Combine(arbeit, "demo"));
        Soll(demo.Partien.Count == 5 && demo.Partien[0].Platz == 1, "Demo-Verlauf mit fünf Partien");
        var schau = new AppState(store, ocr, einstellungen, Dispatcher.CurrentDispatcher, demo);
        var haupt = new MainWindow(schau) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
        haupt.Show();
        await RuheAsync();
        Schreibe(Render(haupt, 2), Path.Combine(ziel, "windows-comps.png"));
        SchreibeBildschirm(Path.Combine(ziel, "desktop-comps.png"));
        schau.Rang = Rang.Meister;
        await RuheAsync();
        Schreibe(Render(haupt, 1), Path.Combine(ziel, "pruef-rang-meister.png"));
        schau.Rang = Rang.Ohne;
        schau.Seite = Seite.Partien;
        await RuheAsync();
        Schreibe(Render(haupt, 2), Path.Combine(ziel, "windows-history.png"));
        var gross = new BildFenster(schau, demo.Partien[0], demo.Partien[0].Aufnahmen[0].Datei) { Owner = haupt };
        gross.Show();
        await RuheAsync();
        Schreibe(Render(gross, 1), Path.Combine(ziel, "pruef-grossbild.png"));
        gross.Close();
        var konto = new AccountMetaWindow(schau) { Owner = haupt };
        konto.Show();
        await RuheAsync();
        Schreibe(Render(konto, 2), Path.Combine(ziel, "windows-account.png"));
        konto.Close();
        schau.Language = AppLanguage.De;
        await RuheAsync();
        Schreibe(Render(haupt, 1), Path.Combine(ziel, "pruef-deutsch.png"));
        schau.Seite = Seite.Comps;
        await RuheAsync();
        Schreibe(Render(haupt, 1), Path.Combine(ziel, "pruef-deutsch-comps.png"));
        haupt.Close();
        await RuheAsync();

        await PartieAsync(ziel, arbeit, store, ocr, schirm);
    }

    private static async Task PartieAsync(string ziel, string arbeit, DataStore store, ScreenService ocr, Rectangle schirm)
    {
        int breite = Math.Min(schirm.Width, schirm.Height * 16 / 9), hoehe = breite * 9 / 16;
        using var spiel = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"spiel {breite} {hoehe}") { RedirectStandardInput = true })!;
        var partien = new PartienSpeicher(Path.Combine(arbeit, "echt"));
        var state = new AppState(store, ocr, new AppSettings { Sprache = "en", CompIndex = 2, BoardAktiv = true, OverlayLeft = 24, OverlayTop = 56 }, Dispatcher.CurrentDispatcher, partien);
        try
        {
            Soll(await WarteAsync(() => GameWindow.FindBounds() is not null, 15), "Spielfenster gefunden");
            state.Start();
            Soll(await WarteAsync(() => state.Runde?.Text == "3-2", 20), $"Runde gelesen: {state.Runde?.Text ?? "keine"}");
            Soll(await WarteAsync(() => state.OcrStand?.ShopAlle.Count == 5, 10), $"Shop gelesen: {string.Join(", ", state.OcrStand?.ShopAlle ?? [])}");
            Soll(state.OcrStand is { Level: 6, Gold: 54 }, $"Level und Gold gelesen: {state.OcrStand?.Level}, {state.OcrStand?.Gold}");
            var erwartet = BoardTrapez.Standard().PlacedOn(new NormRect(0, 0, breite / (double)schirm.Width, hoehe / (double)schirm.Height));
            Soll(state.BoardTrapez.DistanceTo(erwartet) < 0.002, "Hexfelder liegen auf dem Spielfenster");

            Soll(await WarteAsync(() => state.Verkauf.Count == 2 && state.VerkaufSichtbar.Count == 2, 30), $"Coach antwortet, Verkaufsmarken: {string.Join(", ", state.Verkauf.Select(v => $"{v.Platz} {v.Unit}"))}");
            Soll(state.Rat?.Empfehlung.StartsWith("Buy Olaf", StringComparison.Ordinal) == true, $"Empfehlung in {state.Rat?.DauerMs} ms, Fehler: {state.CoachFehler ?? "keiner"}");
            var protokoll = File.Exists(Path.Combine(arbeit, "claude.log")) ? File.ReadAllText(Path.Combine(arbeit, "claude.log")) : "";
            Soll(protokoll.Contains("Belegt sind genau die Pl\u00e4tze 1, 3, 5."), "Bankbild und belegte Plätze kommen beim Coach an");
            foreach (var art in new[] { "LAGE", "DETAILS" })
                if (File.Exists(Path.Combine(arbeit, $"claude.log-{art}.jpg"))) File.Copy(Path.Combine(arbeit, $"claude.log-{art}.jpg"), Path.Combine(ziel, $"pruef-coach-{art}.jpg"), true);

            await RuheAsync();
            Zusammen(ziel, store, breite, hoehe);
            SchreibeBildschirm(Path.Combine(ziel, "pruef-aufnahme.png"));
            using (var hell = ScreenService.CaptureRegion(new Rectangle(0, 0, breite, hoehe)))
            using (var rein = Zeichner.Zeichne(store, Mitte(store), breite, hoehe))
                Soll(Unterschied(hell, rein) < 0.01, "Leiste und Hexfelder fehlen in der Bildschirmaufnahme");

            Soll(await WarteAsync(() => partien.Partien.Count == 1 && partien.Partien[0].Aufnahmen.Count == 1, 12), "Partie mit Screenshot im Verlauf");
            spiel.StandardInput.WriteLine("verkauft");
            Soll(await WarteAsync(() => state.VerkaufSichtbar.SetEquals([3]), 5), "Marke geht aus, sobald die Unit verkauft ist");
            spiel.StandardInput.WriteLine("5-1");
            Soll(await WarteAsync(() => state.Runde?.Text == "5-1", 12), "Neue Runde erkannt");
            Soll(await WarteAsync(() => partien.Partien.FirstOrDefault()?.Stage == 5, 12), "Verlauf folgt der Runde");
            spiel.StandardInput.WriteLine("ende");
            Soll(await WarteAsync(() => partien.Partien.FirstOrDefault()?.Platz == 4, 20), $"Platzierung gelesen: {partien.Partien.FirstOrDefault()?.Platz?.ToString() ?? "keine"}");
        }
        finally
        {
            state.Shutdown();
            spiel.StandardInput.Close();
            if (!spiel.WaitForExit(3000)) spiel.Kill();
        }
    }

    private static double Unterschied(Bitmap a, Bitmap b)
    {
        int n = 0, anders = 0;
        for (int y = 0; y < a.Height; y += 6)
            for (int x = 0; x < a.Width; x += 6, n++)
            {
                var (p, q) = (a.GetPixel(x, y), b.GetPixel(x, y));
                if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 60) anders++;
            }
        return anders / (double)n;
    }

    private static void Zusammen(string ziel, DataStore store, int breite, int hoehe)
    {
        double s = 1920.0 / breite;
        using var bild = Zeichner.Zeichne(store, Mitte(store), 1920, 1080);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawImage(AlsWpf(bild), new Rect(0, 0, 1920, 1080));
            foreach (var w in System.Windows.Application.Current.Windows.OfType<Window>().Where(w => w.IsVisible).OrderBy(w => w is OverlayWindow))
            {
                if (w is not (OverlayWindow or BoardOverlayWindow)) continue;
                var r = Render(w, w is BoardOverlayWindow ? s : 1);
                dc.DrawImage(r, new Rect(w.Left * s, w.Top * s, w is BoardOverlayWindow ? w.ActualWidth * s : w.ActualWidth, w is BoardOverlayWindow ? w.ActualHeight * s : w.ActualHeight));
            }
        }
        var fertig = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
        fertig.Render(v);
        Schreibe(fertig, Path.Combine(ziel, "windows-in-game.jpg"));
    }
}
