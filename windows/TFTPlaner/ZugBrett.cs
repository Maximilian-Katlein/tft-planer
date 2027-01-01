using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Path = System.Windows.Shapes.Path;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace TFTPlaner;

public static class ZugBrett
{
    public const string Marke = "zugbrett";
    private const double Kartenlinks = 476, Kartenschritt = 201, Kartenoben = 922, Kartenbreite = 206, Kartenhoehe = 155, Goldlinks = 1138, Goldoben = 874, Goldbreite = 150;

    public static void Zeichne(Canvas flaeche, AppState state, Zugplan plan, BoardTrapez trapez, NormRect inhalt, Size size, bool kampf = false)
    {
        double k = inhalt.H * size.Height / 1080;
        if (k <= 0) return;
        var lang = state.Language;
        Point Ort(double x, double y) => new((inhalt.X + x / 1920 * inhalt.W) * size.Width, (inhalt.Y + y / 1080 * inhalt.H) * size.Height);
        double Hexbreite(int row, int col) => trapez.HexPolygon(row, col, size, 1) is var p ? Math.Abs(p[1].X - p[5].X) : 0;

        void Setze(UIElement e, double links, double oben)
        {
            Canvas.SetLeft(e, links);
            Canvas.SetTop(e, oben);
            flaeche.Children.Add(e);
        }

        double Schild(string text, Point mitte, double oben, Brush grund, Brush farbe, bool breit = false)
        {
            var t = breit ? ZugStil.Gross(text, 19 * k, farbe) : ZugStil.Wort(text, 19 * k, farbe);
            var schild = new Border { Background = grund, CornerRadius = new CornerRadius(6 * k), Padding = new Thickness(10 * k, 1 * k, 10 * k, 2 * k), Child = t, Tag = Marke };
            schild.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Setze(schild, mitte.X - schild.DesiredSize.Width / 2, oben);
            return schild.DesiredSize.Height;
        }

        void Bogen(Point von, Point nach, Brush farbe)
        {
            var weg = nach - von;
            if (weg.Length < 40 * k) return;
            var quer = new Vector(-weg.Y, weg.X);
            quer.Normalize();
            if (quer.Y > 0) quer = -quer;
            var knick = von + weg * 0.5 + quer * Math.Min(weg.Length * 0.18, 130 * k);
            var richtung = nach - knick;
            richtung.Normalize();
            var seite = new Vector(-richtung.Y, richtung.X);
            var strich = new PathGeometry([new PathFigure(von, [new QuadraticBezierSegment(knick, nach, true)], false)]);
            var kopf = new PathGeometry([new PathFigure(nach - richtung * 24 * k + seite * 16 * k, [new LineSegment(nach, true), new LineSegment(nach - richtung * 24 * k - seite * 16 * k, true)], false)]);
            foreach (var (pinsel, dicke, deckung) in new[] { (Kachel.Fest(ZugFarben.Rand.R, ZugFarben.Rand.G, ZugFarben.Rand.B), 9.0, .55), (farbe, 5.0, 1.0) })
                foreach (var form in new[] { strich, kopf })
                    flaeche.Children.Add(new Path
                    {
                        Data = form, Stroke = pinsel, StrokeThickness = dicke * k, Opacity = deckung, Tag = Marke,
                        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
                    });
        }

        Point Vor(Point von, Point nach, double abstand)
        {
            var weg = von - nach;
            if (weg.Length < 1) return nach;
            weg.Normalize();
            return nach + weg * abstand;
        }

        foreach (var v in plan.Verkaeufe)
        {
            if (v.Platz is not int platz) continue;
            var boden = trapez.Project(Bank.U(platz), 1.30, size);
            double w = Math.Abs(trapez.Project(Bank.U(platz) + Bank.Abstand, 1.30, size).X - boden.X);
            var ring = new Ellipse
            {
                Width = w * 0.94, Height = w * 0.38, Stroke = ZugFarben.Pink, StrokeThickness = 5 * k, Fill = ZugFarben.Durchsichtig(ZugFarben.Pink, .35), Tag = Marke
            };
            double hoch = w * 1.55;
            var licht = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            licht.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0xFF, 0x3E, 0x86), 0));
            licht.GradientStops.Add(new GradientStop(Color.FromArgb(0x8C, 0xFF, 0x3E, 0x86), 1));
            flaeche.Children.Add(new Polygon
            {
                Points = [new Point(boden.X - w * .3, boden.Y - hoch), new Point(boden.X + w * .3, boden.Y - hoch), new Point(boden.X + w * .47, boden.Y), new Point(boden.X - w * .47, boden.Y)], Fill = licht, Tag = Marke
            });
            Setze(ring, boden.X - ring.Width / 2, boden.Y - ring.Height / 2);
            var wort = ZugStil.Gross(ZugTexte.Verkaufwort(lang), 19 * k, ZugFarben.Tinte);
            var schild = new Border { Background = ZugFarben.Pink, CornerRadius = new CornerRadius(6 * k), Padding = new Thickness(8 * k, 1 * k, 8 * k, 2 * k), Child = wort };
            var passend = new Viewbox { Width = w * .98, Child = schild, Stretch = Stretch.Uniform, Tag = Marke };
            Setze(passend, boden.X - w * .49, boden.Y + ring.Height / 2);
        }

        var stellen = kampf ? [] : plan.Stellen;
        foreach (var s in stellen)
        {
            var ecken = trapez.HexPolygon(s.Row, s.Col, size, 0.92);
            flaeche.Children.Add(new Polygon
            {
                Points = new PointCollection(ecken), Stroke = ZugFarben.Gelb, StrokeThickness = 5 * k, Fill = ZugFarben.Durchsichtig(ZugFarben.Gelb, .22), StrokeLineJoin = PenLineJoin.Round, Tag = Marke
            });
            var mitte = trapez.HexCenter(s.Row, s.Col, size);
            double d = Hexbreite(s.Row, s.Col) * 0.68;
            Setze(new Ellipse { Width = d, Height = d, Fill = Kachel.Bild(state, s.Unit.Bild), Opacity = 0.5, Tag = Marke }, mitte.X - d / 2, mitte.Y - d / 2);
            Setze(new Ellipse { Width = d, Height = d, Stroke = ZugFarben.Gelb, StrokeThickness = 3 * k, StrokeDashArray = [2.6, 2], Tag = Marke }, mitte.X - d / 2, mitte.Y - d / 2);
        }

        foreach (var s in stellen.Where(s => s.VonBank is not null))
        {
            var start = trapez.Project(Bank.U(s.VonBank!.Value), 1.229, size);
            var mitte = trapez.HexCenter(s.Row, s.Col, size);
            Bogen(start, Vor(start, mitte, Hexbreite(s.Row, s.Col) * 0.42), ZugFarben.Gelb);
        }

        foreach (var s in stellen)
        {
            if (s.VonFeld is not var (row, col)) continue;
            var start = trapez.HexCenter(row, col, size);
            flaeche.Children.Add(new Polygon
            {
                Points = new PointCollection(trapez.HexPolygon(row, col, size, 0.92)), Stroke = ZugFarben.Gelb, StrokeThickness = 3 * k, StrokeDashArray = [3, 2], StrokeLineJoin = PenLineJoin.Round, Tag = Marke
            });
            var mitte = trapez.HexCenter(s.Row, s.Col, size);
            Bogen(start, Vor(start, mitte, Hexbreite(s.Row, s.Col) * 0.42), ZugFarben.Gelb);
        }

        if (!kampf && plan.Bau is { Row: int reihe, Col: int spalte } bau)
        {
            var mitte = trapez.HexCenter(reihe, spalte, size);
            double g = 60 * k, seite = mitte.X > size.Width / 2 ? 1 : -1;
            var start = new Point(mitte.X + seite * 210 * k, mitte.Y - 90 * k);
            Bogen(start, Vor(start, mitte, Hexbreite(reihe, spalte) * 0.45), ZugFarben.Aqua);
            Setze(new Border
            {
                Width = g, Height = g, CornerRadius = new CornerRadius(g / 2), Background = ZugFarben.Aqua, Padding = new Thickness(6 * k), Tag = Marke,
                Child = new Ellipse { Fill = Kachel.Bild(state, bau.Item.Bild) }
            }, start.X - g / 2, start.Y - g / 2);
        }

        foreach (var s in stellen)
        {
            var ecken = trapez.HexPolygon(s.Row, s.Col, size, 0.92);
            var mitte = trapez.HexCenter(s.Row, s.Col, size);
            if (s.Row == 0) Schild(s.Unit.Name, mitte, ecken[0].Y - 26 * k, ZugFarben.Gelb, ZugFarben.Tinte);
            else Schild(s.Unit.Name, mitte, ecken[3].Y - 6 * k, ZugFarben.Gelb, ZugFarben.Tinte);
            if (s.Statt is null) continue;
            double g = 30 * k;
            var zurueck = new Border
            {
                Width = g, Height = g, CornerRadius = new CornerRadius(g / 2), Background = ZugFarben.Pink, BorderBrush = Brushes.White, BorderThickness = new Thickness(2 * k), Tag = Marke,
                Child = ZugStil.Zeichen(ZugSymbole.Zurueck, 16 * k, ZugFarben.Tinte)
            };
            Setze(zurueck, ecken[1].X - g / 2, ecken[1].Y - g / 2);
        }

        foreach (var platz in plan.Kaeufe.SelectMany(z => z.Plaetze).Distinct())
        {
            var oben = Ort(Kartenlinks + Kartenschritt * platz, Kartenoben);
            var unten = Ort(Kartenlinks + Kartenschritt * platz + Kartenbreite, Kartenoben + Kartenhoehe);
            var wort = ZugStil.Gross(ZugTexte.Kaufwort(false, lang), 23 * k, ZugFarben.Tinte);
            wort.Margin = new Thickness(5 * k, 0, 0, 0);
            var kopf = new Border { Background = ZugFarben.Gelb, Height = 30 * k, VerticalAlignment = VerticalAlignment.Top, Child = wort };
            Setze(new Border
            {
                Width = unten.X - oben.X, Height = unten.Y - oben.Y, BorderBrush = ZugFarben.Gelb, BorderThickness = new Thickness(7 * k), CornerRadius = new CornerRadius(9 * k), Child = kopf, Tag = Marke
            }, oben.X, oben.Y);
        }

        if (plan.Warten is not null) return;
        var gold = ZugStil.Gross(ZugTexte.GoldMarke(plan.Gold, lang), 19 * k, Brushes.White);
        var marke = new Border { Background = ZugFarben.Violett, CornerRadius = new CornerRadius(6 * k), Padding = new Thickness(13 * k, 3 * k, 13 * k, 4 * k), Child = gold };
        var platzGold = Ort(Goldlinks, Goldoben);
        Setze(new Viewbox
        {
            MaxWidth = Goldbreite * inhalt.W * size.Width / 1920, Child = marke, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Tag = Marke
        }, platzGold.X, platzGold.Y);
    }
}
