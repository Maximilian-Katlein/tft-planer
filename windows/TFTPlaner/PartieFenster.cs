using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;

namespace TFTPlaner;

public static class Farben
{
    public static readonly Brush Gold = Kachel.Fest(224, 158, 33);
    public static readonly Brush Leben = Kachel.Fest(41, 140, 84);
    public static readonly Brush Fehler = Kachel.Fest(200, 18, 88);
    public static readonly Brush Coach = Kachel.Fest(18, 122, 146);
    public static readonly Brush Akzent = Kachel.Blau;
}

public sealed class RundenLeiste : FrameworkElement
{
    private readonly Mitschnitt _mitschnitt;
    private readonly HashSet<string> _markiert;
    private int _auswahl;

    public event Action<int>? Gewaehlt;

    public RundenLeiste(Mitschnitt mitschnitt, IEnumerable<Fehler> fehler)
    {
        _mitschnitt = mitschnitt;
        _markiert = fehler.Select(f => f.Runde).ToHashSet();
        Height = 130;
        Focusable = true;
        Cursor = System.Windows.Input.Cursors.Hand;
    }

    public int Auswahl
    {
        get => _auswahl;
        set { _auswahl = value; InvalidateVisual(); }
    }

    private void Waehle(double x) => Gewaehlt?.Invoke(Math.Clamp((int)(x / Math.Max(1, ActualWidth) * _mitschnitt.Runden.Count), 0, _mitschnitt.Runden.Count - 1));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        Waehle(e.GetPosition(this).X);
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        if (IsMouseCaptured) Waehle(e.GetPosition(this).X);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right)) return;
        Gewaehlt?.Invoke(Math.Clamp(Auswahl + (e.Key == Key.Right ? 1 : -1), 0, _mitschnitt.Runden.Count - 1));
        e.Handled = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double breite = ActualWidth, hoch = ActualHeight;
        int n = _mitschnitt.Runden.Count;
        double schritt = breite / n, oben = 16, unten = hoch - 34, hoehe = unten - oben;
        double Y(int w) => unten - Math.Clamp(w, 0, 100) / 100.0 * hoehe;
        void Text(string t, Brush farbe, FontWeight gewicht, double x, double y)
        {
            var f = new FormattedText(t, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
                new Typeface(ZugStil.Normal, FontStyles.Normal, gewicht, FontStretches.Normal), 12.5, farbe, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(f, new Point(x - f.Width / 2, y - f.Height / 2));
        }
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, breite, hoch));
        dc.DrawRoundedRectangle(new SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 74, 23, 196)), null, new Rect(Auswahl * schritt, 0, schritt, hoch), 5, 5);
        var linie = new System.Windows.Media.Pen(new SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 0, 0, 0)), 1);
        foreach (var w in new[] { 0, 50, 100 }) dc.DrawLine(linie, new Point(0, Y(w)), new Point(breite, Y(w)));
        var leben = new List<Point>();
        int? levelZuletzt = null;
        var balken = Farben.Gold.Clone();
        balken.Opacity = 0.75;
        for (int i = 0; i < n; i++)
        {
            var r = _mitschnitt.Runden[i];
            double x = i * schritt, mitte = x + schritt / 2;
            if ((r.GoldEnde ?? r.GoldStart) is int gold)
                dc.DrawRoundedRectangle(balken, null, new Rect(x + schritt * 0.2, Y(gold), schritt * 0.6, Math.Max(1, unten - Y(gold))), 2, 2);
            if (r.Hp is int hp) leben.Add(new Point(mitte, Y(hp)));
            if (_markiert.Contains(r.Id())) dc.DrawEllipse(Farben.Fehler, null, new Point(mitte, 6.5), 4.5, 4.5);
            if (i == 0 || _mitschnitt.Runden[i - 1].Stage != r.Stage) Text(r.Id(), Kachel.Tinte, FontWeights.SemiBold, mitte, hoch - 8);
            if (r.Level is int l && l != levelZuletzt)
            {
                Text($"L{l}", Farben.Akzent, FontWeights.Bold, mitte, hoch - 23);
                levelZuletzt = l;
            }
        }
        var stift = new System.Windows.Media.Pen(Farben.Leben, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        for (int i = 1; i < leben.Count; i++) dc.DrawLine(stift, leben[i - 1], leben[i]);
    }
}

public sealed class PartieFenster : Window
{
    private readonly AppState _state;
    private readonly Partie _partie;
    private readonly Mitschnitt? _mitschnitt;
    private readonly ScrollViewer _bericht = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly StackPanel _rundenText = new() { Margin = new Thickness(0, 12, 0, 0) };
    private readonly Image _bild = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _keinBild = Kachel.Text("", 15.5, farbe: Kachel.Leise);
    private readonly ContentControl _leistenPlatz = new() { Focusable = false };
    private Button? _abspielen;
    private Slider? _regler;
    private TextBlock? _zeit;
    private RundenLeiste? _leiste;
    private bool _stellt;
    private int _auswahl;

    public FilmSpieler? Spieler { get; }
    public int Auswahl => _auswahl;

    public PartieFenster(AppState state, Partie partie)
    {
        _state = state;
        _partie = partie;
        var lang = state.Language;
        var m = state.Rekorder.Lade(partie.Id);
        _mitschnitt = m is { Runden.Count: > 0 } ? m : null;
        Title = "TFT-Planer";
        Width = Math.Min(1096, SystemParameters.WorkArea.Width);
        Height = Math.Min(800, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(850, SystemParameters.WorkArea.Width);
        MinHeight = Math.Min(600, SystemParameters.WorkArea.Height);
        Background = Brushes.White;
        Foreground = Kachel.Tinte;
        FontFamily = ZugStil.Normal;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        UseLayoutRounding = true;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var platz = new Border
        {
            Width = 50, Height = 36, CornerRadius = new CornerRadius(8), Background = PartienView.PlatzFarbe(partie.Platz), Margin = new Thickness(0, 0, 12, 0),
            Child = Mittig(ZugStil.Gross(PartienView.PlatzText(partie.Platz, lang), 18, PartienView.PlatzSchrift(partie.Platz)))
        };
        var zu = new Button { Content = Lang.T("Schließen", "Close", lang), IsCancel = true };
        zu.Click += (_, _) => Close();
        var kopf = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(zu, Dock.Right);
        DockPanel.SetDock(platz, Dock.Left);
        var titel = ZugStil.Gross(string.Join(" → ", partie.Comps.Select(c => c.Title(lang))), 24, Kachel.Tinte);
        titel.TextTrimming = TextTrimming.CharacterEllipsis;
        kopf.Children.Add(zu);
        kopf.Children.Add(platz);
        kopf.Children.Add(titel);
        DockPanel.SetDock(kopf, Dock.Top);
        var alles = new DockPanel { Margin = new Thickness(22) };
        alles.Children.Add(kopf);
        Content = alles;
        if (_mitschnitt is null)
        {
            if (state.Gewinnchancen && PrognoseAnsicht.Detail(partie, lang) is { } detail)
                alles.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = detail });
            return;
        }

        var fehler = state.Analysen.Analyse(partie.Id)?.Fehler ?? [];
        if (fehler.FirstOrDefault() is { } erster) _auswahl = Math.Max(0, _mitschnitt.Runden.FindIndex(r => r.Id() == erster.Runde));
        if (_mitschnitt.Filme.Count > 0)
        {
            var spieler = new FilmSpieler(_mitschnitt.Filme, state.Film.Ordner);
            if (spieler.HatFilm) Spieler = spieler;
            else spieler.Dispose();
        }

        var links = new DockPanel { Margin = new Thickness(0, 0, 26, 0) };
        var flaeche = new Grid { MinHeight = 180 };
        _keinBild.HorizontalAlignment = HorizontalAlignment.Center;
        flaeche.Children.Add(_keinBild);
        flaeche.Children.Add(_bild);
        _rundenText.Height = 108;
        _rundenText.ClipToBounds = true;
        var unten = new StackPanel();
        var legende = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        Legende(legende, Farben.Gold, "Gold");
        Legende(legende, Farben.Leben, "HP");
        if (fehler.Count > 0) Legende(legende, Farben.Fehler, Lang.T("Fehler", "Mistake", lang));
        unten.Children.Add(legende);
        unten.Children.Add(_leistenPlatz);
        DockPanel.SetDock(unten, Dock.Bottom);
        DockPanel.SetDock(_rundenText, Dock.Bottom);
        links.Children.Add(unten);
        links.Children.Add(_rundenText);
        if (Spieler is { } s)
        {
            var steuerung = Steuerung(s, lang);
            DockPanel.SetDock(steuerung, Dock.Bottom);
            links.Children.Add(steuerung);
        }
        links.Children.Add(flaeche);
        var spalten = new Grid();
        spalten.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star), MinWidth = 480 });
        spalten.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
        Grid.SetColumn(_bericht, 1);
        spalten.Children.Add(links);
        spalten.Children.Add(_bericht);
        alles.Children.Add(spalten);

        Leiste();
        Zeige();
        Bericht();
        state.Analysen.Geaendert += Neu;
        Closed += (_, _) =>
        {
            state.Analysen.Geaendert -= Neu;
            Spieler?.Dispose();
        };
        Spieler?.Springe(_mitschnitt.Runden[_auswahl].Zeit);
    }

    private void Neu() => Dispatcher.BeginInvoke(() =>
    {
        Leiste();
        Bericht();
    });

    private static TextBlock Mittig(TextBlock t)
    {
        t.HorizontalAlignment = HorizontalAlignment.Center;
        return t;
    }

    private static TextBlock Umbruch(TextBlock t)
    {
        t.TextWrapping = TextWrapping.Wrap;
        return t;
    }

    private static void Legende(StackPanel ziel, Brush farbe, string text)
    {
        ziel.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = farbe, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        var t = Kachel.Text(text, 13.5, farbe: Kachel.Leise);
        t.Margin = new Thickness(0, 0, 15.5, 0);
        ziel.Children.Add(t);
    }

    private void Leiste()
    {
        var lang = _state.Language;
        _leiste = new RundenLeiste(_mitschnitt!, _state.Analysen.Analyse(_partie.Id)?.Fehler ?? []) { Auswahl = _auswahl };
        _leiste.Gewaehlt += Waehle;
        System.Windows.Automation.AutomationProperties.SetName(_leiste, Lang.T("Verlauf der Partie", "Game timeline", lang));
        _leistenPlatz.Content = _leiste;
    }

    public void Waehle(int i)
    {
        if (i == _auswahl) return;
        _auswahl = i;
        _leiste!.Auswahl = i;
        Zeige();
        Spieler?.Springe(_mitschnitt!.Runden[i].Zeit);
    }

    private FrameworkElement Steuerung(FilmSpieler s, AppLanguage lang)
    {
        _abspielen = new Button { Width = 110, Margin = new Thickness(0, 0, 10, 0) };
        _abspielen.Click += (_, _) => s.Umschalten();
        _zeit = Kachel.Text("", 14.5, farbe: Kachel.Leise);
        _zeit.Margin = new Thickness(10, 0, 0, 0);
        _zeit.MinWidth = 90;
        _regler = new Slider { VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true };
        _regler.ValueChanged += (_, e) =>
        {
            if (_stellt) return;
            s.Setze(TimeSpan.FromSeconds(e.NewValue));
            if (s.Teil is { } t) Folge(t.Beginn.AddSeconds(e.NewValue));
        };
        var reihe = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(_abspielen, Dock.Left);
        DockPanel.SetDock(_zeit, Dock.Right);
        reihe.Children.Add(_abspielen);
        reihe.Children.Add(_zeit);
        reihe.Children.Add(_regler);

        var zeigen = Kachel.Knopf(Kachel.Text(Lang.T("Video im Explorer zeigen", "Show video in Explorer", lang), 14.5, farbe: Farben.Akzent), null, 6,
            () => { if (s.Datei is { } d) Process.Start("explorer.exe", $"/select,\"{d}\""); });
        zeigen.HorizontalAlignment = HorizontalAlignment.Right;
        zeigen.Padding = new Thickness(6, 2, 6, 2);
        zeigen.Margin = new Thickness(0, 4, 0, 0);

        s.BildNeu += () => _bild.Source = s.Bild;
        s.StandNeu += () => Stand(s, lang);
        s.StelleNeu += Folge;
        Stand(s, lang);
        return new StackPanel { Children = { reihe, zeigen } };
    }

    private void Stand(FilmSpieler s, AppLanguage lang)
    {
        static string Uhr(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";
        _abspielen!.Content = s.Laeuft ? "Pause" : Lang.T("Abspielen", "Play", lang);
        _stellt = true;
        _regler!.Maximum = Math.Max(1, s.Dauer.TotalSeconds);
        if (!_regler.IsMouseCaptureWithin) _regler.Value = s.Stelle.TotalSeconds;
        _stellt = false;
        _zeit!.Text = $"{Uhr(s.Stelle)} / {Uhr(s.Dauer)}";
    }

    private void Folge(DateTime d)
    {
        int i = _mitschnitt!.Runden.FindLastIndex(r => r.Zeit <= d);
        if (i < 0 || i == _auswahl) return;
        _auswahl = i;
        _leiste!.Auswahl = i;
        Zeige();
    }

    private void Zeige()
    {
        var lang = _state.Language;
        var m = _mitschnitt!;
        var r = m.Runden[_auswahl];
        if (Spieler is not { Bilder: > 0 })
        {
            _bild.Source = r.Bild is { } name ? BildFenster.Lade(_state.Rekorder.BildPfad(name), 1280) : null;
            _keinBild.Text = _bild.Source is null ? Lang.T($"Kein Bild zu {r.Id()}", $"No picture for {r.Id()}", lang) : "";
        }

        static string Spanne(int? a, int? b) => (b ?? a) is not int e ? "–" : a is null || a == e ? $"{e}" : $"{a} → {e}";
        _rundenText.Children.Clear();
        var werte = new StackPanel { Orientation = Orientation.Horizontal };
        var runde = ZugStil.Gross(r.Id(), 24, Kachel.Tinte);
        runde.Margin = new Thickness(0, 0, 20, 0);
        werte.Children.Add(runde);
        void Wert(string name, string wert)
        {
            werte.Children.Add(Kachel.Text(name, 14.5, farbe: Kachel.Leise));
            var t = Kachel.Text(wert, 15, FontWeights.SemiBold);
            t.Margin = new Thickness(5, 0, 20, 0);
            werte.Children.Add(t);
        }
        Wert("Level", Spanne(r.LevelStart, r.Level));
        Wert("Gold", Spanne(r.GoldStart, r.GoldEnde));
        Wert("HP", r.Hp?.ToString() ?? "–");
        if (r.ShopGelesen) Wert("Rolls", $"{r.Rolls}");
        _rundenText.Children.Add(werte);

        if (r.Raete.LastOrDefault() is { } c)
        {
            var reihe = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var wer = Kachel.Text("Coach", 14.5, FontWeights.Bold, Farben.Akzent);
            wer.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(wer, Dock.Left);
            reihe.Children.Add(wer);
            if (m.Befolgt(_auswahl) is bool ja)
            {
                var folge = Kachel.Text((ja ? "✓ " : "✕ ") + (ja ? Lang.T("befolgt", "followed", lang) : Lang.T("nicht befolgt", "not followed", lang)), 13.5, FontWeights.SemiBold, ja ? Farben.Leben : Farben.Fehler);
                folge.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(folge, Dock.Right);
                reihe.Children.Add(folge);
            }
            var rat = Umbruch(Kachel.Text($"{LiveAktionExtensions.Parse(c.Aktion).Title(lang)}: {c.Schritt ?? c.Empfehlung}", 14.5, FontWeights.Medium));
            rat.MaxHeight = 36;
            rat.TextTrimming = TextTrimming.CharacterEllipsis;
            reihe.Children.Add(rat);
            _rundenText.Children.Add(reihe);
        }
        if (r.Gekauft.Count > 0)
        {
            var gekauft = Kachel.Text(Lang.T("Gekauft: ", "Bought: ", lang) + string.Join(", ", r.Gekauft), 14.5, farbe: Kachel.Leise);
            gekauft.Margin = new Thickness(0, 8, 0, 0);
            gekauft.TextTrimming = TextTrimming.CharacterEllipsis;
            _rundenText.Children.Add(gekauft);
        }
    }

    private void Bericht()
    {
        var lang = _state.Language;
        var m = _mitschnitt!;
        var a = _state.Analysen.Analyse(_partie.Id);
        var alles = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };

        void Satz(StackPanel ziel, string text, double groesse, FontWeight? gewicht = null, Brush? farbe = null, double abstand = 0)
        {
            var t = Umbruch(Kachel.Text(text, groesse, gewicht, farbe));
            t.Margin = new Thickness(0, abstand, 0, 0);
            ziel.Children.Add(t);
        }
        StackPanel Abschnitt(string titel)
        {
            var feld = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
            Satz(feld, titel, 15.5, FontWeights.Bold, Farben.Akzent);
            alles.Children.Add(feld);
            return feld;
        }

        if (_state.Gewinnchancen && PrognoseAnsicht.Detail(_partie, lang) is { } chancen) alles.Children.Add(chancen);
        if (a is not null)
        {
            Satz(alles, a.Fazit.Text(lang), 17, FontWeights.SemiBold);
            Satz(Abschnitt(Lang.T("Für die nächste Partie", "For your next game", lang)), a.Fokus.Text(lang), 15, abstand: 10);
            var fehler = Abschnitt(Lang.T("Fehler", "Mistakes", lang));
            if (a.Fehler.Count == 0) Satz(fehler, Lang.T("Keine belegbaren Fehler gefunden.", "No provable mistakes found.", lang), 15.5, farbe: Kachel.Leise, abstand: 10);
            foreach (var f in a.Fehler) fehler.Children.Add(Fehlerzeile(f, m, lang));
            if (a.Staerken.Count > 0)
            {
                var gut = Abschnitt(Lang.T("Das war gut", "What went well", lang));
                foreach (var x in a.Staerken) gut.Children.Add(Zeile(x.Runde ?? "", Farben.Leben, Umbruch(Kachel.Text(x.Text.Text(lang), 15.5))));
            }
        }
        else if (_state.Analysen.Laufend == _partie.Id)
        {
            var reihe = new StackPanel { Orientation = Orientation.Horizontal };
            reihe.Children.Add(new System.Windows.Controls.ProgressBar { IsIndeterminate = true, Width = 40, Height = 6, Margin = new Thickness(0, 0, 10, 0) });
            var t = Umbruch(Kachel.Text(Lang.T("Die Analyse läuft, das dauert ein paar Minuten.", "The review is running, this takes a few minutes.", lang), 15));
            t.MaxWidth = 300;
            reihe.Children.Add(t);
            alles.Children.Add(reihe);
        }
        else
        {
            Satz(alles, m.Reicht() ? Lang.T("Noch nicht ausgewertet", "Not reviewed yet", lang) : Lang.T("Zu kurz für eine Analyse", "Too short to review", lang), 17, FontWeights.SemiBold);
            if (_state.Analysen.Fehler.TryGetValue(_partie.Id, out var text)) Satz(alles, text, 14.5, farbe: Farben.Fehler, abstand: 20);
            if (m.Reicht())
            {
                var jetzt = new Button { Content = Lang.T("Jetzt analysieren", "Review now", lang), Style = (Style)FindResource("Haupt"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 20, 0, 0) };
                jetzt.IsEnabled = !_state.Analysen.Beschaeftigt && _state.IsProviderReady(_state.Provider);
                jetzt.Click += async (_, _) => await _state.AnalysiereAsync(_partie);
                alles.Children.Add(jetzt);
            }
        }
        alles.Margin = new Thickness(alles.Margin.Left + 8, alles.Margin.Top, alles.Margin.Right, alles.Margin.Bottom);
        _bericht.Content = alles;
    }

    private static DockPanel Zeile(string runde, Brush farbe, UIElement inhalt)
    {
        var reihe = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var r = Kachel.Text(runde, 15.5, FontWeights.Bold, farbe);
        r.Width = 34;
        r.VerticalAlignment = VerticalAlignment.Top;
        r.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(r, Dock.Left);
        reihe.Children.Add(r);
        reihe.Children.Add(inhalt);
        return reihe;
    }

    private Button Fehlerzeile(Fehler f, Mitschnitt m, AppLanguage lang)
    {
        var texte = new StackPanel();
        var kopf = new StackPanel { Orientation = Orientation.Horizontal };
        kopf.Children.Add(Kachel.Text(f.Art.Title(lang), 15.5, FontWeights.Bold));
        if (f.Urheber == Urheber.Coach)
        {
            var coach = Kachel.Text(Lang.T("lag am Coach", "coach's fault", lang), 13.5, FontWeights.SemiBold, Farben.Coach);
            coach.Margin = new Thickness(8, 0, 0, 0);
            kopf.Children.Add(coach);
        }
        texte.Children.Add(kopf);
        var was = Umbruch(Kachel.Text(f.Was.Text(lang), 15.5));
        was.Margin = new Thickness(0, 4, 0, 0);
        texte.Children.Add(was);
        var besser = Umbruch(Kachel.Text(Lang.T("Besser: ", "Better: ", lang) + f.Besser.Text(lang), 15.5, FontWeights.Medium, Farben.Leben));
        besser.Margin = new Thickness(0, 4, 0, 0);
        texte.Children.Add(besser);
        var reihe = Zeile(f.Runde, Farben.Fehler, texte);
        reihe.Margin = new Thickness(8, 7, 8, 8);
        var knopf = Kachel.Knopf(reihe, null, 8, () =>
        {
            int i = m.Runden.FindIndex(r => r.Id() == f.Runde);
            if (i < 0) return;
            _auswahl = i;
            _leiste!.Auswahl = i;
            Zeige();
            Spieler?.Springe(m.Runden[i].Zeit);
        });
        knopf.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        knopf.Margin = new Thickness(-8, 2, 0, 0);
        return knopf;
    }
}
