using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace TFTPlaner;

public partial class BoardOverlayWindow : Window
{
    private readonly AppState _state;
    private readonly List<FrameworkElement> _handles = new();
    private bool _dragging;

    public BoardOverlayWindow(AppState state)
    {
        _state = state;
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeWin32.ExcludeFromScreenCapture(hwnd);
            ApplyInteraction();
        };

        FitToActiveScreen();
        RenderBoard();
    }

    public void FitToActiveScreen()
    {
        var screen = _state.BoardScreen;
        var dpi = VisualTreeHelper.GetDpi(this);
        Left = screen.Bounds.Left / dpi.DpiScaleX;
        Top = screen.Bounds.Top / dpi.DpiScaleY;
        Width = screen.Bounds.Width / dpi.DpiScaleX;
        Height = screen.Bounds.Height / dpi.DpiScaleY;
    }

    public void ApplyInteraction()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            NativeWin32.ApplyOverlayFlags(hwnd, clickThrough: !_state.BoardKalibrieren);
        CalibCanvas.Visibility = _state.BoardKalibrieren ? Visibility.Visible : Visibility.Collapsed;
    }

    public void RenderBoard()
    {
        HexCanvas.Children.Clear();
        var size = new Size(Math.Max(1, Width), Math.Max(1, Height));
        var trapez = _state.BoardTrapez;
        var plaetze = _state.CurrentBoardLayout;
        var byCell = new Dictionary<(int, int), HexPlatz>();
        foreach (var p in plaetze) byCell[(p.Row, p.Col)] = p;

        var zug = _state.BoardKalibrieren ? null : _state.Zuganzeige;
        if (_state.BoardKalibrieren || _state.BoardAktiv && zug is null) DrawBoard(trapez, plaetze, byCell, size);
        if (zug is null)
            foreach (var v in _state.Verkauf.Where(v => _state.VerkaufSichtbar.Contains(v.Platz))) DrawSale(v, trapez, size);
        else if (_state.Brettmarken) ZugBrett.Zeichne(HexCanvas, _state, zug, trapez, _state.SpielFlaeche, size, _state.ImKampf);
        if (!_state.BoardKalibrieren && _state.StellungRat is { } stellung)
            foreach (var p in stellung.Pfeile) DrawMove(p, trapez, size);

        if (!_state.BoardKalibrieren && _state.Gelesen is { } gelesen) DrawRead(gelesen, trapez, size);

        if (_dragging) return;
        DrawHandles(trapez, size);
    }

    public const string GelesenMarke = "gelesen";

    private void DrawRead(GeleseneFigur f, BoardTrapez trapez, Size size)
    {
        double k = _state.SpielFlaeche.H * size.Height / 1080;
        var ort = f.Bank is int platz ? trapez.Project(Bank.U(platz), Bank.Tiefe, size) : trapez.HexCenter(f.Row, f.Col, size);
        var schild = new Border
        {
            Background = ZugFarben.Gelb, CornerRadius = new CornerRadius(6 * k), Padding = new Thickness(10 * k, 2 * k, 10 * k, 3 * k), Tag = GelesenMarke,
            Child = ZugStil.Wort($"{f.Name} {new string('★', f.Sterne)}", 20 * k, ZugFarben.Tinte)
        };
        schild.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(schild, ort.X - schild.DesiredSize.Width / 2);
        Canvas.SetTop(schild, ort.Y - 118 * k);
        HexCanvas.Children.Add(schild);
    }

    private void DrawSale(Verkauf v, BoardTrapez trapez, Size size)
    {
        var red = Color.FromRgb(242, 20, 36);
        var floor = trapez.Project(Bank.U(v.Platz), 1.30, size);
        double w = Math.Abs(trapez.Project(Bank.U(v.Platz) + Bank.Abstand, 1.30, size).X - floor.X), h = w * 1.55;
        HexCanvas.Children.Add(new Polygon
        {
            Points = [new(floor.X - w * 0.13, floor.Y - h), new(floor.X + w * 0.13, floor.Y - h), new(floor.X + w * 0.46, floor.Y), new(floor.X - w * 0.46, floor.Y)],
            Fill = new LinearGradientBrush(Color.FromArgb(13, red.R, red.G, red.B), Color.FromArgb(107, red.R, red.G, red.B), 90)
        });
        var ring = new Ellipse
        {
            Width = w * 0.94, Height = w * 0.36, StrokeThickness = 3, Stroke = new SolidColorBrush(red),
            Fill = new SolidColorBrush(Color.FromArgb(89, red.R, red.G, red.B)),
            Effect = new DropShadowEffect { Color = red, BlurRadius = 18, ShadowDepth = 0 }
        };
        Canvas.SetLeft(ring, floor.X - ring.Width / 2);
        Canvas.SetTop(ring, floor.Y - ring.Height / 2);
        HexCanvas.Children.Add(ring);
        var pill = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(204, 13, 26)), CornerRadius = new CornerRadius(11), Padding = new Thickness(8, 3, 8, 3),
            Child = new TextBlock { Text = v.Marke(_state.Language), Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.Bold }
        };
        pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(pill, floor.X - pill.DesiredSize.Width / 2);
        Canvas.SetTop(pill, floor.Y + w * 0.3 + v.Platz % 2 * 18 - pill.DesiredSize.Height / 2);
        HexCanvas.Children.Add(pill);
    }

    public const string PfeilMarke = "stellung-pfeil";

    private void DrawMove(StellungPfeil p, BoardTrapez trapez, Size size)
    {
        var gold = Color.FromRgb(255, 190, 11);
        var von = trapez.HexCenter(p.Row, p.Col, size);
        var nach = trapez.HexCenter(p.ZielRow, p.ZielCol, size);
        var ziel = new Polygon
        {
            Points = new PointCollection(trapez.HexPolygon(p.ZielRow, p.ZielCol, size, 0.94)),
            Stroke = new SolidColorBrush(gold), StrokeThickness = 4, Fill = new SolidColorBrush(Color.FromArgb(64, gold.R, gold.G, gold.B)),
            Effect = new DropShadowEffect { Color = gold, BlurRadius = 26, ShadowDepth = 0 }
        };
        HexCanvas.Children.Add(ziel);

        var weg = nach - von;
        if (weg.Length < 1) return;
        weg.Normalize();
        var quer = new Vector(-weg.Y, weg.X);
        double rand = Math.Min(18, (nach - von).Length * 0.18), spitze = 20;
        Point anfang = von + weg * rand, ende = nach - weg * rand;
        PathFigure Dreieck(Point a, Vector richtung) => new(a, [new LineSegment(a - richtung * spitze + quer * spitze * 0.6, true), new LineSegment(a - richtung * spitze - quer * spitze * 0.6, true)], true);
        var strich = new StreamGeometry();
        using (var g = strich.Open())
        {
            g.BeginFigure(p.Tausch ? anfang + weg * spitze * 0.7 : anfang, false, false);
            g.LineTo(ende - weg * spitze * 0.7, true, false);
        }
        var koepfe = new PathGeometry([Dreieck(ende, weg)]);
        if (p.Tausch) koepfe.Figures.Add(Dreieck(anfang, -weg));
        foreach (var (breite, farbe) in new[] { (11.0, Colors.White), (6.0, gold) })
        {
            var pinsel = new SolidColorBrush(farbe);
            HexCanvas.Children.Add(new System.Windows.Shapes.Path { Data = strich, Stroke = pinsel, StrokeThickness = breite, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Tag = PfeilMarke });
            HexCanvas.Children.Add(new System.Windows.Shapes.Path { Data = koepfe, Stroke = pinsel, StrokeThickness = breite - 5, StrokeLineJoin = PenLineJoin.Round, Fill = pinsel });
        }

        var mitte = anfang + (ende - anfang) * 0.5;
        var zahl = new Grid { Width = 30, Height = 30 };
        zahl.Children.Add(new Ellipse { Fill = new SolidColorBrush(gold), Stroke = Brushes.White, StrokeThickness = 3 });
        zahl.Children.Add(new TextBlock
        {
            Text = $"{p.Nr}", FontSize = 16, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Color.FromRgb(23, 32, 43)),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        });
        Canvas.SetLeft(zahl, mitte.X - 15);
        Canvas.SetTop(zahl, mitte.Y - 15);
        HexCanvas.Children.Add(zahl);
    }

    private void DrawBoard(BoardTrapez trapez, List<HexPlatz> plaetze, Dictionary<(int, int), HexPlatz> byCell, Size size)
    {
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 7; c++)
            {
                var pts = trapez.HexPolygon(r, c, size, 0.90);
                var poly = new Polygon { Points = new PointCollection(pts) };

                if (byCell.TryGetValue((r, c), out var platz))
                {
                    var col = platz.RoleColor();
                    poly.Fill = new SolidColorBrush(Color.FromArgb(84, col.R, col.G, col.B));
                    poly.Stroke = new SolidColorBrush(Color.FromArgb(245, col.R, col.G, col.B));
                    poly.StrokeThickness = platz.Warnung == true ? 3.5 : 2.6;
                    poly.Effect = new DropShadowEffect { Color = col, BlurRadius = 14, ShadowDepth = 0, Opacity = 0.9 };
                    HexCanvas.Children.Add(poly);

                    var inner = new Polygon
                    {
                        Points = new PointCollection(trapez.HexPolygon(r, c, size, 0.78)),
                        Stroke = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)),
                        StrokeThickness = 1.0,
                        Fill = Brushes.Transparent
                    };
                    HexCanvas.Children.Add(inner);
                }
                else if (_state.BoardKalibrieren)
                {
                    poly.Fill = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
                    poly.Stroke = new SolidColorBrush(Color.FromArgb(145, 255, 140, 0));
                    poly.StrokeThickness = 1.2;
                    HexCanvas.Children.Add(poly);
                }
                else
                {
                    poly.Fill = Brushes.Transparent;
                    poly.Stroke = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255));
                    poly.StrokeThickness = 1.0;
                    HexCanvas.Children.Add(poly);
                }
            }
        }

        foreach (var p in plaetze)
        {
            var center = trapez.HexCenter(p.Row, p.Col, size);
            var col = p.RoleColor();

            var badge = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
            var portrait = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                BorderBrush = new SolidColorBrush(col),
                BorderThickness = new Thickness(2.2),
                ClipToBounds = true,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Background = Kachel.Bild(_state, p.Bild)
            };
            badge.Children.Add(portrait);

            var pill = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(235, col.R, col.G, col.B)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(0, 2, 0, 0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = (p.Sterne ?? 2) >= 3 ? $"{p.Name} 3★" : p.Name,
                    Foreground = Brushes.White,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold
                }
            };
            badge.Children.Add(pill);

            badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(badge, center.X - badge.DesiredSize.Width / 2);
            Canvas.SetTop(badge, center.Y - badge.DesiredSize.Height / 2);
            HexCanvas.Children.Add(badge);
        }

    }

    private void DrawHandles(BoardTrapez trapez, Size size)
    {
        foreach (var h in _handles) CalibCanvas.Children.Remove(h);
        _handles.Clear();

        if (_state.BoardKalibrieren)
        {
            var lang = _state.Language;
            CalibTitle.Text = Lang.T("4×7 Board-Kalibrierung", "4×7 Board Calibration", lang);
            ResetBoardBtn.Content = Lang.T("Standard", "Reset", lang);
            DoneBoardBtn.Content = Lang.T("Fertig", "Done", lang);

            CalibBar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(CalibBar, (size.Width - CalibBar.DesiredSize.Width) / 2);
            Canvas.SetTop(CalibBar, Math.Max(48, size.Height * trapez.TopLeft.Y - 56));

            AddCornerHandle(Lang.T("Front Links", "Front Left", lang), () => trapez.TopLeft, size);
            AddCornerHandle(Lang.T("Front Rechts", "Front Right", lang), () => trapez.TopRight, size);
            AddCornerHandle(Lang.T("Back Links", "Back Left", lang), () => trapez.BottomLeft, size);
            AddCornerHandle(Lang.T("Back Rechts", "Back Right", lang), () => trapez.BottomRight, size);
        }
    }

    private void AddCornerHandle(string label, Func<NormPunkt> getter, Size size)
    {
        var sp = new StackPanel { Cursor = System.Windows.Input.Cursors.Hand };
        sp.Children.Add(new Ellipse
        {
            Width = 22,
            Height = 22,
            Fill = Brushes.DarkOrange,
            Stroke = Brushes.White,
            StrokeThickness = 2.5,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        });
        sp.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(5, 1, 5, 1),
            Margin = new Thickness(0, 2, 0, 0),
            Child = new TextBlock { Text = label, Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeights.Bold }
        });

        void Place()
        {
            var at = getter();
            Canvas.SetLeft(sp, at.X * size.Width - sp.DesiredSize.Width / 2);
            Canvas.SetTop(sp, at.Y * size.Height - 11);
        }

        void EndDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            sp.ReleaseMouseCapture();
            _state.BoardVonHand();
            RenderBoard();
        }

        sp.MouseLeftButtonDown += (_, e) => { _dragging = sp.CaptureMouse(); e.Handled = true; };
        sp.MouseMove += (_, e) =>
        {
            if (!_dragging || !sp.IsMouseCaptured) return;
            var pos = e.GetPosition(CalibCanvas);
            var pt = getter();
            pt.X = Math.Clamp(pos.X / Math.Max(1, size.Width), 0.05, 0.95);
            pt.Y = Math.Clamp(pos.Y / Math.Max(1, size.Height), 0.15, 0.92);
            Place();
            RenderBoard();
        };
        sp.MouseLeftButtonUp += (_, e) => { EndDrag(); e.Handled = true; };
        sp.LostMouseCapture += (_, _) => EndDrag();

        sp.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Place();
        CalibCanvas.Children.Add(sp);
        _handles.Add(sp);
    }

    private void AutoVisionBtn_Click(object sender, RoutedEventArgs e) => _state.DetectBoardViaVision();
    private void ResetBoardBtn_Click(object sender, RoutedEventArgs e) { _state.ResetBoardTrapez(); RenderBoard(); }
    private void DoneBoardBtn_Click(object sender, RoutedEventArgs e) => _state.ToggleBoardCalibration();
}
