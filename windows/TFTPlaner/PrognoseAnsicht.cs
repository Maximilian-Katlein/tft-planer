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
    private static readonly Brush Leer = Kachel.Fest(227, 225, 238);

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
                new Typeface(ZugStil.Normal, FontStyles.Normal, gewicht, FontStretches.Normal), 13, farbe, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(f, new Point(mittig ? Math.Clamp(x - f.Width / 2, 0, Math.Max(0, breite - f.Width)) : x - f.Width, y - f.Height / 2));
        }
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, breite, hoch));
        var fein = new System.Windows.Media.Pen(Kachel.Fest(227, 225, 238), 1);
        var halb = new System.Windows.Media.Pen(Kachel.Fest(138, 131, 168), 1.4);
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
        Margin = new Thickness(26, 22, 18, 0);
    }

    public void Render()
    {
        var lang = _state.Language;
        Children.Clear();
        if (!_state.Gewinnchancen) return;

        var alles = new StackPanel { Margin = new Thickness(0, 0, 8, 24) };
        IReadOnlyList<PrognosePunkt> punkte = _state.Partien.Laeuft
            ? _state.Prognoseverlauf
            : _state.Partien.Partien.FirstOrDefault(p => p.Prognose is { } l && l.Any(x => x?.Top4 is not null))?.Prognose ?? [];
        var verlauf = PrognoseAuswertung.Geordnet(punkte);
        var lage = _state.Partien.Laeuft ? _state.Gewinnchance : null;
        var lobby = lage?.Lobby;
        bool kurve = verlauf.Any(t => t.Punkt.Top4 is not null);
        if (lage?.Top4 is null) alles.Children.Add(ZugStil.Gross(PrognoseTexte.Reiter(lang), 30, Kachel.Tinte));
        else alles.Children.Add(Oben(lage, lang));
        if (!kurve && lobby is null) alles.Children.Add(Satz(PrognoseTexte.Leer(lang), 16, Kachel.Tinte));
        if (lobby is not null)
        {
            if (lobby[0].Top4 is null) alles.Children.Add(Satz(PrognoseTexte.AbDreiEins(lang), 16, Kachel.Tinte));
            alles.Children.Add(Tabelle(lobby, lang));
        }
        if (kurve)
        {
            alles.Children.Add(Titel(Lang.T("Top 4 im Verlauf", "Top 4 over the match", lang), 26));
            var bild = new PrognoseKurve(verlauf) { Height = 230 };
            System.Windows.Automation.AutomationProperties.SetName(bild, Lang.T("Top 4 im Verlauf der Partie", "Top 4 over the game", lang));
            alles.Children.Add(bild);
            var legende = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var (farbe, wort) in new[] { (Farben.Leben, Lang.T("Kampf gewonnen", "Fight won", lang)), (Farben.Fehler, Lang.T("Kampf verloren", "Fight lost", lang)) })
            {
                legende.Children.Add(new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = farbe, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
                var t = ZugStil.Wort(wort, 14.5, Kachel.Tinte, FontWeights.Medium);
                t.Margin = new Thickness(0, 0, 20, 0);
                legende.Children.Add(t);
            }
            alles.Children.Add(legende);
        }
        var (richtig, gesamt) = PrognoseAuswertung.Trefferquote(_state.Partien.Partien);
        if (gesamt >= PrognoseRegeln.Trefferkaempfe)
        {
            var t = Satz(PrognoseTexte.Treffer(richtig, gesamt, lang), 16, Kachel.Tinte);
            t.FontWeight = FontWeights.SemiBold;
            t.Margin = new Thickness(0, 22, 0, 0);
            alles.Children.Add(t);
        }
        _scroll.Content = alles;
        Children.Add(_scroll);
    }

    private static TextBlock Titel(string text, double oben)
    {
        var t = ZugStil.Wort(text, 20, Kachel.Tinte);
        t.Margin = new Thickness(0, oben, 0, 12);
        return t;
    }

    public Func<PrognoseGegner, UnitInfo?>? Gesicht { get; set; }

    private Grid Oben(Prognose lage, AppLanguage lang)
    {
        var feld = new Grid();
        feld.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        feld.ColumnDefinitions.Add(new ColumnDefinition());
        TextBlock Zahl(double wert, double groesse, string wort)
        {
            var t = new TextBlock { Foreground = Kachel.Tinte };
            t.Inlines.Add(new System.Windows.Documents.Run(PrognoseTexte.Prozent(wert, lang)) { FontFamily = ZugStil.Breit, FontWeight = FontWeights.ExtraBold, FontSize = groesse });
            t.Inlines.Add(new System.Windows.Documents.Run(" " + wort) { FontSize = 18, FontWeight = FontWeights.SemiBold });
            return t;
        }
        var links = new StackPanel();
        links.Children.Add(Zahl(lage.Top4!.Value, 66, "Top 4"));
        if (lage.Sieg is double sieg) links.Children.Add(Zahl(sieg, 36, ZugTexte.Erster(lang)));
        if (lage is { Top4BeiSieg: double beiSieg, Top4BeiNiederlage: double beiNiederlage })
        {
            var gabel = ZugKarte.Gabel(lage.Top4.Value, beiSieg, beiNiederlage, lang, Kachel.Tinte, ZugFarben.Violett);
            gabel.LayoutTransform = new ScaleTransform(.92, .92);
            gabel.Margin = new Thickness(0, 6, 0, 0);
            links.Children.Add(gabel);
        }
        feld.Children.Add(links);

        var kampf = _state.Kampfchance;
        IReadOnlyList<PrognoseGegner> gegner = kampf is null ? ZugTexte.Naechste(lage).Where(g => g.Spieler >= 0).ToList() : [new PrognoseGegner(kampf.Spieler, kampf.Name, kampf.Chance)];
        if (gegner.Count == 0) return feld;
        var rechts = new StackPanel();
        rechts.Children.Add(Titel(kampf is null ? ZugTexte.Naechsterkampf(lang) : Lang.T("Dieser Kampf", "This fight", lang), 4));
        var karten = new Grid();
        var gesicht = Gesicht ?? ZugLage.Von(_state).Gesicht;
        for (int i = 0; i < PrognoseRegeln.Gegnerzeilen; i++) karten.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < gegner.Count; i++)
        {
            var g = gegner[i];
            var name = PrognoseTexte.Spieler(g.Spieler, g.Name, lang);
            var bild = new Border { Height = 176, CornerRadius = new CornerRadius(12), Background = Kachel.Gewaehlt };
            if (gesicht?.Invoke(g) is { } unit) Kunst.Setze(bild, _state.Store, unit.Bild, 384, new Rect(0, 0, 1, .9));
            else
            {
                var zeichen = ZugStil.Gross(g.Name.Length > 0 ? g.Name[..1].ToUpperInvariant() : $"{g.Spieler + 1}", 60, ZugFarben.Violett);
                zeichen.HorizontalAlignment = HorizontalAlignment.Center;
                bild.Child = zeichen;
            }
            var wer = ZugStil.Wort(name, 16, Kachel.Tinte, FontWeights.SemiBold);
            wer.TextTrimming = TextTrimming.CharacterEllipsis;
            wer.Margin = new Thickness(0, 9, 0, 0);
            var spalte = new StackPanel { Margin = new Thickness(0, 0, 12, 0), Children = { bild, wer, ZugStil.Gross(PrognoseTexte.Prozent(g.Chance, lang), 32, Kachel.Tinte) } };
            Grid.SetColumn(spalte, i);
            karten.Children.Add(spalte);
        }
        rechts.Children.Add(karten);
        Grid.SetColumn(rechts, 1);
        feld.Children.Add(rechts);
        return feld;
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
        TextBlock Text(string t, FontWeight gewicht, Brush farbe, double groesse = 16)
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
        for (int i = 0; i < namen.Length; i++) Zelle(kopf, i, Text(namen[i], FontWeights.SemiBold, Kachel.Leise, 14));
        kopf.Margin = new Thickness(0, 0, 0, 4);
        tabelle.Children.Add(kopf);
        foreach (var z in lobby.OrderByDescending(z => z.Hp ?? -1).ThenBy(z => z.Spieler))
        {
            var g = Reihe();
            g.Height = 42;
            bool ich = z.Spieler == 0;
            var farbe = ich ? Brushes.White : z.Lebt ? Kachel.Tinte : Kachel.Leise;
            Zelle(g, 0, Text(PrognoseTexte.Spieler(z.Spieler, z.Name, lang), ich ? FontWeights.Bold : FontWeights.SemiBold, farbe));
            Zelle(g, 1, Text(z.Hp?.ToString(CultureInfo.InvariantCulture) ?? "", FontWeights.Medium, farbe));
            Zelle(g, 2, Text(z.Level?.ToString(CultureInfo.InvariantCulture) ?? "", FontWeights.Medium, farbe));
            if (z.Lebt)
            {
                var balken = PrognoseAnsicht.Balken(z.Staerke, ich ? ZugFarben.Gelb : Farben.Akzent, 8);
                balken.Margin = new Thickness(8, 0, 16, 0);
                Zelle(g, 3, balken);
                Zelle(g, 4, Text(z.Top4 is double t4 ? PrognoseTexte.Prozent(t4, lang) : "", FontWeights.SemiBold, farbe));
                Zelle(g, 5, Text(z.Sieg is double s ? PrognoseTexte.Prozent(s, lang) : "", FontWeights.Medium, farbe));
                Zelle(g, 6, Text(z.Tod is double d ? PrognoseTexte.Prozent(d, lang) : "", FontWeights.Medium, z.Tod is >= .05 && !ich ? Farben.Fehler : farbe));
            }
            tabelle.Children.Add(new Border { Background = ich ? ZugFarben.Violett : Brushes.Transparent, CornerRadius = new CornerRadius(9), Child = g });
        }
        return tabelle;
    }
}
