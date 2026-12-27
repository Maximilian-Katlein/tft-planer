using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Screen = System.Windows.Forms.Screen;

namespace TFTPlaner;

public partial class OverlayWindow : Window
{
    private readonly AppState _state;
    private bool _syncingBounds;
    private bool _resizing;
    private Point _resizeStartScreen;
    private double _resizeStartScale;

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

        MouseLeftButtonDown += (_, e) =>
        {
            if (_state.Gesperrt && !_state.Einrichten) return;
            if (e.OriginalSource == ResizeGrip || (e.OriginalSource is FrameworkElement fe && ReferenceEquals(fe.Parent, ResizeGrip)))
                return;
            try { DragMove(); } catch { }
        };

        LocationChanged += (_, _) =>
        {
            if (!_syncingBounds && IsVisible)
                _state.SaveOverlayPosition(Left, Top);
        };

        SizeChanged += (_, e) =>
        {
            if (_syncingBounds || _resizing || !IsVisible) return;
            var (bw, bh) = _state.OverlayBaseSize;
            double dw = Math.Abs(e.NewSize.Width - e.PreviousSize.Width);
            double dh = Math.Abs(e.NewSize.Height - e.PreviousSize.Height);
            double raw = dw >= dh ? (e.NewSize.Width / bw) : (e.NewSize.Height / bh);
            _state.Skala = Math.Clamp(raw, 0.45, 1.6);
        };

        ResizeGrip.MouseLeftButtonDown += ResizeGrip_MouseDown;
        ResizeGrip.MouseMove += ResizeGrip_MouseMove;
        ResizeGrip.MouseLeftButtonUp += ResizeGrip_MouseUp;

        var screen = Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        Left = _state.Settings.OverlayLeft ?? (screen.Left + 68);
        Top = _state.Settings.OverlayTop ?? (screen.Top + 42);
        SyncBounds();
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
            var (bw, bh) = _state.OverlayBaseSize;
            RootScale.ScaleX = _state.Skala;
            RootScale.ScaleY = _state.Skala;
            Width = Math.Round(bw * _state.Skala);
            Height = Math.Round(bh * _state.Skala);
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
        _resizeStartScale = _state.Skala;
        ResizeGrip.CaptureMouse();
        e.Handled = true;
    }

    private void ResizeGrip_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_resizing) return;
        var now = PointToScreen(e.GetPosition(this));
        double dx = now.X - _resizeStartScreen.X;
        double dy = now.Y - _resizeStartScreen.Y;
        var (bw, bh) = _state.OverlayBaseSize;
        double sX = (bw * _resizeStartScale + dx) / bw;
        double sY = (bh * _resizeStartScale + dy) / bh;
        double raw = Math.Abs(dx) >= Math.Abs(dy) ? sX : sY;
        _state.Skala = Math.Clamp(raw, 0.45, 1.6);
        e.Handled = true;
    }

    private void ResizeGrip_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        ResizeGrip.ReleaseMouseCapture();
        e.Handled = true;
    }

    public void RenderState()
    {
        var comp = _state.Comp;
        var phase = _state.CurrentPhase;
        var lang = _state.Language;
        bool narrow = _state.Schmal;

        // Card 1: Plan
        PlanCard.Width = narrow ? 500 : 680;
        PlanCard.Height = narrow ? 40 : 126;
        PlanBadgeCol.Width = new GridLength(narrow ? 64 : 84);
        PlanBadgeBg.Background = new SolidColorBrush(DataStore.ActionColor(phase.Aktion));

        PlanRoundText.Text = (_state.VonHand ? null : _state.Runde?.Text) ?? phase.Ab;
        PlanRoundText.FontSize = narrow ? 19 : 26;
        PlanActionText.Text = Lang.TranslateAction(phase.Aktion, lang);
        PlanActionText.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        PlanCarryText.Text = comp.Items.Count > 0 ? comp.Items[0].Unit.Name : "";
        PlanCarryText.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;

        PlanNarrowGoal.Text = phase.Ziel;
        PlanNarrowGoal.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        PlanFullBody.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;

        if (!narrow)
        {
            PlanGoalText.Text = phase.Ziel;
            PlanNextText.Text = _state.PhaseIndex + 1 < comp.Phasen.Count
                ? $"→ {comp.Phasen[_state.PhaseIndex + 1].Ab} {comp.Phasen[_state.PhaseIndex + 1].Kurz}"
                : Lang.T("→ Endboard", "→ Final board", lang);
            PlanPivotText.Text = $"Pivot: {comp.PivotKurz}";

            PlanUnitsPanel.Children.Clear();
            foreach (var u in phase.Board)
                PlanUnitsPanel.Children.Add(BuildUnitTile(u, 37, 52));

            PlanKitsPanel.Children.Clear();
            foreach (var k in comp.Items)
                PlanKitsPanel.Children.Add(BuildCompactKit(k));
        }

        // Card 2: Live Feedback
        LiveCard.Visibility = _state.LiveAktiv ? Visibility.Visible : Visibility.Collapsed;
        if (!_state.LiveAktiv) return;

        LiveCard.Width = narrow ? 500 : 680;
        LiveCard.Height = narrow ? 36 : 108;
        LiveBadgeCol.Width = new GridLength(narrow ? 64 : 84);

        var rat = _state.Rat;
        var hits = _state.ShopTreffer;
        var hud = _state.OcrStand;

        Color badgeColor = rat is not null
            ? rat.Aktion.Color()
            : (hits.Count > 0 ? LiveAktion.Kaufen.Color() : LiveAktion.Halten.Color());
        LiveBadgeBg.Background = new SolidColorBrush(badgeColor);
        LiveActionText.Text = _state.CoachLaedt
            ? Lang.T("✦ Prüfe…", "✦ Check…", lang)
            : (rat?.Aktion.Title(lang) ?? (hits.Count > 0 ? "Shop" : "Live"));
        LiveActionText.FontSize = narrow ? 11.5 : 13.5;

        var s1Parts = new List<string>();
        if ((rat?.Level ?? hud?.Level) is int lv) s1Parts.Add($"Lv {lv}");
        if ((rat?.Gold ?? hud?.Gold) is int g) s1Parts.Add($"{g}g");
        LiveStats1Text.Text = string.Join(" · ", s1Parts);
        LiveStats1Text.Visibility = (!narrow && s1Parts.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
        LiveStats2Text.Text = rat?.Hp is int hp ? $"{hp} HP" : "";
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
        shownUnits = shownUnits.Take(4).ToList();

        var freeBuys = rat?.UnmappedBuys(_state.Store).Take(2).ToList() ?? new List<string>();

        string mainText = rat is not null
            ? rat.Empfehlung
            : (_state.CoachFehler ?? (hits.Count > 0
                ? Lang.T("Passende Units im Shop — Ctrl+Alt+F für volle Board- & Pivot-Analyse", "Matching units in shop — Ctrl+Alt+F for full board & pivot analysis", lang)
                : (_state.AutoBeiRunde
                    ? Lang.T($"Coach ({_state.Provider.Short()}) bereit — prüft bei Rundenwechsel & per Ctrl+Alt+F", $"Coach ({_state.Provider.Short()}) ready — checks on round change & Ctrl+Alt+F", lang)
                    : Lang.T($"Coach ({_state.Provider.Short()}) bereit — Ctrl+Alt+F für sofortige Empfehlung", $"Coach ({_state.Provider.Short()}) ready — press Ctrl+Alt+F for instant advice", lang))));

        Brush textBrush = (_state.CoachFehler is not null && rat is null)
            ? new SolidColorBrush(Color.FromRgb(184, 31, 41))
            : new SolidColorBrush(Color.FromRgb(23, 32, 43));

        LiveNarrowBody.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        LiveFullBody.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;

        if (narrow)
        {
            LiveNarrowText.Text = mainText;
            LiveNarrowText.Foreground = textBrush;
            LiveNarrowPivotBadge.Visibility = rat?.Pivot.Empfohlen == true ? Visibility.Visible : Visibility.Collapsed;
            LiveNarrowChips.Children.Clear();
            foreach (var u in shownUnits.Take(2))
                LiveNarrowChips.Children.Add(BuildBuyChip(u));
        }
        else
        {
            LiveBuyRow.Children.Clear();
            if (shownUnits.Count > 0 || freeBuys.Count > 0)
            {
                LiveBuyRow.Children.Add(new TextBlock
                {
                    Text = rat is not null ? Lang.T("Kaufen:", "Buy:", lang) : "Shop:",
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(26, 122, 66)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                });
                foreach (var u in shownUnits) LiveBuyRow.Children.Add(BuildBuyChip(u));
                foreach (var n in freeBuys) LiveBuyRow.Children.Add(BuildTextBuyChip(n));
            }
            else
            {
                LiveBuyRow.Children.Add(new TextBlock
                {
                    Text = rat is not null ? Lang.T("Live-Empfehlung", "Live Advice", lang) : $"Coach · {_state.Provider.Short()}",
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 128)),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            if (rat is not null && rat.Pivot.Empfohlen)
            {
                LivePivotPill.Background = new SolidColorBrush(LiveAktion.Pivot.Color());
                LivePivotPillText.Foreground = Brushes.White;
                LivePivotPillText.Text = $"Pivot → {rat.Pivot.Comp ?? comp.PivotKurz} (Ctrl+Alt+P)";
            }
            else if (rat is not null)
            {
                LivePivotPill.Background = Brushes.Transparent;
                LivePivotPillText.Foreground = new SolidColorBrush(Color.FromRgb(26, 122, 66));
                var sec = rat.DauerMs is int ms ? $" · {ms / 1000.0:0.0}s · Ctrl+Alt+F" : " · Ctrl+Alt+F";
                LivePivotPillText.Text = Lang.T("Bleiben", "Stay", lang) + sec;
            }
            else
            {
                LivePivotPill.Background = Brushes.Transparent;
                LivePivotPillText.Foreground = new SolidColorBrush(Color.FromRgb(102, 112, 128));
                LivePivotPillText.Text = "Ctrl+Alt+F";
            }

            LiveAdviceText.Text = mainText;
            LiveAdviceText.Foreground = textBrush;

            bool hasExtra = rat is not null && (!string.IsNullOrEmpty(rat.ItemsTipp) || !string.IsNullOrEmpty(rat.BoardTipp) || !string.IsNullOrEmpty(rat.Pivot.Grund));
            LiveExtraRow.Visibility = hasExtra ? Visibility.Visible : Visibility.Collapsed;
            if (hasExtra && rat is not null)
            {
                bool hasItems = !string.IsNullOrEmpty(rat.ItemsTipp);
                bool hasBoard = !string.IsNullOrEmpty(rat.BoardTipp);
                LiveItemsLabel.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
                LiveItemsText.Text = hasItems ? rat.ItemsTipp : (!hasBoard ? rat.Pivot.Grund : "");
                LiveBoardLabel.Visibility = hasBoard ? Visibility.Visible : Visibility.Collapsed;
                LiveBoardText.Text = hasBoard ? rat.BoardTipp : "";
            }
        }
    }

    private UIElement BuildUnitTile(UnitInfo u, double imgSize, double tileWidth)
    {
        var panel = new StackPanel { Width = tileWidth, Margin = new Thickness(0, 0, 5, 0) };
        panel.Children.Add(BuildPortrait(u, imgSize));
        panel.Children.Add(new TextBlock
        {
            Text = u.Name,
            FontSize = 11,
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
            Width = size,
            Height = size,
            Stretch = Stretch.UniformToFill
        };
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size < 28 ? 4 : 6),
            BorderBrush = new SolidColorBrush(DataStore.CostColor(u.Kosten)),
            BorderThickness = new Thickness(size < 28 ? 1.8 : 2.2),
            ClipToBounds = true,
            Child = img,
            ToolTip = u.Name
        };
    }

    private UIElement BuildCompactKit(Kit kit)
    {
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
        var lead = BuildPortrait(kit.Unit, 24);
        lead.Margin = new Thickness(0, 0, 4, 0);
        row.Children.Add(lead);
        foreach (var it in kit.Items)
        {
            var img = new Image
            {
                Source = _state.ScreenService.LoadWebpImage(_state.Store.ImagePath(it.Bild)),
                Width = 22,
                Height = 22,
                Stretch = Stretch.UniformToFill
            };
            row.Children.Add(new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(4),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 3, 0),
                Child = img,
                ToolTip = it.Name
            });
        }
        return row;
    }

    private UIElement BuildBuyChip(UnitInfo u)
    {
        var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var p = BuildPortrait(u, 19);
        p.Margin = new Thickness(0, 0, 4, 0);
        sp.Children.Add(p);
        sp.Children.Add(new TextBlock
        {
            Text = u.Name,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(23, 32, 43)),
            VerticalAlignment = VerticalAlignment.Center
        });
        return new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(230, 245, 235)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, 26, 122, 66)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(2, 1, 6, 1),
            Margin = new Thickness(0, 0, 4, 0),
            Child = sp
        };
    }

    private static UIElement BuildTextBuyChip(string name) => new Border
    {
        Background = new SolidColorBrush(Color.FromRgb(230, 245, 235)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(90, 26, 122, 66)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(6, 2, 6, 2),
        Margin = new Thickness(0, 0, 4, 0),
        Child = new TextBlock
        {
            Text = name,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(23, 32, 43))
        }
    };
}
