using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using MessageBox = System.Windows.MessageBox;
using Orientation = System.Windows.Controls.Orientation;

namespace TFTPlaner;

public sealed class PartienView : DockPanel
{
    private readonly AppState _state;
    private readonly Dictionary<string, (DateTime Stand, BitmapImage Bild)> _bilder = new();
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private string? _filter;

    public PartienView(AppState state)
    {
        _state = state;
        Margin = new Thickness(26, 22, 18, 0);
    }

    public static string PlatzText(int? p, AppLanguage lang) => p switch
    {
        null => "?",
        int n when lang == AppLanguage.De => $"{n}.",
        1 => "1st",
        2 => "2nd",
        3 => "3rd",
        int n => $"{n}th"
    };

    public static Brush PlatzFarbe(int? p) => p switch
    {
        null => ZugFarben.Pink,
        1 => ZugFarben.Gelb,
        <= 4 => ZugFarben.Violett,
        _ => ZugFarben.Linie
    };

    public static Brush PlatzSchrift(int? p) => p is > 1 and <= 4 ? Brushes.White : ZugFarben.Tinte;

    public void Render()
    {
        var lang = _state.Language;
        var alle = _state.Partien.Partien;
        if (_filter is not null && !alle.Any(p => p.Comps.Any(c => c.Name == _filter))) _filter = null;
        var liste = alle.Where(p => _filter is null || p.Comps.Any(c => c.Name == _filter)).ToList();
        Children.Clear();

        var kopf = new DockPanel { Margin = new Thickness(0, 0, 8, 18) };
        if (liste.Count > 0)
        {
            var bilanz = Bilanz(PartienBilanz.Von(liste), lang);
            SetDock(bilanz, Dock.Right);
            kopf.Children.Add(bilanz);
        }
        kopf.Children.Add(ZugStil.Gross(Lang.T("Partien", "Match history", lang), 40, Kachel.Tinte));
        SetDock(kopf, Dock.Top);
        Children.Add(kopf);

        if (alle.Count == 0)
        {
            var leer = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 440 };
            var titel = ZugStil.Gross(Lang.T("Noch keine Partien", "No games yet", lang), 24, Kachel.Tinte);
            titel.HorizontalAlignment = HorizontalAlignment.Center;
            leer.Children.Add(titel);
            var text = Kachel.Text(Lang.T("Starte vor deiner nächsten Partie die Leiste. Comp, Screenshot und Platzierung erscheinen dann hier.",
                "Start the overlay before your next game. The comp, a screenshot and your placement will show up here.", lang), 16, FontWeights.Medium);
            text.TextWrapping = TextWrapping.Wrap;
            text.TextAlignment = TextAlignment.Center;
            text.Margin = new Thickness(0, 8, 0, 0);
            leer.Children.Add(text);
            Children.Add(leer);
            return;
        }

        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        chips.Children.Add(Chip(Lang.T("Alle", "All", lang), null, alle.Count, null));
        foreach (var g in alle.SelectMany(p => p.Comps.DistinctBy(c => c.Name)).GroupBy(c => c.Name).OrderByDescending(g => g.Count()))
            chips.Children.Add(Chip(g.First().Title(lang), g.First().Carry, g.Count(), g.Key));
        SetDock(chips, Dock.Top);
        Children.Add(chips);

        if (CoachVergleich.Von(liste) is { Count: > 0 } vergleich)
        {
            var reihe = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            foreach (var v in vergleich)
            {
                var t = Kachel.Text(VergleichText(v, lang), 16, FontWeights.SemiBold);
                t.Margin = new Thickness(0, 0, 28, 0);
                reihe.Children.Add(t);
            }
            SetDock(reihe, Dock.Top);
            Children.Add(reihe);
        }

        var zeilen = new StackPanel();
        foreach (var p in liste)
        {
            zeilen.Children.Add(Zeile(p, lang));
        }
        _scroll.Content = zeilen;
        Children.Add(_scroll);
    }

    private static string VergleichText(CoachVergleich v, AppLanguage lang)
    {
        var schnitt = v.Bilanz.Schnitt!.Value.ToString("0.0", CultureInfo.GetCultureInfo(lang == AppLanguage.De ? "de-AT" : "en-GB"));
        return Lang.T($"Coach {v.Stil.Title()}: Schnitt {schnitt} aus {v.Bilanz.Gewertet} {(v.Bilanz.Gewertet == 1 ? "Partie" : "Partien")}",
            $"{v.Stil.Title()} coach: average {schnitt} over {v.Bilanz.Gewertet} {(v.Bilanz.Gewertet == 1 ? "game" : "games")}", lang);
    }

    private static StackPanel Bilanz(PartienBilanz b, AppLanguage lang)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        void Zahl(string wert, string name)
        {
            var w = ZugStil.Gross(wert, 26, Kachel.Tinte);
            w.Margin = new Thickness(24, 0, 5, 0);
            row.Children.Add(w);
            row.Children.Add(Kachel.Text(name, 15, FontWeights.SemiBold));
        }
        Zahl($"{b.Spiele}", Lang.T("Partien", b.Spiele == 1 ? "Game" : "Games", lang));
        Zahl(b.Schnitt?.ToString("0.0", CultureInfo.GetCultureInfo(lang == AppLanguage.De ? "de-AT" : "en-GB")) ?? "–", Lang.T("Schnitt", "Avg place", lang));
        Zahl(b.Gewertet == 0 ? "–" : $"{Math.Round(100.0 * b.Top4 / b.Gewertet)}%", "Top 4");
        Zahl($"{b.Siege}", Lang.T("Siege", b.Siege == 1 ? "Win" : "Wins", lang));
        return row;
    }

    private Button Chip(string titel, UnitInfo? carry, int anzahl, string? wert)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (carry is not null)
        {
            var p = ZugStil.Portraet(_state, carry, 26, 6);
            p.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(p);
        }
        row.Children.Add(Kachel.Text(titel, 15, FontWeights.SemiBold));
        var n = Kachel.Text($"{anzahl}", 15, farbe: Kachel.Leise);
        n.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(n);
        var b = Kachel.Knopf(row, _filter == wert ? Kachel.Gewaehlt : Kachel.Flaeche, 8, () => { _filter = wert; Render(); });
        b.Height = 38;
        b.Padding = new Thickness(12, 0, 12, 0);
        b.Margin = new Thickness(0, 0, 8, 8);
        return b;
    }

    private FrameworkElement Zeile(Partie p, AppLanguage lang)
    {
        bool live = _state.Partien.Aktive?.Id == p.Id;
        var row = new DockPanel { Margin = new Thickness(0, 0, 8, 14) };

        var platz = Kachel.Knopf(ZugStil.Gross(live ? "Live" : PlatzText(p.Platz, lang), 20, live ? Brushes.White : PlatzSchrift(p.Platz)), live ? Kachel.Blau : PlatzFarbe(p.Platz), 8, () => { });
        platz.Width = 76;
        platz.Height = 76;
        platz.Margin = new Thickness(0, 0, 8, 0);
        platz.IsEnabled = !live;
        platz.ToolTip = Lang.T("Platzierung ändern", "Change placement", lang);
        var menu = new ContextMenu { PlacementTarget = platz, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (int? n in Enumerable.Range(1, 8).Select(n => (int?)n).Concat(p.Platz is null ? [] : new int?[] { null }))
        {
            var eintrag = new MenuItem { Header = n is null ? Lang.T("Unbekannt", "Unknown", lang) : PlatzText(n, lang) };
            eintrag.Click += (_, _) => _state.Partien.SetzePlatz(n, p.Id);
            menu.Items.Add(eintrag);
        }
        platz.Click += (_, _) => menu.IsOpen = true;
        row.Children.Add(platz);

        if (p.Comps[^1].Carry is { } carry)
        {
            var bild = new Border { Width = 112, Height = 76, CornerRadius = new CornerRadius(9), Background = ZugFarben.Dunkel, Margin = new Thickness(0, 0, 18, 0), ToolTip = carry.Name };
            Kunst.Setze(bild, _state.Store, carry.Bild, 384, new Rect(0, .06, 1, .68));
            row.Children.Add(bild);
        }

        var rechts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
        if (!live) Analyseknopf(rechts, p, lang);
        foreach (var a in p.Aufnahmen.TakeLast(2)) Vorschau(rechts, p, a.Datei, a.Runde, lang);
        if (p.Endbild is { } ende) Vorschau(rechts, p, ende, Lang.T("Ende", "End", lang), lang);
        var weg = Kachel.Knopf(new TextBlock { Text = "\uE74D", FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"), FontSize = 14, Foreground = Kachel.Leise }, null, 6, () => Loesche(p, lang));
        weg.Width = weg.Height = 28;
        weg.Visibility = live ? Visibility.Hidden : Visibility.Visible;
        weg.ToolTip = Lang.T("Partie löschen", "Delete game", lang);
        rechts.Children.Add(weg);
        SetDock(rechts, Dock.Right);
        row.Children.Add(rechts);

        var texte = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Kachel.Text(string.Join(" → ", p.Comps.Select(c => c.Title(lang))), 18, FontWeights.Bold);
        name.TextWrapping = TextWrapping.Wrap;
        texte.Children.Add(name);
        var teile = new List<string> { p.Beginn.ToString(lang == AppLanguage.De ? "d. MMMM, HH:mm" : "d MMM, HH:mm", CultureInfo.GetCultureInfo(lang == AppLanguage.De ? "de-AT" : "en-GB")), Lang.T($"bis {p.Stand().Text}", $"until {p.Stand().Text}", lang) };
        if (p.Level is int level) teile.Add($"Level {level}");
        teile.Add($"{p.Minuten()} min");
        if (p.Coaches.Any(c => CoachStilExtensions.Parse(c) != CoachStil.Normal)) teile.Add($"Coach {string.Join(" + ", p.Coaches.Select(c => CoachStilExtensions.Parse(c).Title()))}");
        var details = Kachel.Text(string.Join("  ·  ", teile), 14.5, FontWeights.Medium, Kachel.Leise);
        details.TextWrapping = TextWrapping.Wrap;
        details.Margin = new Thickness(0, 4, 0, 0);
        texte.Children.Add(details);
        if (p.Platz is null && !live)
        {
            var offen = Kachel.Text(Lang.T("Platzierung nicht erkannt, links anklicken", "Placement not detected, click ? to set it", lang), 14.5, FontWeights.SemiBold, Farben.Fehler);
            offen.Margin = new Thickness(0, 4, 0, 0);
            texte.Children.Add(offen);
        }
        row.Children.Add(texte);
        return row;
    }

    private void Analyseknopf(StackPanel ziel, Partie p, AppLanguage lang)
    {
        if (_state.Analysen.Laufend == p.Id)
        {
            ziel.Children.Add(new System.Windows.Controls.ProgressBar { IsIndeterminate = true, Width = 40, Height = 6, Margin = new Thickness(0, 0, 8, 0) });
            var laeuft = Kachel.Text(Lang.T("Analyse läuft", "Analyzing", lang), 13, farbe: Kachel.Leise);
            laeuft.Margin = new Thickness(0, 0, 14, 0);
            ziel.Children.Add(laeuft);
        }
        else if (_state.Rekorder.Lade(p.Id) is not null || _state.Gewinnchancen && p.Prognose?.Any(x => x?.Top4 is not null) == true)
        {
            var titel = _state.Rekorder.Lade(p.Id) is null ? PrognoseTexte.Reiter(lang)
                : _state.Analysen.Analyse(p.Id) is null ? Lang.T("Mitschnitt", "Recording", lang) : Lang.T("Analyse", "Review", lang);
            var b = Kachel.Knopf(Kachel.Text(titel, 15, FontWeights.SemiBold), Kachel.Gewaehlt, 9, () => new PartieFenster(_state, p) { Owner = Window.GetWindow(this) }.ShowDialog());
            b.Height = 38;
            b.Padding = new Thickness(12, 0, 12, 0);
            b.Margin = new Thickness(0, 0, 14, 0);
            ziel.Children.Add(b);
        }
    }

    private void Vorschau(StackPanel ziel, Partie p, string datei, string titel, AppLanguage lang)
    {
        if (Lade(datei) is not { } bild) return;
        var feld = new Border
        {
            Width = 128, Height = 76, CornerRadius = new CornerRadius(7), Background = new ImageBrush(bild) { Stretch = Stretch.UniformToFill },
            Child = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(166, 0, 0, 0)), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 2), Margin = new Thickness(4),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Child = Kachel.Text(titel, 11, FontWeights.Bold, Brushes.White)
            }
        };
        var b = Kachel.Knopf(feld, null, 7, () => new BildFenster(_state, p, datei) { Owner = Window.GetWindow(this) }.ShowDialog());
        b.Margin = new Thickness(0, 0, 10, 0);
        b.ToolTip = Lang.T("Screenshot vergrößern", "Enlarge screenshot", lang);
        ziel.Children.Add(b);
    }

    private BitmapImage? Lade(string datei)
    {
        var pfad = _state.Partien.BildPfad(datei);
        var stand = File.GetLastWriteTimeUtc(pfad);
        if (_bilder.TryGetValue(datei, out var alt) && alt.Stand == stand) return alt.Bild;
        if (BildFenster.Lade(pfad, 320) is not { } neu) return null;
        _bilder[datei] = (stand, neu);
        return neu;
    }

    private void Loesche(Partie p, AppLanguage lang)
    {
        var antwort = MessageBox.Show(Window.GetWindow(this)!, Lang.T("Diese Partie löschen? Die Screenshots kommen in den Papierkorb.", "Delete this game? Its screenshots go to the Recycle Bin.", lang),
            Lang.T("Partie löschen", "Delete game", lang), MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (antwort == MessageBoxResult.OK) _state.LoeschePartie(p.Id);
    }
}

public sealed class BildFenster : Window
{
    public BildFenster(AppState state, Partie partie, string start)
    {
        var lang = state.Language;
        Title = "TFT-Planer";
        Width = Math.Min(1040, SystemParameters.WorkArea.Width);
        Height = Math.Min(700, SystemParameters.WorkArea.Height);
        Background = Brushes.White;
        FontFamily = ZugStil.Normal;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var bilder = partie.Aufnahmen.Select(a => (a.Datei, Titel: $"{a.Comp.Title(lang)} {a.Runde}")).ToList();
        if (partie.Endbild is { } ende) bilder.Add((ende, Lang.T("Ende", "End", lang)));
        var bild = new Image { Stretch = Stretch.Uniform };
        var wahl = new ComboBox { MinWidth = 180, Margin = new Thickness(0, 0, 8, 0), ItemsSource = bilder.Select(b => b.Titel), VerticalContentAlignment = VerticalAlignment.Center };
        wahl.SelectionChanged += (_, _) => bild.Source = wahl.SelectedIndex < 0 ? null : Lade(state.Partien.BildPfad(bilder[wahl.SelectedIndex].Datei), 1440);
        wahl.SelectedIndex = Math.Max(0, bilder.FindIndex(b => b.Datei == start));

        var ordner = new Button { Content = Lang.T("Im Explorer zeigen", "Show in Explorer", lang) };
        ordner.Click += (_, _) => Process.Start("explorer.exe", $"/select,\"{state.Partien.BildPfad(bilder[wahl.SelectedIndex].Datei)}\"");
        var knoepfe = new StackPanel { Orientation = Orientation.Horizontal, Children = { wahl, ordner } };
        DockPanel.SetDock(knoepfe, Dock.Right);
        var titel = partie.Comps[^1].Title(lang) + (partie.Platz is null ? "" : $"  {PartienView.PlatzText(partie.Platz, lang)}");
        var kopf = new DockPanel { Margin = new Thickness(0, 0, 0, 14), Children = { knoepfe, ZugStil.Gross(titel, 24, Kachel.Tinte) } };
        DockPanel.SetDock(kopf, Dock.Top);
        Content = new DockPanel { Margin = new Thickness(20), Children = { kopf, bild } };
    }

    public static BitmapImage? Lade(string pfad, int breite)
    {
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            b.DecodePixelWidth = breite;
            b.UriSource = new Uri(pfad);
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException) { return null; }
    }
}
