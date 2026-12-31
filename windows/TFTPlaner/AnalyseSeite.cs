using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;

namespace TFTPlaner;

public sealed class AnalyseSeite : DockPanel
{
    private static readonly int[] Behalten = [1, 3, 5, 10, 20];
    private readonly AppState _state;
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public AnalyseSeite(AppState state)
    {
        _state = state;
        Margin = new Thickness(26, 22, 18, 0);
    }

    public static string Groesse(long bytes, AppLanguage lang)
    {
        var kultur = CultureInfo.GetCultureInfo(lang == AppLanguage.De ? "de-AT" : "en-GB");
        return bytes >= 1_000_000_000 ? (bytes / 1e9).ToString("0.##", kultur) + " GB"
            : bytes >= 1_000_000 ? (bytes / 1e6).ToString("0.#", kultur) + " MB"
            : (bytes / 1000).ToString(kultur) + " KB";
    }

    private static CheckBox Schalter(string text, bool an, Action<bool> setze)
    {
        var c = new CheckBox { Content = text, IsChecked = an, VerticalAlignment = VerticalAlignment.Center };
        c.Click += (_, _) => setze(c.IsChecked == true);
        return c;
    }

    private static TextBlock Satz(string text, double groesse, FontWeight? gewicht = null, Brush? farbe = null, double abstand = 0)
    {
        var t = Kachel.Text(text, groesse, gewicht, farbe);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(0, abstand, 0, 0);
        return t;
    }

    public void Render()
    {
        var lang = _state.Language;
        var an = _state.Analysen;
        double stelle = _scroll.VerticalOffset;
        Children.Clear();
        void Oben(FrameworkElement e, double unten = 22)
        {
            e.Margin = new Thickness(0, 0, 0, unten);
            SetDock(e, Dock.Top);
            Children.Add(e);
        }

        var kopf = new DockPanel();
        var schalter = new StackPanel { Orientation = Orientation.Horizontal };
        schalter.Children.Add(Schalter(Lang.T("Partien automatisch analysieren", "Review games automatically", lang), _state.AnalyseAktiv, v => _state.AnalyseAktiv = v));
        SetDock(schalter, Dock.Right);
        kopf.Children.Add(schalter);
        kopf.Children.Add(ZugStil.Gross(Lang.T("Analyse", "Reviews", lang), 30, Kachel.Tinte));
        Oben(kopf);
        Oben(VideoZeile(lang));

        if (Stand(lang) is { } stand)
        {
            var zeile = new StackPanel { Orientation = Orientation.Horizontal };
            zeile.Children.Add(Kachel.Text(stand, 16, FontWeights.Medium));
            if (an.Beschaeftigt) zeile.Children.Add(new System.Windows.Controls.ProgressBar { IsIndeterminate = true, Width = 50, Height = 6, Margin = new Thickness(10, 0, 0, 0) });
            Oben(zeile);
        }

        var letzte = an.Akte.Analysen.MaxBy(a => a.Zeit);
        var partie = letzte is null ? null : _state.Partien.Partien.FirstOrDefault(p => p.Id == letzte.Id);
        if (partie is not null) Oben(Held(partie, lang), 20);

        var bilanz = an.Bilanz();
        if (bilanz.Count > 0)
        {
            var rechts = Bilanz(bilanz, lang);
            rechts.Margin = new Thickness(40, 0, 0, 0);
            SetDock(rechts, Dock.Right);
            Children.Add(rechts);
        }
        var inhalt = new StackPanel();
        if (letzte is not null && partie is not null) inhalt.Children.Add(LetzteAnalyse(letzte, lang));
        _scroll.Content = inhalt;
        Children.Add(_scroll);
        _scroll.ScrollToVerticalOffset(stelle);
    }

    private FrameworkElement VideoZeile(AppLanguage lang)
    {
        var film = _state.Film;
        var reihe = new WrapPanel();
        void Dazu(FrameworkElement e, double links = 14)
        {
            e.Margin = new Thickness(0, 0, links, 4);
            e.VerticalAlignment = VerticalAlignment.Center;
            reihe.Children.Add(e);
        }
        Dazu(Schalter(Lang.T("Partien als Video aufnehmen", "Record games as video", lang), _state.VideoAktiv, v => _state.VideoAktiv = v));
        Dazu(Kachel.Text(Lang.T("Behalten", "Keep", lang), 15), 8);
        var wahl = new ComboBox { MinWidth = 150, IsEnabled = _state.VideoAktiv, ItemsSource = Behalten.Select(n => Lang.T($"die letzten {n}", $"last {n}", lang)).ToList() };
        wahl.SelectedIndex = Array.IndexOf(Behalten, _state.VideosFuer);
        wahl.SelectionChanged += (_, _) => { if (wahl.SelectedIndex >= 0) _state.VideosFuer = Behalten[wahl.SelectedIndex]; };
        System.Windows.Automation.AutomationProperties.SetName(wahl, Lang.T("Behalten", "Keep", lang));
        Dazu(wahl);
        Dazu(Kachel.Text(Groesse(film.Belegt(), lang), 15, farbe: Kachel.Leise));
        var oeffnen = Kachel.Knopf(Kachel.Text(Lang.T("Ordner öffnen", "Open folder", lang), 15, farbe: Farben.Akzent), null, 6, () =>
        {
            Directory.CreateDirectory(film.Ordner);
            Process.Start("explorer.exe", $"\"{film.Ordner}\"");
        });
        oeffnen.Padding = new Thickness(6, 2, 6, 2);
        Dazu(oeffnen);
        if (film.Laeuft)
        {
            var an = new StackPanel { Orientation = Orientation.Horizontal };
            an.Children.Add(new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Farben.Fehler, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            an.Children.Add(Kachel.Text(Lang.T("Aufnahme läuft", "Recording", lang), 15, FontWeights.SemiBold, Farben.Fehler));
            Dazu(an);
        }
        if (film.Fehler is { } f)
        {
            var t = Satz(f, 15, farbe: Farben.Fehler);
            t.MaxWidth = 420;
            Dazu(t);
        }
        return reihe;
    }

    private string? Stand(AppLanguage lang)
    {
        if (_state.Analysen.Laufend is not null) return Lang.T("Letzte Partie wird analysiert", "Reviewing your last game", lang);
        if (!_state.AnalyseAktiv) return Lang.T("Automatische Analyse ist aus", "Automatic review is off", lang);
        return _state.Analysen.Akte.Analysen.Count > 0 ? null : Lang.T("Nach deiner nächsten Partie steht hier die Analyse.", "Your review shows up here after your next game.", lang);
    }

    private Grid Held(Partie p, AppLanguage lang)
    {
        var feld = new Grid { Height = 196 };
        feld.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = new LinearGradientBrush(Color.FromRgb(27, 10, 82), Color.FromRgb(74, 23, 196), 0) });
        if (p.Comps.LastOrDefault()?.Carry is { } carry)
        {
            var bild = new Border
            {
                Width = 430, HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new CornerRadius(0, 12, 12, 0),
                OpacityMask = new LinearGradientBrush([new GradientStop(Colors.Transparent, 0), new GradientStop(Color.FromArgb(150, 0, 0, 0), .28), new GradientStop(Colors.Black, .55)], new Point(0, 0), new Point(1, 0))
            };
            Kunst.Setze(bild, _state.Store, carry.Bild, 512, new Rect(0, .08, 1, .456));
            feld.Children.Add(bild);
        }
        var text = new StackPanel { Margin = new Thickness(26, 20, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        text.Children.Add(ZugStil.Wort(Lang.T("Deine letzte Partie", "Your last game", lang), 17, Brushes.White, FontWeights.SemiBold));
        var name = ZugStil.Gross(p.Comps.LastOrDefault()?.Title(lang) ?? "", 34, Brushes.White);
        name.MaxWidth = 560;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Margin = new Thickness(0, 4, 0, 0);
        text.Children.Add(name);
        feld.Children.Add(text);

        var unten = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(26, 0, 0, 22) };
        var platz = new Border { Background = PartienView.PlatzFarbe(p.Platz), CornerRadius = new CornerRadius(9), Height = 46, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(0, 0, 10, 0) };
        var wort = ZugStil.Gross(PartienView.PlatzText(p.Platz, lang), 20, PartienView.PlatzSchrift(p.Platz));
        wort.VerticalAlignment = VerticalAlignment.Center;
        platz.Child = wort;
        unten.Children.Add(platz);
        var auf = Kachel.Knopf(ZugStil.Wort(Lang.T("Ganze Analyse öffnen", "Open full review", lang), 17, ZugFarben.Tinte), ZugFarben.Gelb, 9, () => new PartieFenster(_state, p) { Owner = Window.GetWindow(this) }.ShowDialog());
        auf.Height = 46;
        auf.Padding = new Thickness(20, 0, 20, 0);
        System.Windows.Automation.AutomationProperties.SetName(auf, Lang.T("Ganze Analyse öffnen", "Open full review", lang));
        unten.Children.Add(auf);
        feld.Children.Add(unten);
        return feld;
    }

    private static StackPanel LetzteAnalyse(PartieAnalyse a, AppLanguage lang)
    {
        var feld = new StackPanel { Margin = new Thickness(0, 0, 0, 30) };
        feld.Children.Add(Satz(a.Fazit.Text(lang), 20, FontWeights.Bold));
        foreach (var f in a.Fehler.Take(3))
        {
            var reihe = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var runde = Satz(f.Runde, 16, FontWeights.Bold, Farben.Fehler);
            runde.Width = 48;
            SetDock(runde, Dock.Left);
            reihe.Children.Add(runde);
            reihe.Children.Add(Satz(f.Besser.Text(lang), 16));
            feld.Children.Add(reihe);
        }
        feld.Children.Add(Satz(Lang.T("Nächstes Mal: ", "Next time: ", lang) + a.Fokus.Text(lang), 16, FontWeights.Medium, Farben.Leben, 12));
        return feld;
    }

    private static StackPanel Bilanz(List<ArtBilanz> bilanz, AppLanguage lang)
    {
        bool vergleich = bilanz.Any(b => b.Vorher > 0);
        var feld = new StackPanel { Width = 290 };
        feld.Children.Add(Satz(Lang.T($"Fehler in den letzten {AnalyseSpeicher.Takt} Partien", $"Mistakes in your last {AnalyseSpeicher.Takt} games", lang), 20, FontWeights.Bold));
        foreach (var b in bilanz)
        {
            var kopf = new DockPanel { Margin = new Thickness(0, 16, 0, 5) };
            if (vergleich)
            {
                var vorher = Kachel.Text(Lang.T($"vorher {b.Vorher}", $"was {b.Vorher}", lang), 15, farbe: b.Jetzt < b.Vorher ? Farben.Leben : Kachel.Leise);
                vorher.Margin = new Thickness(8, 0, 0, 0);
                SetDock(vorher, Dock.Right);
                kopf.Children.Add(vorher);
            }
            var zahl = Kachel.Text($"{b.Jetzt}", 16, FontWeights.Bold);
            SetDock(zahl, Dock.Right);
            kopf.Children.Add(zahl);
            kopf.Children.Add(Kachel.Text(b.Art.Title(lang), 16, FontWeights.Medium));
            feld.Children.Add(kopf);
            var spur = new Grid { Height = 7 };
            spur.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = ZugFarben.Grau });
            spur.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = ZugFarben.Pink, HorizontalAlignment = HorizontalAlignment.Left, Width = 290.0 * b.Jetzt / AnalyseSpeicher.Takt });
            feld.Children.Add(spur);
        }
        return feld;
    }
}
