using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.VisualBasic.FileIO;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Orientation = System.Windows.Controls.Orientation;

namespace TFTPlaner;

public partial class MainWindow : Window
{
    private readonly AppState _state;
    private bool _syncingUi = true;
    private bool _neustart, _sitzungEndet;
    private HwndSource? _hwndSource;
    private readonly int[] _hotkeyIds = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    private readonly PartienView _partien;
    private readonly AnalyseSeite _analyse;
    private readonly ChancenView _chancen;

    public MainWindow() : this(LoadState()) { }

    private static AppState LoadState()
    {
        var data = Path.GetDirectoryName(AppSettings.SettingsPath)!;
        var partien = new PartienSpeicher(data, path => FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin));
        return new AppState(new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources")), new ScreenService(), AppSettings.Load(), System.Windows.Threading.Dispatcher.CurrentDispatcher, partien);
    }

    public MainWindow(AppState state)
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);

        _state = state;
        _partien = new PartienView(state);
        PartienHost.Content = _partien;
        _analyse = new AnalyseSeite(state);
        AnalyseHost.Content = _analyse;
        _chancen = new ChancenView(state);
        ChancenHost.Content = _chancen;
        _state.PropertyChanged += (_, e) => SyncUi(e.PropertyName);

        SourceInitialized += MainWindow_SourceInitialized;
        Closing += (_, _) =>
        {
            UnregisterHotkeys();
            _state.Shutdown();
            if (!_sitzungEndet) _state.UpdateBeimBeenden(_neustart);
        };
        if (System.Windows.Application.Current is { } app) app.SessionEnding += (_, _) => _sitzungEndet = true;

        SyncUi();
        _ = _state.BewacheAnalysenAsync();
        _ = _state.LadeGegnerLeserAsync();
        _ = _state.BewacheUpdatesAsync();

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
            NativeWin32.VK_B,
            NativeWin32.VK_A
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

    private void SyncUpdate()
    {
        var lang = _state.Language;
        var u = _state.Update;
        AutoUpdateText.Text = Lang.T("Automatisch aktualisieren", "Update automatically", lang);
        AutoUpdateCheckBox.IsChecked = _state.AutoUpdate;
        UpdateText.Text = u.Phase switch
        {
            UpdatePhase.Sucht => Lang.T("Suche nach Updates", "Checking for updates", lang),
            UpdatePhase.Aktuell => Lang.T("Die App ist aktuell", "The app is up to date", lang),
            UpdatePhase.Laedt => Lang.T($"Patch {u.PatchText} wird geladen: {u.Prozent} %", $"Downloading patch {u.PatchText}: {u.Prozent}%", lang),
            UpdatePhase.Fehler => u.Fehler?.Text(lang) ?? "",
            _ => u.Moeglich || u.Eigenbau ? "" : Lang.T("Diese Kopie kann sich nicht selbst aktualisieren. Lade die ZIP-Datei von GitHub.", "This copy cannot update itself. Download the ZIP file from GitHub.", lang)
        };
        UpdateText.Visibility = UpdateText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateBtn.Visibility = u.Moeglich && !u.Beschaeftigt ? Visibility.Visible : Visibility.Collapsed;
        UpdateBtn.IsEnabled = !u.Bereit || !_state.Partien.Laeuft;
        UpdateBtn.Content = u.Bereit ? Lang.T($"Patch {u.PatchText} installieren", $"Install patch {u.PatchText}", lang)
            : u.Phase == UpdatePhase.Fehler ? Lang.T("Erneut versuchen", "Try again", lang)
            : u.Phase == UpdatePhase.Aktuell ? Lang.T("Erneut suchen", "Check again", lang)
            : Lang.T("Nach Updates suchen", "Check for updates", lang);
        UpdateBtn.Style = u.Bereit && TryFindResource("Haupt") is Style haupt ? haupt : null;
        if (UpdateBtn.Style is null) UpdateBtn.ClearValue(StyleProperty);
    }

    private void AutoUpdateCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.AutoUpdate = AutoUpdateCheckBox.IsChecked == true; }

    private void UpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_state.Update.Bereit) { _ = _state.Update.SucheAsync(); return; }
        _neustart = true;
        Close();
    }

    private void SyncUi(string? changed = null)
    {
        if (changed is null or nameof(AppState.Update) or nameof(AppState.Laeuft) or nameof(AppState.Partien) or nameof(AppState.Language)) SyncUpdate();
        if (changed is nameof(AppState.Update)) return;
        if (changed is nameof(AppState.Gewinnchance))
        {
            if (_state.Seite == Seite.Chancen) _chancen.Render();
            return;
        }
        if (changed is nameof(AppState.Analysen) or nameof(AppState.Film))
        {
            if (_state.Seite == Seite.Analyse) _analyse.Render();
            else if (_state.Seite == Seite.Partien) _partien.Render();
            return;
        }
        if (changed is null or nameof(AppState.Partien) or nameof(AppState.Seite) or nameof(AppState.Language) or nameof(AppState.Comp) or nameof(AppState.Gewinnchancen)) SyncSeiten();
        _syncingUi = true;
        try
        {
            var lang = _state.Language;
            var comp = _state.Comp.For(lang);
            LangCombo.SelectedIndex = lang == AppLanguage.En ? 1 : 0;

            PatchInfoText.Text = $"TFT {_state.Store.Plan.Patch}, {Lang.T("Stand", "updated", lang)} {_state.Store.Plan.Stand}{(_state.Store.Plan.Quelle is { } q ? $" · {q}" : "")} · App {typeof(AppState).Assembly.GetName().Version?.ToString(3)}";
            CompSucheText.Text = Lang.T("Am Start passende Comp suchen", "Find the best comp early", lang);
            CompSucheCheckBox.IsChecked = _state.CompSuche;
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
                : Lang.T("Jetzt prüfen", "Check Now", lang);
            CheckNowBtn.IsEnabled = _state.LiveAktiv && !_state.CoachLaedt;

            LiveCheckBox.Content = Lang.T("Live-Feedback", "Live Feedback", lang);
            LiveCheckBox.IsChecked = _state.LiveAktiv;
            AutoRoundCheckBox.Content = Lang.T("Auto bei Rundenwechsel", "Auto on round change", lang);
            AutoRoundCheckBox.IsChecked = _state.AutoBeiRunde;
            AutoRoundCheckBox.IsEnabled = _state.LiveAktiv;
            BoardHexCheckBox.Content = Lang.T("Board-Hex", "Board Hex", lang);
            BoardHexCheckBox.IsChecked = _state.BoardAktiv;
            LockCheckBox.Content = Lang.T("Sperren", "Lock", lang);
            LockCheckBox.IsChecked = _state.Gesperrt;
            StellungCheckBox.Content = StellungTexte.Schalter(lang);
            StellungCheckBox.IsChecked = _state.StellungAktiv;
            StellungCheckBox.IsEnabled = _state.LiveAktiv;
            StellungHinweisText.Text = StellungTexte.SchalterHinweis(lang);
            MerkenCheckBox.Content = StellungTexte.Merken(lang);
            MerkenCheckBox.IsChecked = _state.GegnerMerken;
            MerkenCheckBox.IsEnabled = _state.LiveAktiv;
            MerkenHinweisText.Text = StellungTexte.MerkenHinweis(lang);
            ChancenCheckBox.Content = PrognoseTexte.Schalter(lang);
            ChancenCheckBox.IsChecked = _state.Gewinnchancen;
            ChancenCheckBox.IsEnabled = _state.LiveAktiv;
            ChancenHinweisText.Text = PrognoseTexte.Hinweis(lang);
            SizeLabel.Text = Lang.T("Schriftgröße im Overlay", "Overlay text size", lang);
            ScaleSlider.Value = _state.Skala;
            ScaleText.Text = $"{Math.Round(_state.Skala * 100)} %";
            OpacityLabel.Text = Lang.T("Hintergrund", "Background", lang);
            OpacitySlider.ToolTip = Lang.T("Links durchsichtig, rechts deckend", "Left is see-through, right is solid", lang);
            OpacitySlider.Value = _state.Deckkraft;
            StatusText.Text = _state.Status;
            HotkeyLegendText.Text = Lang.T(
                "Fenster ziehen zum Verschieben, Seitenkante für die Breite · Ctrl+Alt+B Board-Hex · Ctrl+Alt+F Live-Check · Ctrl+Alt+L Sperren · Ctrl+Alt+→/← Phase · Ctrl+Alt+P Pivot · Ctrl+Alt+A Augment ändern · Ctrl+Alt+H ausblenden",
                "Drag a window to move it, a side edge to set its width · Ctrl+Alt+B Board Hex · Ctrl+Alt+F Live Check · Ctrl+Alt+L Lock · Ctrl+Alt+→/← Phase · Ctrl+Alt+P Pivot · Ctrl+Alt+A Change augment · Ctrl+Alt+H Hide",
                lang);

            RankLabel.Text = Lang.T("Rang", "Rank", lang);
            RankCombo.ItemsSource = Enum.GetValues<Rang>().Select(r => r.Title(lang)).ToList();
            RankCombo.SelectedIndex = (int)_state.Rang;
            CoachStilList.SelectedIndex = (int)_state.CoachStil;
            for (int i = 0; i < CoachStilList.Items.Count; i++) ((ListBoxItem)CoachStilList.Items[i]).ToolTip = ((CoachStil)i).Hinweis(lang);
            PivotText.Inlines.Clear();
            PivotText.Inlines.Add(new System.Windows.Documents.Run("Pivot: ") { FontWeight = FontWeights.Bold });
            PivotText.Inlines.Add(new System.Windows.Documents.Run(comp.Pivot));

            BuildCompSidebar(lang);
            BuildMainKits(comp);
            BuildPhases(comp, lang);
        }
        finally { _syncingUi = false; }
    }

    private (Plan Plan, Rang Rang, AppLanguage Lang, int Comp, string Suche, string Feste)? _listenStand;

    private void CompSuchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        CompSuchHinweis.Visibility = CompSuchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        BuildCompSidebar(_state.Language);
    }

    private void BuildCompSidebar(AppLanguage lang)
    {
        bool engine = _state.MitEngine;
        CompSuchFeld.Visibility = engine ? Visibility.Visible : Visibility.Collapsed;
        CompSuchHinweis.Text = Lang.T("Comp suchen", "Search comps", lang);
        var plan = _state.Store.Plan;
        (Plan, Rang, AppLanguage, int, string, string)? stand = engine ? (plan, _state.Rang, lang, _state.CompIndex, CompSuchBox.Text, string.Join(",", _state.Settings.FesteComps)) : null;
        if (stand is not null && stand == _listenStand) return;
        _listenStand = stand;
        CompListPanel.Children.Clear();
        foreach (int idx in engine ? CompListe.Engine(plan, _state.Store.Strategie, _state.Rang, CompSuchBox.Text) : plan.OrderFor(_state.Rang))
        {
            var c = _state.Store.Plan.Comps[idx].For(lang);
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
            var avg = c.AverageFor(_state.Rang);
            if (lang == AppLanguage.De) avg = avg.Replace('.', ',');
            var stufe = engine && CompListe.Stufe(c, _state.Store.Strategie) is { } st ? $"{Lang.T("Stufe", "Tier", lang)} {st}, " : "";
            texts.Children.Add(new TextBlock { Text = avg.Length > 0 ? $"{stufe}{c.Stil}, {Lang.T("Schnitt", "Avg", lang)} {avg}" : $"{stufe}{c.Stil}", FontSize = 12.5, Foreground = new SolidColorBrush(Color.FromRgb(74, 85, 104)) });
            row.Children.Add(texts);

            var btn = Kachel.Knopf(row, selected ? Kachel.Gewaehlt : null, 10, () => _state.SelectComp(idx));
            btn.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left;
            btn.Padding = new Thickness(8);
            var zeile = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            if (c.Quelle is not null && !engine)
            {
                bool fest = _state.IstFest(c);
                var zeichen = new TextBlock { Text = fest ? "\uE841" : "\uE718", FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Foreground = fest ? Kachel.Blau : Kachel.Leise };
                var pin = Kachel.Knopf(zeichen, null, 8, () => _state.SchalteFest(c));
                pin.Padding = new Thickness(7);
                pin.ToolTip = fest ? Lang.T("Angeheftet: bleibt bei jedem Meta-Check", "Pinned: stays after every meta check", lang) : Lang.T("Anheften: beim Meta-Check behalten", "Pin: keep after a meta check", lang);
                DockPanel.SetDock(pin, Dock.Right);
                zeile.Children.Add(pin);
            }
            zeile.Children.Add(btn);
            CompListPanel.Children.Add(zeile);
        }
    }

    private void BuildMainKits(Comp comp)
    {
        MainKitsPanel.Children.Clear();
        foreach (var kit in comp.Items) MainKitsPanel.Children.Add(Kachel.Kit(_state, kit.Unit, kit.Items, 38, 24));

        ItemPlanPanel.Children.Clear();
        AlternativesPanel.Children.Clear();
        if (comp.ItemPlan is not { } plan) return;
        var lang = _state.Language;
        AddItems(Lang.T("Reihenfolge", "Build order", lang), plan.Reihenfolge, "→");
        if (plan.Komponenten.Count > 0) AddItems(Lang.T("Karussell", "Carousel", lang), plan.Komponenten, null);
        if (plan.Alternativen.Count == 0) return;
        AlternativesPanel.Children.Add(Label(Lang.T("Alternativen", "Alternatives", lang)));
        foreach (var alt in plan.Alternativen) AlternativesPanel.Children.Add(Kachel.Kit(_state, alt.Unit, alt.Items, 24, 14));
    }

    private static TextBlock Label(string text)
    {
        var t = Kachel.Text(text, 13, FontWeights.SemiBold);
        t.Margin = new Thickness(0, 0, 10, 0);
        return t;
    }

    private void AddItems(string title, IReadOnlyList<ItemInfo> items, string? arrow)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 26, 6) };
        row.Children.Add(Label(title));
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0 && arrow is not null)
            {
                var a = Kachel.Text(arrow, 12, farbe: Kachel.Leise);
                a.Margin = new Thickness(0, 0, 4, 0);
                row.Children.Add(a);
            }
            row.Children.Add(Kachel.Item(_state, items[i], 26));
        }
        ItemPlanPanel.Children.Add(row);
    }

    private void SyncSeiten()
    {
        bool partien = _state.Seite == Seite.Partien, analyse = _state.Seite == Seite.Analyse, chancen = _state.Seite == Seite.Chancen;
        CompsSeite.Visibility = _state.Seite == Seite.Comps ? Visibility.Visible : Visibility.Collapsed;
        PartienHost.Visibility = partien ? Visibility.Visible : Visibility.Collapsed;
        AnalyseHost.Visibility = analyse ? Visibility.Visible : Visibility.Collapsed;
        ChancenHost.Visibility = chancen ? Visibility.Visible : Visibility.Collapsed;
        if (chancen) _chancen.Render();
        if (partien) _partien.Render();
        if (analyse) _analyse.Render();

        TaschenPanel.Children.Clear();
        foreach (var seite in Enum.GetValues<Seite>().Where(s => s != Seite.Chancen || _state.Gewinnchancen))
        {
            bool gewaehlt = _state.Seite == seite;
            var fach = new Grid { Width = 60, Height = 56 };
            var kachel = new Border
            {
                Width = 52, Height = 52, CornerRadius = new CornerRadius(9), Background = System.Windows.Media.Brushes.White, Padding = new Thickness(3),
                BorderBrush = gewaehlt ? Kachel.Blau : Kachel.Fest(194, 194, 194), BorderThickness = new Thickness(gewaehlt ? 3 : 1.5)
            };
            if (seite == Seite.Comps)
                kachel.Child = new Border { CornerRadius = new CornerRadius(5), Background = _state.Comp.Items.FirstOrDefault() is { } k ? Kachel.Bild(_state, k.Unit.Bild) : null };
            else if (seite == Seite.Chancen)
                kachel.Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M2,2 V22 H22 M5,17 L10,12 L14,15 L21,6"),
                    Stroke = Kachel.Blau, StrokeThickness = 2.6, Stretch = Stretch.Uniform, Margin = new Thickness(8),
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
                };
            else if (seite == Seite.Analyse)
                kachel.Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M12,4 A8,8 0 1 1 11.99,4 Z M12,9 A3,3 0 1 1 11.99,9 Z M12,0 V6 M12,18 V24 M0,12 H6 M18,12 H24"),
                    Stroke = Kachel.Blau, StrokeThickness = 2.6, Stretch = Stretch.Uniform, Margin = new Thickness(8)
                };
            else
                kachel.Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M6,2 H18 V4 H22 V7 C22,10 20,12 17,12 C16,14 15,15 13,15 V18 H17 V21 H7 V18 H11 V15 C9,15 8,14 7,12 C4,12 2,10 2,7 V4 H6 Z M4,6 V7 C4,8.5 5,9.6 6.3,9.9 C6.1,9 6,8 6,6 Z M20,6 H18 C18,8 17.9,9 17.7,9.9 C19,9.6 20,8.5 20,7 Z"),
                    Fill = Kachel.Fest(194, 135, 20), Stretch = Stretch.Uniform, Margin = new Thickness(8)
                };
            fach.Children.Add(kachel);
            if (seite == Seite.Partien && _state.Partien.Partien.Count > 0)
                fach.Children.Add(new Border
                {
                    Background = Kachel.Tinte, CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 0, 5, 1),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                    Child = Kachel.Text($"{_state.Partien.Partien.Count}", 11, FontWeights.Bold, System.Windows.Media.Brushes.White)
                });
            var titel = Kachel.Text(seite switch { Seite.Comps => "Comps", Seite.Partien => Lang.T("Verlauf", "History", _state.Language), Seite.Chancen => PrognoseTexte.Reiter(_state.Language), _ => Lang.T("Analyse", "Reviews", _state.Language) }, 11, gewaehlt ? FontWeights.Bold : FontWeights.Medium, gewaehlt ? Kachel.Tinte : Kachel.Leise);
            titel.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            titel.Margin = new Thickness(0, 3, 0, 0);
            var knopf = Kachel.Knopf(new StackPanel { Children = { fach, titel } }, null, 9, () => _state.Seite = seite);
            knopf.Margin = new Thickness(0, 0, 0, 14);
            System.Windows.Automation.AutomationProperties.SetName(knopf, titel.Text);
            TaschenPanel.Children.Add(knopf);
        }
    }

    private void BuildPhases(Comp comp, AppLanguage lang)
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
            if (p.Halter is { Count: > 0 } halter)
            {
                var kits = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                foreach (var h in halter) kits.Children.Add(Kachel.Kit(_state, h.Unit, h.Items, 24, 14));
                right.Children.Add(kits);
            }
            if (p.ItemText is { } hint)
                right.Children.Add(new TextBlock { Text = hint.Text(lang), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            PhasesPanel.Children.Add(grid);
        }
    }

    private Border BuildPortrait(UnitInfo u, double size) => Kachel.Portraet(_state, u, size);

    private void CopyCodeBtn_Click(object sender, RoutedEventArgs e) => _state.CopyTeamCode();
    private void StartStopBtn_Click(object sender, RoutedEventArgs e) { if (_state.Laeuft) _state.Stop(); else _state.Start(); }
    private void CheckNowBtn_Click(object sender, RoutedEventArgs e) => _state.TriggerLiveAnalysis(Lang.T("Manuell", "Manual", _state.Language));
    private void RegionBtn_Click(object sender, RoutedEventArgs e) => _state.ToggleRegionSetup();
    private void BoardCalibBtn_Click(object sender, RoutedEventArgs e) => _state.ToggleBoardCalibration();
    private void AutoBoardBtn_Click(object sender, RoutedEventArgs e) => _state.DetectBoardViaVision();
    private void AccountMetaBtn_Click(object sender, RoutedEventArgs e) { new AccountMetaWindow(_state) { Owner = this }.ShowDialog(); }
    private void CompSucheCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.CompSuche = CompSucheCheckBox.IsChecked == true; }
    private void StellungCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.StellungAktiv = StellungCheckBox.IsChecked == true; }
    private void MerkenCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.GegnerMerken = MerkenCheckBox.IsChecked == true; }
    private void ChancenCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.Gewinnchancen = ChancenCheckBox.IsChecked == true; }
    private void LiveCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.LiveAktiv = LiveCheckBox.IsChecked == true; }
    private void AutoRoundCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.AutoBeiRunde = AutoRoundCheckBox.IsChecked == true; }
    private void BoardHexCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.BoardAktiv = BoardHexCheckBox.IsChecked == true; }
    private void LockCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.Gesperrt = LockCheckBox.IsChecked == true; }
    private void CoachStilList_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_syncingUi && CoachStilList.SelectedIndex >= 0) _state.CoachStil = (CoachStil)CoachStilList.SelectedIndex; }
    private void RankCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_syncingUi && RankCombo.SelectedIndex >= 0) _state.Rang = (Rang)RankCombo.SelectedIndex; }
    private void LangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_syncingUi) _state.Language = LangCombo.SelectedIndex == 1 ? AppLanguage.En : AppLanguage.De; }
    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_syncingUi) _state.Deckkraft = OpacitySlider.Value; }
    private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_syncingUi) _state.Skala = ScaleSlider.Value; }
}
