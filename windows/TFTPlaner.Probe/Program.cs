using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace TFTPlaner.Probe;

public static partial class Program
{
    private static readonly string Ressourcen = Path.Combine(AppContext.BaseDirectory, "Resources");
    private static int _fehler;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "spiel") return Spiel(int.Parse(args[1]), int.Parse(args[2]));
        if (args.FirstOrDefault() == "ocr") return OcrAsync().GetAwaiter().GetResult() ? 0 : 1;
        if (args.FirstOrDefault() == "film") return Filme((IntPtr)long.Parse(args[1]), int.Parse(args[2]), args[3], args.Length > 4);
        var ziel = Path.GetFullPath(args.ElementAtOrDefault(0) ?? "bilder");
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Directory.CreateDirectory(ziel);
        var arbeit = Directory.CreateTempSubdirectory("tft-probe-").FullName;
        AppSettings.SettingsPath = Path.Combine(arbeit, "settings.json");
        Environment.SetEnvironmentVariable("PROBE_LOG", Path.Combine(arbeit, "claude.log"));
        CliHelper.NurOrdner = AppContext.BaseDirectory;

        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("/TFT-Planer;component/Stil.xaml", UriKind.Relative) };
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
        return new Szene(runde, comp, comp.IndexForRound(Runde.Parse(runde)!), bank, ["Olaf", "Taric", "Ekko", "Kayle", "Graves"], 6, 54,
            Items: new() { ["gnar"] = ["da_guinsoosrageblade", "da_krakensfury"], ["taric"] = ["da_gargoylestoneplate"] },
            Lager: ["da_component_recurvebow", "da_component_sparringgloves"]);
    }

    private static Szene Anfang(DataStore store) => Mitte(store, "2-1") with
    {
        Bank = new() { [2] = "gnar" }, Shop = ["Kennen", "Draven", "Gnar", "Taric", "Ekko"], Level = 4, Gold = 12, Items = null, Lager = null
    };

    private static readonly string[] Augmentwahl = ["Dummify", "Investment Strategy", "Stats On Stats"];

    private static Szene Kampf(DataStore store) => Mitte(store) with { Kampf = true };

    private static int Spiel(int breite, int hoehe)
    {
        var store = Daten();
        var engine = Daten();
        engine.Waehle(CoachStil.Engine);
        var fenster = new Forms.Form { FormBorderStyle = Forms.FormBorderStyle.None, StartPosition = Forms.FormStartPosition.Manual, Bounds = new Rectangle(0, 0, breite, hoehe), ShowInTaskbar = false };
        var bild = new Forms.PictureBox { Dock = Forms.DockStyle.Fill, Image = Zeichner.Zeichne(store, Mitte(store), breite, hoehe) };
        fenster.Controls.Add(bild);
        fenster.Shown += (_, _) => _ = Task.Run(() =>
        {
            while (Console.ReadLine() is { } zeile)
            {
                var s = zeile.StartsWith("tafel ") ? Tafelszene(engine, zeile.Split(' ')) : zeile.StartsWith("engine ") ? Engineszene(engine, Enginelagen[zeile[7..]]) : zeile switch { "verkauft" => Mitte(store, ohneLillia: true), "ende" => Mitte(store) with { Ende = 4 }, "start" => Anfang(store), "augment" => Anfang(store) with { Augments = Augmentwahl }, "kampf" => Kampf(store), _ => Mitte(store, zeile) };
                fenster.Invoke(() => bild.Image = Zeichner.Zeichne(store, s, breite, hoehe));
            }
            fenster.Invoke(fenster.Close);
        });
        Forms.Application.Run(fenster);
        return 0;
    }

    private static int Filme(IntPtr fenster, int prozess, string pfad, bool vomBildschirm)
    {
        FilmAufnahme.NurBildschirm = vomBildschirm;
        try { FilmAufnahme.StarteAsync(fenster, prozess, pfad).GetAwaiter().GetResult(); }
        catch (Exception e)
        {
            Console.WriteLine(e.Message);
            return 1;
        }
        Console.WriteLine("laeuft");
        Thread.Sleep(60000);
        return 0;
    }

    private sealed record FilmBefund(double Dauer, int Breite, int Hoehe, long Bytes, List<Bitmap> Bilder);

    private static Task<FilmBefund> PruefeFilmAsync(string pfad, params double[] stellen) => Task.Run(() =>
    {
        using var leser = new FilmLeser(pfad);
        double dauer = leser.Dauer();
        var bilder = new List<Bitmap>();
        foreach (var anteil in stellen)
        {
            using var bild = leser.Bild(anteil * dauer);
            if (bild is null) continue;
            using var daten = bild.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            using var strom = new MemoryStream(daten.ToArray());
            using var roh = new Bitmap(strom);
            bilder.Add(new Bitmap(roh));
        }
        foreach (var ausfall in leser.Ausfaelle) Console.WriteLine($"Zweiter Versuch für ein Bild: {ausfall}");
        return new FilmBefund(dauer, leser.Breite, leser.Hoehe, new FileInfo(pfad).Length, bilder);
    });

    private static async Task<(string Pfad, DateTime Beginn)?> AbbruchAsync(Process aufnahme, string pfad)
    {
        var zeile = await aufnahme.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
        if (zeile != "laeuft")
        {
            Soll(false, $"Zweite Aufnahme startet: {zeile}");
            return null;
        }
        var beginn = DateTime.Now;
        await Task.Delay(16000);
        aufnahme.Kill();
        aufnahme.WaitForExit(5000);
        return (pfad, beginn);
    }

    private static Task<string> FilmgrundAsync(string pfad) => Task.Run(() =>
    {
        try
        {
            using var leser = new FilmLeser(pfad);
            var bilder = Enumerable.Range(0, 20).Where(s => { using var b = leser.Bild(s); return b is not null; }).ToList();
            return $"Bilder bei {string.Join(",", bilder)} s, {string.Join("; ", leser.Ausfaelle)}";
        }
        catch (Exception e) { return e.Message; }
    });

    private static async Task AnalyseAsync(string ziel, string arbeit, DataStore store, ScreenService ocr, string video)
    {
        var ordner = Path.Combine(arbeit, "training");
        var partien = new PartienSpeicher(ordner);
        var state = new AppState(store, ocr, new AppSettings { Sprache = "en", CompIndex = 2 }, Dispatcher.CurrentDispatcher, partien);
        for (int i = 0; i < 5; i++)
        {
            var beginn = DateTime.Now.AddSeconds((i - 6) * 5400);
            FilmTeil? film = null;
            if (i == 4)
            {
                Directory.CreateDirectory(state.Film.Ordner);
                File.Copy(video, Path.Combine(state.Film.Ordner, "probe.mp4"));
                film = new FilmTeil("probe.mp4", beginn.AddSeconds(15));
            }
            TFTPlaner.Tests.Uebungspartie.Spiele(store, partien, state.Rekorder, store.Plan.Comps[2], beginn, i < 4, new[] { 6, 5, 3, 7, 6 }[i], film);
        }
        var log = Path.Combine(arbeit, "claude.log");
        state.AnalyseAktiv = false;
        _ = state.BewacheAnalysenAsync(TimeSpan.FromMilliseconds(300));
        await Task.Delay(1500);
        Soll(state.Analysen.Akte.Analysen.Count == 0 && !state.Analysen.Beschaeftigt, "Ausgeschaltet läuft keine Analyse");
        state.AnalyseAktiv = true;
        await Task.Delay(1500);
        Soll(state.Analysen.Akte.Analysen.Count == 0 && !state.Analysen.Beschaeftigt, "Einschalten holt übersprungene Partien nicht nach");
        state.Settings.AnalyseAb = null;
        Soll(await WarteAsync(() => state.Analysen.Akte.Analysen.Count == 5, 60), $"Fünf Partien automatisch analysiert: {state.Analysen.Akte.Analysen.Count} {string.Join("; ", state.Analysen.Fehler.Values)}");
        var protokoll = File.ReadAllText(log);
        bool mitVideo = protokoll.Contains("Die Bilder stammen aus dem Video der Partie."), mitRunden = protokoll.Contains("Das Bild zeigt von links nach rechts");
        Soll(mitVideo && mitRunden, $"Analyse bekommt Videobögen oder Rundenbilder: Video {mitVideo}, Runden {mitRunden}{(mitVideo && mitRunden ? "" : " | " + await FilmgrundAsync(Path.Combine(state.Film.Ordner, "probe.mp4")))}");
        Soll(protokoll.Contains("\"art\":\"ANALYSE\""), "Nachgestellte Antwort für ANALYSE");
        if (File.Exists($"{log}-ANALYSE.jpg")) File.Copy($"{log}-ANALYSE.jpg", Path.Combine(ziel, "pruef-analysebild.jpg"), true);
        var haupt = new MainWindow(state) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
        haupt.Show();
        foreach (var sprache in new[] { AppLanguage.En, AppLanguage.De })
        {
            var name = sprache == AppLanguage.En ? "en" : "de";
            state.Language = sprache;
            state.Seite = Seite.Analyse;
            await RuheAsync();
            Schreibe(Render(haupt, 1), Path.Combine(ziel, $"pruef-analysen-{name}.png"));
            state.Seite = Seite.Partien;
            await RuheAsync();
            Schreibe(Render(haupt, 1), Path.Combine(ziel, $"pruef-verlauf-analyse-{name}.png"));
        }
        state.Language = AppLanguage.En;
        var fenster = new PartieFenster(state, partien.Partien[0]) { Owner = haupt };
        fenster.Show();
        fenster.Waehle(0);
        fenster.Spieler?.Umschalten();
        Soll(await WarteAsync(() => fenster.Spieler is { Bilder: > 0 } s && s.Stelle > TimeSpan.FromSeconds(1), 20), $"Video läuft im Analysefenster: {fenster.Spieler?.Stelle}, {fenster.Spieler?.Fehler ?? "ohne Fehler"}");
        fenster.Spieler?.Umschalten();
        fenster.Spieler?.Setze(TimeSpan.FromSeconds(4));
        await RuheAsync();
        Soll(await WarteAsync(() => ZeigtVideo(fenster, Render(fenster, 1)), 10), "Analysefenster zeigt ein echtes Videobild");
        Schreibe(Render(fenster, 1), Path.Combine(ziel, "windows-review.png"));
        fenster.Close();
        haupt.Close();
        await Task.Delay(1000);
        var zuletzt = partien.Partien[0].Id;
        state.LoeschePartie(zuletzt);
        Soll(state.Rekorder.Lade(zuletzt) is null && state.Analysen.Analyse(zuletzt) is null && partien.Partien.Count == 4 && !File.Exists(Path.Combine(state.Film.Ordner, "probe.mp4")), "Partie löschen nimmt Video, Mitschnitt und Analyse mit");
        state.Shutdown();
    }

    private static async Task<bool> OcrAsync()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var store = Daten();
        var ocr = new ScreenService();
        var bilder = new List<(Bitmap Bild, Szene S, double F, bool Kern)>();
        foreach (var schrift in new[] { "Cambria", "Times New Roman", "Segoe UI" })
            foreach (var hoehe in new[] { 900, 1080, 1440 })
                foreach (var (r, l, muenzen, folge, stand, hp, kern) in new[] { ("2-1", 4, 8, -2, "2/10", 100, true), ("3-2", 6, 54, 4, "10/36", 74, true), ("4-7", 8, 31, 12, "36/68", 47, true), ("5-1", 9, 0, -5, "0/68", 7, true), ("1-3", 3, 17, 0, "2/6", 100, true), ("4-1", 7, 7, 3, "10/60", 3, false) })
                {
                    var s = Mitte(store, r) with { Level = l, Gold = muenzen, Schrift = schrift, Serie = folge, Xp = stand, Hp = hp };
                    bilder.Add((Zeichner.Zeichne(store, s, hoehe * 16 / 9, hoehe), s, hoehe / 1080.0, kern));
                }
        Rectangle F(double f, int x, int y, int w, int h) => new((int)(x * f), (int)(y * f), (int)(w * f), (int)(h * f));
        int runde = 0, level = 0, gold = 0, serien = 0, xp = 0, leben = 0;
        int falsch = 0;
        var fehl = new List<string>();
        var fehlStand = new List<string>();
        foreach (var (b, s, f, kern) in bilder)
        {
            using var oben = b.Clone(F(f, 680, 0, 360, 60), b.PixelFormat);
            using var unten = b.Clone(new Rectangle((int)(b.Width * 0.08), b.Height - (int)(b.Height * 0.26), (int)(b.Width * 0.84), (int)(b.Height * 0.26)), b.PixelFormat);
            var mitXp = (await ocr.RecognizeShopAndHudAsync(unten, store, true)).Wert;
            int sollXp = int.Parse(s.Xp!.Split('/')[0]);
            var ort = $"{s.Schrift} {b.Height} {s.Runde} Lvl {s.Level}";
            if (mitXp.Xp == sollXp) xp++; else fehlStand.Add($"{ort}: XP Soll {s.Xp} Ist {mitXp.Xp?.ToString() ?? "nichts"} (Level gelesen {mitXp.Level?.ToString() ?? "nichts"})");
            using var liste = b.Clone(ScreenService.HpFeld(new Rectangle(0, 0, b.Width, b.Height)), b.PixelFormat);
            var hp = await ocr.RecognizeHpAsync(liste);
            if (hp == s.Hp) leben++; else fehlStand.Add($"{ort}: HP Soll {s.Hp} Ist {hp?.ToString() ?? "nichts"} aus {string.Join(" ", (await ocr.HpWoerterAsync(liste, 3)).Where(z => z.NurPosition).Select(z => $"[{z.Text}|{885 + z.X * 115:0}|{140 + z.Y * 620:0}|{z.Breite * 115:0}x{z.Hoehe * 620:0}]"))}");
            if (!kern) continue;
            var r = (await ocr.RecognizeRoundAsync(oben)).Wert?.Text;
            var hud = (await ocr.RecognizeShopAndHudAsync(unten, store)).Wert;
            if (r == s.Runde) runde++; else fehl.Add($"{s.Runde}:{r}");
            if (hud.Level == s.Level) level++; else fehl.Add($"L{s.Level}:{hud.Level}");
            if (hud.Gold == s.Gold) gold++;
            else
            {
                fehl.Add($"G{s.Gold}:{hud.Gold} ({s.Schrift} {b.Height}: {ocr.Muenzstand(unten)})");
                unten.Save(Path.Combine(Directory.CreateDirectory("probe").FullName, $"gold-{s.Gold}-{s.Schrift}-{b.Height}.png".Replace(' ', '-')), System.Drawing.Imaging.ImageFormat.Png);
            }
            using var farbig = ScreenService.ToImage(unten);
            var serie = await ocr.RecognizeStreakAsync(unten, farbig, SerieLeser.Streifen);
            if (serie?.Wert == s.Serie) serien++; else fehl.Add($"S{s.Serie}:{serie?.Wert}");
            falsch += serie is not null && Math.Sign(serie.Wert) != Math.Sign(s.Serie) ? 1 : 0;
        }
        int n = bilder.Count(x => x.Kern), augments = 0;
        foreach (var hoehe in new[] { 900, 1080, 1440 })
        {
            using var b = Zeichner.Zeichne(store, Anfang(store) with { Augments = Augmentwahl }, hoehe * 16 / 9, hoehe);
            using var feld = b.Clone(ScreenService.AugmentFeld(new Rectangle(0, 0, b.Width, b.Height)), b.PixelFormat);
            var namen = (await ocr.RecognizeAugmentsAsync(feld, store.Strategie)).Select(k => k.Info.Name).ToList();
            if (namen.SequenceEqual(Augmentwahl)) augments++; else fehl.Add($"A{hoehe}:{string.Join(",", namen)}");
        }
        bool gut = new[] { runde, level, gold, serien }.Min() >= n * 0.95 && falsch == 0 && augments == 3;
        Console.WriteLine($"{(gut ? "OK    " : "FEHLER")} OCR Runde {runde}, Level {level}, Gold {gold}, Serie {serien} von {n}, Augments {augments} von 3 | {string.Join(" ; ", fehl.Take(20))}");
        bool standGut = Math.Min(xp, leben) >= bilder.Count * 0.95;
        Console.WriteLine($"{(standGut ? "OK    " : "FEHLER")} OCR XP {xp}, HP {leben} von {bilder.Count} | {string.Join(" ; ", fehlStand.Take(30))}");
        return gut && standGut;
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

    private static IEnumerable<T> Nachfahren<T>(DependencyObject wurzel) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(wurzel); i++)
        {
            var kind = VisualTreeHelper.GetChild(wurzel, i);
            if (kind is T t) yield return t;
            foreach (var n in Nachfahren<T>(kind)) yield return n;
        }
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

    private static PartienSpeicher DemoVerlauf(DataStore store, string ordner, bool beideCoaches = false, bool voll = false)
    {
        var sp = new PartienSpeicher(ordner);
        var c = store.Plan.Comps.ToList();
        if (voll) c.AddRange(Enumerable.Range(0, 10).Select(i =>
        {
            var vorlage = store.Plan.Comps[i % store.Plan.Comps.Count];
            var unit = vorlage.Board[(i + 3) % vorlage.Board.Count];
            return vorlage with { Name = $"{unit.Name} und {vorlage.Board[i % 3].Name} {i + 1}", En = null, Items = [vorlage.Items[0] with { Unit = unit }] };
        }));
        var spiele = new (int Comp, int? Danach, int? Platz, string Ende, int Level, int Vor, int Dauer)[]
        {
            (4, null, 6, "5-3", 8, 98, 31), (0, null, 2, "6-5", 9, 75, 37), (1, null, 5, "5-5", 7, 51, 33), (2, 3, 3, "6-2", 8, 27, 35), (2, null, 1, "6-6", 9, 3, 38)
        };
        if (voll) spiele = [.. Enumerable.Range(5, 11).Select(i => (i, i % 4 == 0 ? (int?)(i - 1) : null, i == 7 ? (int?)null : i % 8 + 1, "5-5", 8, 100 + (15 - i) * 4, 33)), .. spiele];
        foreach (var s in spiele)
        {
            var start = new DateTime(2026, 12, 27, 21, 10, 0).AddHours(-s.Vor);
            void Runde(int comp, string r, int level, int minute, bool bild)
            {
                var runde = TFTPlaner.Runde.Parse(r)!;
                sp.NeueRunde(runde, c[comp], store.Plan.Patch, level, 50, start.AddMinutes(minute), beideCoaches ? s.Comp == 0 || s.Danach is not null ? CoachStil.Sologesang : CoachStil.Normal : null);
                if (bild) sp.MerkeBild(Jpg(store, new Szene(r, c[comp], c[comp].IndexForRound(runde), new() { [2] = "olaf", [4] = "taric" }, ["Olaf", "Taric", "Ekko", "Kayle", "Graves"], level, 32)), c[comp]);
            }
            Runde(s.Comp, "2-1", 4, 4, s.Danach is not null);
            if (voll && s.Danach is int e) Runde(e - 1, "3-2", 6, 12, false);
            if (s.Danach is int d) Runde(d, "4-2", 7, 20, false);
            int zuletzt = s.Danach ?? s.Comp;
            Runde(zuletzt, s.Ende, s.Level, s.Dauer - 1, true);
            var ende = Jpg(store, new Szene(s.Ende, c[zuletzt], 0, [], [], s.Level, 0, s.Platz));
            if (s.Platz is null) continue;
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
        Soll(CliHelper.FindCli("claude") == Path.Combine(AppContext.BaseDirectory, "claude.cmd") && CliHelper.FindCli("codex") is null, "Nur der nachgestellte Coach ist erreichbar");
        var schirm = Forms.Screen.PrimaryScreen!.Bounds;
        Console.WriteLine($"Bildschirm {schirm.Width}x{schirm.Height}, Windows {Environment.OSVersion.Version}");

        var einstellungen = new AppSettings { Sprache = "en", CompIndex = 2, BoardAktiv = true, Skala = 1.0 };
        var demo = DemoVerlauf(store, Path.Combine(arbeit, "demo"));
        Soll(demo.Partien.Count == 5 && demo.Partien[0].Platz == 1, "Demo-Verlauf mit fünf Partien");
        var schau = new AppState(store, ocr, einstellungen, Dispatcher.CurrentDispatcher, demo);
        var haupt = new MainWindow(schau) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
        haupt.Show();
        await Task.Delay(1500);
        await RuheAsync();
        Schreibe(Render(haupt, 2), Path.Combine(ziel, "windows-comps.png"));
        List<System.Windows.Controls.Button> Rundenknoepfe() => Nachfahren<System.Windows.Controls.Button>(haupt).Where(b => Equals(b.Tag, CompsSeite.RundenMarke)).ToList();
        var seite = Nachfahren<CompsSeite>(haupt).Single();
        Soll(Rundenknoepfe().Count == schau.Comp.Phasen.Count && seite.Runde == schau.Comp.Phasen.Count - 1, $"Comps zeigt alle Runden und beginnt beim fertigen Brett: {Rundenknoepfe().Count}");
        Rundenknoepfe()[1].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await Task.Delay(800);
        await RuheAsync();
        int belegt = Nachfahren<System.Windows.Controls.Border>(Nachfahren<System.Windows.Controls.Canvas>(seite).Single(c => Equals(c.Tag, CompsSeite.BrettMarke))).Count(b => b.Background is ImageBrush);
        Soll(seite.Runde == 1 && schau.PhaseIndex == 0 && belegt == schau.Comp.CurrentLayout(1).Count, $"Klick auf eine Runde zeigt ihr Brett und ändert den Coach nicht: {belegt} Units");
        Schreibe(Render(haupt, 1), Path.Combine(ziel, "fenster-runde-en.png"));
        foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
        {
            schau.Language = sprache;
            schau.Seite = Seite.Einstellungen;
            haupt.Height = sprache == AppLanguage.De ? 1060 : 860;
            await RuheAsync();
            Schreibe(Render(haupt, 1), Path.Combine(ziel, $"fenster-einstellungen-{(sprache == AppLanguage.De ? "de" : "en")}.png"));
        }
        await TeilenbilderAsync(schau, haupt, ziel);
        schau.Seite = Seite.Einstellungen;
        await RuheAsync();
        foreach (var name in new[] { "LiveCheckBox", "AutoRoundCheckBox", "BoardHexCheckBox", "MerkenCheckBox", "ChancenCheckBox", "StellungCheckBox", "CompSucheCheckBox", "TafelCheckBox", "LockCheckBox" })
        {
            var schalter = (System.Windows.Controls.CheckBox)haupt.FindName(name);
            Func<bool> wert = name switch
            {
                "LiveCheckBox" => () => schau.LiveAktiv, "AutoRoundCheckBox" => () => schau.AutoBeiRunde, "BoardHexCheckBox" => () => schau.BoardAktiv, "MerkenCheckBox" => () => schau.GegnerMerken,
                "ChancenCheckBox" => () => schau.Gewinnchancen, "StellungCheckBox" => () => schau.StellungAktiv, "CompSucheCheckBox" => () => schau.CompSuche, "TafelCheckBox" => () => schau.TafelAktiv, _ => () => schau.Gesperrt
            };
            bool vorher = wert(), gezeigt = schalter.IsChecked == vorher;
            void Klick()
            {
                schalter.IsChecked = schalter.IsChecked != true;
                schalter.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }
            Klick();
            bool gewechselt = wert() != vorher;
            Klick();
            Soll(gezeigt && gewechselt && wert() == vorher, $"Einstellung {name} schaltet hin und zurück");
        }
        schau.Seite = Seite.Comps;
        schau.CoachStil = CoachStil.Engine;
        await Task.Delay(2500);
        await RuheAsync();
        Schreibe(Render(haupt, 1), Path.Combine(ziel, "fenster-engine-en.png"));
        schau.CoachStil = CoachStil.Normal;
        haupt.Width = 1100;
        haupt.Height = 640;
        await RuheAsync();
        Schreibe(Render(haupt, 1), Path.Combine(ziel, "fenster-klein-en.png"));
        haupt.Width = 1280;
        haupt.Height = 860;
        await RuheAsync();
        SchreibeBildschirm(Path.Combine(ziel, "desktop-comps.png"));
        schau.Rang = Rang.Meister;
        await RuheAsync();
        Schreibe(Render(haupt, 1), Path.Combine(ziel, "pruef-rang-meister.png"));
        schau.Rang = Rang.Ohne;
        var wahl = (System.Windows.Controls.ListBox)haupt.FindName("CoachStilList");
        Soll(wahl.SelectedIndex == 0 && schau.CoachStil == CoachStil.Normal, "Normaler Coach ist die Vorgabe");
        wahl.SelectedIndex = 1;
        await RuheAsync();
        Soll(schau.CoachStil == CoachStil.Sologesang && schau.CoachWissen.Denkweise.Count > 0 && schau.Settings.CoachStil == "sologesang", "Coach Sologesang gewählt und gespeichert");
        Schreibe(Render(haupt, 1), Path.Combine(ziel, "pruef-coach-sologesang.png"));
        var beide = new AppState(store, ocr, new AppSettings { Sprache = "de" }, Dispatcher.CurrentDispatcher, DemoVerlauf(store, Path.Combine(arbeit, "beide"), true)) { Seite = Seite.Partien };
        var vergleich = new MainWindow(beide) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
        vergleich.Show();
        await RuheAsync();
        Schreibe(Render(vergleich, 1), Path.Combine(ziel, "pruef-coach-vergleich.png"));
        vergleich.Close();
        foreach (var (sprache, breite) in new[] { (AppLanguage.De, 1280), (AppLanguage.En, 1100) })
        {
            var kurz = sprache == AppLanguage.De ? "de" : "en";
            var voll = new AppState(store, ocr, new AppSettings { Sprache = kurz }, Dispatcher.CurrentDispatcher, DemoVerlauf(store, Path.Combine(arbeit, "voll-" + kurz), true, true)) { Seite = Seite.Partien };
            var fenster = new MainWindow(voll) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0, Width = breite };
            fenster.Show();
            await RuheAsync();
            var zeilen = Nachfahren<System.Windows.Controls.DockPanel>(fenster).Where(z => Equals(z.Tag, PartienView.ZeilenMarke)).ToList();
            var filter = Nachfahren<System.Windows.Controls.StackPanel>(fenster).Single(f => Equals(f.Tag, PartienView.FilterMarke));
            var sicht = Nachfahren<PartienView>(fenster).Single();
            var letzter = filter.Children[^1];
            double rand = letzter.TranslatePoint(new System.Windows.Point(letzter.RenderSize.Width, 0), sicht).X;
            Soll(zeilen.Count == 16 && voll.Partien.Partien.Any(p => p.Platz is null) && voll.Partien.Partien.Any(p => p.Comps.Count > 2) && filter.Children.Count == 10 && zeilen.All(z => z.ActualHeight <= 57) && filter.ActualHeight <= 33 && rand <= sicht.ActualWidth,
                $"Verlauf bleibt bei vielen Partien ruhig: {zeilen.Count} Zeilen, höchste {zeilen.Max(z => z.ActualHeight):0}, Filter {filter.ActualHeight:0} hoch bis {rand:0} von {sicht.ActualWidth:0}");
            Schreibe(Render(fenster, 1), Path.Combine(ziel, $"pruef-verlauf-voll-{kurz}.png"));
            if (sprache == AppLanguage.En)
            {
                ((System.Windows.Controls.Button)filter.Children[1]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await RuheAsync();
                Schreibe(Render(fenster, 1), Path.Combine(ziel, "pruef-verlauf-filter-en.png"));
            }
            fenster.Close();
        }
        wahl.SelectedIndex = 0;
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
        await StartUndRivalenAsync(ziel, arbeit, store, ocr, schirm);
        await EngineAsync(ziel, arbeit, ocr, schirm);
        await MitspielerAsync(ziel, arbeit, ocr, schirm);
        await ZugbilderAsync(ziel, arbeit, ocr);
        await StellungAsync(ziel, arbeit, ocr, schirm);
        await ChancenAsync(ziel, arbeit, ocr, schirm);
        await TafelAsync(ziel, arbeit, ocr, schirm);
    }

    private static async Task PartieAsync(string ziel, string arbeit, DataStore store, ScreenService ocr, Rectangle schirm)
    {
        int breite = Math.Min(schirm.Width, schirm.Height * 16 / 9), hoehe = breite * 9 / 16;
        using var spiel = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"spiel {breite} {hoehe}") { RedirectStandardInput = true })!;
        var partien = new PartienSpeicher(Path.Combine(arbeit, "echt"));
        var state = new AppState(store, ocr, new AppSettings { Sprache = "en", CompIndex = 2, BoardAktiv = true, OverlayLeft = 24, OverlayTop = 56 }, Dispatcher.CurrentDispatcher, partien);
        Process? zweite = null;
        Task<(string Pfad, DateTime Beginn)?>? abbruch = null;
        var uhr = new Stopwatch();
        string? video = null;
        try
        {
            Soll(await WarteAsync(() => GameWindow.FindBounds() is not null, 15), "Spielfenster gefunden");
            state.Start();
            uhr.Start();
            Soll(await WarteAsync(() => state.Runde?.Text == "3-2", 20), $"Runde gelesen: {state.Runde?.Text ?? "keine"}");
            Soll(await WarteAsync(() => state.OcrStand?.ShopAlle.Count == 5, 10), $"Shop gelesen: {string.Join(", ", state.OcrStand?.ShopAlle ?? [])}");
            Soll(state.OcrStand is { Level: 6, Gold: 54 }, $"Level und Gold gelesen: {state.OcrStand?.Level}, {state.OcrStand?.Gold}");
            Soll(await WarteAsync(() => state.Serie is { Flamme: Flamme.Sieg, Zahl: 4 }, 10), $"Rote Flamme als Siegesserie gelesen: {state.Serie?.Text(AppLanguage.De) ?? "nichts"}");
            var erwartet = BoardTrapez.Standard().PlacedOn(new NormRect(0, 0, breite / (double)schirm.Width, hoehe / (double)schirm.Height));
            Soll(state.BoardTrapez.DistanceTo(erwartet) < 0.002, "Hexfelder liegen auf dem Spielfenster");

            Soll(await WarteAsync(() => state.Verkauf.Count == 2 && state.VerkaufSichtbar.Count == 2, 30), $"Coach antwortet, Verkaufsmarken: {string.Join(", ", state.Verkauf.Select(v => $"{v.Platz} {v.Unit}"))}");
            Soll(state.Rat is { Schritt: "Buy Olaf and Taric" } && state.Fehlt.Count > 0, $"Empfehlung in {state.Rat?.DauerMs} ms, Fehler: {state.CoachFehler ?? "keiner"}");
            Soll(Bildsprache.Offen(state.Rat!, 6, store) is { Count: 3 } offen && offen.All(a => a.Unit?.Bild != "vayne") && Bildsprache.Items(state.Rat!.ItemsTipp, store) is { Count: 2 }, "Ablauf und Items kommen als Bilder an");
            Soll(state.Einkaufsliste is { VomCoach: true } e && e.Units.Select(u => u.Bild).SequenceEqual(["olaf", "taric"]), $"Kaufen zeigt nur die Units des Coachs: {string.Join(", ", state.Einkaufsliste.Units.Select(u => u.Name))}, im Shop {string.Join(", ", state.OcrStand?.ShopAlle ?? [])}");
            var protokoll = File.Exists(Path.Combine(arbeit, "claude.log")) ? File.ReadAllText(Path.Combine(arbeit, "claude.log")) : "";
            Soll(protokoll.Contains("Belegt sind genau die Pl\u00e4tze 1, 3, 5."), "Bankbild und belegte Plätze kommen beim Coach an");
            foreach (var art in new[] { "LAGE", "DETAILS" })
                if (File.Exists(Path.Combine(arbeit, $"claude.log-{art}.jpg"))) File.Copy(Path.Combine(arbeit, $"claude.log-{art}.jpg"), Path.Combine(ziel, $"pruef-coach-{art}.jpg"), true);

            Soll(await WarteAsync(() => state.Film.Laeuft, 30), $"Video wird aufgenommen: {state.Film.Fehler ?? "ohne Fehler"}");
            Console.WriteLine($"Aufnahme: Hardware {state.Film.Aufnahme?.Hardware}, Ton {state.Film.Aufnahme?.MitTon}");
            if (GameWindow.FindWindow() is { } fensterSpiel)
            {
                var pfad = Path.Combine(arbeit, "abbruch.mp4");
                zweite = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"film {fensterSpiel.Handle} {fensterSpiel.Pid} \"{pfad}\" bildschirm") { RedirectStandardOutput = true })!;
                abbruch = AbbruchAsync(zweite, pfad);
            }

            var items = state.ItemRat;
            string Stand(Traeger t) => $"{t.Unit}{(t.Sicher ? "" : "?")} = {store.Items.Namen(t.Items)}";
            Soll(state.ItemLage?.Traeger.Select(t => t.Unit).Order().SequenceEqual(["gnar", "taric"]) == true, $"Getragene Items gelesen: {string.Join("; ", state.ItemLage?.Traeger.Select(Stand) ?? [])}");
            Soll(items?.Status.SelectMany(k => k).Count(s => s.Zustand == ItemZustand.Da) == 3, "Getragene Items sind abgehakt");
            Soll(items?.Schritte.Select(s => $"{s.Item.Bild}>{s.Unit.Bild}").SequenceEqual(["da_lastwhisper>gnar"]) == true, $"Bauschritt: {string.Join("; ", items?.Schritte.Select(s => $"{s.Item.Name} auf {s.Unit.Name}") ?? [])}");
            Soll(protokoll.Contains("schon getragen: ") && protokoll.Contains("Guinsoo's Rageblade, Kraken's Fury"), "Coach erf\u00e4hrt die getragenen Items");

            await RuheAsync();
            Zusammen(ziel, store, breite, hoehe);
            SchreibeBildschirm(Path.Combine(ziel, "pruef-aufnahme.png"));
            var leisten = System.Windows.Application.Current.Windows.OfType<OverlayWindow>().ToDictionary(w => w.Teil);
            var (coach, plan) = (leisten[OverlayTeil.Coach], leisten[OverlayTeil.Plan]);
            Soll(coach.IsVisible && plan.IsVisible && !new Lage(coach.Left, coach.Top, coach.Width, coach.Height).Schneidet(new Lage(plan.Left, plan.Top, plan.Width, plan.Height)), "Coach und Plan stehen in zwei getrennten Fenstern");
            var (planLinks, coachLinks) = (plan.Left, coach.Left);
            plan.Left += 90;
            await RuheAsync();
            Soll(coach.Left == coachLinks && state.OverlayLage(OverlayTeil.Plan).X == planLinks + 90 && state.OverlayLage(OverlayTeil.Coach).X == coachLinks, "Plan l\u00e4sst sich allein verschieben, Lage gespeichert");
            state.LiveAktiv = false;
            await RuheAsync();
            Soll(!coach.IsVisible && plan.IsVisible, "Ohne Live-Feedback bleibt nur der Plan");
            state.LiveAktiv = true;
            await RuheAsync();
            Soll(coach.IsVisible && plan.IsVisible && !coach.Rechteck.Schneidet(plan.Rechteck), "Mit Live-Feedback kommt der Coach zur\u00fcck, der Plan weicht aus");
            var (hoch, oben) = (coach.Height, coach.Top);
            state.Skala = OverlayStil.SchriftMin;
            await RuheAsync();
            var klein = coach.Height;
            Soll(hoch > klein * 1.1 && coach.Top == oben, $"Coach w\u00e4chst mit der Schrift: {klein} auf {hoch}");
            state.Skala = 1.6;
            await RuheAsync();
            Soll(coach.Height >= hoch * 0.95 && coach.Height <= SystemParameters.PrimaryScreenHeight && coach.Top >= 0 && coach.Top + coach.Height <= SystemParameters.PrimaryScreenHeight + 1, $"Gro\u00dfe Schrift bleibt auf dem Bildschirm: {coach.Height} von {SystemParameters.PrimaryScreenHeight}");
            state.Skala = 1.1;
            await RuheAsync();
            Soll(coach.Height == hoch && coach.Top == oben, "Coach schrumpft wieder auf den Inhalt");
            double unten = schirm.Height / VisualTreeHelper.GetDpi(coach).DpiScaleY;
            coach.Top = unten - hoch - 10;
            await RuheAsync();
            state.Skala = 1.6;
            await RuheAsync();
            Soll(Math.Abs(coach.Top + coach.Height - unten) < 1, "Am unteren Rand weicht das Fenster nach oben aus");
            state.Skala = 1.1;
            await RuheAsync();
            Soll(Math.Abs(coach.Top - (unten - hoch - 10)) < 1, "Danach steht es wieder an seinem Platz");
            coach.Top = oben;
            await RuheAsync();
            foreach (var (name, fenster, b, schrift, deck, schmal) in new[]
            {
                ("standard", coach, 650, 1.1, 0.95, false), ("hoch", coach, 427, 1.1, 0.95, false), ("durchsichtig", coach, 427, 1.1, 0.3, false), ("gross", coach, 760, 1.6, 0.75, false), ("schmal", coach, 520, 1.1, 0.95, true),
                ("plan-standard", plan, 650, 1.1, 0.95, false), ("plan-hoch", plan, 427, 1.1, 0.3, false), ("plan-gross", plan, 650, 1.6, 0.95, false), ("plan-schmal", plan, 520, 1.1, 0.95, true)
            })
            {
                (state.Schmal, state.Skala, state.Deckkraft) = (schmal, schrift, deck);
                fenster.Width = b;
                await RuheAsync();
                Schreibe(AufSpiel(Render(fenster, 2)), Path.Combine(ziel, $"pruef-leiste-{name}.png"));
            }
            (state.Schmal, state.Skala, state.Deckkraft) = (false, 1.1, 0.95);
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

            var dauer = uhr.Elapsed.TotalSeconds;
            await state.Film.Fertigstellung;
            var videos = state.Rekorder.Videos(partien.Partien[0].Id);
            Soll(!state.Film.Laeuft && videos.Count == 1 && state.Film.Fehler is null, $"Ein durchgehendes Video gehört zur Partie: {videos.Count}, {state.Film.Fehler ?? "ohne Fehler"}");
            if (videos.Count >= 1)
            {
                video = videos[0];
                var f = await PruefeFilmAsync(video, 0, 0.5, 0.9);
                Soll(f.Dauer > 8 && f.Dauer < dauer + 5, $"Videodauer {f.Dauer:0.0} s bei {dauer:0.0} s Partie");
                Soll(f.Breite is >= 640 and <= 1920 && f.Breite % 2 == 0 && f.Hoehe % 2 == 0 && f.Bytes > 30_000 && f.Bytes < f.Dauer * 1_500_000 + 1_000_000, $"Video {f.Breite}x{f.Hoehe}, {f.Bytes / 1024} KB");
                var (geholt, nochmal) = await Task.Run(() =>
                {
                    using var leser = new FilmLeser(video);
                    int da = 0;
                    for (int i = 0; i < 24; i++)
                        using (var bild = leser.Bild(i / 24.0 * f.Dauer))
                            if (bild is not null) da++;
                    return (da, leser.Ausfaelle);
                });
                var danach = await Task.Run(() =>
                {
                    using var leser = new FilmLeser(video);
                    var uhr = System.Diagnostics.Stopwatch.StartNew();
                    int falsch = 0;
                    for (int i = 0; i < 40; i++)
                        using (var bild = leser.Bild(f.Dauer + 30 + i * 20))
                            if (bild is not null) falsch++;
                    var sekunden = uhr.Elapsed.TotalSeconds;
                    using var mitte = leser.Bild(f.Dauer / 2);
                    return (Sekunden: sekunden, Falsch: falsch, Mitte: mitte is not null, Versuche: leser.Ausfaelle);
                });
                Soll(danach.Falsch == 0 && danach.Mitte && danach.Sekunden < 20, $"Nach dem Ende gibt es kein Bild und kaum Wartezeit: {danach.Sekunden:0.0} s für 40, falsche Bilder {danach.Falsch}, danach Mitte {danach.Mitte}{string.Concat(danach.Versuche.Select(z => " | " + z))}");
                Soll(geholt == 24, $"Jede Stelle im Video liefert ein Bild: {geholt} von 24, zweiter Versuch {nochmal.Count}{string.Concat(nochmal.Select(z => " | " + z))}");
                Soll(f.Bilder.Count == 3 && f.Bilder.All(b => !ScreenService.IsBlack(b)), $"Bilder aus dem Video sind nicht schwarz: {f.Bilder.Count}");
                if (f.Bilder.Count > 0)
                {
                    f.Bilder[0].Save(Path.Combine(ziel, "pruef-video.png"), System.Drawing.Imaging.ImageFormat.Png);
                    using var soll = new Bitmap(Zeichner.Zeichne(store, Mitte(store), breite, hoehe), f.Breite, f.Hoehe);
                    Soll(Unterschied(f.Bilder[0], soll) < 0.08, $"Video zeigt nur das Spielfenster: Abweichung {Unterschied(f.Bilder[0], soll):0.000}");
                }
                f.Bilder.ForEach(b => b.Dispose());
            }
            if (abbruch is not null && await abbruch is { } a)
            {
                var f = await PruefeFilmAsync(a.Pfad, 0.8);
                Soll(f.Dauer >= 5 && f.Bilder.Count == 1 && !ScreenService.IsBlack(f.Bilder[0]), $"Abgebrochene Aufnahme bleibt abspielbar: {f.Dauer:0.0} s, {f.Bytes / 1024} KB");
                f.Bilder.ForEach(b => b.Dispose());
            }
        }
        finally
        {
            state.Shutdown();
            if (zweite is { HasExited: false }) zweite.Kill();
            spiel.StandardInput.Close();
            if (!spiel.WaitForExit(3000)) spiel.Kill();
        }
        Soll(await Task.Run(() => FilmAufnahme.Kodierprobe(arbeit, false, false)), "Probeaufnahme mit dem Software-Encoder zeigt ein Bild");
        Console.WriteLine($"Probeaufnahme mit Hardware: {await Task.Run(() => FilmAufnahme.Kodierprobe(arbeit, true, false))}, über die Grafikkarte: {await Task.Run(() => FilmAufnahme.Kodierprobe(arbeit, true, true))}");
        if (video is not null) await AnalyseAsync(ziel, arbeit, store, ocr, video);
    }

    private static async Task StartUndRivalenAsync(string ziel, string arbeit, DataStore store, ScreenService ocr, Rectangle schirm)
    {
        int breite = Math.Min(schirm.Width, schirm.Height * 16 / 9), hoehe = breite * 9 / 16;
        var comps = store.Plan.Comps;
        int qiyana = comps.FindIndex(c => c.Name.Contains("Qiyana")), vayne = comps.FindIndex(c => c.Name.Contains("Vayne"));
        Environment.SetEnvironmentVariable("PROBE_COMP", comps[qiyana].Name);
        using var spiel = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"spiel {breite} {hoehe}") { RedirectStandardInput = true })!;
        var state = new AppState(store, ocr, new AppSettings { Sprache = "en", CompIndex = vayne, VideoAktiv = false, OverlayLeft = 24, OverlayTop = 56 },
            Dispatcher.CurrentDispatcher, new PartienSpeicher(Path.Combine(arbeit, "start")));
        try
        {
            spiel.StandardInput.WriteLine("start");
            Soll(await WarteAsync(() => GameWindow.FindBounds() is not null, 15), "Spielfenster für den Start gefunden");
            await Task.Delay(1500);
            state.Start();
            Soll(await WarteAsync(() => state.Rat?.Start is not null, 30), $"Coach antwortet in der Frühphase: {state.Runde?.Text ?? "keine Runde"}, {state.CoachFehler ?? "ohne Fehler"}");
            Soll(state.StartLage is { Festgelegt: false } && state.Rat?.Start is { Tempo: StartTempo.Stark } s && s.Comp == qiyana, "Startkarte bei offener Comp");
            Soll(state.CompIndex == vayne && state.ItemRat is null, "Eine KI-Meinung ohne Zeichen stellt nichts um");
            var coach = System.Windows.Application.Current.Windows.OfType<OverlayWindow>().First(w => w.Teil == OverlayTeil.Coach);
            foreach (var (sprache, datei, titel) in new[] { (AppLanguage.De, "pruef-start.png", "Starkes Board spielen"), (AppLanguage.En, "start-en.png", "Play your strongest board") })
            {
                state.Language = sprache;
                await RuheAsync();
                Soll(Texte(coach).Contains(titel), $"Startkarte sichtbar: {titel}");
                Schreibe(AufSpiel(Render(coach, 2)), Path.Combine(ziel, datei));
            }
            Soll(await WarteAsync(() => !state.CoachLaedt, 20), "Erste Prüfung fertig");
            state.TriggerLiveAnalysis("Probe");
            Soll(await WarteAsync(() => state.CompIndex == qiyana, 30), $"Zweimal dieselbe Comp stellt um: {state.Comp.Name}");

            Soll(await WarteAsync(() => !state.CoachLaedt, 20), "Zweite Prüfung fertig");
            spiel.StandardInput.WriteLine("augment");
            Soll(await WarteAsync(() => state.AugmentWahl.Count == 3, 15), $"Augments am Bildschirm gelesen: {string.Join(", ", state.AugmentWahl.Select(a => a.Karte.Info.Name))}");
            Soll(state.AugmentWahl.LastOrDefault()?.Karte.Info.Name == "Dummify", "Dummify steht hinten");
            foreach (var (sprache, datei, titel) in new[] { (AppLanguage.De, "pruef-augment.png", "Nimm Investment Strategy"), (AppLanguage.En, "augment-en.png", "Take Investment Strategy") })
            {
                state.Language = sprache;
                await RuheAsync();
                Soll(Texte(coach).Contains(titel), $"Augment-Karte sichtbar: {sprache}");
                Schreibe(AufSpiel(Render(coach, 2)), Path.Combine(ziel, datei));
            }
            KlickAuf(breite / 2, hoehe / 2);
            spiel.StandardInput.WriteLine("start");
            Soll(await WarteAsync(() => state.Augments.Count == 1, 15) && state.Augments[0] is { Sicher: true, Info.Name: "Investment Strategy" }, $"Klick bestimmt das Augment: {state.Augments.FirstOrDefault()?.Info.Name}, sicher {state.Augments.FirstOrDefault()?.Sicher}");
            Soll(await WarteAsync(() => File.ReadAllText(Path.Combine(arbeit, "claude.log")).Contains("AUGMENT 2-1: Investment Strategy"), 30), "Coach bekommt das genommene Augment");
            Soll(await WarteAsync(() => !state.CoachLaedt, 20) && state.CompIndex == qiyana, "Reroll-Comp bleibt nach Investment Strategy");

            spiel.StandardInput.WriteLine("kampf");
            Soll(await WarteAsync(() => state.RivalenWarnung is not null, 45), $"Rivale erkannt: {state.Runde?.Text}, {state.Sichtungen.Count} Sichtungen, {state.SpaeherFehler ?? "ohne Fehler"}");
            Soll(await WarteAsync(() => !state.CoachLaedt, 20) && state.RivalenWarnung is { Rat: RivalenRat.Wechseln, Gegner: 1 }, $"Rat zum Rivalen: {state.RivalenWarnung?.Rat}");
            foreach (var (sprache, datei, titel) in new[] { (AppLanguage.De, "pruef-rivale.png", "Ein Gegner spielt deine Reroll-Comp"), (AppLanguage.En, "pruef-rivale-en.png", "A rival is on your reroll comp") })
            {
                state.Language = sprache;
                await RuheAsync();
                Soll(Texte(coach).Contains(titel), $"Rivalenwarnung sichtbar: {titel}");
                Schreibe(AufSpiel(Render(coach, 2)), Path.Combine(ziel, datei));
            }
            var log = Path.Combine(arbeit, "claude.log");
            state.TriggerLiveAnalysis("Probe");
            Soll(await WarteAsync(() => !state.CoachLaedt, 30) && File.ReadAllText(log).Contains("RIVALEN: Ein Gegner spielt auch "), "Coach bekommt den Rivalen in der Lage");
            state.CompIndex = vayne;
            state.TriggerLiveAnalysis("Probe");
            Soll(await WarteAsync(() => !state.CoachLaedt && state.Verkauf.All(v => v.Unit != "Olaf"), 30), "Units fürs Freischalten werden nicht verkauft");
            Soll(state.Freischaltungen.Any(t => t.Unit.Bild == "zac"), $"Freischaltung steht an: {state.Runde?.Text}, {string.Join(", ", state.Freischaltungen.Select(t => t.Unit.Name))}");
            foreach (var (sprache, datei, titel) in new[] { (AppLanguage.De, "pruef-freischalten.png", "Freischalten"), (AppLanguage.En, "unlock-en.png", "Unlock") })
            {
                state.Language = sprache;
                await RuheAsync();
                Soll(Texte(coach).Contains(titel), $"Freischalt-Karte sichtbar: {titel}");
                Schreibe(AufSpiel(Render(coach, 2)), Path.Combine(ziel, datei));
            }
            if (File.Exists($"{log}-SPAEHER.jpg")) File.Copy($"{log}-SPAEHER.jpg", Path.Combine(ziel, "pruef-spaeherbild.jpg"), true);
        }
        finally
        {
            state.Shutdown();
            spiel.StandardInput.Close();
            if (!spiel.WaitForExit(3000)) spiel.Kill();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void mouse_event(uint art, uint x, uint y, uint daten, UIntPtr extra);

    private static void KlickAuf(int x, int y)
    {
        SetCursorPos(x, y);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(150);
        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
    }

    private static HashSet<string> Texte(DependencyObject wurzel)
    {
        var alle = new HashSet<string>();
        var offen = new Stack<DependencyObject>([wurzel]);
        while (offen.TryPop(out var d))
        {
            if (d is System.Windows.Controls.TextBlock t) alle.Add(t.Text);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) offen.Push(VisualTreeHelper.GetChild(d, i));
        }
        return alle;
    }

    private static bool ZeigtVideo(PartieFenster fenster, RenderTargetBitmap bild)
    {
        var offen = new Stack<DependencyObject>([fenster]);
        while (offen.TryPop(out var d))
        {
            if (d is System.Windows.Controls.Image { Source: { } quelle } flaeche && quelle == fenster.Spieler?.Bild)
            {
                var inhalt = (Visual)VisualTreeHelper.GetChild(fenster, 0);
                var feld = flaeche.TransformToAncestor(inhalt).TransformBounds(new Rect(flaeche.RenderSize));
                feld.Intersect(new Rect(0, 0, bild.PixelWidth, bild.PixelHeight));
                if (feld.IsEmpty || feld.Width < 100 || feld.Height < 50) return false;
                int b = (int)feld.Width, h = (int)feld.Height, hell = 0;
                var punkte = new byte[b * h * 4];
                bild.CopyPixels(new Int32Rect((int)feld.X, (int)feld.Y, b, h), punkte, b * 4, 0);
                for (int i = 0; i < punkte.Length; i += 4)
                    if (punkte[i] + punkte[i + 1] + punkte[i + 2] > 90) hell++;
                return hell > b * h / 4;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) offen.Push(VisualTreeHelper.GetChild(d, i));
        }
        return false;
    }

    private static RenderTargetBitmap AufSpiel(BitmapSource bild)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(System.Windows.Media.Color.FromRgb(107, 69, 158), System.Windows.Media.Color.FromRgb(178, 158, 168), 45), null, new Rect(0, 0, bild.PixelWidth, bild.PixelHeight));
            dc.DrawImage(bild, new Rect(0, 0, bild.PixelWidth, bild.PixelHeight));
        }
        var fertig = new RenderTargetBitmap(bild.PixelWidth, bild.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        fertig.Render(v);
        return fertig;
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
