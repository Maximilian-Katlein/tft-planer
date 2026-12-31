using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace TFTPlaner;

public sealed class OverlayStil(double deckkraft)
{
    public const double SchriftMin = 0.75, SchriftMax = 2.0;
    public double Deckkraft { get; } = Math.Clamp(deckkraft, 0, 1);
    public bool Hell => Deckkraft < 0.6;
    public Brush Text => Hell ? Brushes.White : Kachel.Tinte;
    public Brush Zweit => Hell ? Brushes.White : Kachel.Fest(92, 105, 122);
    public Brush Grau { get; } = Kachel.Fest(92, 105, 122);
    public Brush Gruen { get; } = Kachel.Fest(26, 122, 66);
    public Brush Rot { get; } = Kachel.Fest(204, 13, 26);
    public Brush Blau { get; } = Kachel.Fest(28, 94, 209);
    public Brush Orange { get; } = Kachel.Fest(184, 74, 0);
    public Brush Violett { get; } = Kachel.Fest(74, 23, 196);
    public Brush Schrift(Brush farbe) => Hell ? Brushes.White : farbe;
    public Effect? Schatten => Hell ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 4, ShadowDepth = 0, Opacity = 1 } : null;

    public Brush Grund(bool pivot = false)
    {
        var b = new SolidColorBrush(pivot ? Color.FromRgb(255, 245, 245) : Colors.White) { Opacity = Deckkraft };
        b.Freeze();
        return b;
    }
}

public static class Anweisung
{
    private static readonly FontFamily Symbole = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private const string Wagen = "\uE7BF", Rollen = "\uE72C", Hoch = "\uE74A", Halt = "\uE769", Wechsel = "\uE8AB", Auge = "\uE890", Lupe = "\uE721", Schloss = "\uE785", Uhr = "\uE916", Minus = "\uE738",
        Zu = "\uE72E", Blitz = "\uE945", Geld = "\uE8C7", Blick = "\uE7B3", Achtung = "\uE7BA", Stern = "\uE734", Bauen = "\uE90F", Brett = "\uF0E2", Diagramm = "\uE9D2";

    private static string Symbol(LiveAktion a) => a switch
    {
        LiveAktion.Kaufen => Wagen, LiveAktion.Rollen => Rollen, LiveAktion.Leveln => Hoch, LiveAktion.Pivot => Wechsel, _ => Halt
    };

    private static TextBlock Wort(string text, double groesse, FontWeight staerke, Brush farbe, bool umbruch = false) => new()
    {
        Text = text, FontSize = groesse, FontWeight = staerke, Foreground = farbe, VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = umbruch ? TextWrapping.Wrap : TextWrapping.NoWrap
    };

    private static TextBlock Zeichen(string z, double groesse, Brush farbe) => new()
    {
        Text = z, FontFamily = Symbole, FontSize = groesse, Foreground = farbe, VerticalAlignment = VerticalAlignment.Center
    };

    private static StackPanel Reihe(params UIElement[] teile)
    {
        var r = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var t in teile) r.Children.Add(t);
        return r;
    }

    private static Border Bildchen(AppState state, string bild, double g) => new()
    {
        Width = g, Height = g, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 5, 0), Background = Kachel.Bild(state, bild), ToolTip = state.Store.Items.Name(bild)
    };

    private static TextBlock Pfeil(double groesse, OverlayStil stil) => Wort("→", groesse, FontWeights.Bold, stil.Zweit);

    private static WrapPanel Ablauf(AppState state, IReadOnlyList<AblaufSchritt> schritte, double f, OverlayStil stil)
    {
        var reihe = new WrapPanel();
        for (int i = 0; i < schritte.Count; i++)
        {
            var s = schritte[i];
            var (zeichen, farbe) = s.Art switch
            {
                AblaufArt.Kaufen => (Wagen, stil.Gruen),
                AblaufArt.Stellen => (Brett, stil.Gruen),
                AblaufArt.Rollen => (Rollen, new SolidColorBrush(LiveAktion.Rollen.Color())),
                AblaufArt.Level or AblaufArt.Xp => (Hoch, new SolidColorBrush(LiveAktion.Leveln.Color())),
                AblaufArt.Sparen => (Geld, stil.Grau),
                AblaufArt.Verkaufen => (Minus, stil.Rot),
                AblaufArt.Scouten => (Blick, stil.Violett),
                _ => (Lupe, stil.Violett)
            };
            var links = Reihe(Zeichen(zeichen, 15 * f, Brushes.White));
            if (s.Unit is null && s.Zahl is int n)
            {
                var zahl = Wort($"{n}", 18 * f, FontWeights.ExtraBold, Brushes.White);
                zahl.Margin = new Thickness(4 * f, 0, 0, 0);
                links.Children.Add(zahl);
            }
            double r = 7;
            var kachel = Reihe(new Border { Background = farbe, Height = 34 * f, Padding = new Thickness(8 * f, 0, 8 * f, 0), CornerRadius = s.Unit is null ? new CornerRadius(r) : new CornerRadius(r, 0, 0, r), Child = links });
            if (s.Unit is { } u) kachel.Children.Add(new Border { Width = 34 * f, Height = 34 * f, CornerRadius = new CornerRadius(0, r, r, 0), Background = Kachel.Bild(state, u.Bild) });
            kachel.HorizontalAlignment = HorizontalAlignment.Left;
            var worte = Wort(s.Text(state.Language), 12.5 * f, FontWeights.SemiBold, stil.Text);
            worte.Margin = new Thickness(0, 2 * f, 0, 0);
            var spalte = new StackPanel();
            spalte.Children.Add(kachel);
            spalte.Children.Add(worte);
            var teil = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 8 * f, 5 * f) };
            if (i > 0 && (s.Art != schritte[i - 1].Art || s.Runde != schritte[i - 1].Runde))
            {
                var pfeil = Pfeil(17 * f, stil);
                pfeil.VerticalAlignment = VerticalAlignment.Top;
                pfeil.Margin = new Thickness(0, 5 * f, 8 * f, 0);
                teil.Children.Add(pfeil);
            }
            teil.Children.Add(spalte);
            reihe.Children.Add(teil);
        }
        return reihe;
    }

    private static WrapPanel ItemReihe(AppState state, IEnumerable<ItemZeichen> zeichen, double f, OverlayStil stil)
    {
        var reihe = new WrapPanel();
        foreach (var z in zeichen)
        {
            var teil = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16 * f, 4 * f) };
            void Mit(TextBlock t)
            {
                t.Margin = new Thickness(0, 0, 5, 0);
                teil.Children.Add(t);
            }
            for (int i = 0; i < z.Teile.Count; i++)
            {
                if (i > 0) Mit(Wort("+", 14 * f, FontWeights.Bold, stil.Text));
                teil.Children.Add(Bildchen(state, z.Teile[i], 26 * f));
            }
            if (z.Teile.Count > 0) Mit(Pfeil(15 * f, stil));
            teil.Children.Add(Bildchen(state, z.Item, 34 * f));
            if (z.Unit is { } u)
            {
                Mit(Pfeil(15 * f, stil));
                teil.Children.Add(Kachel.Portraet(state, u, 34 * f));
            }
            reihe.Children.Add(teil);
        }
        return reihe;
    }

    private static Button Richtung(AppState state, EngineRichtung r, double f, OverlayStil stil)
    {
        var zeile = new DockPanel { LastChildFill = true };
        if (r.Carry is { } u)
        {
            var bild = Kachel.Portraet(state, u, 28 * f);
            bild.Margin = new Thickness(0, 0, 7 * f, 0);
            DockPanel.SetDock(bild, Dock.Left);
            zeile.Children.Add(bild);
        }
        void Rechts(TextBlock t)
        {
            t.Margin = new Thickness(8 * f, 0, 0, 0);
            DockPanel.SetDock(t, Dock.Right);
            zeile.Children.Add(t);
        }
        if (r.Fest) Rechts(Zeichen(Zu, 12 * f, stil.Text));
        if (r.Anteil >= .1) Rechts(Wort($"{Math.Round(r.Anteil * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture)} %", 12.5 * f, FontWeights.SemiBold, stil.Zweit));
        var name = Wort(r.Name, 13.5 * f, FontWeights.Bold, stil.Text);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var balken = new Grid { Height = 3 * f, Margin = new Thickness(0, 3 * f, 0, 0) };
        balken.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(r.Anteil, 0, 1), GridUnitType.Star) });
        balken.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - Math.Clamp(r.Anteil, 0, 1), GridUnitType.Star) });
        balken.Children.Add(new Border { Background = stil.Schrift(stil.Blau), CornerRadius = new CornerRadius(1.5 * f) });
        var mitte = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        mitte.Children.Add(name);
        mitte.Children.Add(balken);
        zeile.Children.Add(mitte);
        var knopf = Kachel.Knopf(zeile, stil.Hell ? Brushes.Transparent : r.Fest ? Kachel.Gewaehlt : null, 6, () => state.WaehleRichtung(r.Index));
        knopf.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        knopf.Padding = new Thickness(4 * f, 3 * f, 6 * f, 3 * f);
        knopf.Margin = new Thickness(0, 0, 0, 3 * f);
        knopf.ToolTip = !r.Fest ? Lang.T("Klick legt fest", "Click to lock", state.Language)
            : state.CompSuche ? Lang.T("Klick löst", "Click to release", state.Language)
            : Lang.T("Comp-Suche ist aus", "Comp search is off", state.Language);
        System.Windows.Automation.AutomationProperties.SetName(knopf, r.Name);
        return knopf;
    }

    public const string BrettMarke = "gegnerbrett";
    private static readonly Brush Leerfeld = Halb(56), Fragefeld = Halb(178), Traegerfarbe = Kachel.Fest(222, 41, 41);

    private static SolidColorBrush Halb(byte deckung)
    {
        var b = new SolidColorBrush(Color.FromArgb(deckung, 112, 130, 158));
        b.Freeze();
        return b;
    }

    private static Canvas Gegnerbrett(AppState state, StellungRivale r, double kante)
    {
        double hoehe = kante * 1.1547;
        var brett = new Canvas { Width = kante * 7.5, Height = hoehe * 3.25, Tag = BrettMarke };
        void Hex(double x, int y, double anteil, Brush farbe)
        {
            var (mx, my) = ((x + 0.5) * kante, hoehe * (0.5 + 0.75 * y));
            var hex = new System.Windows.Shapes.Polygon { Fill = farbe };
            for (int n = 0; n < 6; n++)
            {
                double w = (n * 60 - 90) * Math.PI / 180;
                hex.Points.Add(new System.Windows.Point(mx + Math.Cos(w) * hoehe / 2 * anteil, my + Math.Sin(w) * hoehe / 2 * anteil));
            }
            brett.Children.Add(hex);
        }
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 7; x++) Hex(x + (y % 2 == 0 ? 0 : 0.5), y, 0.92, Leerfeld);
        foreach (var u in r.Units)
        {
            var (x, y) = StellungRivale.Platz(u);
            if (state.Store.UnitOderStart(u.Unit) is not { } info)
            {
                Hex(x, y, 0.92, Fragefeld);
                var frage = Wort("?", kante * 0.6, FontWeights.Bold, Brushes.White);
                frage.Width = kante;
                frage.TextAlignment = TextAlignment.Center;
                Canvas.SetLeft(frage, x * kante);
                Canvas.SetTop(frage, hoehe * (0.5 + 0.75 * y) - kante * 0.4);
                brett.Children.Add(frage);
                continue;
            }
            bool traeger = u == r.Traeger;
            Hex(x, y, 1.04, traeger ? Traegerfarbe : new SolidColorBrush(DataStore.CostColor(info.Kosten)));
            Hex(x, y, traeger ? 0.8 : 0.88, Kachel.Bild(state, info.Bild));
        }
        return brett;
    }

    private static StackPanel Gegnerkarte(AppState state, StellungKarte karte, double f, OverlayStil stil)
    {
        var lang = state.Language;
        var spalte = new StackPanel();
        var bekannt = karte.Rivalen.Where(r => r.Bekannt).ToList();
        double kante = (bekannt.Count > 1 ? 23 : 28) * f;
        foreach (var r in bekannt)
        {
            var worte = new StackPanel { Margin = new Thickness(10 * f, 0, 0, 0) };
            worte.Children.Add(Wort(r.Name, 14 * f, FontWeights.Bold, stil.Text));
            worte.Children.Add(Wort(StellungTexte.Alter(r, lang), 12 * f, FontWeights.Medium, stil.Zweit));
            foreach (var u in r.Staerkste.Take(2))
                if (state.Store.UnitOderStart(u.Unit) is { } info)
                {
                    var reihe = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3 * f, 0, 0) };
                    reihe.Children.Add(Kachel.Portraet(state, info, 24 * f));
                    foreach (var i in u.Items.Take(3))
                        reihe.Children.Add(new Border { Width = 18 * f, Height = 18 * f, CornerRadius = new CornerRadius(3 * f), Margin = new Thickness(2 * f, 0, 0, 0), Background = Kachel.Bild(state, i) });
                    worte.Children.Add(reihe);
                }
            var zeile = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, spalte.Children.Count > 0 ? 10 * f : 0, 0, 0) };
            zeile.Children.Add(Gegnerbrett(state, r, kante));
            zeile.Children.Add(worte);
            spalte.Children.Add(zeile);
        }
        if (karte.Rivalen.Where(r => !r.Bekannt).ToList() is { Count: > 0 } offen)
        {
            var rest = Wort($"{string.Join(", ", offen.Select(r => r.Name))}: {StellungTexte.Alter(offen[0], lang)}", 12 * f, FontWeights.Medium, stil.Zweit, umbruch: true);
            rest.Margin = new Thickness(0, 8 * f, 0, 0);
            spalte.Children.Add(rest);
        }
        return spalte;
    }

    public static UIElement Karte(AppState state, double breite, double f, OverlayStil stil)
    {
        var lang = state.Language;
        var store = state.Store;
        var rat = state.TeilRat ?? state.Rat;
        bool laedt = state.CoachLaedt;
        string? tipp = laedt && state.TeilRat is null ? state.SofortTipp : null;
        var start = state.StartLage;
        var rivalen = state.RivalenWarnung;
        IReadOnlyList<UnitInfo> treffer = start?.Kaeufe ?? state.ShopTreffer;
        var hud = state.OcrStand;
        bool pivot = rat?.Pivot.Empfohlen == true;
        var ansicht = state.MitEngine ? rat?.Rechnung : null;

        var einkauf = state.Einkaufsliste;
        var kaeufe = einkauf.Units;
        var frei = einkauf.VomCoach ? rat?.UnmappedBuys(store).Take(3).ToList() ?? [] : [];
        var gesperrt = state.Freischaltungen;
        var brett = state.BrettLage;
        var ablauf = rat is null || tipp is not null ? [] : Bildsprache.Offen(Freischalt.Saeubere(rat, gesperrt, store), hud?.Level, store);
        var offen = start is null ? state.Fehlt.Where(u => gesperrt.All(g => g.Unit.Bild != u.Bild) && kaeufe.All(k => k.Bild != u.Bild) && ablauf.All(a => a.Art != AblaufArt.Suchen || a.Unit!.Bild != u.Bild)).ToList() : [];

        var augmentSchritt = AugmentPlaner.Schritt(state.AugmentWahl, lang);
        Brush farbe = augmentSchritt is not null ? stil.Violett : new SolidColorBrush(rat?.Aktion.Color() ?? (treffer.Count > 0 ? LiveAktion.Kaufen : LiveAktion.Halten).Color());
        string zeichen = augmentSchritt is not null ? Stern : laedt ? Uhr : rat is not null ? Symbol(rat.Aktion) : treffer.Count > 0 ? Wagen : Auge;
        string pruefe = Lang.T("Prüfe…", "Checking…", lang);
        string titel = augmentSchritt is not null ? augmentSchritt : laedt && (rat is null || tipp is not null) ? pruefe
            : ansicht is not null ? ansicht.Titel
            : rat is not null ? rat.Schritt ?? rat.Aktion.Title(lang)
            : state.MitEngine ? "Engine"
            : treffer.Count > 0 ? Lang.T("Im Shop", "In shop", lang) : "Live-Coach";
        string name = state.Provider.Short();
        string text = tipp ?? rat?.Empfehlung ?? state.CoachFehler ?? (state.EngineFehlt
            ? Lang.T("Die Engine-Daten fehlen. Bitte die App neu installieren.", "The engine data is missing. Please reinstall the app.", lang)
            : state.MitEngine
            ? Lang.T("Die Engine wartet auf Runde, Level und Gold.", "The engine is waiting for round, level and gold.", lang)
            : treffer.Count > 0
            ? Lang.T("Passende Units im Shop. Ctrl+Alt+F prüft Board und Pivot.", "Matching units in shop. Ctrl+Alt+F checks board and pivot.", lang)
            : state.AutoBeiRunde
                ? Lang.T($"Coach ({name}) bereit. Er prüft bei jedem Rundenwechsel und mit Ctrl+Alt+F.", $"Coach ({name}) ready. It checks on every round change and with Ctrl+Alt+F.", lang)
                : Lang.T($"Coach ({name}) bereit. Ctrl+Alt+F holt eine Empfehlung.", $"Coach ({name}) ready. Press Ctrl+Alt+F for advice.", lang));
        var textFarbe = state.CoachFehler is not null && rat is null ? stil.Schrift(stil.Rot) : stil.Text;

        UIElement PivotTafel(bool kurz)
        {
            var comps = store.Plan.Comps;
            var ziel = rat!.PivotCompIndex is int pi && pi >= 0 && pi < comps.Count ? comps[pi].For(lang).Name : rat.Pivot.Comp ?? state.Comp.For(lang).PivotKurz;
            var taste = state.Wechsel is not null && rat.PivotCompIndex == state.CompIndex ? Lang.T("Ctrl+Alt+P zurück", "Ctrl+Alt+P undo", lang) : "Ctrl+Alt+P";
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
            tb.Inlines.Add(new Run(kurz ? "Pivot  " : $"Pivot → {ziel}  ") { FontSize = 14 * f, FontWeight = FontWeights.Bold });
            tb.Inlines.Add(new Run(taste) { FontSize = 12 * f, FontWeight = FontWeights.SemiBold });
            return new Border
            {
                Background = new SolidColorBrush(LiveAktion.Pivot.Color()), CornerRadius = new CornerRadius(6), Padding = new Thickness(9 * f, 5 * f, 9 * f, 5 * f),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = tb
            };
        }

        if (state.Schmal)
        {
            var zeile = new DockPanel { Height = 46 * f, LastChildFill = true };
            var kopf = Reihe(Zeichen(zeichen, 13 * f, Brushes.White), Wort(augmentSchritt is not null ? "Augment" : laedt && rat is null ? pruefe : rat?.Aktion.Title(lang) ?? titel, 13.5 * f, FontWeights.Bold, Brushes.White));
            ((TextBlock)kopf.Children[1]).Margin = new Thickness(5 * f, 0, 0, 0);
            var links = new Border { Background = farbe, CornerRadius = new CornerRadius(11, 0, 0, 11), Padding = new Thickness(9 * f, 0, 9 * f, 0), Child = kopf };
            DockPanel.SetDock(links, Dock.Left);
            zeile.Children.Add(links);
            if (rivalen is not null)
            {
                var warnzeichen = Zeichen(Achtung, 17 * f, stil.Schrift(stil.Rot));
                warnzeichen.Margin = new Thickness(6 * f, 0, 0, 0);
                warnzeichen.VerticalAlignment = VerticalAlignment.Center;
                warnzeichen.ToolTip = rivalen.Titel(lang);
                System.Windows.Automation.AutomationProperties.SetName(warnzeichen, rivalen.Titel(lang));
                DockPanel.SetDock(warnzeichen, Dock.Left);
                zeile.Children.Add(warnzeichen);
            }
            if (state.StellungKarte is { } naechste)
            {
                var marke = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6 * f, 0, 0, 0), ToolTip = StellungTexte.Titel(naechste, lang) };
                foreach (var u in naechste.Rivalen.Select(r => r.Traeger ?? r.Staerkste.FirstOrDefault()).OfType<StellungUnit>().Take(3))
                    if (store.UnitOderStart(u.Unit) is { } info)
                    {
                        var bild = Kachel.Portraet(state, info, 26 * f);
                        bild.Margin = new Thickness(0, 0, 3 * f, 0);
                        marke.Children.Add(bild);
                    }
                DockPanel.SetDock(marke, Dock.Right);
                zeile.Children.Add(marke);
            }
            if (pivot)
            {
                var p = (FrameworkElement)PivotTafel(true);
                p.Margin = new Thickness(6, 0, 6, 0);
                DockPanel.SetDock(p, Dock.Right);
                zeile.Children.Add(p);
            }
            if (state.Gewinnchance is { } chance)
            {
                var kurz = PrognoseAnsicht.Kurz(chance, state.Kampfchance, lang, f, stil);
                kurz.Margin = new Thickness(8 * f, 0, 4 * f, 0);
                DockPanel.SetDock(kurz, Dock.Right);
                zeile.Children.Add(kurz);
            }
            foreach (var u in kaeufe.Take(2))
            {
                var p = Kachel.Portraet(state, u, 28 * f);
                p.Margin = new Thickness(6 * f, 0, 0, 0);
                DockPanel.SetDock(p, Dock.Left);
                zeile.Children.Add(p);
            }
            var satz = Wort(augmentSchritt ?? tipp ?? ansicht?.Titel ?? rat?.Schritt ?? text, 13.5 * f, FontWeights.SemiBold, textFarbe, umbruch: true);
            satz.Margin = new Thickness(8 * f, 0, 6, 0);
            satz.TextTrimming = TextTrimming.CharacterEllipsis;
            satz.MaxHeight = 40 * f;
            satz.Effect = stil.Schatten;
            zeile.Children.Add(satz);
            return zeile;
        }

        var karte = new StackPanel();
        var leiste = new DockPanel { LastChildFill = true };
        var symbol = Zeichen(zeichen, 19 * f, Brushes.White);
        symbol.Margin = new Thickness(0, 0, 9 * f, 0);
        DockPanel.SetDock(symbol, Dock.Left);
        leiste.Children.Add(symbol);
        var stand = new List<string>();
        if ((hud?.Level ?? rat?.Level) is int lv) stand.Add($"Lv {lv}");
        if ((hud?.Gold ?? rat?.Gold) is int g) stand.Add($"{g} {Lang.T("Gold", "gold", lang)}");
        if (rat?.Hp is int hp) stand.Add($"{hp} HP");
        if (state.Serie is { Flamme: not Flamme.Keine } serie)
        {
            var farbton = serie.Flamme == Flamme.Sieg ? Kachel.Fest(199, 41, 15) : Kachel.Fest(13, 92, 184);
            var flamme = new System.Windows.Shapes.Path { Data = Geometry.Parse("M7,0 C8,4 13,6 13,12 C13,16 10.3,18 7,18 C3.7,18 1,16 1,12 C1,9 3,7.5 3.6,5 C5,6 5.6,7.4 5.6,8.6 C7,6.6 7.6,3.4 7,0 Z"), Fill = farbton, Stretch = Stretch.Uniform, Height = 14 * f, VerticalAlignment = VerticalAlignment.Center };
            var zahl = Wort($"{serie.Zahl}", 12.5 * f, FontWeights.Bold, farbton);
            zahl.Margin = new Thickness(4 * f, 0, 0, 0);
            var marke = Reihe(flamme, zahl);
            var pille = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10 * f), Padding = new Thickness(7 * f, 2 * f, 7 * f, 2 * f), Margin = new Thickness(8 * f, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = marke, ToolTip = serie.Text(lang) };
            System.Windows.Automation.AutomationProperties.SetName(pille, serie.Text(lang));
            DockPanel.SetDock(pille, Dock.Right);
            leiste.Children.Add(pille);
        }
        if (stand.Count > 0)
        {
            var s = Wort(string.Join(" · ", stand), 12.5 * f, FontWeights.SemiBold, Brushes.White);
            s.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(s, Dock.Right);
            leiste.Children.Add(s);
        }
        leiste.Children.Add(Wort(titel, 21 * f, FontWeights.Bold, Brushes.White, umbruch: true));
        karte.Children.Add(new Border { Background = farbe, CornerRadius = new CornerRadius(11, 11, 0, 0), Padding = new Thickness(12 * f, 7 * f, 12 * f, 8 * f), Child = leiste });

        var inhalt = new StackPanel { Margin = new Thickness(12 * f, 9 * f, 12 * f, 0), Effect = stil.Schatten };
        karte.Children.Add(inhalt);
        void Dazu(FrameworkElement e, double abstand = 9)
        {
            e.Margin = new Thickness(0, 0, 0, abstand * f);
            inhalt.Children.Add(e);
        }
        FrameworkElement Punkt(string z, string kopf, Brush b, UIElement was)
        {
            var k = Reihe(Zeichen(z, 12 * f, stil.Schrift(b)), Wort(kopf, 13 * f, FontWeights.Bold, stil.Schrift(b)));
            ((TextBlock)k.Children[1]).Margin = new Thickness(5 * f, 0, 0, 0);
            var tafel = new Border
            {
                Background = stil.Hell ? b : Brushes.Transparent, CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left,
                Padding = stil.Hell ? new Thickness(7 * f, 1 * f, 7 * f, 2 * f) : new Thickness(0), Margin = new Thickness(0, 0, 0, 4 * f), Child = k
            };
            var p = new StackPanel();
            p.Children.Add(tafel);
            p.Children.Add(was);
            return p;
        }
        UIElement Unit(UnitInfo u, string? zusatz)
        {
            var bild = Kachel.Portraet(state, u, 34 * f);
            bild.Margin = new Thickness(0, 0, 6 * f, 0);
            var worte = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            worte.Children.Add(Wort(u.Name, 14.5 * f, FontWeights.Bold, stil.Text));
            if (zusatz is not null) worte.Children.Add(Wort(zusatz, 12 * f, FontWeights.Medium, stil.Zweit));
            var r = Reihe(bild, worte);
            r.Margin = new Thickness(0, 0, 12 * f, 4 * f);
            return r;
        }
        void Hinweis(string kopf, string? was, Brush b)
        {
            if (string.IsNullOrWhiteSpace(was)) return;
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5 * f, Foreground = stil.Text };
            tb.Inlines.Add(new Run(kopf + ": ") { FontWeight = FontWeights.Bold, Foreground = stil.Schrift(b) });
            tb.Inlines.Add(new Run(was));
            Dazu(tb, 5);
        }

        if (state.Gewinnchance is { } prognose)
            Dazu(Punkt(Diagramm, PrognoseTexte.Titel(lang), stil.Blau, PrognoseAnsicht.Abschnitt(prognose, state.Kampfchance, lang, f, stil)));
        if (pivot) Dazu((FrameworkElement)PivotTafel(false));
        if (rivalen is not null)
        {
            var warnung = state.MitEngine
                ? EngineRat.Rivalentext(rivalen, state.EngineRechnung, state.Comp, store.Plan.Comps, lang)
                : rivalen.Text(store.Plan.Comps, store, lang) + (rivalen.Rat == RivalenRat.Wechseln ? " Ctrl+Alt+P" : "");
            Dazu(Punkt(Achtung, rivalen.Titel(lang), stil.Rot, Wort(warnung, 14.5 * f, FontWeights.SemiBold, stil.Text, umbruch: true)));
        }
        if (state.StellungKarte is { } gegner)
            Dazu(Punkt(Blick, StellungTexte.Titel(gegner, lang), stil.Blau, Gegnerkarte(state, gegner, f, stil)));
        if (state.StellungRat is { Passt: false } zuege)
            Dazu(Wort(StellungTexte.Zuege(lang) + (zuege.GegenFeld ? ": " + StellungTexte.Feld(lang) : ""), 13.5 * f, FontWeights.Bold, stil.Schrift(stil.Blau), umbruch: true));
        if (state.AugmentWahl is { Count: > 0 } wahl)
        {
            var liste = new StackPanel();
            for (int i = 0; i < wahl.Count; i++)
            {
                var u = wahl[i];
                bool nehmen = i == 0 && u.Punkte >= 1.5, weg = u.Punkte < 1.5;
                var b = nehmen ? stil.Gruen : weg ? stil.Rot : stil.Zweit;
                var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4 * f), Foreground = stil.Text };
                tb.Inlines.Add(new Run(nehmen ? Lang.T("Nehmen: ", "Take: ", lang) : weg ? Lang.T("Neu rollen: ", "Reroll: ", lang) : "") { FontSize = 14.5 * f, FontWeight = FontWeights.Bold, Foreground = stil.Schrift(b) });
                tb.Inlines.Add(new Run(u.Karte.Info.Name + (u.Rang is { } s ? $" ({s})" : "") + "  ") { FontSize = 14.5 * f, FontWeight = FontWeights.Bold });
                tb.Inlines.Add(new Run(u.Grund(store.Plan.Comps, lang)) { FontSize = 13 * f, Foreground = stil.Zweit });
                liste.Children.Add(tb);
            }
            Dazu(Punkt(Stern, "Augment", stil.Violett, liste));
        }
        else if (state.Augments.LastOrDefault() is { } genommen && state.Runde?.Text == genommen.Runde)
            Hinweis("Augment", $"{genommen.Info.Name}. {genommen.Info.Text.Fuer(lang)}" + (genommen.Sicher ? "" : Lang.T(" Falsch erkannt? Ctrl+Alt+A", " Wrong one? Ctrl+Alt+A", lang)), stil.Violett);
        if (start is not null && (rat?.Start is not null || start.Passt().Any()))
        {
            var tempo = rat?.Start?.Tempo;
            var reihe = new StackPanel();
            if (!start.Festgelegt)
                foreach (var p in start.Passt(rat?.Start?.Comp))
                {
                    var comp = store.Plan.Comps[p.Comp].For(lang);
                    var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Effect = stil.Schatten };
                    tb.Inlines.Add(new Run(comp.Name) { FontSize = 14.5 * f, FontWeight = FontWeights.Bold, Foreground = stil.Text });
                    if (p.Kurz(lang) is { Length: > 0 } kurz) tb.Inlines.Add(new Run("  " + kurz) { FontSize = 12.5 * f, FontWeight = FontWeights.Medium, Foreground = stil.Zweit });
                    reihe.Children.Add(tb);
                }
            Dazu(Punkt(tempo == StartTempo.Stark ? Blitz : tempo == StartTempo.Sparen ? Geld : Blick, tempo?.Titel(lang) ?? Lang.T("Passt bisher", "Fits so far", lang),
                tempo == StartTempo.Stark ? stil.Gruen : tempo == StartTempo.Sparen ? stil.Orange : stil.Blau, reihe));
        }
        if (ansicht is not null)
        {
            if (ansicht.Kaeufe.Count > 0)
            {
                var reihe = new WrapPanel();
                foreach (var k in ansicht.Kaeufe)
                {
                    var teil = (FrameworkElement)Unit(k.Unit, k.Zusatz);
                    if (!k.Jetzt) teil.Opacity = 0.65;
                    reihe.Children.Add(teil);
                }
                Dazu(Punkt(Wagen, Lang.T("Kaufen", "Buy", lang), stil.Gruen, reihe));
            }
            if (ablauf.Count > 0) Dazu(Ablauf(state, ablauf, f, stil));
            foreach (var grund in ansicht.Gruende) Dazu(Wort(grund, 14.5 * f, FontWeights.SemiBold, stil.Text, umbruch: true), 5);
            if (ansicht.Beleg is { } beleg) Dazu(Wort(beleg, 12.5 * f, FontWeights.Medium, stil.Zweit, umbruch: true));
            if (ansicht.Richtungen.Count > 0)
            {
                var spalte = new StackPanel();
                foreach (var r in ansicht.Richtungen) spalte.Children.Add(Richtung(state, r, f, stil));
                Dazu(Punkt(Blick, ansicht.Offen ? Lang.T("Offen für", "Open for", lang) : Lang.T("Richtungen", "Directions", lang), stil.Blau, spalte), 6);
            }
        }
        else if (kaeufe.Count > 0 || frei.Count > 0)
        {
            var reihe = new WrapPanel();
            foreach (var u in kaeufe) reihe.Children.Add(Unit(u, start is null && brett?.Statt(u.Bild) is { } statt ? Lang.T($"statt {statt.Name}", $"instead of {statt.Name}", lang) : null));
            foreach (var n in frei)
            {
                var w = Wort(n, 14.5 * f, FontWeights.Bold, stil.Text);
                w.Margin = new Thickness(0, 0, 12 * f, 4 * f);
                reihe.Children.Add(w);
            }
            Dazu(Punkt(Wagen, einkauf.VomCoach ? Lang.T("Kaufen", "Buy", lang) : Lang.T("Im Shop", "In shop", lang), stil.Gruen, reihe));
        }
        if (start?.Eroeffnung is { Da.Count: >= 2 } er)
        {
            var reihe = new WrapPanel();
            foreach (var b in er.Board.Units)
                if (store.UnitOderStart(b) is { } u)
                {
                    var teil = (FrameworkElement)Unit(u, er.Da.Contains(b) ? Lang.T("Hast du", "You have it", lang)
                        : er.Board.Halter.TryGetValue(b, out var h) ? store.Items.Namen(h.Take(2)) : $"{u.Kosten} {Lang.T("Gold", "gold", lang)}");
                    if (er.Da.Contains(b)) teil.Opacity = 0.65;
                    reihe.Children.Add(teil);
                }
            Dazu(Punkt(Blitz, Lang.T("Startboard", "Opening board", lang), stil.Gruen, reihe));
        }
        var optionen = StartPlaner.Optionen(start, rat, kaeufe, store.Plan.Comps);
        if (optionen.Count > 0)
        {
            var reihe = new WrapPanel();
            foreach (var o in optionen) reihe.Children.Add(Unit(o.Unit, o.Text(store.Plan.Comps, lang)));
            Dazu(Punkt(Wagen, Lang.T("Hält Comps offen", "Keeps comps open", lang), stil.Blau, reihe));
        }
        if (brett?.ZeigtBoard(start is not null) == true)
        {
            bool schwach = brett.Urteil == BrettUrteil.Schwach;
            var reihe = new WrapPanel();
            var kacheln = state.MitEngine
                ? EngineRat.Brettkacheln(brett, ansicht, store)
                : brett.Jetzt.Select(b => store.UnitOderStart(b.Bild) is { } u ? new Brettkachel(u, b.Sterne, brett.Besitz.Contains(b.Bild), !brett.Besitz.Contains(b.Bild)) : null).OfType<Brettkachel>().ToList();
            foreach (var k in kacheln)
            {
                var teil = new StackPanel { Margin = new Thickness(0, 0, 7 * f, 4 * f), ToolTip = k.Unit.Name };
                teil.Children.Add(Kachel.Portraet(state, k.Unit, 34 * f));
                if (k.Da || k.Kaufen)
                {
                    var wort = Wort(k.Da ? new string('★', k.Sterne) : Lang.T("Kaufen", "Buy", lang), 11 * f, FontWeights.Bold, k.Da ? stil.Zweit : stil.Schrift(stil.Gruen));
                    wort.HorizontalAlignment = HorizontalAlignment.Center;
                    teil.Children.Add(wort);
                }
                reihe.Children.Add(teil);
            }
            if (reihe.Children.Count > 0) Dazu(Punkt(schwach ? Achtung : Blitz, schwach ? Lang.T("Schwaches Board, so stärker", "Weak board, play this", lang) : Lang.T("Stärkstes Board jetzt", "Strongest board now", lang), schwach ? stil.Rot : stil.Gruen, reihe));
        }
        if (gesperrt.Count > 0)
        {
            var spalte = new StackPanel();
            foreach (var t in gesperrt)
            {
                var reihe = new WrapPanel();
                foreach (var u in t.Helfer)
                {
                    var feld = new Grid { Margin = new Thickness(0, 0, 8 * f, 6 * f), ToolTip = u.Name };
                    feld.Children.Add(Kachel.Portraet(state, u, 34 * f));
                    if (t.Da.Contains(u.Bild))
                    {
                        var haken = Wort("✓", 11 * f, FontWeights.Bold, Brushes.White);
                        haken.HorizontalAlignment = HorizontalAlignment.Center;
                        haken.VerticalAlignment = VerticalAlignment.Center;
                        feld.Children.Add(new Border
                        {
                            Width = 16 * f, Height = 16 * f, CornerRadius = new CornerRadius(8 * f), Background = stil.Gruen, Child = haken,
                            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -5 * f, -5 * f)
                        });
                    }
                    reihe.Children.Add(feld);
                }
                if (t.Helfer.Count > 0)
                {
                    var pfeil = Wort("→", 17 * f, FontWeights.Bold, stil.Zweit);
                    pfeil.VerticalAlignment = VerticalAlignment.Center;
                    pfeil.Margin = new Thickness(3 * f, 0, 7 * f, 4 * f);
                    reihe.Children.Add(pfeil);
                }
                reihe.Children.Add(Unit(t.Unit, null));
                spalte.Children.Add(reihe);
                var satz = Wort(t.Text(lang, store), 13.5 * f, FontWeights.SemiBold, stil.Text, umbruch: true);
                satz.Margin = new Thickness(0, 0, 0, 6 * f);
                spalte.Children.Add(satz);
            }
            Dazu(Punkt(Schloss, Lang.T("Freischalten", "Unlock", lang), stil.Orange, spalte));
        }
        if (ansicht is null)
        {
            if (ablauf.Count > 0) Dazu(Ablauf(state, ablauf, f, stil));
            Dazu(Wort(text.Length == 0 ? " " : text, (ablauf.Count > 0 ? 14 : 16) * f, ablauf.Count > 0 ? FontWeights.Medium : FontWeights.SemiBold, textFarbe, umbruch: true));
        }
        FrameworkElement? fehlt = null, verkauf = null;
        if (offen.Count > 0)
        {
            var reihe = new WrapPanel();
            foreach (var u in offen) reihe.Children.Add(Unit(u, $"{u.Kosten} {Lang.T("Gold", "gold", lang)}"));
            fehlt = Punkt(Lupe, Lang.T("Fehlt noch", "Still missing", lang), stil.Violett, reihe);
        }
        if (state.Verkauf.Count > 0)
        {
            var liste = new StackPanel();
            foreach (var v in state.Verkauf)
            {
                var zahl = Wort($"{v.Platz}", 14 * f, FontWeights.Bold, Brushes.White);
                zahl.HorizontalAlignment = HorizontalAlignment.Center;
                var kreis = new Border { Width = 24 * f, Height = 24 * f, CornerRadius = new CornerRadius(12 * f), Background = Kachel.Fest(204, 13, 26), Margin = new Thickness(0, 0, 7 * f, 0), VerticalAlignment = VerticalAlignment.Top, Child = zahl };
                var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = stil.Text };
                tb.Inlines.Add(new Run(v.Unit.Length == 0 ? $"{Lang.T("Bankplatz", "Bench slot", lang)} {v.Platz}  " : v.Unit + "  ") { FontSize = 14.5 * f, FontWeight = FontWeights.Bold });
                tb.Inlines.Add(new Run(v.Grund) { FontSize = 13 * f, Foreground = stil.Zweit });
                var reihe = new DockPanel { Margin = new Thickness(0, 0, 0, 4 * f) };
                DockPanel.SetDock(kreis, Dock.Left);
                reihe.Children.Add(kreis);
                if (store.UnitOderStart(v.Unit) is { } vu)
                {
                    var bild = Kachel.Portraet(state, vu, 28 * f);
                    bild.Margin = new Thickness(0, 0, 7 * f, 0);
                    DockPanel.SetDock(bild, Dock.Left);
                    reihe.Children.Add(bild);
                }
                reihe.Children.Add(tb);
                liste.Children.Add(reihe);
            }
            verkauf = Punkt(Minus, Lang.T("Verkaufen", "Sell", lang), stil.Rot, liste);
        }
        if (fehlt is not null && verkauf is not null && breite >= 560 * f)
        {
            var paar = new Grid();
            paar.ColumnDefinitions.Add(new ColumnDefinition());
            paar.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(verkauf, 1);
            paar.Children.Add(fehlt);
            paar.Children.Add(verkauf);
            Dazu(paar);
        }
        else
        {
            if (fehlt is not null) Dazu(fehlt);
            if (verkauf is not null) Dazu(verkauf);
        }
        if (start is null && ansicht?.Offen != true && brett is { Ersatz.Count: > 0 })
        {
            var spalte = new StackPanel();
            foreach (var e in brett.Ersatz)
            {
                var zeile = new DockPanel { LastChildFill = true };
                var weg = (FrameworkElement)Kachel.Portraet(state, e.Fuer, 34 * f);
                weg.Opacity = 0.5;
                weg.ToolTip = e.Fuer.Name;
                weg.VerticalAlignment = VerticalAlignment.Top;
                var pfeil = Pfeil(17 * f, stil);
                pfeil.VerticalAlignment = VerticalAlignment.Top;
                pfeil.Margin = new Thickness(7 * f, 5 * f, 8 * f, 0);
                DockPanel.SetDock(weg, Dock.Left);
                DockPanel.SetDock(pfeil, Dock.Left);
                zeile.Children.Add(weg);
                zeile.Children.Add(pfeil);
                var reihe = new WrapPanel();
                foreach (var u in e.Units)
                    reihe.Children.Add(Unit(u, brett.Besitz.Contains(u.Bild) ? Lang.T("Gekauft", "Bought", lang) : brett.Shop.Contains(u.Bild) ? Lang.T("Im Shop", "In shop", lang) : $"{u.Kosten} {Lang.T("Gold", "gold", lang)}"));
                zeile.Children.Add(reihe);
                spalte.Children.Add(zeile);
            }
            Dazu(Punkt(Wechsel, Lang.T("Ersatz", "Stand-ins", lang), stil.Blau, spalte));
        }
        foreach (var w in state.Werkzeuge)
        {
            var zeile = new DockPanel();
            var bild = Bildchen(state, w.Bild, 28 * f);
            bild.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(bild, Dock.Left);
            zeile.Children.Add(bild);
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5 * f, Foreground = stil.Text, Margin = new Thickness(3 * f, 0, 0, 0) };
            tb.Inlines.Add(new Run(store.Items.Name(w.Bild) + ": ") { FontWeight = FontWeights.Bold, Foreground = stil.Schrift(stil.Blau) });
            tb.Inlines.Add(new Run(w.Text));
            zeile.Children.Add(tb);
            Dazu(zeile, 5);
        }
        if (rat is not null && tipp is null)
        {
            var items = rat.ItemsTipp;
            if (items is not null && state.ItemRat is { } ir && state.ItemLage is { } lage && ItemPlaner.Ueberholt(items, ir, lage, store.Items)) items = null;
            if (Bildsprache.Items(items, store) is { } zeichnung)
            {
                var bilder = new WrapPanel();
                void Daneben(FrameworkElement p) { p.Margin = new Thickness(0, 0, 16 * f, 0); bilder.Children.Add(p); }
                if (zeichnung.Where(z => !z.Halten).ToList() is { Count: > 0 } bauen) Daneben(Punkt(Bauen, Lang.T("Bauen", "Build", lang), stil.Blau, ItemReihe(state, bauen, f, stil)));
                if (zeichnung.Where(z => z.Halten).ToList() is { Count: > 0 } halten) Daneben(Punkt(Halt, Lang.T("Aufheben", "Keep", lang), stil.Grau, ItemReihe(state, halten, f, stil)));
                Dazu(bilder);
            }
            else Hinweis("Items", items, stil.Blau);
            Hinweis("Board", rat.BoardTipp, stil.Orange);
            if (pivot && ansicht?.Gruende.Contains(rat.Pivot.Grund) != true) Hinweis("Pivot", rat.Pivot.Grund, stil.Rot);
        }
        string fuss = rat?.DauerMs is int ms ? $"{(ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s · Ctrl+Alt+F" : "Ctrl+Alt+F";
        if (state.MitEngine && state.EngineKiFehler is not null) fuss = Lang.T("KI-Details fehlen · Ctrl+Alt+F", "AI details missing · Ctrl+Alt+F", lang);
        if (!laedt) Dazu(Wort(fuss, 11 * f, FontWeights.Normal, stil.Zweit), 7);
        return karte;
    }
}
