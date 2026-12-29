using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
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
    private const string Wagen = "\uE7BF", Rollen = "\uE72C", Hoch = "\uE74A", Halt = "\uE769", Wechsel = "\uE8AB", Auge = "\uE890", Lupe = "\uE721", Uhr = "\uE916", Minus = "\uE738",
        Blitz = "\uE945", Geld = "\uE8C7", Blick = "\uE7B3", Achtung = "\uE7BA", Stern = "\uE734";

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

        var einkauf = state.Einkaufsliste;
        var kaeufe = einkauf.Units;
        var frei = einkauf.VomCoach ? rat?.UnmappedBuys(store).Take(3).ToList() ?? [] : [];
        var offen = start is null ? state.Fehlt.Where(u => kaeufe.All(k => k.Bild != u.Bild)).ToList() : [];

        var augmentSchritt = AugmentPlaner.Schritt(state.AugmentWahl, lang);
        Brush farbe = augmentSchritt is not null ? stil.Violett : new SolidColorBrush(rat?.Aktion.Color() ?? (treffer.Count > 0 ? LiveAktion.Kaufen : LiveAktion.Halten).Color());
        string zeichen = augmentSchritt is not null ? Stern : laedt ? Uhr : rat is not null ? Symbol(rat.Aktion) : treffer.Count > 0 ? Wagen : Auge;
        string pruefe = Lang.T("Prüfe…", "Checking…", lang);
        string titel = augmentSchritt is not null ? augmentSchritt : laedt && (rat is null || tipp is not null) ? pruefe
            : rat is not null ? rat.Schritt ?? rat.Aktion.Title(lang)
            : treffer.Count > 0 ? Lang.T("Im Shop", "In shop", lang) : "Live-Coach";
        string name = state.Provider.Short();
        string text = tipp ?? rat?.Empfehlung ?? state.CoachFehler ?? (treffer.Count > 0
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
            if (pivot)
            {
                var p = (FrameworkElement)PivotTafel(true);
                p.Margin = new Thickness(6, 0, 6, 0);
                DockPanel.SetDock(p, Dock.Right);
                zeile.Children.Add(p);
            }
            foreach (var u in kaeufe.Take(2))
            {
                var p = Kachel.Portraet(state, u, 28 * f);
                p.Margin = new Thickness(6 * f, 0, 0, 0);
                DockPanel.SetDock(p, Dock.Left);
                zeile.Children.Add(p);
            }
            var satz = Wort(augmentSchritt ?? tipp ?? rat?.Schritt ?? text, 13.5 * f, FontWeights.SemiBold, textFarbe, umbruch: true);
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

        if (pivot) Dazu((FrameworkElement)PivotTafel(false));
        if (rivalen is not null)
        {
            var warnung = rivalen.Text(store.Plan.Comps, store, lang) + (rivalen.Rat == RivalenRat.Wechseln ? " Ctrl+Alt+P" : "");
            Dazu(Punkt(Achtung, rivalen.Titel(lang), stil.Rot, Wort(warnung, 14.5 * f, FontWeights.SemiBold, stil.Text, umbruch: true)));
        }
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
        if (kaeufe.Count > 0 || frei.Count > 0)
        {
            var reihe = new WrapPanel();
            foreach (var u in kaeufe) reihe.Children.Add(Unit(u, null));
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
        Dazu(Wort(text.Length == 0 ? " " : text, 16 * f, FontWeights.SemiBold, textFarbe, umbruch: true));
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
        foreach (var w in state.Werkzeuge) Hinweis(store.Items.Name(w.Bild), w.Text, stil.Blau);
        if (rat is not null && tipp is null)
        {
            var items = rat.ItemsTipp;
            if (items is not null && state.ItemRat is { } ir && state.ItemLage is { } lage && ItemPlaner.Ueberholt(items, ir, lage, store.Items)) items = null;
            Hinweis("Items", items, stil.Blau);
            Hinweis("Board", rat.BoardTipp, stil.Orange);
            Hinweis(pivot ? "Pivot" : Lang.T("Einschätzung", "Note", lang), rat.Pivot.Grund, pivot ? stil.Rot : stil.Zweit);
        }
        if (!laedt) Dazu(Wort(rat?.DauerMs is int ms ? $"{(ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s · Ctrl+Alt+F" : "Ctrl+Alt+F", 11 * f, FontWeights.Normal, stil.Zweit), 7);
        return karte;
    }
}
