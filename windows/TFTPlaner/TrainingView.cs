using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace TFTPlaner;

public sealed class TrainingView : DockPanel
{
    private static readonly int[] Behalten = [1, 3, 5, 10, 20];
    private readonly AppState _state;
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public TrainingView(AppState state)
    {
        _state = state;
        Margin = new Thickness(24);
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
        var nutzt = Schalter(Lang.T("Coach nutzt die Anweisungen", "Coach uses the instructions", lang), _state.AnweisungenAktiv, v => _state.AnweisungenAktiv = v);
        nutzt.Margin = new Thickness(20, 0, 0, 0);
        schalter.Children.Add(nutzt);
        SetDock(schalter, Dock.Right);
        kopf.Children.Add(schalter);
        kopf.Children.Add(Kachel.Text("Training", 26, FontWeights.Bold));
        Oben(kopf);
        Oben(VideoZeile(lang));

        int neue = Math.Min(an.Neue.Count, AnalyseSpeicher.Takt);
        var fortschritt = new DockPanel { LastChildFill = false };
        for (int i = 0; i < AnalyseSpeicher.Takt; i++)
            fortschritt.Children.Add(new Border { Width = 40, Height = 9, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 8, 0), Background = i < neue ? Farben.Akzent : Kachel.Fest(227, 232, 240) });
        var stand = Kachel.Text(Stand(neue, lang), 14, FontWeights.Medium);
        stand.Margin = new Thickness(8, 0, 10, 0);
        fortschritt.Children.Add(stand);
        if (an.Beschaeftigt) fortschritt.Children.Add(new System.Windows.Controls.ProgressBar { IsIndeterminate = true, Width = 50, Height = 6 });
        if (an.Anweisungen.Count > 0)
        {
            var weg = new Button { Content = Lang.T("Alle löschen", "Remove all", lang), Margin = new Thickness(8, 0, 0, 0) };
            weg.Click += (_, _) =>
            {
                an.VergissAnweisungen();
                _state.UebernimmAnweisungen();
            };
            SetDock(weg, Dock.Right);
            fortschritt.Children.Add(weg);
        }
        var jetzt = new Button { Content = Lang.T("Jetzt auswerten", "Update now", lang) };
        jetzt.IsEnabled = an.Akte.Analysen.Count >= 2 && !an.Beschaeftigt && !_state.Partien.Laeuft && _state.IsProviderReady(_state.Provider);
        jetzt.Click += async (_, _) =>
        {
            await _state.TrainiereAsync();
            _state.UebernimmAnweisungen();
        };
        SetDock(jetzt, Dock.Right);
        fortschritt.Children.Add(jetzt);
        Oben(fortschritt);
        if (an.Fehler.TryGetValue(AnalyseSpeicher.TrainingId, out var fehler)) Oben(Satz(fehler, 13, farbe: Farben.Fehler));

        var bilanz = an.Bilanz();
        if (bilanz.Count > 0)
        {
            var rechts = Bilanz(bilanz, lang);
            rechts.Margin = new Thickness(40, 0, 0, 0);
            SetDock(rechts, Dock.Right);
            Children.Add(rechts);
        }
        var inhalt = Anweisungen(lang);
        if (an.Akte.Analysen.MaxBy(a => a.Zeit) is { } letzte && _state.Partien.Partien.FirstOrDefault(p => p.Id == letzte.Id) is { } partie)
            inhalt.Children.Insert(0, LetzteAnalyse(letzte, partie, lang));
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
        Dazu(Kachel.Text(Lang.T("Behalten", "Keep", lang), 13), 8);
        var wahl = new ComboBox { MinWidth = 150, IsEnabled = _state.VideoAktiv, ItemsSource = Behalten.Select(n => Lang.T($"die letzten {n}", $"last {n}", lang)).ToList() };
        wahl.SelectedIndex = Array.IndexOf(Behalten, _state.VideosFuer);
        wahl.SelectionChanged += (_, _) => { if (wahl.SelectedIndex >= 0) _state.VideosFuer = Behalten[wahl.SelectedIndex]; };
        System.Windows.Automation.AutomationProperties.SetName(wahl, Lang.T("Behalten", "Keep", lang));
        Dazu(wahl);
        Dazu(Kachel.Text(Groesse(film.Belegt(), lang), 13, farbe: Kachel.Leise));
        var oeffnen = Kachel.Knopf(Kachel.Text(Lang.T("Ordner öffnen", "Open folder", lang), 13, farbe: Farben.Akzent), null, 6, () =>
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
            an.Children.Add(Kachel.Text(Lang.T("Aufnahme läuft", "Recording", lang), 13, FontWeights.SemiBold, Farben.Fehler));
            Dazu(an);
        }
        if (film.Fehler is { } f)
        {
            var t = Satz(f, 13, farbe: Farben.Fehler);
            t.MaxWidth = 420;
            Dazu(t);
        }
        return reihe;
    }

    private string Stand(int neue, AppLanguage lang)
    {
        if (_state.Analysen.Trainiert) return Lang.T("Der Coach wird angepasst", "Tuning the coach", lang);
        if (_state.Analysen.Laufend is not null) return Lang.T("Letzte Partie wird analysiert", "Reviewing your last game", lang);
        if (!_state.AnalyseAktiv) return Lang.T("Automatische Analyse ist aus", "Automatic review is off", lang);
        return Lang.T($"{neue} von {AnalyseSpeicher.Takt} Partien bis zur nächsten Anpassung", $"{neue} of {AnalyseSpeicher.Takt} games until the next update", lang);
    }

    private StackPanel LetzteAnalyse(PartieAnalyse a, Partie p, AppLanguage lang)
    {
        var feld = new StackPanel { Margin = new Thickness(0, 0, 0, 30) };
        var kopf = new DockPanel();
        var auf = new Button { Content = Lang.T("Ganze Analyse öffnen", "Open full review", lang) };
        if (TryFindResource("Haupt") is Style stil) auf.Style = stil;
        auf.Click += (_, _) => new PartieFenster(_state, p) { Owner = Window.GetWindow(this) }.ShowDialog();
        SetDock(auf, Dock.Right);
        kopf.Children.Add(auf);
        kopf.Children.Add(Satz(Lang.T("Deine letzte Partie", "Your last game", lang), 17, FontWeights.Bold));
        feld.Children.Add(kopf);
        feld.Children.Add(Satz(a.Fazit.Text(lang), 15, FontWeights.SemiBold, abstand: 12));
        foreach (var f in a.Fehler.Take(3))
        {
            var reihe = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var runde = Satz(f.Runde, 14, FontWeights.Bold, Farben.Fehler);
            runde.Width = 42;
            SetDock(runde, Dock.Left);
            reihe.Children.Add(runde);
            reihe.Children.Add(Satz(f.Besser.Text(lang), 14));
            feld.Children.Add(reihe);
        }
        feld.Children.Add(Satz(Lang.T("Nächstes Mal: ", "Next time: ", lang) + a.Fokus.Text(lang), 14, FontWeights.Medium, Farben.Leben, 12));
        return feld;
    }

    private StackPanel Anweisungen(AppLanguage lang)
    {
        var an = _state.Analysen;
        var liste = new StackPanel();
        liste.Children.Add(Satz(Lang.T("Darauf achtet dein Coach", "What your coach watches for", lang), 17, FontWeights.Bold));
        if (an.Anweisungen.Count == 0)
            liste.Children.Add(Satz(an.Akte.Training is null
                ? Lang.T($"Nach {AnalyseSpeicher.Takt} analysierten Partien stehen hier deine wiederkehrenden Fehler und was der Coach dagegen sagt.", $"After {AnalyseSpeicher.Takt} reviewed games, your recurring mistakes and what the coach does about them show up here.", lang)
                : Lang.T("Zurzeit gibt es keine persönlichen Anweisungen.", "There are no personal instructions right now.", lang), 15, farbe: Kachel.Leise, abstand: 18));
        foreach (var a in an.Anweisungen)
        {
            var reihe = new DockPanel { Margin = new Thickness(0, 18, 0, 0) };
            var wahl = Schalter("", a.Aktiv, v =>
            {
                an.Schalte(a.Id, v);
                _state.UebernimmAnweisungen();
            });
            wahl.VerticalAlignment = VerticalAlignment.Top;
            wahl.Margin = new Thickness(0, 0, 8, 0);
            System.Windows.Automation.AutomationProperties.SetName(wahl, a.Text.Text(lang));
            DockPanel.SetDock(wahl, Dock.Left);
            reihe.Children.Add(wahl);
            var texte = new StackPanel { Opacity = a.Aktiv ? 1 : 0.45 };
            texte.Children.Add(Satz(a.Text.Text(lang), 15, FontWeights.SemiBold));
            texte.Children.Add(Satz(a.Grund.Text(lang), 14, abstand: 5));
            var meta = $"{a.Bedingung(lang)}  ·  {a.Art.Title(lang)}  ·  {Lang.T($"aus {a.Belege.Count} Partien", $"from {a.Belege.Count} games", lang)}";
            if (a.Urheber == Urheber.Coach) meta += Lang.T("  ·  Korrektur am Coach", "  ·  coach correction", lang);
            texte.Children.Add(Satz(meta, 13, farbe: Kachel.Leise, abstand: 5));
            reihe.Children.Add(texte);
            liste.Children.Add(reihe);
        }
        return liste;
    }

    private static StackPanel Bilanz(List<ArtBilanz> bilanz, AppLanguage lang)
    {
        bool vergleich = bilanz.Any(b => b.Vorher > 0);
        var feld = new StackPanel { Width = 290 };
        feld.Children.Add(Satz(Lang.T($"Fehler in den letzten {AnalyseSpeicher.Takt} Partien", $"Mistakes in your last {AnalyseSpeicher.Takt} games", lang), 17, FontWeights.Bold));
        foreach (var b in bilanz)
        {
            var kopf = new DockPanel { Margin = new Thickness(0, 14, 0, 5) };
            if (vergleich)
            {
                var vorher = Kachel.Text(Lang.T($"vorher {b.Vorher}", $"was {b.Vorher}", lang), 13, farbe: b.Jetzt < b.Vorher ? Farben.Leben : Kachel.Leise);
                vorher.Margin = new Thickness(8, 0, 0, 0);
                SetDock(vorher, Dock.Right);
                kopf.Children.Add(vorher);
            }
            var zahl = Kachel.Text($"{b.Jetzt}", 14, FontWeights.Bold);
            SetDock(zahl, Dock.Right);
            kopf.Children.Add(zahl);
            kopf.Children.Add(Kachel.Text(b.Art.Title(lang), 14, FontWeights.Medium));
            feld.Children.Add(kopf);
            var spur = new Grid { Height = 7 };
            spur.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Kachel.Fest(237, 240, 245) });
            spur.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Farben.Fehler, Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Left, Width = 290.0 * b.Jetzt / AnalyseSpeicher.Takt });
            feld.Children.Add(spur);
        }
        return feld;
    }
}
