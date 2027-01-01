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
        if (_state.BoardKalibrieren) DrawGrid(trapez, size);
        else if (_state.Brettansicht is { } plan) ZugBrett.Zeichne(HexCanvas, _state, plan, trapez, _state.SpielFlaeche, size, _state.ImKampf);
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
            Background = f.Art == Leseart.Erkannt ? ZugFarben.Gelb : ZugFarben.Grau, CornerRadius = new CornerRadius(6 * k), Padding = new Thickness(10 * k, 2 * k, 10 * k, 3 * k), Tag = GelesenMarke,
            Child = ZugStil.Wort(f.Art switch
            {
                Leseart.Laeuft => Lang.T("liest …", "reading …", _state.Language),
                Leseart.Nichts => Lang.T("Nicht erkannt, nochmal rechts klicken", "Not recognised, right-click again", _state.Language),
                _ => $"{f.Name} {new string('★', f.Sterne)}"
            }, 20 * k, ZugFarben.Tinte)
        };
        schild.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(schild, ort.X - schild.DesiredSize.Width / 2);
        Canvas.SetTop(schild, ort.Y - 118 * k);
        HexCanvas.Children.Add(schild);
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

    private void DrawGrid(BoardTrapez trapez, Size size)
    {
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 7; c++)
                HexCanvas.Children.Add(new Polygon
                {
                    Points = new PointCollection(trapez.HexPolygon(r, c, size, 0.90)),
                    Fill = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)),
                    Stroke = new SolidColorBrush(Color.FromArgb(145, 255, 140, 0)),
                    StrokeThickness = 1.2
                });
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
