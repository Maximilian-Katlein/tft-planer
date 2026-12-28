using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;

namespace TFTPlaner;

public partial class OverlayWindow : Window
{
    private readonly AppState _state;
    private bool _syncingBounds;
    private bool _warSchmal;

    public OverlayTeil Teil { get; }

    private bool _resizing;
    private Point _resizeStartScreen;
    private double _resizeStartW;
    private double _resizeStartH;

    public OverlayWindow(AppState state, OverlayTeil teil)
    {
        _state = state;
        Teil = teil;
        InitializeComponent();
        LiveCard.Visibility = teil == OverlayTeil.Coach ? Visibility.Visible : Visibility.Collapsed;
        PlanCard.Visibility = teil == OverlayTeil.Plan ? Visibility.Visible : Visibility.Collapsed;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeWin32.ExcludeFromScreenCapture(hwnd);
            ApplyInteraction();
        };

        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_state.Gesperrt && !_state.Einrichten) return;
            var p = e.GetPosition(this);
            const double edge = 9;
            bool onEdge = p.X < edge || p.X > ActualWidth - edge || p.Y < edge || p.Y > ActualHeight - edge;
            bool onGrip = p.X > ActualWidth - 24 && p.Y > ActualHeight - 24;
            if (onEdge || onGrip) return;
            try
            {
                DragMove();
                e.Handled = true;
            }
            catch { }
        };

        LocationChanged += (_, _) =>
        {
            if (!_syncingBounds && IsVisible) Sichere();
        };

        SizeChanged += (_, _) =>
        {
            if (_syncingBounds || !IsVisible) return;
            if (!_resizing) Sichere();
            RenderState();
        };

        ResizeGrip.MouseLeftButtonDown += ResizeGrip_MouseDown;
        ResizeGrip.MouseMove += ResizeGrip_MouseMove;
        ResizeGrip.MouseLeftButtonUp += ResizeGrip_MouseUp;

        var l = _state.OverlayLage(teil);
        (Left, Top, Width, Height) = (l.X, l.Y, l.B, l.H);
        RenderState();
    }

    public void ApplyInteraction()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            bool clickThrough = _state.Gesperrt && !_state.Einrichten;
            NativeWin32.ApplyOverlayFlags(hwnd, clickThrough);
        }
        ResizeGrip.Visibility = (_state.Gesperrt && !_state.Einrichten) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Sichere() => _state.SaveOverlayBounds(Teil, Left, Top, Width, Height);

    public void SyncBounds()
    {
        if (_state.Schmal || _warSchmal)
        {
            _syncingBounds = true;
            try
            {
                var normal = _state.OverlayLage(Teil);
                Width = _state.Schmal ? Math.Min(normal.B, 520 * Math.Max(1, _state.Skala)) : normal.B;
                Height = _state.Schmal ? Fensterlage.SchmaleHoehe(_state.Skala) : normal.H;
            }
            finally
            {
                _syncingBounds = false;
            }
            _warSchmal = _state.Schmal;
        }
        RenderState();
    }

    private void ResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_state.Gesperrt && !_state.Einrichten) return;
        _resizing = true;
        _resizeStartScreen = PointToScreen(e.GetPosition(this));
        _resizeStartW = Width;
        _resizeStartH = Height;
        ResizeGrip.CaptureMouse();
        e.Handled = true;
    }

    private void ResizeGrip_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_resizing) return;
        var now = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        double dx = (now.X - _resizeStartScreen.X) / dpi.DpiScaleX;
        double dy = (now.Y - _resizeStartScreen.Y) / dpi.DpiScaleY;
        Width = Fensterlage.Breite(_resizeStartW + dx);
        Height = Fensterlage.Hoehe(_resizeStartH + dy);
        e.Handled = true;
    }

    private void ResizeGrip_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        ResizeGrip.ReleaseMouseCapture();
        Sichere();
        e.Handled = true;
    }

    public void RenderState()
    {
        var lang = _state.Language;
        ResizeGrip.ToolTip = Lang.T("Breite & Höhe frei ziehen", "Drag to resize", lang);
        double f = Math.Clamp(_state.Skala, OverlayStil.SchriftMin, OverlayStil.SchriftMax);
        var stil = new OverlayStil(_state.Deckkraft);
        bool narrow = _state.Schmal;
        double platz = Height + 5;
        if (Teil == OverlayTeil.Coach)
        {
            LiveCard.Background = stil.Grund((_state.TeilRat ?? _state.Rat)?.Pivot.Empfohlen == true);
            foreach (double kleiner in narrow ? [1.0] : new[] { 1, 0.85, 0.7 })
                if (ZeigeAnweisung(f * kleiner, stil) <= platz) break;
            return;
        }
        PlanCard.Background = stil.Grund();
        RenderPlan(narrow, f, stil);
        if (narrow || Hoehe(PlanCard) <= platz) return;
        RenderPlan(false, f * 0.85, stil);
        if (Hoehe(PlanCard) > platz) RenderPlan(true, f, stil);
    }

    private double Hoehe(UIElement e)
    {
        e.Measure(new System.Windows.Size(Width, double.PositiveInfinity));
        return e.DesiredSize.Height;
    }

    private double ZeigeAnweisung(double f, OverlayStil stil)
    {
        LiveCard.Child = Anweisung.Karte(_state, Width, f, stil);
        return Hoehe(LiveCard);
    }

    private void RenderPlan(bool narrow, double f, OverlayStil stil)
    {
        var lang = _state.Language;
        var comp = _state.Comp.For(lang);
        var phase = _state.CurrentPhase.For(lang);
        bool vertical = !narrow && Width < 470 * Math.Max(1, f);
        var itemRat = _state.ItemRat;

        PlanDock.Effect = stil.Schatten;
        foreach (var t in new[] { PlanNarrowGoal, PlanGoalText, PlanItemText }) t.Foreground = stil.Text;
        foreach (var t in new[] { PlanNextText, PlanPivotText }) t.Foreground = stil.Zweit;
        DockPanel.SetDock(PlanBadgeBg, vertical ? Dock.Top : Dock.Left);
        PlanBadgeBg.Width = vertical ? double.NaN : Math.Round((narrow ? 64 : 82) * f);
        PlanBadgeStack.Orientation = vertical ? Orientation.Horizontal : Orientation.Vertical;
        PlanBadgeBg.Background = new SolidColorBrush(DataStore.ActionColor(phase.Aktion));

        PlanRoundText.Text = (_state.VonHand ? null : _state.Runde?.Text) ?? phase.Ab;
        PlanRoundText.FontSize = (vertical ? 19 : (narrow ? 19 : 25)) * f;
        PlanRoundText.Margin = vertical ? new Thickness(0, 0, 8, 0) : new Thickness(0);

        PlanActionText.Text = Lang.TranslateAction(phase.Aktion, lang);
        PlanActionText.FontSize = 12.5 * f;
        PlanActionText.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        PlanActionText.VerticalAlignment = VerticalAlignment.Center;

        PlanCarryText.Text = comp.Items.Count > 0 ? comp.Items[0].Unit.Name : "";
        PlanCarryText.FontSize = 11 * f;
        PlanCarryText.Visibility = (narrow || vertical) ? Visibility.Collapsed : Visibility.Visible;

        PlanNarrowGoal.Text = phase.Ziel;
        PlanNarrowGoal.FontSize = 13 * f;
        PlanNarrowGoal.MaxHeight = 36 * f;
        PlanNarrowGoal.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        PlanFullBody.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;

        if (!narrow)
        {
            PlanGoalText.Text = phase.Ziel;
            PlanGoalText.FontSize = 14 * f;
            PlanNextText.Text = _state.PhaseIndex + 1 < comp.Phasen.Count
                ? $"→ {comp.Phasen[_state.PhaseIndex + 1].Ab} {comp.Phasen[_state.PhaseIndex + 1].Kurz}"
                : Lang.T("→ Endboard", "→ Final board", lang);
            PlanNextText.FontSize = 11 * f;
            PlanPivotText.Text = _state.Wechsel?.Hinweis(_state.Store.Plan.Comps, lang) ?? $"Pivot: {comp.PivotKurz}";
            PlanPivotText.MaxWidth = _state.Wechsel is null ? double.PositiveInfinity : 220 * f;
            PlanPivotText.FontSize = 11 * f;

            PlanUnitsPanel.Children.Clear();
            foreach (var u in phase.Board)
                PlanUnitsPanel.Children.Add(BuildUnitTile(u, 35 * f, 49 * f, f, stil));

            PlanKitsPanel.Children.Clear();
            foreach (var k in phase.Halter ?? comp.Items)
                PlanKitsPanel.Children.Add(Kachel.Kit(_state, k.Unit, k.Items, 24 * f, 10, itemRat?.Fuer(k)));
            PlanBauPanel.Children.Clear();
            if (itemRat is not null)
                foreach (var teil in Kachel.Bauzeile(_state, itemRat, lang, f, stil)) PlanBauPanel.Children.Add(teil);
            PlanBauPanel.Visibility = itemRat is null ? Visibility.Collapsed : Visibility.Visible;
            PlanItemText.Text = phase.ItemText?.Text(lang) ?? "";
            PlanItemText.FontSize = 11.5 * f;
            PlanItemText.Visibility = phase.ItemText is null || itemRat is not null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private UIElement BuildUnitTile(UnitInfo u, double imgSize, double tileWidth, double f, OverlayStil stil)
    {
        var panel = new StackPanel { Width = tileWidth, Margin = new Thickness(0, 0, 5, 4) };
        panel.Children.Add(BuildPortrait(u, imgSize));
        panel.Children.Add(new TextBlock
        {
            Text = u.Name,
            FontSize = 10.5 * f,
            Foreground = stil.Text,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        });
        return panel;
    }

    private Border BuildPortrait(UnitInfo u, double size) => Kachel.Portraet(_state, u, size);
}
