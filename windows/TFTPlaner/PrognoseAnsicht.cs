using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;

namespace TFTPlaner;

public static class PrognoseAnsicht
{
    public const string BalkenMarke = "chancenbalken", KurvenMarke = "chancenkurve", TabellenMarke = "lobbytabelle";
    private const string Haken = "\uE73E", Kreuz = "\uE711";
    private static readonly FontFamily Symbole = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private static readonly Brush Leer = Kachel.Fest(228, 232, 238);

    private static TextBlock Wort(string text, double groesse, FontWeight staerke, Brush farbe) => new()
    {
        Text = text, FontSize = groesse, FontWeight = staerke, Foreground = farbe, VerticalAlignment = VerticalAlignment.Center
    };

    public static Brush Farbe(double p, OverlayStil stil) => PrognoseAuswertung.Prozentzahl(p) switch
    {
        >= 60 => stil.Gruen,
        >= 40 => stil.Blau,
        >= 20 => stil.Orange,
        _ => stil.Rot
    };

    public static FrameworkElement Balken(double anteil, Brush farbe, double hoehe)
    {
        double a = Math.Clamp(anteil, 0, 1);
        var grid = new Grid { Height = hoehe, Tag = BalkenMarke, VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(a, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - a, GridUnitType.Star) });
        var grund = new Border { Background = Leer, CornerRadius = new CornerRadius(hoehe / 2) };
        Grid.SetColumnSpan(grund, 2);
        grid.Children.Add(grund);
        if (a > 0) grid.Children.Add(new Border { Background = farbe, CornerRadius = new CornerRadius(hoehe / 2) });
        return grid;
    }

    private static FrameworkElement Gegnerzeile(string name, double chance, AppLanguage lang, double f, OverlayStil stil)
    {
        var zeile = new Grid { Margin = new Thickness(0, 5 * f, 0, 0) };
        zeile.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150 * f) });
        zeile.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        zeile.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 48 * f });
        var wer = Wort(name, 13.5 * f, FontWeights.SemiBold, stil.Text);
        wer.TextTrimming = TextTrimming.CharacterEllipsis;
        wer.Margin = new Thickness(0, 0, 8 * f, 0);
        var balken = Balken(chance, Farbe(chance, stil), 7 * f);
        var prozent = Wort(PrognoseTexte.Prozent(chance, lang), 13.5 * f, FontWeights.Bold, stil.Text);
        prozent.HorizontalAlignment = HorizontalAlignment.Right;
        prozent.Margin = new Thickness(8 * f, 0, 0, 0);
        Grid.SetColumn(balken, 1);
        Grid.SetColumn(prozent, 2);
        zeile.Children.Add(wer);
        zeile.Children.Add(balken);
        zeile.Children.Add(prozent);
        return zeile;
    }

    private static FrameworkElement Ausgangszeile(bool sieg, string satz, double abstand, double f, OverlayStil stil)
    {
        var zeile = new DockPanel { Margin = new Thickness(0, abstand * f, 0, 0) };
        var zeichen = Wort(sieg ? Haken : Kreuz, 12 * f, FontWeights.Normal, stil.Schrift(sieg ? stil.Gruen : stil.Rot));
        zeichen.FontFamily = Symbole;
        zeichen.VerticalAlignment = VerticalAlignment.Top;
        zeichen.Width = 19 * f;
        zeichen.Margin = new Thickness(0, 3 * f, 0, 0);
        DockPanel.SetDock(zeichen, Dock.Left);
        var text = Wort(satz, 13 * f, FontWeights.SemiBold, stil.Text);
        text.TextWrapping = TextWrapping.Wrap;
        zeile.Children.Add(zeichen);
        zeile.Children.Add(text);
        return zeile;
    }

    public static StackPanel Abschnitt(Prognose p, PrognoseKampf? kampf, AppLanguage lang, double f, OverlayStil stil)
    {
        var spalte = new StackPanel();
        if (p.Top4 is double top4)
        {
            var kopf = new DockPanel { LastChildFill = false };
            if (p.Sieg is double sieg)
            {
                var platz = Wort(PrognoseTexte.Platz1(sieg, lang), 13 * f, FontWeights.SemiBold, stil.Zweit);
                platz.VerticalAlignment = VerticalAlignment.Bottom;
                platz.Margin = new Thickness(8 * f, 0, 0, 4 * f);
                DockPanel.SetDock(platz, Dock.Right);
                kopf.Children.Add(platz);
            }
            var marke = Wort("Top 4", 14 * f, FontWeights.Bold, stil.Text);
            marke.VerticalAlignment = VerticalAlignment.Bottom;
            marke.Margin = new Thickness(0, 0, 8 * f, 4 * f);
            var zahl = Wort(PrognoseTexte.Prozent(top4, lang), 27 * f, FontWeights.ExtraBold, stil.Text);
            zahl.VerticalAlignment = VerticalAlignment.Bottom;
            kopf.Children.Add(marke);
            kopf.Children.Add(zahl);
            if (PrognoseAuswertung.Veraenderung(p.Verlauf, p.Runde, top4) is int d)
            {
                var pfeil = Wort(PrognoseTexte.Veraenderung(d), 13 * f, FontWeights.Bold, stil.Schrift(d > 0 ? stil.Gruen : stil.Rot));
                pfeil.VerticalAlignment = VerticalAlignment.Bottom;
                pfeil.Margin = new Thickness(9 * f, 0, 0, 4 * f);
                kopf.Children.Add(pfeil);
            }
            spalte.Children.Add(kopf);
            var balken = Balken(top4, Farbe(top4, stil), 14 * f);
            balken.Margin = new Thickness(0, 2 * f, 0, 0);
            spalte.Children.Add(balken);
        }
        else spalte.Children.Add(Wort(PrognoseTexte.AbDreiEins(lang), 13 * f, FontWeights.Medium, stil.Zweit));

        if (kampf is not null)
        {
            var satz = Wort(PrognoseTexte.Kampf(PrognoseTexte.Spieler(kampf.Spieler, kampf.Name, lang), kampf.Chance, lang), 15 * f, FontWeights.Bold, stil.Text);
            satz.Margin = new Thickness(0, 7 * f, 0, 3 * f);
            satz.TextWrapping = TextWrapping.Wrap;
            spalte.Children.Add(satz);
            spalte.Children.Add(Balken(kampf.Chance, Farbe(kampf.Chance, stil), 7 * f));
        }
        else if (p.Gesamt is double gesamt)
        {
            if (p.Markiert)
                foreach (var g in p.Gegner.Take(PrognoseRegeln.Gegnerzeilen))
                    spalte.Children.Add(Gegnerzeile(PrognoseTexte.Spieler(g.Spieler, g.Name, lang), g.Chance, lang, f, stil));
            else spalte.Children.Add(Gegnerzeile(PrognoseTexte.Zufaellig(lang), gesamt, lang, f, stil));
        }

        double abstand = 6;
        foreach (var (sieg, satz) in PrognoseTexte.Ausgaenge(p, lang))
        {
            spalte.Children.Add(Ausgangszeile(sieg, satz, abstand, f, stil));
            abstand = 2;
        }
        if (PrognoseTexte.Gefaehrlich(p))
        {
            var t = Wort(PrognoseTexte.Gefahr(p.Tod!.Value, lang), 14 * f, FontWeights.Bold, stil.Schrift(stil.Rot));
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 6 * f, 0, 0);
            spalte.Children.Add(t);
        }
        return spalte;
    }

    public static StackPanel Kurz(Prognose p, PrognoseKampf? kampf, AppLanguage lang, double f, OverlayStil stil)
    {
        var spalte = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var teile = PrognoseTexte.Schmal(p, kampf, lang).Split(" · ");
        for (int i = 0; i < teile.Length; i++)
        {
            var t = Wort(teile[i], (i == 0 ? 13 : 11.5) * f, i == 0 ? FontWeights.ExtraBold : FontWeights.SemiBold, stil.Text);
            t.HorizontalAlignment = HorizontalAlignment.Right;
            spalte.Children.Add(t);
        }
        spalte.Effect = stil.Schatten;
        return spalte;
    }

    public static StackPanel? Detail(Partie partie, AppLanguage lang)
    {
        var verlauf = PrognoseAuswertung.Geordnet(partie.Prognose);
        if (!verlauf.Any(t => t.Punkt.Top4 is not null)) return null;
        var spalte = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        spalte.Children.Add(Kachel.Text("Top 4", 14, FontWeights.Bold, Farben.Akzent));
        var kurve = new PrognoseKurve(verlauf) { Height = 150, Margin = new Thickness(0, 8, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(kurve, Lang.T("Top 4 im Verlauf der Partie", "Top 4 over the game", lang));
        spalte.Children.Add(kurve);
        foreach (var w in PrognoseAuswertung.Wendepunkte(partie.Prognose))
        {
            var t = Kachel.Text(PrognoseTexte.Wende(w, lang), 14, FontWeights.SemiBold, w.Gewonnen switch { true => Farben.Leben, false => Farben.Fehler, _ => Kachel.Tinte });
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 8, 0, 0);
            spalte.Children.Add(t);
        }
        return spalte;
    }
}

public sealed class PrognoseKurve : FrameworkElement
{
    private const double Links = 30, Rechts = 8, Oben = 8, Unten = 22;
    private readonly IReadOnlyList<(Runde Runde, PrognosePunkt Punkt)> _punkte;

    public PrognoseKurve(IReadOnlyList<(Runde Runde, PrognosePunkt Punkt)> punkte)
    {
        _punkte = punkte.Where(t => t.Punkt.Top4 is not null && PrognoseRunden.Index(t.Runde) is not null).ToList();
        Tag = PrognoseAnsicht.KurvenMarke;
    }

    public int Anzahl => _punkte.Count;

    protected override void OnRender(DrawingContext dc)
    {
        double breite = ActualWidth, hoch = ActualHeight;
        double flaeche = Math.Max(1, breite - Links - Rechts), hoehe = Math.Max(1, hoch - Oben - Unten);
        double Y(double v) => Oben + (1 - Math.Clamp(v, 0, 1)) * hoehe;
        int von = _punkte.Count > 0 ? PrognoseRunden.Index(_punkte[0].Runde)!.Value : 0;
        int bis = _punkte.Count > 0 ? PrognoseRunden.Index(_punkte[^1].Runde)!.Value : 0;
        double X(Runde r) => bis == von ? Links + flaeche / 2 : Links + 6 + (PrognoseRunden.Index(r)!.Value - von) / (double)(bis - von) * (flaeche - 12);
        void Text(string t, Brush farbe, FontWeight gewicht, double x, double y, bool mittig)
        {
            var f = new FormattedText(t, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, gewicht, FontStretches.Normal), 11, farbe, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(f, new Point(mittig ? Math.Clamp(x - f.Width / 2, 0, Math.Max(0, breite - f.Width)) : x - f.Width, y - f.Height / 2));
        }
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, breite, hoch));
        var fein = new System.Windows.Media.Pen(Kachel.Fest(228, 232, 238), 1);
        var halb = new System.Windows.Media.Pen(Kachel.Fest(160, 170, 184), 1.4);
        foreach (var (wert, stift) in new[] { (0.0, fein), (0.5, halb), (1.0, fein) })
        {
            dc.DrawLine(stift, new Point(Links, Y(wert)), new Point(breite - Rechts, Y(wert)));
            Text(((int)(wert * 100)).ToString(CultureInfo.InvariantCulture), Kachel.Leise, FontWeights.Normal, Links - 6, Y(wert), false);
        }
        var linie = new System.Windows.Media.Pen(Farben.Akzent, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        for (int i = 1; i < _punkte.Count; i++)
            dc.DrawLine(linie, new Point(X(_punkte[i - 1].Runde), Y(_punkte[i - 1].Punkt.Top4!.Value)), new Point(X(_punkte[i].Runde), Y(_punkte[i].Punkt.Top4!.Value)));
        int stage = 0;
        double belegt = double.MinValue;
        foreach (var (runde, punkt) in _punkte)
        {
            var ort = new Point(X(runde), Y(punkt.Top4!.Value));
            var (farbe, radius) = punkt.Gewonnen switch { true => (Farben.Leben, 5.0), false => (Farben.Fehler, 5.0), _ => (Farben.Akzent, 3.0) };
            dc.DrawEllipse(farbe, new System.Windows.Media.Pen(Brushes.White, 1.2), ort, radius, radius);
            if (runde.Stage != stage && ort.X - belegt > 34)
            {
                Text(runde.Text, Kachel.Tinte, FontWeights.SemiBold, ort.X, hoch - 8, true);
                belegt = ort.X;
                stage = runde.Stage;
            }
        }
    }
}

public sealed class ChancenView : DockPanel
{
    private readonly AppState _state;
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    public ChancenView(AppState state)
    {
        _state = state;
        Margin = new Thickness(24);
    }

    public void Render()
    {
        var lang = _state.Language;
        Children.Clear();
        var titel = Kachel.Text(PrognoseTexte.Reiter(lang), 26, FontWeights.Bold);
        titel.Margin = new Thickness(0, 0, 0, 18);
        SetDock(titel, Dock.Top);
        Children.Add(titel);
        if (!_state.Gewinnchancen) return;

        var alles = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        IReadOnlyList<PrognosePunkt> punkte = _state.Partien.Laeuft
            ? _state.Prognoseverlauf
            : _state.Partien.Partien.FirstOrDefault(p => p.Prognose is { } l && l.Any(x => x?.Top4 is not null))?.Prognose ?? [];
        var verlauf = PrognoseAuswertung.Geordnet(punkte);
        var lobby = _state.Partien.Laeuft ? _state.Gewinnchance?.Lobby : null;
        bool kurve = verlauf.Any(t => t.Punkt.Top4 is not null);
        if (kurve)
        {
            alles.Children.Add(Kachel.Text("Top 4", 14, FontWeights.Bold, Farben.Akzent));
            var bild = new PrognoseKurve(verlauf) { Height = 230, Margin = new Thickness(0, 8, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(bild, Lang.T("Top 4 im Verlauf der Partie", "Top 4 over the game", lang));
            alles.Children.Add(bild);
        }
        else if (lobby is null) alles.Children.Add(Satz(PrognoseTexte.Leer(lang), 15, Kachel.Leise));
        if (lobby is not null)
        {
            if (lobby[0].Top4 is null) alles.Children.Add(Satz(PrognoseTexte.AbDreiEins(lang), 14, Kachel.Leise));
            alles.Children.Add(Tabelle(lobby, lang));
        }
        var (richtig, gesamt) = PrognoseAuswertung.Trefferquote(_state.Partien.Partien);
        if (gesamt >= PrognoseRegeln.Trefferkaempfe)
        {
            var t = Satz(PrognoseTexte.Treffer(richtig, gesamt, lang), 15, Kachel.Tinte);
            t.FontWeight = FontWeights.SemiBold;
            t.Margin = new Thickness(0, 22, 0, 0);
            alles.Children.Add(t);
        }
        _scroll.Content = alles;
        Children.Add(_scroll);
    }

    private static TextBlock Satz(string text, double groesse, Brush farbe)
    {
        var t = Kachel.Text(text, groesse, farbe: farbe);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(0, 10, 0, 0);
        return t;
    }

    private static StackPanel Tabelle(IReadOnlyList<PrognoseZeile> lobby, AppLanguage lang)
    {
        var tabelle = new StackPanel { Margin = new Thickness(0, 22, 0, 0), Tag = PrognoseAnsicht.TabellenMarke };
        double[] breiten = [2.2, .8, .8, 1.8, 1, 1, 2.2];
        Grid Reihe()
        {
            var g = new Grid();
            foreach (var b in breiten) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(b, GridUnitType.Star) });
            return g;
        }
        void Zelle(Grid g, int spalte, UIElement inhalt)
        {
            Grid.SetColumn(inhalt, spalte);
            g.Children.Add(inhalt);
        }
        TextBlock Text(string t, FontWeight gewicht, Brush farbe, double groesse = 14)
        {
            var b = Kachel.Text(t, groesse, gewicht, farbe);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.TextTrimming = TextTrimming.CharacterEllipsis;
            b.Margin = new Thickness(8, 0, 8, 0);
            return b;
        }
        var kopf = Reihe();
        string[] namen =
        [
            Lang.T("Spieler", "Player", lang), "HP", "Level", Lang.T("Stärke", "Strength", lang), "Top 4", Lang.T("Platz 1", "1st", lang),
            Lang.T("Raus im nächsten Kampf", "Out next fight", lang)
        ];
        for (int i = 0; i < namen.Length; i++) Zelle(kopf, i, Text(namen[i], FontWeights.SemiBold, Kachel.Leise, 12.5));
        kopf.Margin = new Thickness(0, 0, 0, 4);
        tabelle.Children.Add(kopf);
        foreach (var z in lobby.OrderByDescending(z => z.Hp ?? -1).ThenBy(z => z.Spieler))
        {
            var g = Reihe();
            g.Height = 34;
            bool ich = z.Spieler == 0;
            var farbe = z.Lebt ? Kachel.Tinte : Kachel.Leise;
            Zelle(g, 0, Text(PrognoseTexte.Spieler(z.Spieler, z.Name, lang), ich ? FontWeights.Bold : FontWeights.SemiBold, farbe));
            Zelle(g, 1, Text(z.Hp?.ToString(CultureInfo.InvariantCulture) ?? "", FontWeights.Medium, farbe));
            Zelle(g, 2, Text(z.Level?.ToString(CultureInfo.InvariantCulture) ?? "", FontWeights.Medium, farbe));
            if (z.Lebt)
            {
                var balken = PrognoseAnsicht.Balken(z.Staerke, Farben.Akzent, 8);
                balken.Margin = new Thickness(8, 0, 16, 0);
                Zelle(g, 3, balken);
                Zelle(g, 4, Text(z.Top4 is double t4 ? PrognoseTexte.Prozent(t4, lang) : "", FontWeights.SemiBold, farbe));
                Zelle(g, 5, Text(z.Sieg is double s ? PrognoseTexte.Prozent(s, lang) : "", FontWeights.Medium, farbe));
                Zelle(g, 6, Text(z.Tod is double d ? PrognoseTexte.Prozent(d, lang) : "", FontWeights.Medium, z.Tod is >= .05 ? Farben.Fehler : farbe));
            }
            tabelle.Children.Add(new Border { Background = ich ? Kachel.Gewaehlt : Brushes.Transparent, CornerRadius = new CornerRadius(6), Child = g });
            tabelle.Children.Add(new Border { Height = 1, Background = Kachel.Fest(228, 232, 238) });
        }
        return tabelle;
    }
}
