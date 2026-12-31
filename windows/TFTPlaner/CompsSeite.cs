using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Path = System.Windows.Shapes.Path;
using Point = System.Windows.Point;

namespace TFTPlaner;

public sealed class CompsSeite : DockPanel
{
    public const string BrettMarke = "compbrett", RundenMarke = "comprunde";
    private const double Sechseck = 74, Reihenabstand = 66, Spaltenabstand = 77;
    private readonly AppState _state;
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private int _comp = -1, _runde = -1;
    private (Plan, int, int, AppLanguage, Rang, bool, bool, bool, bool)? _stand;

    public CompsSeite(AppState state)
    {
        _state = state;
        Margin = new Thickness(26, 22, 26, 0);
        LastChildFill = true;
    }

    public int Runde => _runde;

    public void Waehle(int runde)
    {
        _runde = runde;
        Render();
    }

    public void FolgePartie()
    {
        if (_state.Laeuft) _runde = _state.PhaseIndex;
    }

    public void Render()
    {
        var lang = _state.Language;
        var comp = _state.Comp.For(lang);
        if (_comp != _state.CompIndex)
        {
            _comp = _state.CompIndex;
            _runde = _state.Laeuft ? _state.PhaseIndex : comp.Phasen.Count - 1;
            _scroll.ScrollToTop();
        }
        _runde = Math.Clamp(_runde, 0, comp.Phasen.Count - 1);
        var stand = (_state.Store.Plan, _comp, _runde, lang, _state.Rang, _state.Laeuft, _state.CoachLaedt, _state.Kopiert, _state.LiveAktiv);
        if (stand == _stand) return;
        _stand = stand;
        Children.Clear();
        Oben(Kopf(comp, lang));
        Oben(Runden(comp));
        _scroll.Content = Inhalt(comp, lang);
        Children.Add(_scroll);
    }

    private void Oben(FrameworkElement e)
    {
        SetDock(e, Dock.Top);
        Children.Add(e);
    }

    private FrameworkElement Kopf(Comp comp, AppLanguage lang)
    {
        var feld = new Grid { Height = 264 };
        feld.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = new LinearGradientBrush(Color.FromRgb(27, 10, 82), Color.FromRgb(74, 23, 196), 0) });
        if (comp.Items.FirstOrDefault()?.Unit is { } carry)
        {
            var bild = new Border
            {
                Width = 540, HorizontalAlignment = HorizontalAlignment.Right, CornerRadius = new CornerRadius(0, 12, 12, 0),
                OpacityMask = new LinearGradientBrush([new GradientStop(Colors.Transparent, 0), new GradientStop(Color.FromArgb(150, 0, 0, 0), .28), new GradientStop(Colors.Black, .55)], new Point(0, 0), new Point(1, 0))
            };
            Kunst.Setze(bild, _state.Store, carry.Bild, 512, new Rect(0, .06, 1, .49));
            feld.Children.Add(bild);
        }

        var name = ZugStil.Gross(comp.Name, comp.Name.Length > 18 ? 40 : 52, Brushes.White);
        name.TextWrapping = TextWrapping.Wrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        name.LineHeight = name.FontSize * 1.04;
        name.MaxHeight = name.LineHeight * 2 + 6;
        name.MaxWidth = 520;
        var schnitt = Schnitt(comp, lang);
        var zeile = ZugStil.Wort(comp.Stil + (schnitt.Length > 0 ? Lang.T($", Platz {schnitt} im Schnitt", $", {schnitt} average place", lang) : ""), 17, Brushes.White, FontWeights.SemiBold);
        zeile.Margin = new Thickness(2, 8, 0, 0);
        feld.Children.Add(new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(30, 24, 0, 0), Children = { name, zeile } });

        var unten = new WrapPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(30, 0, 24, 20) };
        void Dazu(FrameworkElement e, double rechts)
        {
            e.Margin = new Thickness(0, 0, rechts, 6);
            e.VerticalAlignment = VerticalAlignment.Center;
            unten.Children.Add(e);
        }
        Dazu(Knopf(_state.Laeuft ? Lang.T("Overlay beenden", "Stop Overlay", lang) : Lang.T("Overlay starten", "Start Overlay", lang), _state.Laeuft ? ZugSymbole.Stopp : ZugSymbole.Start, true,
            () => { if (_state.Laeuft) _state.Stop(); else _state.Start(); }), 10);
        if (_state.Laeuft)
        {
            var pruefen = Knopf(_state.CoachLaedt ? Lang.T("Prüfe…", "Checking…", lang) : Lang.T("Jetzt prüfen", "Check Now", lang), null, false, () => _state.TriggerLiveAnalysis(Lang.T("Manuell", "Manual", lang)));
            pruefen.IsEnabled = _state.LiveAktiv && !_state.CoachLaedt;
            pruefen.Opacity = pruefen.IsEnabled ? 1 : .55;
            pruefen.ToolTip = "Ctrl+Alt+F";
            Dazu(pruefen, 10);
        }
        Dazu(Knopf(_state.Kopiert ? Lang.T("Kopiert", "Copied", lang) : Lang.T("Team-Code kopieren", "Copy Team Code", lang), null, false, _state.CopyTeamCode), 0);
        feld.Children.Add(unten);
        return feld;
    }

    public string Schnitt(Comp comp, AppLanguage lang)
    {
        var s = comp.AverageFor(_state.Rang);
        if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wert)) s = wert.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        return lang == AppLanguage.De ? s.Replace('.', ',') : s;
    }

    private static Button Knopf(string text, Geometry? zeichen, bool haupt, Action klick)
    {
        Brush farbe = haupt ? ZugFarben.Tinte : Brushes.White;
        var reihe = new StackPanel { Orientation = Orientation.Horizontal };
        if (zeichen is not null)
        {
            var z = ZugStil.Zeichen(zeichen, 16, farbe);
            z.Margin = new Thickness(0, 0, 9, 0);
            reihe.Children.Add(z);
        }
        reihe.Children.Add(ZugStil.Wort(text, haupt ? 17 : 15, farbe));
        var b = Kachel.Knopf(reihe, haupt ? ZugFarben.Gelb : Kachel.Fest(27, 10, 82), 9, klick);
        b.Height = 46;
        b.Padding = new Thickness(haupt ? 20 : 16, 0, haupt ? 20 : 16, 0);
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        return b;
    }

    private FrameworkElement Runden(Comp comp)
    {
        var leiste = new Grid();
        for (int i = 0; i < comp.Phasen.Count; i++)
        {
            int n = i;
            bool an = i == _runde;
            Brush farbe = an ? Brushes.White : ZugFarben.Tinte;
            var kurz = ZugStil.Wort(comp.Phasen[i].Kurz, 13.5, farbe, FontWeights.Medium);
            kurz.TextTrimming = TextTrimming.CharacterEllipsis;
            var texte = new StackPanel { Children = { ZugStil.Wort(comp.Phasen[i].Ab, 18, farbe), kurz } };
            var b = Kachel.Knopf(texte, an ? ZugFarben.Violett : null, 8, () => Waehle(n));
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            b.Padding = new Thickness(12, 6, 8, 7);
            b.Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0);
            b.ToolTip = comp.Phasen[i].Kurz;
            b.Tag = RundenMarke;
            System.Windows.Automation.AutomationProperties.SetName(b, $"{comp.Phasen[i].Ab} {comp.Phasen[i].Kurz}");
            leiste.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(b, i);
            leiste.Children.Add(b);
        }
        return new Border { Background = ZugFarben.Grau, CornerRadius = new CornerRadius(12), Padding = new Thickness(5), Margin = new Thickness(0, 14, 0, 18), Child = leiste };
    }

    private FrameworkElement Inhalt(Comp comp, AppLanguage lang)
    {
        var phase = comp.Phasen[_runde];
        var alles = new StackPanel { Margin = new Thickness(0, 0, 10, 22) };
        var ziel = ZugStil.Wort(phase.Ziel, 20, ZugFarben.Tinte);
        ziel.TextWrapping = TextWrapping.Wrap;
        alles.Children.Add(ziel);
        if (phase.ItemText is { } hinweis) alles.Children.Add(Satz(hinweis.Text(lang), 4));

        bool halter = phase.Halter is { Count: > 0 } && _runde < comp.Phasen.Count - 1;
        var mitte = new Grid { Margin = new Thickness(0, 18, 0, 22) };
        mitte.ColumnDefinitions.Add(new ColumnDefinition());
        mitte.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        mitte.Children.Add(new Viewbox { Child = Brett(comp.CurrentLayout(_runde)), MaxWidth = 600, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top });
        var traeger = new StackPanel { Margin = new Thickness(26, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var kit in halter ? phase.Halter! : comp.Items) traeger.Children.Add(Traeger(kit));
        Grid.SetColumn(traeger, 1);
        mitte.Children.Add(traeger);
        alles.Children.Add(mitte);

        if (halter) Zeile(alles, Lang.T("Am Ende", "Final items", lang), Kits(comp.Items.Select(k => (k.Unit, k.Items))));
        if (comp.ItemPlan is { } plan)
        {
            if (plan.Reihenfolge.Count > 0) Zeile(alles, Lang.T("Reihenfolge", "Build order", lang), Reihe(plan.Reihenfolge, true));
            if (plan.Komponenten.Count > 0) Zeile(alles, Lang.T("Karussell", "Carousel", lang), Reihe(plan.Komponenten, false));
            if (plan.Alternativen.Count > 0) Zeile(alles, Lang.T("Alternativen", "Alternatives", lang), Kits(plan.Alternativen.Select(a => (a.Unit, a.Items))));
        }
        if (!string.IsNullOrWhiteSpace(comp.Start)) Zeile(alles, Lang.T("Guter Start", "Good start", lang), Satz(comp.Start, 0));
        if (!string.IsNullOrWhiteSpace(comp.Pivot)) Zeile(alles, "Pivot", Satz(comp.Pivot, 0));
        return alles;
    }

    private static TextBlock Satz(string text, double oben)
    {
        var t = ZugStil.Wort(text, 15.5, ZugFarben.Tinte, FontWeights.Medium);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(0, oben, 0, 0);
        return t;
    }

    private static void Zeile(StackPanel ziel, string titel, FrameworkElement inhalt)
    {
        var zeile = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var t = ZugStil.Wort(titel, 15.5, ZugFarben.Tinte);
        t.Width = 124;
        t.VerticalAlignment = inhalt is TextBlock ? VerticalAlignment.Top : VerticalAlignment.Center;
        SetDock(t, Dock.Left);
        zeile.Children.Add(t);
        inhalt.VerticalAlignment = VerticalAlignment.Center;
        zeile.Children.Add(inhalt);
        ziel.Children.Add(zeile);
    }

    private FrameworkElement Traeger(Kit kit)
    {
        var reihe = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        var bild = ZugStil.Portraet(_state, kit.Unit, 54, 8);
        bild.Margin = new Thickness(0, 0, 10, 0);
        reihe.Children.Add(bild);
        foreach (var it in kit.Items)
        {
            var i = ZugStil.Item(_state, it.Bild, 38, 7);
            i.Margin = new Thickness(0, 0, 6, 0);
            reihe.Children.Add(i);
        }
        return reihe;
    }

    private WrapPanel Kits(IEnumerable<(UnitInfo Unit, List<ItemInfo> Items)> kits)
    {
        var feld = new WrapPanel();
        foreach (var (unit, items) in kits)
        {
            var reihe = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 22, 4) };
            var bild = ZugStil.Portraet(_state, unit, 34, 6);
            bild.Margin = new Thickness(0, 0, 6, 0);
            reihe.Children.Add(bild);
            foreach (var it in items)
            {
                var i = ZugStil.Item(_state, it.Bild, 28, 5);
                i.Margin = new Thickness(0, 0, 4, 0);
                reihe.Children.Add(i);
            }
            feld.Children.Add(reihe);
        }
        return feld;
    }

    private WrapPanel Reihe(IReadOnlyList<ItemInfo> items, bool pfeile)
    {
        var feld = new WrapPanel();
        for (int n = 0; n < items.Count; n++)
        {
            if (n > 0 && pfeile)
            {
                var p = ZugStil.Zeichen(ZugSymbole.Pfeil, 12, ZugFarben.Tinte);
                p.Margin = new Thickness(6, 0, 6, 0);
                feld.Children.Add(p);
            }
            var i = ZugStil.Item(_state, items[n].Bild, 32, 6);
            if (!pfeile) i.Margin = new Thickness(0, 0, 5, 0);
            feld.Children.Add(i);
        }
        return feld;
    }

    private Canvas Brett(IReadOnlyList<HexPlatz> plaetze)
    {
        double hoehe = Sechseck * 2 / Math.Sqrt(3);
        var flaeche = new Canvas { Width = Spaltenabstand * 7.5 - 3, Height = Reihenabstand * 3 + hoehe, Tag = BrettMarke };
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 7; c++)
            {
                var platz = plaetze.FirstOrDefault(p => p.Row == r && p.Col == c);
                var feld = new Border { Width = Sechseck, Height = hoehe, Clip = Form(hoehe), Background = ZugFarben.Grau };
                if (platz is not null)
                {
                    feld.ToolTip = platz.Name;
                    Kunst.Setze(feld, _state.Store, platz.Bild, 192, new Rect(.1, .02, .74, .85));
                }
                Canvas.SetLeft(feld, c * Spaltenabstand + (r % 2 == 1 ? Spaltenabstand / 2 : 0));
                Canvas.SetTop(feld, r * Reihenabstand);
                flaeche.Children.Add(feld);
            }
        return flaeche;
    }

    private static Geometry Form(double hoehe)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(Sechseck / 2, 0), true, true);
            c.PolyLineTo([new(Sechseck, hoehe / 4), new(Sechseck, hoehe * .75), new(Sechseck / 2, hoehe), new(0, hoehe * .75), new(0, hoehe / 4)], false, false);
        }
        g.Freeze();
        return g;
    }
}
