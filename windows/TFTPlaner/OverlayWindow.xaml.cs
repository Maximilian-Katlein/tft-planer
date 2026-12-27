using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;
using Screen = System.Windows.Forms.Screen;

namespace TFTPlaner;

public partial class OverlayWindow : Window
{
    private readonly AppState _state;
    private bool _syncingBounds;
    private bool _resizing;
    private Point _resizeStartScreen;
    private double _resizeStartW;
    private double _resizeStartH;

    public OverlayWindow(AppState state)
    {
        _state = state;
        InitializeComponent();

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
            if (!_syncingBounds && IsVisible)
                _state.SaveOverlayBounds(Left, Top, Width, Height);
        };

        SizeChanged += (_, _) =>
        {
            if (_syncingBounds || !IsVisible) return;
            if (!_resizing) _state.SaveOverlayBounds(Left, Top, Width, Height);
            RenderState();
        };

        ResizeGrip.MouseLeftButtonDown += ResizeGrip_MouseDown;
        ResizeGrip.MouseMove += ResizeGrip_MouseMove;
        ResizeGrip.MouseLeftButtonUp += ResizeGrip_MouseUp;

        var screen = Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        Left = _state.Settings.OverlayLeft ?? (screen.Left + 68);
        Top = _state.Settings.OverlayTop ?? (screen.Top + 42);
        Width = Math.Clamp(_state.Settings.OverlayWidth <= 0 ? 650 : _state.Settings.OverlayWidth, 280, 1200);
        Height = Math.Clamp(_state.Settings.OverlayHeight <= 0 ? 260 : _state.Settings.OverlayHeight, 95, 760);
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

    public void SyncBounds()
    {
        _syncingBounds = true;
        try
        {
            if (_state.Schmal)
            {
                Width = Math.Min(Width, 520);
                Height = 104;
            }
            else if (Height < 200)
            {
                Height = Math.Max(_state.Settings.OverlayHeight, 260);
            }
        }
        finally
        {
            _syncingBounds = false;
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
        Width = Math.Clamp(Math.Round(_resizeStartW + dx), 280, 1200);
        Height = Math.Clamp(Math.Round(_resizeStartH + dy), 95, 760);
        e.Handled = true;
    }

    private void ResizeGrip_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        ResizeGrip.ReleaseMouseCapture();
        _state.SaveOverlayBounds(Left, Top, Width, Height);
        e.Handled = true;
    }

    public void RenderState()
    {
        var lang = _state.Language;
        var comp = _state.Comp.For(lang);
        var phase = _state.CurrentPhase.For(lang);
        ResizeGrip.ToolTip = Lang.T("Breite & Höhe frei ziehen", "Drag to resize", lang);
        bool narrow = _state.Schmal;
        bool vertical = !narrow && Width < 470;
        double f = Math.Clamp(_state.Skala, 0.75, 1.35);

        // Card 1: Phase Plan orientation (left sidebar vs top header bar when narrow/tall)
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
            PlanPivotText.Text = $"Pivot: {comp.PivotKurz}";
            PlanPivotText.FontSize = 11 * f;

            PlanUnitsPanel.Children.Clear();
            foreach (var u in phase.Board)
                PlanUnitsPanel.Children.Add(BuildUnitTile(u, 35 * f, 49 * f, f));

            PlanKitsPanel.Children.Clear();
            foreach (var k in comp.Items)
                PlanKitsPanel.Children.Add(BuildCompactKit(k, f));
        }

        // Card 2: Live Feedback
        LiveCard.Visibility = _state.LiveAktiv ? Visibility.Visible : Visibility.Collapsed;
        if (!_state.LiveAktiv) return;

        DockPanel.SetDock(LiveBadgeBg, vertical ? Dock.Top : Dock.Left);
        LiveBadgeBg.Width = vertical ? double.NaN : Math.Round((narrow ? 64 : 82) * f);
        LiveBadgeStack.Orientation = vertical ? Orientation.Horizontal : Orientation.Vertical;

        var rat = _state.TeilRat ?? _state.Rat;
        string? instant = _state.CoachLaedt && _state.TeilRat is null ? _state.SofortTipp : null;
        var hits = _state.ShopTreffer;
        var hud = _state.OcrStand;

        Color badgeColor = rat is not null
            ? rat.Aktion.Color()
            : (hits.Count > 0 ? LiveAktion.Kaufen.Color() : LiveAktion.Halten.Color());
        LiveBadgeBg.Background = new SolidColorBrush(badgeColor);
        LiveActionText.Text = _state.CoachLaedt
            ? Lang.T("✦ Prüfe…", "✦ Check…", lang)
            : (rat?.Aktion.Title(lang) ?? (hits.Count > 0 ? "Shop" : "Live"));
        LiveActionText.FontSize = (narrow ? 11.5 : 13.5) * f;
        LiveActionText.Margin = vertical ? new Thickness(0, 0, 8, 0) : new Thickness(0);

        var s1Parts = new List<string>();
        if ((rat?.Level ?? hud?.Level) is int lv) s1Parts.Add($"Lv {lv}");
        if ((rat?.Gold ?? hud?.Gold) is int g) s1Parts.Add($"{g}g");
        LiveStats1Text.Text = string.Join(" · ", s1Parts);
        LiveStats1Text.FontSize = 10.5 * f;
        LiveStats1Text.Margin = vertical ? new Thickness(0, 0, 6, 0) : new Thickness(0);
        LiveStats1Text.VerticalAlignment = VerticalAlignment.Center;
        LiveStats1Text.Visibility = (!narrow && s1Parts.Count > 0) ? Visibility.Visible : Visibility.Collapsed;

        LiveStats2Text.Text = rat?.Hp is int hp ? $"{hp} HP" : "";
        LiveStats2Text.FontSize = 10 * f;
        LiveStats2Text.VerticalAlignment = VerticalAlignment.Center;
        LiveStats2Text.Visibility = (!narrow && rat?.Hp is not null) ? Visibility.Visible : Visibility.Collapsed;

        LiveCard.Background = new SolidColorBrush(rat?.Pivot.Empfohlen == true
            ? Color.FromArgb(245, 255, 245, 245)
            : Color.FromArgb(242, 255, 255, 255));

        var shownUnits = new List<UnitInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (rat is not null)
            foreach (var u in rat.KaufUnits(_state.Store))
                if (seen.Add(u.Bild)) shownUnits.Add(u);
        foreach (var u in hits)
            if (seen.Add(u.Bild)) shownUnits.Add(u);
        shownUnits = shownUnits.Take(5).ToList();

        var freeBuys = rat?.UnmappedBuys(_state.Store).Take(3).ToList() ?? new List<string>();

        string mainText = instant ?? (rat is not null
            ? rat.Empfehlung
            : (_state.CoachFehler ?? (hits.Count > 0
                ? Lang.T("Passende Units im Shop — Ctrl+Alt+F für volle Board- & Pivot-Analyse", "Matching units in shop — Ctrl+Alt+F for full board & pivot analysis", lang)
                : (_state.AutoBeiRunde
                    ? Lang.T($"Coach ({_state.Provider.Short()}) bereit — prüft bei Rundenwechsel & per Ctrl+Alt+F", $"Coach ({_state.Provider.Short()}) ready — checks on round change & Ctrl+Alt+F", lang)
                    : Lang.T($"Coach ({_state.Provider.Short()}) bereit — Ctrl+Alt+F für sofortige Empfehlung", $"Coach ({_state.Provider.Short()}) ready — press Ctrl+Alt+F for instant advice", lang)))));

        Brush textBrush = (_state.CoachFehler is not null && rat is null)
            ? new SolidColorBrush(Color.FromRgb(184, 31, 41))
            : new SolidColorBrush(Color.FromRgb(23, 32, 43));

        LiveNarrowBody.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        LiveFullScroll.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;

        if (narrow)
        {
            LiveNarrowText.Text = mainText;
            LiveNarrowText.FontSize = 11.5 * f;
            LiveNarrowText.Foreground = textBrush;
            LiveNarrowPivotBadge.Visibility = rat?.Pivot.Empfohlen == true ? Visibility.Visible : Visibility.Collapsed;
            LiveNarrowChips.Children.Clear();
            foreach (var u in shownUnits.Take(2))
                LiveNarrowChips.Children.Add(BuildBuyChip(u, f));
        }
        else
        {
            LiveBuyRow.Children.Clear();
            if (shownUnits.Count > 0 || freeBuys.Count > 0)
            {
                LiveBuyRow.Children.Add(new TextBlock
                {
                    Text = rat is not null ? Lang.T("Kaufen:", "Buy:", lang) : "Shop:",
                    FontSize = 11.5 * f,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(26, 122, 66)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 3)
                });
                foreach (var u in shownUnits) LiveBuyRow.Children.Add(BuildBuyChip(u, f));
                foreach (var n in freeBuys) LiveBuyRow.Children.Add(BuildTextBuyChip(n, f));
            }
            else
            {
                LiveBuyRow.Children.Add(new TextBlock
                {
                    Text = rat is not null ? Lang.T("Live-Empfehlung", "Live Advice", lang) : $"Coach · {_state.Provider.Short()}",
                    FontSize = 11.5 * f,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 128)),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            if (rat is not null && rat.Pivot.Empfohlen)
            {
                LivePivotPill.Background = new SolidColorBrush(LiveAktion.Pivot.Color());
                LivePivotPillText.Foreground = Brushes.White;
                LivePivotPillText.FontSize = 11 * f;
                var comps = _state.Store.Plan.Comps;
                var pivotName = rat.PivotCompIndex is int pi && pi >= 0 && pi < comps.Count ? comps[pi].For(lang).Name : rat.Pivot.Comp;
                LivePivotPillText.Text = $"Pivot → {pivotName ?? comp.PivotKurz} (Ctrl+Alt+P)";
            }
            else if (rat?.DauerMs is not null)
            {
                LivePivotPill.Background = Brushes.Transparent;
                LivePivotPillText.Foreground = new SolidColorBrush(Color.FromRgb(26, 122, 66));
                LivePivotPillText.FontSize = 11 * f;
                var sec = rat.DauerMs is int ms ? $" · {ms / 1000.0:0.0}s · Ctrl+Alt+F" : " · Ctrl+Alt+F";
                LivePivotPillText.Text = Lang.T("Bleiben", "Stay", lang) + sec;
            }
            else
            {
                LivePivotPill.Background = Brushes.Transparent;
                LivePivotPillText.Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 128));
                LivePivotPillText.FontSize = 11 * f;
                LivePivotPillText.Text = "Ctrl+Alt+F";
            }

            LiveAdviceText.Text = mainText;
            LiveAdviceText.FontSize = 13.5 * f;
            LiveAdviceText.Foreground = textBrush;

            bool hasExtra = rat is not null && instant is null && (!string.IsNullOrEmpty(rat.ItemsTipp) || !string.IsNullOrEmpty(rat.BoardTipp) || !string.IsNullOrEmpty(rat.Pivot.Grund));
            LiveExtraRow.Visibility = hasExtra ? Visibility.Visible : Visibility.Collapsed;
            if (hasExtra && rat is not null)
            {
                SetLabeledBlock(LiveItemsBlock, "Items: ", rat.ItemsTipp, Color.FromRgb(28, 94, 209), 12 * f);
                SetLabeledBlock(LiveBoardBlock, "Board: ", rat.BoardTipp, Color.FromRgb(184, 74, 0), 12 * f);
                string noteLabel = rat.Pivot.Empfohlen ? "Pivot: " : Lang.T("Einschätzung: ", "Note: ", lang);
                Color noteColor = rat.Pivot.Empfohlen ? LiveAktion.Pivot.Color() : Color.FromRgb(90, 102, 118);
                SetLabeledBlock(LiveNoteBlock, noteLabel, string.IsNullOrEmpty(rat.Pivot.Grund) ? null : rat.Pivot.Grund, noteColor, 11.5 * f);
            }
        }
    }

    private static void SetLabeledBlock(TextBlock tb, string label, string? value, Color labelColor, double fontSize)
    {
        tb.Inlines.Clear();
        if (string.IsNullOrWhiteSpace(value))
        {
            tb.Visibility = Visibility.Collapsed;
            return;
        }
        tb.Visibility = Visibility.Visible;
        tb.FontSize = fontSize;
        tb.Inlines.Add(new Run(label) { FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(labelColor) });
        tb.Inlines.Add(new Run(value));
    }

    private UIElement BuildUnitTile(UnitInfo u, double imgSize, double tileWidth, double f)
    {
        var panel = new StackPanel { Width = tileWidth, Margin = new Thickness(0, 0, 5, 4) };
        panel.Children.Add(BuildPortrait(u, imgSize));
        panel.Children.Add(new TextBlock
        {
            Text = u.Name,
            FontSize = 10.5 * f,
            Foreground = new SolidColorBrush(Color.FromRgb(23, 32, 43)),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        });
        return panel;
    }

    private Border BuildPortrait(UnitInfo u, double size)
    {
        var img = new Image
        {
            Source = _state.ScreenService.LoadWebpImage(_state.Store.ImagePath(u.Bild)),
            Width = size, Height = size, Stretch = Stretch.UniformToFill
        };
        return new Border
        {
            Width = size, Height = size,
            CornerRadius = new CornerRadius(size < 28 ? 4 : 6),
            BorderBrush = new SolidColorBrush(DataStore.CostColor(u.Kosten)),
            BorderThickness = new Thickness(size < 28 ? 1.8 : 2.2),
            ClipToBounds = true, Child = img, ToolTip = u.Name
        };
    }

    private UIElement BuildCompactKit(Kit kit, double f)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 3) };
        var lead = BuildPortrait(kit.Unit, 24 * f);
        lead.Margin = new Thickness(0, 0, 4, 0);
        row.Children.Add(lead);
        foreach (var it in kit.Items)
        {
            row.Children.Add(new Border
            {
                Width = 22 * f, Height = 22 * f, CornerRadius = new CornerRadius(4), ClipToBounds = true,
                Margin = new Thickness(0, 0, 3, 0), ToolTip = it.Name,
                Child = new Image
                {
                    Source = _state.ScreenService.LoadWebpImage(_state.Store.ImagePath(it.Bild)),
                    Width = 22 * f, Height = 22 * f, Stretch = Stretch.UniformToFill
                }
            });
        }
        return row;
    }

    private UIElement BuildBuyChip(UnitInfo u, double f)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var p = BuildPortrait(u, 19 * f);
        p.Margin = new Thickness(0, 0, 4, 0);
        sp.Children.Add(p);
        sp.Children.Add(new TextBlock
        {
            Text = u.Name, FontSize = 11.5 * f, FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(23, 32, 43)), VerticalAlignment = VerticalAlignment.Center
        });
        return new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(230, 245, 235)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, 26, 122, 66)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(2, 1, 6, 1), Margin = new Thickness(0, 0, 4, 3), Child = sp
        };
    }

    private static UIElement BuildTextBuyChip(string name, double f) => new Border
    {
        Background = new SolidColorBrush(Color.FromRgb(230, 245, 235)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(90, 26, 122, 66)),
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
        Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 4, 3),
        Child = new TextBlock { Text = name, FontSize = 11.5 * f, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(23, 32, 43)) }
    };
}
