using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;

namespace TFTPlaner;

public partial class MainWindow : Window
{
    private readonly AppState _state;
    private bool _syncingUi;
    private HwndSource? _hwndSource;
    private readonly int[] _hotkeyIds = [1, 2, 3, 4, 5, 6, 7, 8, 9];

    public MainWindow()
    {
        InitializeComponent();

        var resDir = Path.Combine(AppContext.BaseDirectory, "Resources");
        var store = new DataStore(resDir);
        var screenService = new ScreenService();
        var settings = AppSettings.Load();
        _state = new AppState(store, screenService, settings, Dispatcher);
        _state.PropertyChanged += (_, _) => SyncUi();

        SourceInitialized += MainWindow_SourceInitialized;
        Closing += (_, _) =>
        {
            UnregisterHotkeys();
            _state.Shutdown();
        };

        SyncUi();

        if (Environment.GetCommandLineArgs().Contains("--leiste", StringComparer.OrdinalIgnoreCase))
            _state.Start();
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);

        uint mods = NativeWin32.MOD_CONTROL | NativeWin32.MOD_ALT | NativeWin32.MOD_NOREPEAT;
        uint[] keys =
        [
            NativeWin32.VK_RIGHT,
            NativeWin32.VK_LEFT,
            NativeWin32.VK_UP,
            NativeWin32.VK_DOWN,
            NativeWin32.VK_H,
            NativeWin32.VK_P,
            NativeWin32.VK_F,
            NativeWin32.VK_L,
            NativeWin32.VK_B
        ];
        for (int i = 0; i < keys.Length; i++)
            NativeWin32.RegisterHotKey(hwnd, _hotkeyIds[i], mods, keys[i]);
    }

    private void UnregisterHotkeys()
    {
        if (_hwndSource is null) return;
        var hwnd = _hwndSource.Handle;
        foreach (var id in _hotkeyIds)
            NativeWin32.UnregisterHotKey(hwnd, id);
        _hwndSource.RemoveHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeWin32.WM_HOTKEY)
        {
            _state.HandleHotkey(wParam.ToInt32());
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void SyncUi()
    {
        _syncingUi = true;
        try
        {
            var lang = _state.Language;
            var comp = _state.Comp.For(lang);
            LangCombo.SelectedIndex = lang == AppLanguage.En ? 1 : 0;

            PatchInfoText.Text = $"Patch {_state.Store.Plan.Patch}, {Lang.T("Stand", "Updated", lang)} {_state.Store.Plan.Stand}";
            AccountMetaBtn.Content = Lang.T($"Konto & Meta-Agent ({_state.Provider.Short()})", $"Account & Meta Agent ({_state.Provider.Short()})", lang);

            CompTitleText.Text = comp.Name;
            CompStartText.Text = comp.Start;
            CopyCodeBtn.Content = _state.Kopiert ? Lang.T("Kopiert", "Copied", lang) : Lang.T("Team-Code kopieren", "Copy Team Code", lang);
            StartStopBtn.Content = _state.Laeuft ? Lang.T("Leiste beenden", "Stop Overlay", lang) : Lang.T("Leiste starten", "Start Overlay", lang);
            RegionBtn.Content = _state.Einrichten ? Lang.T("Fertig", "Done", lang) : Lang.T("Runden-Rahmen", "Round Frame", lang);
            BoardCalibBtn.Content = _state.BoardKalibrieren ? Lang.T("Board fertig", "Board Done", lang) : Lang.T("Board kalibrieren", "Calibrate Board", lang);
            AutoBoardBtn.Content = Lang.T("Auto-Board", "Auto Board", lang);
            CheckNowBtn.Content = _state.CoachLaedt
                ? Lang.T("Prüfe…", "Checking…", lang)
                : Lang.T("Jetzt prüfen (Ctrl+Alt+F)", "Check Now (Ctrl+Alt+F)", lang);
            CheckNowBtn.IsEnabled = _state.LiveAktiv && !_state.CoachLaedt;

            LiveCheckBox.Content = Lang.T("Live-Feedback", "Live Feedback", lang);
            LiveCheckBox.IsChecked = _state.LiveAktiv;
            AutoRoundCheckBox.Content = Lang.T("Auto bei Rundenwechsel", "Auto on round change", lang);
            AutoRoundCheckBox.IsChecked = _state.AutoBeiRunde;
            AutoRoundCheckBox.IsEnabled = _state.LiveAktiv;
            BoardHexCheckBox.Content = Lang.T("Board-Hex (Ctrl+Alt+B)", "Board Hex (Ctrl+Alt+B)", lang);
            BoardHexCheckBox.IsChecked = _state.BoardAktiv;
            LockCheckBox.Content = Lang.T("Sperren", "Lock", lang);
            LockCheckBox.IsChecked = _state.Gesperrt;
            SizeLabel.Text = Lang.T("Schrift", "Text", lang);
            ScaleSlider.Value = Math.Clamp(_state.Skala, 0.75, 1.35);
            StatusText.Text = _state.Status;
            HotkeyLegendText.Text = Lang.T(
                "Fenster an allen Kanten frei skalierbar & ziehbar · Ctrl+Alt+B Board-Hex · Ctrl+Alt+F Live-Check · Ctrl+Alt+L Sperren · Ctrl+Alt+→/← Phase · Ctrl+Alt+P Pivot · Ctrl+Alt+H ausblenden",
                "Overlay freely resizable on all edges & draggable · Ctrl+Alt+B Board Hex · Ctrl+Alt+F Live Check · Ctrl+Alt+L Lock · Ctrl+Alt+→/← Phase · Ctrl+Alt+P Pivot · Ctrl+Alt+H Hide",
                lang);

            BuildCompSidebar(lang);
            BuildMainKits(comp);
            BuildPhases(comp);
        }
        finally { _syncingUi = false; }
    }

    private void BuildCompSidebar(AppLanguage lang)
    {
        CompListPanel.Children.Clear();
        for (int i = 0; i < _state.Store.Plan.Comps.Count; i++)
        {
            int idx = i;
            var c = _state.Store.Plan.Comps[i].For(lang);
            bool selected = idx == _state.CompIndex;

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (c.Items.Count > 0)
            {
                var p = BuildPortrait(c.Items[0].Unit, 40);
                p.Margin = new Thickness(0, 0, 10, 0);
                row.Children.Add(p);
            }

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = c.Name, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(23, 32, 43)) });
            var avg = lang == AppLanguage.De ? c.Schnitt.Replace('.', ',') : c.Schnitt;
            texts.Children.Add(new TextBlock { Text = $"{c.Stil}, {Lang.T("Schnitt", "Avg", lang)} {avg}", FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(74, 85, 104)) });
            row.Children.Add(texts);

            var btn = new Button
            {
                Content = row,
                HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 0, 4),
                BorderThickness = new Thickness(0),
                Background = selected ? new SolidColorBrush(Color.FromRgb(222, 235, 255)) : System.Windows.Media.Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            btn.Click += (_, _) => _state.SelectComp(idx);
            CompListPanel.Children.Add(btn);
        }
    }

    private void BuildMainKits(Comp comp)
    {
        MainKitsPanel.Children.Clear();
        foreach (var kit in comp.Items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 28, 0) };
            var u = BuildPortrait(kit.Unit, 42);
            u.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(u);
            foreach (var it in kit.Items)
            {
                row.Children.Add(new Border
                {
                    Width = 42, Height = 42, CornerRadius = new CornerRadius(7), ClipToBounds = true,
                    Margin = new Thickness(0, 0, 5, 0), ToolTip = it.Name,
                    Child = new Image { Source = _state.ScreenService.LoadWebpImage(_state.Store.ImagePath(it.Bild)), Width = 42, Height = 42, Stretch = Stretch.UniformToFill }
                });
            }
            MainKitsPanel.Children.Add(row);
        }
    }

    private void BuildPhases(Comp comp)
    {
        PhasesPanel.Children.Clear();
        foreach (var p in comp.Phasen)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var badge = new Border
            {
                Width = 58, Height = 40, CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DataStore.ActionColor(p.Aktion)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = p.Ab, Foreground = System.Windows.Media.Brushes.White, FontSize = 18, FontWeight = FontWeights.Bold, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);

            var right = new StackPanel { Orientation = Orientation.Vertical };
            right.Children.Add(new TextBlock { Text = p.Ziel, FontSize = 14.5, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            var unitsRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var u in p.Board)
            {
                var portrait = BuildPortrait(u, 34);
                portrait.Margin = new Thickness(0, 0, 5, 0);
                unitsRow.Children.Add(portrait);
            }
            right.Children.Add(unitsRow);
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            PhasesPanel.Children.Add(grid);
        }

        PhasesPanel.Children.Add(new TextBlock { Text = "Pivot", FontSize = 16.5, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 4) });
        PhasesPanel.Children.Add(new TextBlock { Text = comp.Pivot, FontSize = 14.5, TextWrapping = TextWrapping.Wrap });
    }

    private Border BuildPortrait(UnitInfo u, double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(7),
        BorderBrush = new SolidColorBrush(DataStore.CostColor(u.Kosten)), BorderThickness = new Thickness(2.5),
        ClipToBounds = true, ToolTip = u.Name,
        Child = new Image { Source = _state.ScreenService.LoadWebpImage(_state.Store.ImagePath(u.Bild)), Width = size, Height = size, Stretch = Stretch.UniformToFill }
    };

    private void CopyCodeBtn_Click(object sender, RoutedEventArgs e) => _state.CopyTeamCode();
    private void StartStopBtn_Click(object sender, RoutedEventArgs e) { if (_state.Laeuft) _state.Stop(); else _state.Start(); }
    private void CheckNowBtn_Click(object sender, RoutedEventArgs e) => _state.TriggerLiveAnalysis(Lang.T("Manuell", "Manual", _state.Language));
    private void RegionBtn_Click(object sender, RoutedEventArgs e) => _state.ToggleRegionSetup();
    private void BoardCalibBtn_Click(object sender, RoutedEventArgs e) => _state.ToggleBoardCalibration();
    private void AutoBoardBtn_Click(object sender, RoutedEventArgs e) => _state.DetectBoardViaVision();
    private void AccountMetaBtn_Click(object sender, RoutedEventArgs e) { new AccountMetaWindow(_state) { Owner = this }.ShowDialog(); }
    private void LiveCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.LiveAktiv = LiveCheckBox.IsChecked == true; }
    private void AutoRoundCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.AutoBeiRunde = AutoRoundCheckBox.IsChecked == true; }
    private void BoardHexCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.BoardAktiv = BoardHexCheckBox.IsChecked == true; }
    private void LockCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.Gesperrt = LockCheckBox.IsChecked == true; }
    private void LangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_syncingUi) _state.Language = LangCombo.SelectedIndex == 1 ? AppLanguage.En : AppLanguage.De; }
    private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_syncingUi) _state.Skala = ScaleSlider.Value; }
}
