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
    private const int AltAb = 100;
    private static readonly uint[] Tasten =
    [
        NativeWin32.VK_RIGHT, NativeWin32.VK_LEFT, NativeWin32.VK_UP, NativeWin32.VK_DOWN, NativeWin32.VK_H,
        NativeWin32.VK_P, NativeWin32.VK_F, NativeWin32.VK_L, NativeWin32.VK_B, NativeWin32.VK_A
    ];
    private NativeWin32.WinEventProc? _vordergrund;
    private IntPtr _vordergrundHook;
    private bool _altAktiv;

    private readonly PartienView _partien;
    private readonly AnalyseSeite _analyse;
    private readonly ChancenView _chancen;
    private readonly CompsSeite _comps;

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
        _comps = new CompsSeite(state);
        CompsHost.Content = _comps;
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
        _ = _state.BewacheVersandAsync();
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

        Registriere(0, NativeWin32.MOD_CONTROL | NativeWin32.MOD_ALT);
        _vordergrund = (_, _, _, _, _, _, _) => AltTasten();
        _vordergrundHook = NativeWin32.SetWinEventHook(NativeWin32.EVENT_SYSTEM_FOREGROUND, NativeWin32.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _vordergrund, 0, 0, 0);
        AltTasten();
    }

    private void Registriere(int ab, uint mods)
    {
        for (int i = 0; i < Tasten.Length; i++) NativeWin32.RegisterHotKey(_hwndSource!.Handle, ab + i + 1, mods | NativeWin32.MOD_NOREPEAT, Tasten[i]);
    }

    private void Entferne(int ab)
    {
        for (int i = 0; i < Tasten.Length; i++) NativeWin32.UnregisterHotKey(_hwndSource!.Handle, ab + i + 1);
    }

    private void AltTasten()
    {
        bool soll = _hwndSource is { IsDisposed: false } && GameWindow.VorneIstSpielOderApp(_state.Spielfenster);
        if (soll == _altAktiv) return;
        _altAktiv = soll;
        if (soll) Registriere(AltAb, NativeWin32.MOD_ALT);
        else if (_hwndSource is { IsDisposed: false }) Entferne(AltAb);
    }

    private void UnregisterHotkeys()
    {
        if (_hwndSource is null) return;
        if (_vordergrundHook != IntPtr.Zero) NativeWin32.UnhookWinEvent(_vordergrundHook);
        _vordergrundHook = IntPtr.Zero;
        Entferne(0);
        if (_altAktiv) Entferne(AltAb);
        _altAktiv = false;
        _hwndSource.RemoveHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeWin32.WM_HOTKEY)
        {
            _state.HandleHotkey(wParam.ToInt32() % AltAb);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void SyncTeilen()
    {
        var lang = _state.Language;
        TeilenFrage.Visibility = _state.TeilenFragen ? Visibility.Visible : Visibility.Collapsed;
        TeilenFrageTitel.Text = TeilenTexte.Frage(lang);
        TeilenFrageText.Text = TeilenTexte.Erklaerung(lang);
        TeilenMehr.Inlines.Clear();
        TeilenMehr.Inlines.Add(TeilenTexte.Mehr(lang));
        TeilenJaBtn.Content = TeilenTexte.Ja(lang);
        TeilenNeinBtn.Content = TeilenTexte.Nein(lang);
        TeilenPanel.Visibility = _state.TeilenMoeglich ? Visibility.Visible : Visibility.Collapsed;
        TeilenTitel.Text = TeilenTexte.Titel(lang);
        TeilenCheckBox.Content = TeilenTexte.Schalter(lang);
        TeilenCheckBox.IsChecked = _state.Teilen;
        TeilenText.Text = TeilenTexte.Erklaerung(lang);
        TeilenZeigenBtn.Content = TeilenTexte.Zeigen(lang);
        TeilenLoeschenBtn.Content = TeilenTexte.Loeschen(lang);
        TeilenLoeschenBtn.IsEnabled = _state.Settings.Installation is not null && !_state.LoeschtDaten;
        TeilenMeldung.Text = _state.TeilenMeldung ?? "";
        TeilenMeldung.Visibility = TeilenMeldung.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void TeilenCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.Teilen = TeilenCheckBox.IsChecked == true; }
    private void TeilenJaBtn_Click(object sender, RoutedEventArgs e) => _state.Teilen = true;
    private void TeilenNeinBtn_Click(object sender, RoutedEventArgs e) => _state.Teilen = false;
    private void TeilenMehr_Click(object sender, RoutedEventArgs e) => Oeffne(TeilenTexte.Seite);
    private async void TeilenLoeschenBtn_Click(object sender, RoutedEventArgs e) => await _state.LoescheGesendetesAsync();
    private async void TeilenZeigenBtn_Click(object sender, RoutedEventArgs e) { if (await _state.ZeigeSpieldatenAsync() is { } ordner) Oeffne(ordner); }

    private static void Oeffne(string ziel)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ziel) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private void SyncUpdate()
    {
        var lang = _state.Language;
        var u = _state.Update;
        AutoUpdateCheckBox.Content = Lang.T("Automatisch aktualisieren", "Update automatically", lang);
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
        UpdateSchnellBtn.Content = Lang.T($"Patch {u.PatchText} installieren", $"Install patch {u.PatchText}", lang);
        UpdateSchnellBtn.Visibility = u.Bereit && u.Moeglich ? Visibility.Visible : Visibility.Collapsed;
        UpdateSchnellBtn.IsEnabled = UpdateBtn.IsEnabled;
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
            if (changed is null or nameof(AppState.CurrentPhase) or nameof(AppState.Laeuft)) _comps.FolgePartie();
            if (_state.Seite == Seite.Comps) _comps.Render();
            CoachStilList.SelectedIndex = (int)_state.CoachStil;
            for (int i = 0; i < CoachStilList.Items.Count; i++) ((ListBoxItem)CoachStilList.Items[i]).ToolTip = ((CoachStil)i).Hinweis(lang);
            StatusText.Text = _state.Status;
            StatusText.ToolTip = _state.Status;
            BuildCompSidebar(lang);
            if (_state.Seite == Seite.Einstellungen) SyncEinstellungen(lang);
            SyncTeilen();
        }
        finally { _syncingUi = false; }
    }

    private void SyncEinstellungen(AppLanguage lang)
    {
        EinstellungenTitel.Text = Lang.T("Einstellungen", "Settings", lang);
        SpielTitel.Text = Lang.T("Du und dein Rang", "You and your rank", lang);
        CoachTitel.Text = "Coach";
        OverlayTitel.Text = "Overlay";
        TastenTitel.Text = Lang.T("Tastenkürzel", "Shortcuts", lang);
        AppTitel.Text = "App";
        SpracheLabel.Text = Lang.T("Sprache", "Language", lang);
        LangCombo.SelectedIndex = lang == AppLanguage.En ? 1 : 0;
        RankLabel.Text = Lang.T("Rang", "Rank", lang);
        RankCombo.ItemsSource = Enum.GetValues<Rang>().Select(r => r.Title(lang)).ToList();
        RankCombo.SelectedIndex = (int)_state.Rang;
        CompSucheCheckBox.Content = Lang.T("Am Start passende Comp suchen", "Find the best comp early", lang);
        CompSucheCheckBox.IsChecked = _state.CompSuche;

        LiveCheckBox.Content = Lang.T("Live-Feedback", "Live feedback", lang);
        LiveCheckBox.IsChecked = _state.LiveAktiv;
        AutoRoundCheckBox.Content = Lang.T("Bei jeder neuen Runde prüfen", "Check on every new round", lang);
        AutoRoundCheckBox.IsChecked = _state.AutoBeiRunde;
        AutoRoundCheckBox.IsEnabled = _state.LiveAktiv;
        BoardHexCheckBox.Content = _state.MitEngine ? Lang.T("Züge im Spiel markieren", "Mark moves in the game", lang) : Lang.T("Felder auf dem Brett markieren", "Mark hexes on the board", lang);
        BoardHexCheckBox.IsChecked = _state.Brettmarken;
        TafelCheckBox.Content = StellungTexte.Tafel(lang);
        TafelCheckBox.ToolTip = StellungTexte.TafelHinweis(lang);
        TafelCheckBox.IsChecked = _state.TafelAktiv;
        TafelCheckBox.IsEnabled = _state.LiveAktiv && _state.MitEngine;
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

        SizeLabel.Text = Lang.T("Schriftgröße", "Text size", lang);
        ScaleSlider.Value = _state.Skala;
        ScaleText.Text = $"{Math.Round(_state.Skala * 100)} %";
        OpacityLabel.Text = Lang.T("Hintergrund", "Background", lang);
        OpacitySlider.ToolTip = Lang.T("Links durchsichtig, rechts deckend", "Left is see-through, right is solid", lang);
        OpacitySlider.Value = _state.Deckkraft;
        RegionBtn.Content = _state.Einrichten ? Lang.T("Fertig", "Done", lang) : Lang.T("Runden-Rahmen", "Round Frame", lang);
        BoardCalibBtn.Content = _state.BoardKalibrieren ? Lang.T("Brett fertig", "Board Done", lang) : Lang.T("Brett kalibrieren", "Calibrate Board", lang);
        AutoBoardBtn.Content = Lang.T("Brett suchen", "Auto Board", lang);
        AutoBoardBtn.ToolTip = Lang.T("Findet das Brett im laufenden Spiel", "Finds the board in a running match", lang);
        LockCheckBox.Content = Lang.T("Fenster sperren", "Lock windows", lang);
        LockCheckBox.IsChecked = _state.Gesperrt;

        FensterHinweisText.Text = Lang.T("Overlay-Fenster ziehst du an der Fläche, die Breite änderst du an der Seitenkante.", "Drag an overlay window to move it, drag a side edge to set its width.", lang);
        TastenPanel.Children.Clear();
        foreach (var (taste, was) in new[]
                 {
                     ("F", Lang.T("Jetzt prüfen", "Check now", lang)), ("H", Lang.T("Overlay ausblenden", "Hide overlay", lang)), ("B", Lang.T("Brettfelder", "Board hexes", lang)),
                     ("L", Lang.T("Fenster sperren", "Lock windows", lang)), ("P", "Pivot"), ("A", Lang.T("Augment ändern", "Change augment", lang)), ("→  ←", Lang.T("Runde wechseln", "Change round", lang))
                 })
            TastenPanel.Children.Add(Taste("Alt ", taste, was));

        PatchInfoText.Text = $"TFT {_state.Store.Plan.Patch}, {Lang.T("Stand", "updated", lang)} {_state.Store.Plan.Stand}{(_state.Store.Plan.Quelle is { } q ? $" · {q}" : "")} · App {typeof(AppState).Assembly.GetName().Version?.ToString(3)}";
        AccountMetaBtn.Content = Lang.T($"Konto & Meta-Agent ({_state.Provider.Short()})", $"Account & Meta Agent ({_state.Provider.Short()})", lang);
    }

    private static StackPanel Taste(string griff, string taste, string was)
    {
        var name = taste.Contains('→') ? new TextBlock { Text = taste, FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontWeight = FontWeights.Bold } : ZugStil.Wort(taste, 15, ZugFarben.Tinte);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Width = 272, Margin = new Thickness(0, 0, 0, 9),
            Children =
            {
                new Border { Background = ZugFarben.Grau, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 10, 0), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { ZugStil.Wort(griff, 15, Kachel.Leise, FontWeights.SemiBold), name } } },
                ZugStil.Wort(was, 15, ZugFarben.Tinte, FontWeights.Medium)
            }
        };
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
        var stand = (plan, _state.Rang, lang, _state.CompIndex, engine ? CompSuchBox.Text : "\n", string.Join(",", _state.Settings.FesteComps));
        if (stand == _listenStand) return;
        _listenStand = stand;
        CompListPanel.Children.Clear();
        foreach (int idx in engine ? CompListe.Engine(plan, _state.Store.Strategie, _state.Rang, CompSuchBox.Text) : plan.OrderFor(_state.Rang))
            CompListPanel.Children.Add(CompKarte(idx, engine, lang));
    }

    private FrameworkElement CompKarte(int idx, bool engine, AppLanguage lang)
    {
        var c = _state.Store.Plan.Comps[idx].For(lang);
        var karte = new Grid { Height = 74 };
        var bild = new Border { CornerRadius = new CornerRadius(11), Background = ZugFarben.Tinte };
        if (c.Items.FirstOrDefault()?.Unit is { } carry) Kunst.Setze(bild, _state.Store, carry.Bild, 384, new Rect(0, .16, 1, .28));
        karte.Children.Add(bild);
        karte.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(11),
            Background = new LinearGradientBrush(Color.FromArgb(20, 20, 9, 60), Color.FromArgb(238, 20, 9, 60), 90)
        });
        var fuss = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, 8) };
        if (_comps.Schnitt(c, lang) is { Length: > 0 } schnitt)
        {
            var zahl = ZugStil.Wort(schnitt, 17, System.Windows.Media.Brushes.White);
            zahl.VerticalAlignment = VerticalAlignment.Bottom;
            zahl.Margin = new Thickness(8, 0, 0, 0);
            zahl.ToolTip = Lang.T("Platz im Schnitt", "Average place", lang);
            DockPanel.SetDock(zahl, Dock.Right);
            fuss.Children.Add(zahl);
        }
        var name = ZugStil.Wort(c.Name, 16, System.Windows.Media.Brushes.White);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var stufe = engine && CompListe.Stufe(c, _state.Store.Strategie) is { } st ? $"{Lang.T("Stufe", "Tier", lang)} {st}, " : "";
        fuss.Children.Add(new StackPanel { Children = { name, ZugStil.Wort(stufe + c.Stil, 13.5, System.Windows.Media.Brushes.White, FontWeights.Medium) } });
        karte.Children.Add(fuss);
        var knopf = Kachel.Knopf(new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(3), BorderBrush = idx == _state.CompIndex ? ZugFarben.Gelb : System.Windows.Media.Brushes.Transparent, Child = karte }, null, 14, () =>
        {
            _state.SelectComp(idx);
            _state.Seite = Seite.Comps;
        });
        knopf.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch;
        knopf.ToolTip = c.Name;
        System.Windows.Automation.AutomationProperties.SetName(knopf, c.Name);
        var feld = new Grid { Margin = new Thickness(0, 0, 0, 3), Children = { knopf } };
        if (c.Quelle is null || engine) return feld;
        bool fest = _state.IstFest(c);
        var pin = Kachel.Knopf(ZugStil.Zeichen(ZugSymbole.Nadel, 15, fest ? ZugFarben.Gelb : System.Windows.Media.Brushes.White), ZugFarben.Durchsichtig(ZugFarben.Tinte, .72), 7, () => _state.SchalteFest(c));
        pin.Width = pin.Height = 26;
        pin.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        pin.VerticalAlignment = VerticalAlignment.Top;
        pin.Margin = new Thickness(0, 9, 9, 0);
        pin.ToolTip = fest ? Lang.T("Angeheftet: bleibt bei jedem Meta-Check", "Pinned: stays after every meta check", lang) : Lang.T("Anheften: beim Meta-Check behalten", "Pin: keep after a meta check", lang);
        System.Windows.Automation.AutomationProperties.SetName(pin, (string)pin.ToolTip);
        feld.Children.Add(pin);
        return feld;
    }

    private void SyncSeiten()
    {
        var lang = _state.Language;
        foreach (var (host, seite) in new (FrameworkElement, Seite)[] { (CompsHost, Seite.Comps), (PartienHost, Seite.Partien), (ChancenHost, Seite.Chancen), (AnalyseHost, Seite.Analyse), (EinstellungenHost, Seite.Einstellungen) })
            host.Visibility = _state.Seite == seite ? Visibility.Visible : Visibility.Collapsed;
        if (_state.Seite == Seite.Chancen) _chancen.Render();
        if (_state.Seite == Seite.Partien) _partien.Render();
        if (_state.Seite == Seite.Analyse) _analyse.Render();

        Markenzeile.Children.Clear();
        var rad = Navknopf(Seite.Einstellungen, ZugSymbole.Zahnrad, "");
        System.Windows.Automation.AutomationProperties.SetName(rad, Lang.T("Einstellungen", "Settings", lang));
        rad.ToolTip = Lang.T("Einstellungen", "Settings", lang);
        rad.Width = rad.Height = 40;
        DockPanel.SetDock(rad, Dock.Right);
        Markenzeile.Children.Add(rad);
        Markenzeile.Children.Add(Marke());

        NavPanel.Children.Clear();
        NavPanel.ColumnDefinitions.Clear();
        NavPanel.RowDefinitions.Clear();
        for (int i = 0; i < 2; i++)
        {
            NavPanel.ColumnDefinitions.Add(new ColumnDefinition());
            NavPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
        }
        var seiten = new List<(Seite, Geometry, string)> { (Seite.Comps, ZugSymbole.Kacheln, "Comps") };
        if (_state.Gewinnchancen) seiten.Add((Seite.Chancen, ZugSymbole.Kurve, PrognoseTexte.Reiter(lang)));
        seiten.Add((Seite.Partien, ZugSymbole.Pokal, Lang.T("Verlauf", "History", lang)));
        seiten.Add((Seite.Analyse, ZugSymbole.Ziel, Lang.T("Analyse", "Reviews", lang)));
        for (int i = 0; i < seiten.Count; i++)
        {
            var (seite, form, titel) = seiten[i];
            var b = Navknopf(seite, form, titel);
            b.Margin = new Thickness(i % 2 == 0 ? 0 : 2, 0, i % 2 == 0 ? 2 : 0, 2);
            Grid.SetColumn(b, i % 2);
            Grid.SetRow(b, i / 2);
            NavPanel.Children.Add(b);
        }
    }

    private Button Navknopf(Seite seite, Geometry form, string titel)
    {
        bool an = _state.Seite == seite;
        var farbe = an ? System.Windows.Media.Brushes.White : ZugFarben.Tinte;
        var zeichen = ZugStil.Zeichen(form, titel.Length > 0 ? 19 : 21, farbe);
        Button Knopf(UIElement inhalt) => Kachel.Knopf(inhalt, an ? ZugFarben.Violett : null, 9, () => _state.Seite = seite);
        if (titel.Length == 0) return Knopf(zeichen);
        zeichen.Margin = new Thickness(0, 0, 9, 0);
        var b = Knopf(new StackPanel { Orientation = Orientation.Horizontal, Children = { zeichen, ZugStil.Wort(titel, 16, farbe, FontWeights.SemiBold) } });
        b.HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left;
        b.Padding = new Thickness(12, 0, 6, 0);
        System.Windows.Automation.AutomationProperties.SetName(b, titel);
        return b;
    }

    private static StackPanel Marke()
    {
        System.Windows.Shapes.Path Form(string weg, System.Windows.Media.Brush farbe) => new() { Data = Geometry.Parse(weg), Fill = farbe };
        var zeichen = new Canvas { Width = 34, Height = 34, Margin = new Thickness(0, 0, 10, 0) };
        zeichen.Children.Add(Form("M7,13 H18 L23.5,22.5 L18,32 H7 L1.5,22.5 Z", ZugFarben.Violett));
        zeichen.Children.Add(Form("M22,3 H29 L32.5,9 L29,15 H22 L18.5,9 Z", ZugFarben.Gelb));
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { zeichen, ZugStil.Gross("TFT-Planer", 18, ZugFarben.Tinte) } };
    }

    private void RegionBtn_Click(object sender, RoutedEventArgs e) => _state.ToggleRegionSetup();
    private void BoardCalibBtn_Click(object sender, RoutedEventArgs e) => _state.ToggleBoardCalibration();
    private void AutoBoardBtn_Click(object sender, RoutedEventArgs e) => _state.DetectBoardViaVision();
    private void AccountMetaBtn_Click(object sender, RoutedEventArgs e) { new AccountMetaWindow(_state) { Owner = this }.ShowDialog(); }
    private void CompSucheCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.CompSuche = CompSucheCheckBox.IsChecked == true; }
    private void TafelCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.TafelAktiv = TafelCheckBox.IsChecked == true; }
    private void StellungCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.StellungAktiv = StellungCheckBox.IsChecked == true; }
    private void MerkenCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.GegnerMerken = MerkenCheckBox.IsChecked == true; }
    private void ChancenCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.Gewinnchancen = ChancenCheckBox.IsChecked == true; }
    private void LiveCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.LiveAktiv = LiveCheckBox.IsChecked == true; }
    private void AutoRoundCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.AutoBeiRunde = AutoRoundCheckBox.IsChecked == true; }
    private void BoardHexCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.Brettmarken = BoardHexCheckBox.IsChecked == true; }
    private void LockCheckBox_Click(object sender, RoutedEventArgs e) { if (!_syncingUi) _state.Gesperrt = LockCheckBox.IsChecked == true; }
    private void CoachStilList_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_syncingUi && CoachStilList.SelectedIndex >= 0) _state.CoachStil = (CoachStil)CoachStilList.SelectedIndex; }
    private void RankCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_syncingUi && RankCombo.SelectedIndex >= 0) _state.Rang = (Rang)RankCombo.SelectedIndex; }
    private void LangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (!_syncingUi) _state.Language = LangCombo.SelectedIndex == 1 ? AppLanguage.En : AppLanguage.De; }
    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_syncingUi) _state.Deckkraft = OpacitySlider.Value; }
    private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_syncingUi) _state.Skala = ScaleSlider.Value; }
}
