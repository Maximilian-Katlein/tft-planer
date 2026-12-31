using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace TFTPlaner;

public static class WegKarte
{
    public const string Marke = "wegkarte";
    private const int Schritte = 5;

    public static FrameworkElement Karte(AppState state, GoldenerWeg weg, double f, OverlayStil stil, bool senkrecht, IReadOnlyList<EngineRichtung>? richtungen = null)
    {
        int zuviel = Math.Max(0, Math.Min(ZugTexte.Jetzt(weg.Schritte), weg.Schritte.Count - Schritte));
        weg = weg with { Schritte = weg.Schritte.Skip(zuviel).ToList() };
        var wege = richtungen ?? state.Rat?.Rechnung?.Richtungen ?? [];
        var bau = new Bau(state, weg, f, stil, senkrecht, wege.FirstOrDefault(r => r.Index == weg.CompIndex));
        var karte = new StackPanel { Margin = new Thickness(14 * f, 12 * f, 14 * f, 14 * f), Tag = Marke };
        karte.Children.Add(bau.Kopf());
        karte.Children.Add(senkrecht ? bau.Untereinander() : bau.Nebeneinander());
        if (wege.Where(r => r.Index != weg.CompIndex).Take(2).ToList() is { Count: > 0 } andere) karte.Children.Add(bau.Andere(andere));
        Typography.SetNumeralAlignment(karte, FontNumeralAlignment.Tabular);
        return karte;
    }

    private sealed class Bau(AppState state, GoldenerWeg weg, double f, OverlayStil stil, bool senkrecht, EngineRichtung? eigene)
    {
        private readonly AppLanguage _lang = state.Language;
        private readonly int _jetzt = ZugTexte.Jetzt(weg.Schritte);
        private Brush Hauptfarbe => stil.Hell ? Brushes.White : ZugFarben.Tinte;
        private Brush Linienfarbe => stil.Hell ? Brushes.White : ZugFarben.Linie;

        private TextBlock Wort(string text, double groesse, Brush farbe, FontWeight? staerke = null) => ZugStil.Wort(text, groesse * f, farbe, staerke);

        public FrameworkElement Kopf()
        {
            var kopf = new DockPanel { Margin = new Thickness(0, 0, 0, 10 * f), Effect = stil.Schatten };
            if (weg.Carry is { } carry)
            {
                FrameworkElement bild = ZugStil.Portraet(state, carry, 44 * f, 8 * f);
                if (eigene is not null)
                    bild = Waehler(new Border
                    {
                        BorderBrush = eigene.Fest ? ZugFarben.Gelb : Brushes.Transparent, BorderThickness = new Thickness(3 * f), CornerRadius = new CornerRadius(11 * f), Child = bild
                    }, eigene, ZugTexte.Festlegen(eigene.Fest, _lang));
                bild.Margin = new Thickness(0, 0, 10 * f, 0);
                DockPanel.SetDock(bild, Dock.Left);
                kopf.Children.Add(bild);
            }
            var stand = ZugStil.Gross($"{weg.Da}/{weg.Von}", 26 * f, Hauptfarbe);
            stand.Margin = new Thickness(10 * f, 0, 0, 0);
            DockPanel.SetDock(stand, Dock.Right);
            kopf.Children.Add(stand);
            var name = ZugStil.Gross(ZugTexte.Wegkopf(weg, _lang), (senkrecht ? 16 : 20) * f, Hauptfarbe);
            name.TextWrapping = senkrecht ? TextWrapping.Wrap : TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            kopf.Children.Add(name);
            return kopf;
        }

        private System.Windows.Controls.Button Waehler(FrameworkElement inhalt, EngineRichtung r, string tipp)
        {
            var knopf = Kachel.Knopf(inhalt, Brushes.Transparent, 6, () => state.WaehleRichtung(r.Index));
            knopf.ToolTip = tipp;
            System.Windows.Automation.AutomationProperties.SetName(knopf, r.Name);
            return knopf;
        }

        public FrameworkElement Andere(IReadOnlyList<EngineRichtung> richtungen)
        {
            var reihe = new WrapPanel { Margin = new Thickness(0, 8 * f, 0, 0), Effect = stil.Schatten };
            var wort = Wort(ZugTexte.Andere(_lang), 14, Hauptfarbe, FontWeights.SemiBold);
            wort.Margin = new Thickness(0, 4 * f, 12 * f, 0);
            reihe.Children.Add(wort);
            foreach (var r in richtungen)
            {
                var inhalt = new StackPanel { Orientation = Orientation.Horizontal };
                if (r.Carry is { } carry) inhalt.Children.Add(ZugStil.Portraet(state, carry, 28 * f, 6 * f));
                var name = Wort(r.Anteil >= .1 ? $"{r.Name}  {PrognoseTexte.Prozent(r.Anteil, _lang)}" : r.Name, 14, Hauptfarbe, FontWeights.Bold);
                name.Margin = new Thickness(6 * f, 0, 0, 0);
                name.MaxWidth = 220 * f;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                inhalt.Children.Add(name);
                var knopf = Waehler(inhalt, r, ZugTexte.Festlegen(false, _lang));
                knopf.Margin = new Thickness(0, 4 * f, 16 * f, 0);
                reihe.Children.Add(knopf);
            }
            return reihe;
        }

        private FrameworkElement Knoten(int i)
        {
            bool erreicht = i <= _jetzt, letzter = i == weg.Schritte.Count - 1, jetzt = i == _jetzt;
            double g = (letzter ? 28 : jetzt ? 24 : 20) * f;
            var kreis = new Border
            {
                Width = g, Height = g, CornerRadius = new CornerRadius(g / 2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Background = erreicht ? ZugFarben.Gelb : Brushes.White,
                BorderBrush = jetzt ? ZugFarben.Tinte : erreicht ? ZugFarben.Gelb : ZugFarben.Linie, BorderThickness = new Thickness((jetzt ? 3 : 2) * f)
            };
            if (letzter) kreis.Child = ZugStil.Zeichen(ZugSymbole.Krone, 16 * f, ZugFarben.Tinte);
            else if (weg.Schritte[i].Stand == WegStand.Fertig) kreis.Child = ZugStil.Zeichen(ZugSymbole.Haken, 11 * f, ZugFarben.Tinte);
            return kreis;
        }

        private Border Strich(bool golden, bool sichtbar) => new() { Background = !sichtbar ? Brushes.Transparent : golden ? ZugFarben.Gelb : Linienfarbe };

        private Border Art(GoldArt art)
        {
            var zeichen = art switch
            {
                GoldArt.Rollen or GoldArt.LevelRollen => ZugSymbole.Rollen,
                GoldArt.Level or GoldArt.Xp => ZugSymbole.Hoch,
                _ => ZugSymbole.Muenzen
            };
            var r = new StackPanel { Orientation = Orientation.Horizontal };
            r.Children.Add(ZugStil.Zeichen(zeichen, 11 * f, Brushes.White));
            var t = Wort(ZugTexte.Wegart(art, _lang), 13, Brushes.White);
            t.Margin = new Thickness(4 * f, 0, 0, 0);
            r.Children.Add(t);
            return new Border
            {
                Background = ZugFarben.Violett, CornerRadius = new CornerRadius(6 * f), Padding = new Thickness(6 * f, 1 * f, 6 * f, 2 * f),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = r
            };
        }

        private FrameworkElement Bildchen(WegUnit u, double groesse, Brush farbe)
        {
            var bild = ZugStil.Portraet(state, u.Unit, groesse * f, 6 * f);
            var feld = new Grid { Width = groesse * f, Height = groesse * f, Margin = new Thickness(2 * f) };
            feld.Children.Add(bild);
            if (u.Da) return feld;
            bild.Opacity = 0.35;
            feld.Children.Add(new System.Windows.Shapes.Rectangle { Stroke = farbe, StrokeThickness = 1.5 * f, StrokeDashArray = [2.5, 2], RadiusX = 6 * f, RadiusY = 6 * f, IsHitTestVisible = false });
            return feld;
        }

        private WrapPanel Bilder(WegSchritt s, double groesse, Brush farbe)
        {
            var reihe = new WrapPanel { HorizontalAlignment = senkrecht ? HorizontalAlignment.Left : HorizontalAlignment.Center };
            foreach (var u in s.Units) reihe.Children.Add(Bildchen(u, groesse, farbe));
            return reihe;
        }

        private Border Kasten(int i, FrameworkElement inhalt, Thickness rand)
        {
            var stand = weg.Schritte[i].Stand;
            bool jetzt = i == _jetzt;
            if (!jetzt) inhalt.Effect = stil.Schatten;
            if (stand == WegStand.Fertig && !jetzt) inhalt.Opacity = 0.75;
            Brush grund = jetzt ? ZugFarben.Gelb : stand == WegStand.Kommt ? stil.Hell ? ZugFarben.Durchsichtig(ZugFarben.Grau, stil.Deckkraft) : ZugFarben.Grau : Brushes.Transparent;
            return new Border { Background = grund, CornerRadius = new CornerRadius(10 * f), Padding = new Thickness(4 * f, 6 * f, 4 * f, 6 * f), Margin = rand, Child = inhalt };
        }

        public FrameworkElement Nebeneinander()
        {
            var raster = new Grid();
            raster.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32 * f) });
            raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < weg.Schritte.Count; i++)
            {
                var s = weg.Schritte[i];
                bool jetzt = i == _jetzt;
                raster.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(jetzt ? 1.9 : 1, GridUnitType.Star) });

                var knoten = new Grid();
                knoten.ColumnDefinitions.Add(new ColumnDefinition());
                knoten.ColumnDefinitions.Add(new ColumnDefinition());
                var links = Strich(i <= _jetzt, i > 0);
                var rechts = Strich(i < _jetzt, i < weg.Schritte.Count - 1);
                links.Height = rechts.Height = 4 * f;
                Grid.SetColumn(rechts, 1);
                knoten.Children.Add(links);
                knoten.Children.Add(rechts);
                var kreis = Knoten(i);
                Grid.SetColumnSpan(kreis, 2);
                knoten.Children.Add(kreis);
                Grid.SetColumn(knoten, i);
                raster.Children.Add(knoten);

                var farbe = jetzt ? ZugFarben.Tinte : Hauptfarbe;
                var inhalt = new StackPanel();
                var runde = Wort(s.Runde, jetzt ? 20 : 16, farbe, FontWeights.ExtraBold);
                runde.HorizontalAlignment = HorizontalAlignment.Center;
                var level = Wort($"Level {s.Level}", jetzt ? 15 : 14, farbe, FontWeights.SemiBold);
                level.HorizontalAlignment = HorizontalAlignment.Center;
                var art = new Viewbox { Child = Art(s.Art), Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 3 * f, 0, 4 * f) };
                inhalt.Children.Add(runde);
                inhalt.Children.Add(level);
                inhalt.Children.Add(art);
                inhalt.Children.Add(Bilder(s, jetzt ? 34 : 28, farbe));
                var kasten = Kasten(i, inhalt, new Thickness(2 * f, 4 * f, 2 * f, 0));
                Grid.SetColumn(kasten, i);
                Grid.SetRow(kasten, 1);
                raster.Children.Add(kasten);
            }
            return raster;
        }

        public FrameworkElement Untereinander()
        {
            var liste = new StackPanel();
            for (int i = 0; i < weg.Schritte.Count; i++)
            {
                var s = weg.Schritte[i];
                bool jetzt = i == _jetzt;
                var zeile = new Grid();
                zeile.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32 * f) });
                zeile.ColumnDefinitions.Add(new ColumnDefinition());

                var knoten = new Grid();
                knoten.RowDefinitions.Add(new RowDefinition());
                knoten.RowDefinitions.Add(new RowDefinition());
                var oben = Strich(i <= _jetzt, i > 0);
                var unten = Strich(i < _jetzt, i < weg.Schritte.Count - 1);
                oben.Width = unten.Width = 4 * f;
                Grid.SetRow(unten, 1);
                knoten.Children.Add(oben);
                knoten.Children.Add(unten);
                var kreis = Knoten(i);
                Grid.SetRowSpan(kreis, 2);
                knoten.Children.Add(kreis);
                zeile.Children.Add(knoten);

                var farbe = jetzt ? ZugFarben.Tinte : Hauptfarbe;
                var kopf = new DockPanel { LastChildFill = false };
                var runde = Wort(s.Runde, 16, farbe, FontWeights.ExtraBold);
                var level = Wort($"Level {s.Level}", 13, farbe, FontWeights.SemiBold);
                level.Margin = new Thickness(8 * f, 0, 0, 0);
                var art = Art(s.Art);
                DockPanel.SetDock(art, Dock.Right);
                kopf.Children.Add(art);
                kopf.Children.Add(runde);
                kopf.Children.Add(level);
                var inhalt = new StackPanel();
                inhalt.Children.Add(kopf);
                if (ZugTexte.MitBildern(weg.Schritte, i, true) && s.Units.Count > 0)
                {
                    var bilder = Bilder(s, 28, farbe);
                    bilder.Margin = new Thickness(0, 4 * f, 0, 0);
                    inhalt.Children.Add(bilder);
                }
                var kasten = Kasten(i, inhalt, new Thickness(4 * f, 1 * f, 0, 1 * f));
                Grid.SetColumn(kasten, 1);
                zeile.Children.Add(kasten);
                liste.Children.Add(zeile);
            }
            return liste;
        }
    }
}
