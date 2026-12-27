using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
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
        var screen = ScreenService.ActiveScreen(_state.CurrentRegion);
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

        // 1. Perspective 4x7 hex polygons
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

        // 2. Champion badges on occupied target hexes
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
                Child = new Image
                {
                    Source = _state.ScreenService.LoadWebpImage(_state.Store.ImagePath(p.Bild)),
                    Width = 28,
                    Height = 28,
                    Stretch = Stretch.UniformToFill
                }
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

        if (_dragging) return;

        // 3. Calibration handles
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
            _state.SaveBoardTrapez();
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
