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

    public OverlayTeil Teil { get; }

    private bool _resizing;
    private Point _resizeStartScreen;
    private double _resizeStartW;
    private double _gesetztOben = double.NaN;
    private bool _ausgewichen;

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
            bool onGrip = p.X > ActualWidth - 24 && p.Y > ActualHeight - 24 || ResizeGrip.IsMouseOver;
            if (onEdge || onGrip || AufKnopf(e.OriginalSource as DependencyObject)) return;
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

        SizeChanged += (_, e) =>
        {
            if (_syncingBounds || !IsVisible || !e.WidthChanged) return;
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

    private static bool AufKnopf(DependencyObject? teil)
    {
        while (teil is not null)
        {
            if (teil is System.Windows.Controls.Primitives.ButtonBase) return true;
            teil = teil is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(teil) : LogicalTreeHelper.GetParent(teil);
        }
        return false;
    }

    private void Sichere() =>
        _state.SaveOverlayBounds(Teil, Left, !_ausgewichen && Math.Abs(Top - _gesetztOben) < 1 ? _state.OverlayLage(Teil).Y : Top, Width, Height);

    public void SyncBounds()
    {
        _syncingBounds = true;
        try
        {
            double b = _state.OverlayLage(Teil).B;
            Width = _state.Schmal ? Math.Min(b, 520 * Math.Max(1, _state.Skala)) : b;
        }
        finally
        {
            _syncingBounds = false;
        }
        RenderState();
    }

    public Lage Rechteck => new(Left, Top, Width, Height);

    private Lage Schirm()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return new(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var s = System.Windows.Forms.Screen.FromHandle(hwnd).Bounds;
        var dpi = VisualTreeHelper.GetDpi(this);
        return new(s.Left / dpi.DpiScaleX, s.Top / dpi.DpiScaleY, s.Width / dpi.DpiScaleX, s.Height / dpi.DpiScaleY);
    }

    private void PasseHoeheAn(double inhalt, Lage schirm)
    {
        _syncingBounds = true;
        try
        {
            Height = Math.Clamp(Math.Ceiling(inhalt), Fensterlage.HoeheMin, Fensterlage.HoeheMax);
            var ort = _state.OverlayLage(Teil);
            var ziel = new Lage(ort.X, Fensterlage.Oberkante(ort.Y, Height, schirm.Y, schirm.Unten), Width, Height);
            var frei = Teil == OverlayTeil.Plan && _state.CoachRechteck is { } coach ? Fensterlage.Ausweichen(ziel, coach, schirm) : ziel;
            if ((frei != ziel || _ausgewichen) && Mouse.LeftButton == MouseButtonState.Pressed) return;
            if (frei != ziel || _ausgewichen) Left = frei.X;
            _ausgewichen = frei != ziel;
            _gesetztOben = frei.Y;
            Top = frei.Y;
        }
        finally
        {
            _syncingBounds = false;
        }
    }

    private void ResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_state.Gesperrt && !_state.Einrichten) return;
        _resizing = true;
        _resizeStartScreen = PointToScreen(e.GetPosition(this));
        _resizeStartW = Width;
        ResizeGrip.CaptureMouse();
        e.Handled = true;
    }

    private void ResizeGrip_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_resizing) return;
        var now = PointToScreen(e.GetPosition(this));
        var dpi = VisualTreeHelper.GetDpi(this);
        double dx = (now.X - _resizeStartScreen.X) / dpi.DpiScaleX;
        Width = Fensterlage.Breite(_resizeStartW + dx);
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
        ResizeGrip.ToolTip = Lang.T("Breite ziehen, die Höhe folgt dem Inhalt", "Drag to set the width, the height follows the content", lang);
        double f = Math.Clamp(_state.Skala, OverlayStil.SchriftMin, OverlayStil.SchriftMax);
        var stil = new OverlayStil(_state.Deckkraft);
        bool narrow = _state.Schmal;
        var schirm = Schirm();
        double platz = schirm.H;
        var zug = _state.Zuganzeige;
        ResizeGrip.Margin = new Thickness(0);
        if (Teil == OverlayTeil.Coach)
        {
            var lage = zug is null ? null : ZugLage.Von(_state);
            LiveCard.Background = lage is null ? stil.Grund((_state.TeilRat ?? _state.Rat)?.Pivot.Empfohlen == true) : System.Windows.Media.Brushes.Transparent;
            double h = 0;
            foreach (double kleiner in narrow ? [1.0] : new[] { 1, 0.85, 0.7 })
            {
                if (zug is null || lage is null) h = ZeigeAnweisung(f * kleiner, stil);
                else
                {
                    LiveCard.Child = ZugKarte.Karte(_state, zug, lage, Width, f * kleiner, stil);
                    h = Hoehe(LiveCard);
                    if (!narrow) ResizeGrip.Margin = new Thickness(0, 0, Math.Max(0, Width - ZugKarte.Breite(lage, f * kleiner)), 0);
                }
                if (h <= platz) break;
            }
            PasseHoeheAn(Math.Min(h, platz), schirm);
            return;
        }
        PlanCard.Background = stil.Grund();
        if (zug is not null)
        {
            foreach (double kleiner in narrow ? [1.0] : new[] { 1, 0.85, 0.7 })
            {
                PlanCard.Child = WegKarte.Karte(_state, zug.Weg, f * kleiner, stil, narrow || Width < 460 * f * kleiner);
                if (Hoehe(PlanCard) <= platz) break;
            }
            PasseHoeheAn(Math.Min(Hoehe(PlanCard), platz), schirm);
            return;
        }
        if (PlanCard.Child != PlanDock) PlanCard.Child = PlanDock;
        RenderPlan(narrow, f, stil);
        if (!narrow && Hoehe(PlanCard) > platz) RenderPlan(false, f * 0.85, stil);
        if (!narrow && Hoehe(PlanCard) > platz) RenderPlan(true, f, stil);
        PasseHoeheAn(Hoehe(PlanCard), schirm);
    }

    private double Hoehe(UIElement e)
    {
        e.InvalidateMeasure();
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
