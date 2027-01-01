using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Path = System.Windows.Shapes.Path;

namespace TFTPlaner;

public enum ZugTeil { Chancen, Augment, Warten, Kaufen, Stellen, Verkaufen, Bauen, Gold, Vorschau, Hinweis, Naechster }

public sealed record ZugLage(Prognose? Chance, PrognoseKampf? Kampf, IReadOnlyList<AugmentUrteil>? Augments = null, Func<PrognoseGegner, UnitInfo?>? Gesicht = null)
{
    public static ZugLage Von(AppState state) => new(state.Gewinnchance, state.Kampfchance, state.AugmentWahl, g => Gegnergesicht(state, g));

    private static UnitInfo? Gegnergesicht(AppState state, PrognoseGegner gegner)
    {
        if (gegner.Name.Length == 0) return null;
        bool Gleich(string? name) => string.Equals(name, gegner.Name, StringComparison.OrdinalIgnoreCase);
        var rivale = state.StellungKarte?.Rivalen.FirstOrDefault(r => Gleich(r.Name));
        var unit = (rivale?.Traeger ?? rivale?.Staerkste.FirstOrDefault())?.Unit
            ?? state.Sichtungen.LastOrDefault(s => Gleich(s.Gegner))?.Units.Where(u => u.Gegner).OrderByDescending(u => u.Sterne).FirstOrDefault()?.Unit;
        return unit is null ? null : state.Store.UnitOderStart(unit);
    }
}

public static class ZugTexte
{
    private static string T(string de, string en, AppLanguage lang) => Lang.T(de, en, lang);

    public static List<ZugTeil> Teile(Zugplan plan, ZugLage lage)
    {
        bool kampf = lage.Kampf is not null;
        var aus = new List<ZugTeil>();
        if (kampf || lage.Chance?.Top4 is not null) aus.Add(ZugTeil.Chancen);
        if (lage.Augments is { Count: > 0 }) aus.Add(ZugTeil.Augment);
        if (plan.Warten is not null) aus.Add(ZugTeil.Warten);
        if (plan.Kaeufe.Count > 0) aus.Add(ZugTeil.Kaufen);
        if (!kampf && plan.Warten is null && Stellen(plan).Count > 0) aus.Add(ZugTeil.Stellen);
        if (plan.Verkaeufe.Count > 0) aus.Add(ZugTeil.Verkaufen);
        if (plan.Bau is not null || !kampf && plan.Warten is null && plan.Halten is not null) aus.Add(ZugTeil.Bauen);
        if (plan.Warten is null) aus.Add(ZugTeil.Gold);
        if (!string.IsNullOrWhiteSpace(plan.Naechste)) aus.Add(ZugTeil.Vorschau);
        if (!string.IsNullOrWhiteSpace(plan.Hinweis)) aus.Add(ZugTeil.Hinweis);
        if (!kampf && Naechste(lage.Chance).Count > 0) aus.Add(ZugTeil.Naechster);
        return aus;
    }

    public static List<ZugStellen> Stellen(Zugplan plan) => plan.Stellen.Where(s => !s.AusShop).ToList();

    public static ZugStellen? Feldplatz(Zugplan plan, ZugKauf kauf) => plan.Stellen.FirstOrDefault(s => s.AusShop && s.Unit.Bild == kauf.Unit.Bild);

    public static List<PrognoseGegner> Naechste(Prognose? p) =>
        p is null ? [] : p.Markiert && p.Gegner.Count > 0 ? p.Gegner.Take(3).ToList() : p.Gesamt is double g ? [new PrognoseGegner(-1, "", g)] : [];

    public static string Ort(int row, int col, AppLanguage lang)
    {
        var reihe = row switch
        {
            0 => T("vorne", "front", lang),
            1 => T("zweite Reihe", "second row", lang),
            2 => T("dritte Reihe", "third row", lang),
            _ => T("hinten", "back", lang)
        };
        var seite = col <= 1 ? T("links", "left", lang) : col >= 5 ? T("rechts", "right", lang) : T("Mitte", "middle", lang);
        return $"{reihe} {seite}";
    }

    public static (string Wort, string? Zahl) Gold(ZugGold gold, AppLanguage lang)
    {
        int level = gold.Level ?? gold.Zahl;
        return gold.Art switch
        {
            GoldArt.Sparen => (T("Sparen", "Save", lang), $"{gold.Zahl}"),
            GoldArt.Xp => (T("XP kaufen", "Buy XP", lang), $"{gold.Zahl}×"),
            GoldArt.Level => ($"Level {level}", null),
            GoldArt.Rollen => (T($"Rollen bis {gold.Zahl}", $"Roll to {gold.Zahl}", lang), null),
            _ => (T($"Level {level}, rollen bis {gold.Zahl}", $"Level {level}, roll to {gold.Zahl}", lang), null)
        };
    }

    public static string GoldMarke(ZugGold gold, AppLanguage lang) => Gold(gold, lang) is var (wort, zahl) && zahl is null ? wort : $"{wort} {zahl}";

    public static string? Dann(ZugGold gold, AppLanguage lang) =>
        gold.Art == GoldArt.Sparen && gold.Dann is var (level, bei) ? T($"dann Level {level} bei {bei.Text}", $"then level {level} at {bei.Text}", lang) : null;

    public static string? Erloes(Zugplan plan, AppLanguage lang) => plan.NachVerkauf is int danach && plan.Verkaeufe.Sum(v => v.Gold) is > 0 and var plus
        ? T($"+{plus} Gold, dann {danach}", $"+{plus} gold, then {danach}", lang) : null;

    public static string? Rollziel(ZugGold gold, AppLanguage lang)
    {
        if (gold.Art is not (GoldArt.Rollen or GoldArt.LevelRollen) || gold.Bis is not { } u) return null;
        var name = $"{u.Name} {Sterne(gold.BisSterne)}".TrimEnd();
        return T($"für {name}", $"for {name}", lang);
    }

    public static string Sterne(int sterne) => sterne >= 2 ? new string('★', Math.Min(sterne, 3)) : "";

    public static string? Anzahl(ZugKauf kauf) => kauf.Plaetze.Count > 1 ? $"{kauf.Plaetze.Count}×" : null;

    public static string Augment(IReadOnlyList<AugmentUrteil> wahl, AppLanguage lang) =>
        wahl.FirstOrDefault(u => u.Punkte >= 1.5) is { } nimm ? T($"Nimm {nimm.Karte.Info.Name}", $"Take {nimm.Karte.Info.Name}", lang) : T("Neu rollen", "Reroll", lang);

    public static string Kaufwort(bool kampf, AppLanguage lang) => kampf ? T("Dann kaufen", "Buy next", lang) : T("Kaufen", "Buy", lang);
    public static string Fehlt(string teil, AppLanguage lang) => T($"{teil} fehlt noch", $"{teil} still missing", lang);
    public static string Vorschauwort(AppLanguage lang) => T("Nächste Runde", "Next round", lang);
    public static string Stellwort(AppLanguage lang) => T("Stellen", "Place", lang);
    public static string Fuer(AppLanguage lang) => T("für", "for", lang);
    public static string Verkaufwort(AppLanguage lang) => T("Verkaufen", "Sell", lang);

    public const int Verkaufsreihe = 4;

    public static IReadOnlyList<(UnitInfo Unit, int Zahl)> Verkaufsgruppen(Zugplan plan) => plan.Verkaeufe.GroupBy(v => v.Unit.Bild).Select(g => (g.First().Unit, g.Count())).ToList();

    public static string Verkaufsname(UnitInfo unit, int zahl, int gruppen) => (gruppen <= 3 ? unit.Name : "") + (zahl > 1 ? $" {zahl}×" : "");
    public static string Bauwort(Zugplan plan, AppLanguage lang) => plan.Bau is null ? T("Aufheben", "Hold", lang) : T("Bauen", "Build", lang);
    public static string Erster(AppLanguage lang) => T("Platz 1", "First", lang);
    public static string Gegen(string name, AppLanguage lang) => T($"gegen {name}", $"against {name}", lang);
    public static string Naechsterkampf(AppLanguage lang) => T("Nächster Kampf", "Next fight", lang);

    public static string Andere(AppLanguage lang) => T("Andere Wege", "Other paths", lang);

    public static string Festlegen(bool fest, AppLanguage lang) => fest ? T("Klick löst", "Click to release", lang) : T("Klick legt fest", "Click to lock", lang);

    public static string Wegkopf(GoldenerWeg weg, AppLanguage lang) => weg.Offen ? T("Erst stärkstes Board", "Strongest board first", lang) : weg.Comp;

    public static string Wegart(GoldArt art, AppLanguage lang) => art switch
    {
        GoldArt.Rollen or GoldArt.LevelRollen => T("Rollen", "Roll", lang),
        GoldArt.Level => T("Leveln", "Level up", lang),
        GoldArt.Xp => "XP",
        _ => T("Sparen", "Save", lang)
    };

    public static int Jetzt(IReadOnlyList<WegSchritt> schritte)
    {
        for (int i = 0; i < schritte.Count; i++)
            if (schritte[i].Stand == WegStand.Jetzt) return i;
        return schritte.Count(s => s.Stand == WegStand.Fertig) - 1;
    }

    public static bool MitBildern(IReadOnlyList<WegSchritt> schritte, int index, bool senkrecht) =>
        !senkrecht || Jetzt(schritte) is var jetzt && index >= jetzt;
}

public static class ZugKarte
{
    public static Canvas Gabel(double jetzt, double sieg, double niederlage, AppLanguage lang, Brush schrift, Brush gut)
    {
        var flaeche = new Canvas { Width = 332, Height = 172, HorizontalAlignment = HorizontalAlignment.Left };
        void Linie(string weg, Brush farbe) => flaeche.Children.Add(new Path { Data = Geometry.Parse(weg), Stroke = farbe, StrokeThickness = 4 });
        void Text(TextBlock t, double x, double y)
        {
            Canvas.SetLeft(t, x);
            Canvas.SetTop(t, y);
            flaeche.Children.Add(t);
        }
        Linie("M0,90 H92", schrift);
        Linie("M92,90 C158,90 162,36 240,36", gut);
        Linie("M92,90 C158,90 162,142 240,142", ZugFarben.Pink);
        var punkt = new Ellipse { Width = 14, Height = 14, Fill = schrift };
        Canvas.SetLeft(punkt, 85);
        Canvas.SetTop(punkt, 83);
        flaeche.Children.Add(punkt);
        Text(ZugStil.Wort($"Top 4  {PrognoseTexte.Prozent(jetzt, lang)}", 18, schrift, FontWeights.SemiBold), 0, 58);
        Text(ZugStil.Gross(PrognoseTexte.Prozent(sieg, lang), 28, schrift), 256, 6);
        Text(ZugStil.Wort(Lang.T("Sieg", "Win", lang), 18, schrift, FontWeights.SemiBold), 256, 46);
        Text(ZugStil.Gross(PrognoseTexte.Prozent(niederlage, lang), 28, schrift), 256, 112);
        Text(ZugStil.Wort(Lang.T("Niederlage", "Loss", lang), 18, schrift, FontWeights.SemiBold), 256, 152);
        return flaeche;
    }

    public const string Marke = "zugkarte";
    private const double Tafel = 380, Balkenbreite = 30, Luecke = 14, Rand = 24, Innen = Tafel - 2 * Rand;

    public static double Breite(ZugLage lage, double f) => (lage.Chance?.Top4 is null ? Tafel : Tafel + Balkenbreite + Luecke) * f;

    public static FrameworkElement Karte(AppState state, Zugplan plan, ZugLage lage, double breite, double f, OverlayStil stil)
    {
        var bau = new Bau(state, plan, lage, f, stil);
        FrameworkElement karte = state.Schmal ? bau.Schmal(breite) : new Viewbox
        {
            Child = bau.Voll(), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        karte.Tag = Marke;
        Typography.SetNumeralAlignment(karte, FontNumeralAlignment.Tabular);
        return karte;
    }

    private sealed class Bau(AppState state, Zugplan plan, ZugLage lage, double f, OverlayStil stil)
    {
        private readonly AppLanguage _lang = state.Language;
        private Brush Hauptfarbe => stil.Hell ? Brushes.White : ZugFarben.Tinte;
        private bool Kampf => lage.Kampf is not null;

        private TextBlock Wort(string text, double groesse, Brush farbe, FontWeight? staerke = null) => ZugStil.Wort(text, groesse * f, farbe, staerke);
        private TextBlock Gross(string text, double groesse, Brush farbe) => ZugStil.Gross(text, groesse * f, farbe);
        private Border Bild(UnitInfo u, double groesse) => ZugStil.Portraet(state, u, groesse * f, 8 * f);
        private Thickness Abstand(double links, double oben = 0, double rechts = 0, double unten = 0) => new(links * f, oben * f, rechts * f, unten * f);

        private static StackPanel Reihe(params UIElement[] teile)
        {
            var r = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var t in teile) r.Children.Add(t);
            return r;
        }

        private UIElement Pfeil(Brush farbe, double seite = 5)
        {
            var p = ZugStil.Zeichen(ZugSymbole.Pfeil, 16 * f, farbe);
            p.Margin = Abstand(seite, 0, seite);
            return p;
        }

        public FrameworkElement Voll()
        {
            var sektionen = ZugTexte.Teile(plan, lage).Select(Sektion).ToList();
            sektionen[0].CornerRadius = new CornerRadius(12 * f, 12 * f, sektionen.Count == 1 ? 12 * f : 0, sektionen.Count == 1 ? 12 * f : 0);
            if (sektionen.Count > 1) sektionen[^1].CornerRadius = new CornerRadius(0, 0, 12 * f, 12 * f);
            var tafel = new StackPanel { Width = Tafel * f };
            foreach (var s in sektionen) tafel.Children.Add(s);
            if (lage.Chance?.Top4 is not double top4) return tafel;
            var alles = new Grid();
            alles.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            alles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Luecke * f) });
            alles.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            alles.Children.Add(Balken(top4));
            Grid.SetColumn(tafel, 2);
            alles.Children.Add(tafel);
            return alles;
        }

        private Border Balken(double top4)
        {
            double v = Math.Clamp(top4, .08, 1);
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - v, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(v, GridUnitType.Star) });
            var zahl = Wort($"{PrognoseAuswertung.Prozentzahl(top4)}", 17, ZugFarben.Tinte, FontWeights.ExtraBold);
            zahl.HorizontalAlignment = HorizontalAlignment.Center;
            zahl.VerticalAlignment = VerticalAlignment.Top;
            zahl.Margin = Abstand(0, 3);
            var fuellung = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(0, 0, 6 * f, 6 * f), Child = zahl };
            Grid.SetRow(fuellung, 1);
            grid.Children.Add(fuellung);
            return new Border
            {
                Width = Balkenbreite * f, Background = ZugFarben.Dunkel, BorderBrush = Brushes.White, BorderThickness = new Thickness(2 * f), CornerRadius = new CornerRadius(8 * f), Child = grid
            };
        }

        private Border Sektion(ZugTeil teil) => teil switch
        {
            ZugTeil.Chancen => Weiss(Kampf ? Kampfkopf() : Chancenkopf(), Abstand(Rand, 18, Rand, 14)),
            ZugTeil.Augment => Farbig(ZugFarben.Violett, Augment(), 56),
            ZugTeil.Warten => Farbig(ZugFarben.Violett, Warten(), 70),
            ZugTeil.Kaufen => Farbig(ZugFarben.Gelb, Kaufen(), Kampf ? 108 : 138),
            ZugTeil.Stellen => Stellen(),
            ZugTeil.Verkaufen => Farbig(ZugFarben.Pink, Verkaufen(), 70),
            ZugTeil.Bauen => Farbig(ZugFarben.Aqua, Bauen(), 70),
            ZugTeil.Gold => Farbig(ZugFarben.Violett, Gold(), 70),
            ZugTeil.Vorschau => Weiss(Vorschau(), Abstand(Rand, 10, Rand, 10)),
            ZugTeil.Hinweis => Weiss(Hinweis(), Abstand(Rand, 10, Rand, 10)),
            _ => Weiss(Naechste(), Abstand(Rand, 14, Rand, 18))
        };

        private Border Weiss(FrameworkElement inhalt, Thickness rand)
        {
            inhalt.Effect = stil.Schatten;
            return new Border { Background = stil.Grund(), Padding = rand, Child = inhalt };
        }

        private Border Farbig(Brush farbe, FrameworkElement inhalt, double hoehe)
        {
            inhalt.VerticalAlignment = VerticalAlignment.Center;
            return new Border { Background = farbe, Padding = Abstand(Rand, 8, Rand, 8), MinHeight = hoehe * f, Child = inhalt };
        }

        private Viewbox Zeile(FrameworkElement links, FrameworkElement? rechts, double breite = Innen)
        {
            var zeile = new DockPanel { MinWidth = breite * f, LastChildFill = false };
            DockPanel.SetDock(links, Dock.Left);
            zeile.Children.Add(links);
            if (rechts is not null)
            {
                DockPanel.SetDock(rechts, Dock.Right);
                rechts.Margin = Abstand(12);
                rechts.VerticalAlignment = VerticalAlignment.Center;
                zeile.Children.Add(rechts);
            }
            return new Viewbox { Child = zeile, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        }

        private TextBlock Zahlenzeile(string zahl, double groesse, string wort)
        {
            var t = new TextBlock { Foreground = Hauptfarbe, FontFamily = ZugStil.Normal };
            t.Inlines.Add(new Run(zahl) { FontFamily = ZugStil.Breit, FontSize = groesse * f, FontWeight = FontWeights.ExtraBold });
            t.Inlines.Add(new Run(" " + wort) { FontSize = 19 * f, FontWeight = FontWeights.SemiBold });
            return t;
        }

        private FrameworkElement Chancenkopf()
        {
            var p = lage.Chance!;
            var links = Zahlenzeile(PrognoseTexte.Prozent(p.Top4!.Value, _lang), 46, "Top 4");
            if (p.Sieg is not double sieg) return Zeile(links, null);
            var rechts = Zahlenzeile(PrognoseTexte.Prozent(sieg, _lang), 27, ZugTexte.Erster(_lang));
            var zeile = Zeile(links, rechts);
            rechts.VerticalAlignment = VerticalAlignment.Top;
            rechts.Margin = Abstand(12, ZugStil.Breit.Baseline * 18);
            return zeile;
        }

        private FrameworkElement Kampfkopf()
        {
            var k = lage.Kampf!;
            var name = PrognoseTexte.Spieler(k.Spieler, k.Name, _lang);
            var spalte = new StackPanel();
            spalte.Children.Add(Zeile(Zahlenzeile(PrognoseTexte.Prozent(k.Chance, _lang), 48, ZugTexte.Gegen(name, _lang)), null));
            if (lage.Chance is { Top4: double jetzt, Top4BeiSieg: double sieg, Top4BeiNiederlage: double niederlage }) spalte.Children.Add(Gabel(jetzt, sieg, niederlage));
            return spalte;
        }

        private FrameworkElement Gabel(double jetzt, double sieg, double niederlage)
        {
            var flaeche = ZugKarte.Gabel(jetzt, sieg, niederlage, _lang, Hauptfarbe, stil.Hell ? Brushes.White : ZugFarben.Violett);
            flaeche.LayoutTransform = new ScaleTransform(f, f);
            return flaeche;
        }

        private TextBlock Augmentwort(double groesse)
        {
            var t = Wort(ZugTexte.Augment(lage.Augments!, _lang), groesse, Brushes.White);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Margin = Abstand(10);
            return t;
        }

        private FrameworkElement Augment()
        {
            var zeile = new DockPanel();
            var stern = ZugStil.Zeichen(ZugSymbole.Stern, 22 * f, Brushes.White);
            DockPanel.SetDock(stern, Dock.Left);
            zeile.Children.Add(stern);
            zeile.Children.Add(Augmentwort(22));
            return zeile;
        }

        private FrameworkElement Kaufbild(ZugKauf kauf, double groesse)
        {
            var feld = new Grid { Width = groesse * f, Height = groesse * f };
            feld.Children.Add(Bild(kauf.Unit, groesse));
            if (ZugTexte.Anzahl(kauf) is { } anzahl)
                feld.Children.Add(new Border
                {
                    Background = ZugFarben.Tinte, CornerRadius = new CornerRadius(6 * f), Padding = Abstand(5, 0, 5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                    Margin = Abstand(0, -5, -5), Child = Wort(anzahl, groesse > 40 ? 15 : 12, Brushes.White, FontWeights.ExtraBold)
                });
            return feld;
        }

        private FrameworkElement Kaufen()
        {
            double groesse = Kampf ? 56 : plan.Kaeufe.Count > 3 ? 58 : 76;
            var karten = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var kauf in plan.Kaeufe)
            {
                var spalte = new StackPanel { Margin = Abstand(karten.Children.Count == 0 ? 0 : 12), MinWidth = groesse * f };
                spalte.Children.Add(Kaufbild(kauf, groesse));
                var name = Wort(kauf.Unit.Name, 18, ZugFarben.Tinte);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                spalte.Children.Add(name);
                if (ZugTexte.Sterne(kauf.Sterne) is { Length: > 0 } sterne)
                {
                    var t = Wort(sterne, 14, ZugFarben.Tinte);
                    t.HorizontalAlignment = HorizontalAlignment.Center;
                    spalte.Children.Add(t);
                }
                if (!Kampf && ZugTexte.Feldplatz(plan, kauf) is { } feld)
                {
                    var ort = Wort(ZugTexte.Ort(feld.Row, feld.Col, _lang), 13, ZugFarben.Tinte, FontWeights.SemiBold);
                    ort.HorizontalAlignment = HorizontalAlignment.Center;
                    spalte.Children.Add(ort);
                }
                karten.Children.Add(spalte);
            }
            double schrift = Kampf ? _lang == AppLanguage.En ? 28 : 22 : _lang == AppLanguage.En ? 44 : 32;
            var zeile = new Grid();
            zeile.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            zeile.ColumnDefinitions.Add(new ColumnDefinition());
            zeile.Children.Add(Gross(ZugTexte.Kaufwort(Kampf, _lang), schrift, ZugFarben.Tinte));
            var bilder = new Viewbox { Child = karten, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Right, Margin = Abstand(12) };
            Grid.SetColumn(bilder, 1);
            zeile.Children.Add(bilder);
            return zeile;
        }

        private Border Stellen()
        {
            var eintraege = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var s in ZugTexte.Stellen(plan))
            {
                var worte = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = Abstand(10) };
                worte.Children.Add(Wort(s.Unit.Name, 20, Hauptfarbe));
                worte.Children.Add(Wort(ZugTexte.Ort(s.Row, s.Col, _lang), 15, Hauptfarbe, FontWeights.SemiBold));
                var zeile = Reihe(Bild(s.Unit, 42), worte);
                if (s.Statt is { } weg)
                {
                    var fuer = Wort(ZugTexte.Fuer(_lang), 15, Hauptfarbe, FontWeights.SemiBold);
                    fuer.Margin = Abstand(10, 0, 6);
                    zeile.Children.Add(fuer);
                    zeile.Children.Add(Bild(weg, 30));
                }
                eintraege.Children.Add(new Viewbox
                {
                    Child = zeile, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = Abstand(0, eintraege.Children.Count == 0 ? 0 : 8)
                });
            }
            var alles = new Grid { Effect = stil.Schatten };
            alles.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            alles.ColumnDefinitions.Add(new ColumnDefinition());
            alles.Children.Add(Gross(ZugTexte.Stellwort(_lang), _lang == AppLanguage.En ? 28 : 24, Hauptfarbe));
            eintraege.Margin = Abstand(12);
            Grid.SetColumn(eintraege, 1);
            alles.Children.Add(eintraege);
            return new Border { Background = stil.Grund(), BorderBrush = ZugFarben.Gelb, BorderThickness = new Thickness(4 * f), Padding = Abstand(Rand - 4, 8, Rand - 4, 8), Child = alles };
        }

        private FrameworkElement Verkaufen()
        {
            var reihen = new StackPanel();
            var bilder = new StackPanel();
            var gruppen = ZugTexte.Verkaufsgruppen(plan);
            foreach (var (unit, zahl) in gruppen)
            {
                if (bilder.Children.Count % ZugTexte.Verkaufsreihe == 0)
                    reihen.Children.Add(bilder = new StackPanel { Orientation = Orientation.Horizontal, Margin = Abstand(0, reihen.Children.Count == 0 ? 0 : 6) });
                var name = Wort(ZugTexte.Verkaufsname(unit, zahl, gruppen.Count), 15, ZugFarben.Tinte);
                name.HorizontalAlignment = HorizontalAlignment.Center;
                var figur = new StackPanel { Margin = Abstand(bilder.Children.Count == 0 ? 0 : 10) };
                figur.Children.Add(Bild(unit, gruppen.Count > 3 ? 42 : 46));
                if (name.Text.Length > 0) figur.Children.Add(name);
                bilder.Children.Add(figur);
            }
            var worte = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            worte.Children.Add(Gross(ZugTexte.Verkaufwort(_lang), 28, ZugFarben.Tinte));
            if (ZugTexte.Erloes(plan, _lang) is { } erloes) worte.Children.Add(Wort(erloes, 17, ZugFarben.Tinte));
            return Zeile(worte, reihen);
        }

        private StackPanel Bauweg(double groesse)
        {
            var weg = new StackPanel { Orientation = Orientation.Horizontal };
            void Dazu(FrameworkElement e, double links = 0)
            {
                e.Margin = Abstand(links);
                weg.Children.Add(e);
            }
            if (plan.Bau is not { } bau)
            {
                var halten = plan.Halten!;
                Dazu(ZugStil.Item(state, halten.Habe, groesse * f, 8 * f));
                var fehlt = ZugStil.Item(state, halten.Fehlt, groesse * f, 8 * f);
                fehlt.Opacity = .38;
                var platz = new Grid { ToolTip = ZugTexte.Fehlt(state.Store.Items.Name(halten.Fehlt), _lang) };
                platz.Children.Add(fehlt);
                platz.Children.Add(new System.Windows.Shapes.Rectangle { Stroke = ZugFarben.Tinte, StrokeThickness = 3 * f, StrokeDashArray = [2, 1.5], RadiusX = 8 * f, RadiusY = 8 * f });
                Dazu(platz, 6);
                weg.Children.Add(Pfeil(ZugFarben.Tinte));
                Dazu(ZugStil.Item(state, halten.Item.Bild, groesse * f, 8 * f));
                weg.Children.Add(Pfeil(ZugFarben.Tinte));
                Dazu(Bild(halten.Traeger, groesse));
                return weg;
            }
            for (int i = 0; i < bau.Teile.Count; i++) Dazu(ZugStil.Item(state, bau.Teile[i], groesse * f, 8 * f), i == 0 ? 0 : 6);
            if (bau.Teile.Count > 0) weg.Children.Add(Pfeil(ZugFarben.Tinte));
            Dazu(ZugStil.Item(state, bau.Item.Bild, groesse * f, 8 * f));
            weg.Children.Add(Pfeil(ZugFarben.Tinte));
            Dazu(Bild(bau.Traeger, groesse));
            return weg;
        }

        private FrameworkElement Bauen() => Zeile(Gross(ZugTexte.Bauwort(plan, _lang), 28, ZugFarben.Tinte), Bauweg(40));

        private FrameworkElement Gold()
        {
            var (wort, zahl) = ZugTexte.Gold(plan.Gold, _lang);
            FrameworkElement? rechts = null;
            if (ZugTexte.Dann(plan.Gold, _lang) is { } dann) return Zeile(Gross($"{wort} {zahl}", 28, Brushes.White), Wort(dann, 17, Brushes.White, FontWeights.SemiBold));
            if (zahl is not null) rechts = Gross(zahl, 36, Brushes.White);
            else if (ZugTexte.Rollziel(plan.Gold, _lang) is { } ziel)
            {
                var t = Wort(ziel, 17, Brushes.White, FontWeights.SemiBold);
                t.Margin = Abstand(0, 0, 8);
                rechts = Reihe(t, Bild(plan.Gold.Bis!, 36));
            }
            return Zeile(Gross(wort, 28, Brushes.White), rechts);
        }

        private FrameworkElement Warten() => Zeile(Gross(plan.Warten!.Titel, 28, Brushes.White), Wort(plan.Warten.Text, 18, Brushes.White, FontWeights.SemiBold));

        private FrameworkElement Vorschau()
        {
            var spalte = new StackPanel();
            spalte.Children.Add(Wort(ZugTexte.Vorschauwort(_lang), 15, Hauptfarbe, FontWeights.ExtraBold));
            var t = Wort(plan.Naechste!, 17, Hauptfarbe, FontWeights.SemiBold);
            t.TextWrapping = TextWrapping.Wrap;
            spalte.Children.Add(t);
            return spalte;
        }

        private FrameworkElement Hinweis()
        {
            var t = Wort(plan.Hinweis!, 17, Hauptfarbe, FontWeights.SemiBold);
            t.TextWrapping = TextWrapping.Wrap;
            t.ToolTip = plan.Hinweis;
            return t;
        }

        private FrameworkElement Gesicht(PrognoseGegner gegner, double groesse)
        {
            var name = PrognoseTexte.Spieler(gegner.Spieler, gegner.Name, _lang);
            if (lage.Gesicht?.Invoke(gegner) is { } u)
            {
                var bild = Bild(u, groesse);
                bild.ToolTip = name;
                return bild;
            }
            var zeichen = Wort(gegner.Name.Length > 0 ? gegner.Name[..1].ToUpperInvariant() : $"{gegner.Spieler + 1}", groesse * .45, Brushes.White, FontWeights.ExtraBold);
            zeichen.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Width = groesse * f, Height = groesse * f, CornerRadius = new CornerRadius(8 * f), Background = ZugFarben.Dunkel, Child = zeichen, ToolTip = name };
        }

        private FrameworkElement Naechste()
        {
            var spalte = new StackPanel();
            var titel = Wort(ZugTexte.Naechsterkampf(_lang), 18, Hauptfarbe);
            titel.Margin = Abstand(0, 0, 0, 8);
            spalte.Children.Add(titel);
            var gegner = ZugTexte.Naechste(lage.Chance);
            var reihe = new DockPanel { LastChildFill = false };
            for (int i = 0; i < gegner.Count; i++)
            {
                var g = gegner[i];
                var prozent = Wort(PrognoseTexte.Prozent(g.Chance, _lang), 21, Hauptfarbe, FontWeights.ExtraBold);
                prozent.Margin = Abstand(8);
                var teil = g.Spieler < 0 ? Reihe(Wort(PrognoseTexte.Zufaellig(_lang), 18, Hauptfarbe, FontWeights.SemiBold), prozent) : Reihe(Gesicht(g, 42), prozent);
                teil.Margin = Abstand(i == 0 ? 0 : 28);
                DockPanel.SetDock(teil, Dock.Left);
                reihe.Children.Add(teil);
            }
            spalte.Children.Add(new Viewbox { Child = reihe, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
            return spalte;
        }

        public FrameworkElement Schmal(double breite)
        {
            var leiste = new WrapPanel { MaxWidth = breite, HorizontalAlignment = HorizontalAlignment.Left };
            void Stueck(Brush farbe, FrameworkElement inhalt, Brush? rand = null)
            {
                inhalt.VerticalAlignment = VerticalAlignment.Center;
                leiste.Children.Add(new Border
                {
                    Background = farbe, Height = 46 * f, CornerRadius = new CornerRadius(8 * f), Padding = Abstand(10, 0, 10), Margin = Abstand(0, 0, 4, 4),
                    BorderBrush = rand, BorderThickness = new Thickness(rand is null ? 0 : 3 * f), Child = inhalt
                });
            }
            StackPanel Mit(TextBlock wort, IEnumerable<FrameworkElement> teile)
            {
                var r = Reihe(wort);
                foreach (var t in teile)
                {
                    t.Margin = Abstand(6);
                    r.Children.Add(t);
                }
                return r;
            }
            foreach (var teil in ZugTexte.Teile(plan, lage))
                switch (teil)
                {
                    case ZugTeil.Chancen:
                        var kopf = lage.Kampf is { } k
                            ? Zahlenzeile(PrognoseTexte.Prozent(k.Chance, _lang), 24, ZugTexte.Gegen(PrognoseTexte.Spieler(k.Spieler, k.Name, _lang), _lang))
                            : Zahlenzeile(PrognoseTexte.Prozent(lage.Chance!.Top4!.Value, _lang), 24, "Top 4");
                        kopf.Effect = stil.Schatten;
                        Stueck(stil.Grund(), kopf);
                        break;
                    case ZugTeil.Augment:
                        Stueck(ZugFarben.Violett, Reihe(ZugStil.Zeichen(ZugSymbole.Stern, 18 * f, Brushes.White), Augmentwort(17)));
                        break;
                    case ZugTeil.Warten:
                        Stueck(ZugFarben.Violett, Mit(Gross(plan.Warten!.Titel, 18, Brushes.White), [Wort(plan.Warten.Text, 14, Brushes.White, FontWeights.SemiBold)]));
                        break;
                    case ZugTeil.Kaufen:
                        Stueck(ZugFarben.Gelb, Mit(Gross(ZugTexte.Kaufwort(Kampf, _lang), 18, ZugFarben.Tinte), plan.Kaeufe.Select(kauf => Kaufbild(kauf, 32))));
                        break;
                    case ZugTeil.Stellen:
                        Stueck(stil.Grund(), Mit(Wort(ZugTexte.Stellwort(_lang), 16, Hauptfarbe, FontWeights.ExtraBold), ZugTexte.Stellen(plan).Select(s =>
                            (FrameworkElement)Reihe(Bild(s.Unit, 30), Wort(" " + ZugTexte.Ort(s.Row, s.Col, _lang), 13, Hauptfarbe, FontWeights.SemiBold)))), ZugFarben.Gelb);
                        break;
                    case ZugTeil.Verkaufen:
                        Stueck(ZugFarben.Pink, Mit(Gross(ZugTexte.Verkaufwort(_lang), 18, ZugFarben.Tinte), plan.Verkaeufe.Select(v => Bild(v.Unit, 30))));
                        break;
                    case ZugTeil.Bauen:
                        Stueck(ZugFarben.Aqua, Mit(Gross(ZugTexte.Bauwort(plan, _lang), 18, ZugFarben.Tinte), [Bauweg(28)]));
                        break;
                    case ZugTeil.Gold:
                        Stueck(ZugFarben.Violett, Gross(ZugTexte.GoldMarke(plan.Gold, _lang), 18, Brushes.White));
                        break;
                    case ZugTeil.Hinweis:
                        var hinweis = (TextBlock)Hinweis();
                        hinweis.Text = plan.Hinweis!.Split('\n')[0];
                        hinweis.MaxWidth = 260 * f;
                        hinweis.TextWrapping = TextWrapping.NoWrap;
                        hinweis.TextTrimming = TextTrimming.CharacterEllipsis;
                        hinweis.Effect = stil.Schatten;
                        Stueck(stil.Grund(), hinweis);
                        break;
                }
            return leiste;
        }
    }
}
