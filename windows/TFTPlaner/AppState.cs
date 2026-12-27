using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows;
using Clipboard = System.Windows.Clipboard;
using Dispatcher = System.Windows.Threading.Dispatcher;

namespace TFTPlaner;

public sealed class AppState : INotifyPropertyChanged
{
    public DataStore Store { get; }
    public ScreenService ScreenService { get; }
    public AppSettings Settings { get; }
    private readonly ClaudeCoach _coach = new();
    private readonly MetaResearchAgent _metaAgent = new();
    private readonly Dispatcher _dispatcher;

    private int _compIndex;
    private int _phaseIndex;
    private Runde? _runde;
    private bool _vonHand;
    private bool _schmal;
    private bool _laeuft;
    private bool _einrichten;
    private bool _kopiert;
    private string _status = "Bereit";
    private double _skala;
    private bool _gesperrt;
    private bool _liveAktiv;
    private bool _autoBeiRunde;
    private AboAnbieter _provider;
    private CoachModell _modell;
    private AppLanguage _language;
    private string _apiKey;
    private List<UnitInfo> _shopTreffer = new();
    private HudStand? _ocrStand;
    private LiveRat? _rat;
    private bool _coachLaedt;
    private string? _coachFehler;

    private bool _metaLaedt;
    private string _metaStatus = "";
    private bool _boardAktiv;
    private bool _boardKalibrieren;
    private BoardTrapez _boardTrapez;

    private int? _vorPivot;
    private CancellationTokenSource? _loopCts;
    private CancellationTokenSource? _coachCts;
    private readonly List<string> _history = new();

    private OverlayWindow? _overlay;
    private RegionWindow? _regionWindow;
    private BoardOverlayWindow? _boardOverlay;

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppState(DataStore store, ScreenService screenService, AppSettings settings, Dispatcher dispatcher)
    {
        Store = store;
        ScreenService = screenService;
        Settings = settings;
        _dispatcher = dispatcher;

        _compIndex = Math.Clamp(settings.CompIndex, 0, Math.Max(0, store.Plan.Comps.Count - 1));
        _skala = Math.Clamp(settings.Skala <= 0 ? 0.9 : settings.Skala, 0.45, 1.6);
        _liveAktiv = settings.LiveAktiv;
        _autoBeiRunde = settings.AutoBeiRunde;
        _gesperrt = settings.Gesperrt;
        _boardAktiv = settings.BoardAktiv;
        _provider = AboAnbieterExtensions.Parse(settings.Anbieter);
        _modell = settings.Modell.Equals("haiku", StringComparison.OrdinalIgnoreCase) ? CoachModell.Haiku : CoachModell.Sonnet;
        _language = settings.Sprache.Equals("en", StringComparison.OrdinalIgnoreCase) ? AppLanguage.En : AppLanguage.De;
        _apiKey = settings.ApiKey ?? "";
        _boardTrapez = settings.BoardTrapez ?? BoardTrapez.Standard();
        _status = Lang.T("Bereit", "Ready", _language);
    }

    public Comp Comp => Store.Plan.Comps[Math.Clamp(_compIndex, 0, Store.Plan.Comps.Count - 1)];
    public Phase CurrentPhase => Comp.Phasen[Math.Clamp(_phaseIndex, 0, Comp.Phasen.Count - 1)];

    public List<HexPlatz> CurrentBoardLayout =>
        Rat is not null && Rat.Aufstellung.Count > 0 ? Rat.Aufstellung : Comp.CurrentLayout(PhaseIndex);

    public int CompIndex
    {
        get => _compIndex;
        set
        {
            if (Set(ref _compIndex, Math.Clamp(value, 0, Store.Plan.Comps.Count - 1)))
            {
                OnPropertyChanged(nameof(Comp));
                OnPropertyChanged(nameof(CurrentPhase));
                RefreshOverlays();
            }
        }
    }

    public int PhaseIndex
    {
        get => _phaseIndex;
        set
        {
            if (Set(ref _phaseIndex, Math.Clamp(value, 0, Comp.Phasen.Count - 1)))
            {
                OnPropertyChanged(nameof(CurrentPhase));
                RefreshOverlays();
            }
        }
    }

    public Runde? Runde { get => _runde; private set { if (Set(ref _runde, value)) RefreshOverlays(); } }
    public bool VonHand { get => _vonHand; private set { if (Set(ref _vonHand, value)) RefreshOverlays(); } }
    public bool Schmal { get => _schmal; set { if (Set(ref _schmal, value)) { RefreshOverlays(); _overlay?.SyncBounds(); } } }
    public bool Laeuft { get => _laeuft; private set => Set(ref _laeuft, value); }
    public bool Einrichten { get => _einrichten; private set => Set(ref _einrichten, value); }
    public bool Kopiert { get => _kopiert; private set => Set(ref _kopiert, value); }
    public string Status { get => _status; set => Set(ref _status, value); }

    public double Skala
    {
        get => _skala;
        set
        {
            var clamped = Math.Clamp(value, 0.75, 1.35);
            if (Math.Abs(_skala - clamped) > 0.001)
            {
                _skala = clamped;
                Settings.Skala = clamped;
                Settings.Save();
                OnPropertyChanged();
                RefreshOverlays();
            }
        }
    }

    public bool Gesperrt
    {
        get => _gesperrt;
        set
        {
            if (Set(ref _gesperrt, value))
            {
                Settings.Gesperrt = value;
                Settings.Save();
                _overlay?.ApplyInteraction();
                RefreshOverlays();
            }
        }
    }

    public bool LiveAktiv
    {
        get => _liveAktiv;
        set
        {
            if (Set(ref _liveAktiv, value))
            {
                Settings.LiveAktiv = value;
                Settings.Save();
                RefreshOverlays();
                _overlay?.SyncBounds();
            }
        }
    }

    public bool AutoBeiRunde
    {
        get => _autoBeiRunde;
        set { if (Set(ref _autoBeiRunde, value)) { Settings.AutoBeiRunde = value; Settings.Save(); RefreshOverlays(); } }
    }

    public AboAnbieter Provider
    {
        get => _provider;
        set { if (Set(ref _provider, value)) { Settings.Anbieter = value.ToString().ToLowerInvariant(); Settings.Save(); } }
    }

    public CoachModell Modell
    {
        get => _modell;
        set { if (Set(ref _modell, value)) { Settings.Modell = value.CliName(); Settings.Save(); RefreshOverlays(); } }
    }

    public AppLanguage Language
    {
        get => _language;
        set
        {
            if (Set(ref _language, value))
            {
                Settings.Sprache = value == AppLanguage.En ? "en" : "de";
                Settings.Save();
                if (!Laeuft) Status = Lang.T("Bereit", "Ready", value);
                RefreshOverlays();
            }
        }
    }

    public string ApiKey
    {
        get => _apiKey;
        set { if (Set(ref _apiKey, value)) { Settings.ApiKey = value; Settings.Save(); } }
    }

    public bool BoardAktiv
    {
        get => _boardAktiv;
        set { if (Set(ref _boardAktiv, value)) { Settings.BoardAktiv = value; Settings.Save(); UpdateBoardVisibility(); } }
    }

    public bool BoardKalibrieren
    {
        get => _boardKalibrieren;
        private set => Set(ref _boardKalibrieren, value);
    }

    public BoardTrapez BoardTrapez
    {
        get => _boardTrapez;
        set { if (Set(ref _boardTrapez, value)) { SaveBoardTrapez(); _boardOverlay?.RenderBoard(); } }
    }

    public bool MetaLaedt { get => _metaLaedt; private set => Set(ref _metaLaedt, value); }
    public string MetaStatus { get => _metaStatus; private set => Set(ref _metaStatus, value); }

    public List<UnitInfo> ShopTreffer { get => _shopTreffer; private set { if (Set(ref _shopTreffer, value)) RefreshOverlays(); } }
    public HudStand? OcrStand { get => _ocrStand; private set { if (Set(ref _ocrStand, value)) RefreshOverlays(); } }
    public LiveRat? Rat { get => _rat; private set { if (Set(ref _rat, value)) RefreshOverlays(); } }
    public bool CoachLaedt { get => _coachLaedt; private set { if (Set(ref _coachLaedt, value)) RefreshOverlays(); } }
    public string? CoachFehler { get => _coachFehler; private set { if (Set(ref _coachFehler, value)) RefreshOverlays(); } }

    public (double Width, double Height) OverlayBaseSize =>
        Schmal ? (500, LiveAktiv ? 81 : 40) : (680, LiveAktiv ? 239 : 126);

    public Rectangle CurrentRegion => new(Settings.RegionX, Settings.RegionY, Math.Max(40, Settings.RegionW), Math.Max(20, Settings.RegionH));

    public bool IsProviderReady(AboAnbieter a) => a switch
    {
        AboAnbieter.Claude => CliHelper.FindCli("claude") is not null,
        AboAnbieter.Codex => CliHelper.FindCli("codex") is not null,
        AboAnbieter.Gemini => CliHelper.FindCli("gemini") is not null,
        _ => !string.IsNullOrWhiteSpace(ApiKey)
    };

    public void SaveBoardTrapez()
    {
        Settings.BoardTrapez = BoardTrapez;
        Settings.Save();
    }

    public void ResetBoardTrapez()
    {
        BoardTrapez = BoardTrapez.Standard();
    }

    public void SelectComp(int index)
    {
        _vorPivot = null;
        CompIndex = index;
        Settings.CompIndex = CompIndex;
        Settings.Save();
        Kopiert = false;
        PhaseIndex = Runde is not null ? Comp.IndexForRound(Runde) : 0;
        VonHand = false;
        Rat = null;
        CoachFehler = null;
        if (OcrStand is not null)
            ShopTreffer = ShopAbgleich.Matches(OcrStand, Comp, PhaseIndex, Store);
    }

    public void TogglePivot()
    {
        var ab = Runde.Parse(Comp.Phasen[PhaseIndex].Ab) ?? new Runde(2, 1);
        var stand = VonHand ? ab : (Runde ?? ab);
        if (_vorPivot is int alt)
        {
            CompIndex = alt;
            _vorPivot = null;
        }
        else
        {
            _vorPivot = CompIndex;
            int target = Comp.PivotZu;
            if (Rat is not null && Rat.Pivot.Empfohlen && Rat.PivotCompIndex is int idx
                && idx >= 0 && idx < Store.Plan.Comps.Count && idx != CompIndex)
                target = idx;
            CompIndex = target;
        }
        Kopiert = false;
        PhaseIndex = Comp.IndexForRound(stand);
        Rat = null;
        CoachFehler = null;
        if (OcrStand is not null)
            ShopTreffer = ShopAbgleich.Matches(OcrStand, Comp, PhaseIndex, Store);
    }

    public void CopyTeamCode() { Clipboard.SetText(Comp.Code); Kopiert = true; }

    private void EnsureWindows()
    {
        _overlay ??= new OverlayWindow(this);
        _regionWindow ??= new RegionWindow(this);
        _boardOverlay ??= new BoardOverlayWindow(this);
    }

    public void UpdateBoardVisibility()
    {
        EnsureWindows();
        _boardOverlay!.FitToActiveScreen();
        _boardOverlay.ApplyInteraction();
        _boardOverlay.RenderBoard();
        if ((Laeuft && BoardAktiv) || BoardKalibrieren)
        {
            _boardOverlay.Show();
            if (Laeuft && _overlay?.IsVisible == true) _overlay.Topmost = true;
        }
        else
        {
            _boardOverlay.Hide();
        }
    }

    public void ToggleBoardCalibration()
    {
        EnsureWindows();
        BoardKalibrieren = !BoardKalibrieren;
        if (BoardKalibrieren)
        {
            BoardAktiv = true;
            Status = Lang.T("4 orange Ecken aufs 4×7 Board ziehen oder Auto (Vision) klicken", "Drag 4 orange corners onto your 4×7 board or click Auto (Vision)", Language);
        }
        else
        {
            SaveBoardTrapez();
            Status = Lang.T("Board-Position gespeichert (Ctrl+Alt+B)", "Board position saved (Ctrl+Alt+B)", Language);
        }
        UpdateBoardVisibility();
    }

    public void DetectBoardViaVision()
    {
        Status = Lang.T("Suche 4×7 TFT-Board per Windows Vision…", "Detecting 4×7 TFT board via Windows Vision…", Language);
        var region = CurrentRegion;
        _ = Task.Run(async () =>
        {
            try
            {
                var screen = ScreenService.ActiveScreen(region);
                (BoardTrapez trapez, string conf) res;
                using (var full = ScreenService.CaptureFullScreen(screen))
                {
                    res = await ScreenService.DetectBoardAsync(full, Store);
                }
                await _dispatcher.InvokeAsync(() =>
                {
                    BoardTrapez = res.trapez;
                    BoardAktiv = true;
                    UpdateBoardVisibility();
                    Status = Lang.T($"Board erkannt: {res.conf}", $"Board detected: {res.conf}", Language);
                });
            }
            catch (Exception ex)
            {
                await _dispatcher.InvokeAsync(() => Status = ex.Message);
            }
        });
    }

    public void RunMetaResearchAgent()
    {
        if (MetaLaedt) return;
        MetaLaedt = true;
        MetaStatus = Lang.T($"Starte Meta-Research-Agent ({Provider.Title()})…", $"Starting Meta Research Agent ({Provider.Title()})…", Language);
        var p = Provider;
        var m = Modell;
        var k = ApiKey;
        var l = Language;

        _ = Task.Run(async () =>
        {
            try
            {
                var newPlan = await _metaAgent.UpdateMetaAsync(Store, p, m, k, l,
                    msg => _dispatcher.InvokeAsync(() => MetaStatus = msg), CancellationToken.None);
                await _dispatcher.InvokeAsync(() =>
                {
                    ScreenService.ClearImageCache();
                    CompIndex = Math.Min(CompIndex, Math.Max(0, newPlan.Comps.Count - 1));
                    PhaseIndex = 0;
                    Rat = null;
                    MetaLaedt = false;
                    MetaStatus = Lang.T($"Aktualisiert: Patch {newPlan.Patch} ({newPlan.Comps.Count} Comps, Stand {newPlan.Stand})",
                        $"Updated: Patch {newPlan.Patch} ({newPlan.Comps.Count} comps, {newPlan.Stand})", Language);
                    Status = $"Meta updated (Patch {newPlan.Patch})";
                    OnPropertyChanged(nameof(Comp));
                });
            }
            catch (Exception ex)
            {
                await _dispatcher.InvokeAsync(() => { MetaLaedt = false; MetaStatus = ex.Message; Status = ex.Message; });
            }
        });
    }

    public void RestoreDefaultMeta()
    {
        Store.RestoreDefaultPlan();
        ScreenService.ClearImageCache();
        CompIndex = 0;
        PhaseIndex = 0;
        Rat = null;
        MetaStatus = Lang.T($"Standard-Meta wiederhergestellt (Patch {Store.Plan.Patch})", $"Default meta restored (Patch {Store.Plan.Patch})", Language);
        Status = MetaStatus;
        OnPropertyChanged(nameof(Comp));
    }

    public void Start()
    {
        EnsureWindows();
        Runde = null;
        VonHand = false;
        PhaseIndex = 0;
        Rat = null;
        ShopTreffer = new();
        OcrStand = null;
        CoachFehler = null;
        _history.Clear();
        Laeuft = true;

        _overlay!.SyncBounds();
        _overlay.Show();
        _overlay.ApplyInteraction();
        UpdateBoardVisibility();
        RefreshOverlays();

        Status = LiveAktiv
            ? Lang.T("Suche Runde & Shop (Live-Coach aktiv)", "Scanning round & shop (Live Coach active)", Language)
            : Lang.T("Suche die Rundenanzeige", "Scanning round indicator", Language);

        _loopCts?.Cancel();
        _loopCts = new CancellationTokenSource();
        _ = RunScanLoopAsync(_loopCts.Token);
    }

    public void Stop()
    {
        if (Einrichten) ToggleRegionSetup();
        if (BoardKalibrieren) ToggleBoardCalibration();
        _loopCts?.Cancel();
        _loopCts = null;
        _coachCts?.Cancel();
        _coachCts = null;
        _coach.CancelRunning();
        CoachLaedt = false;
        _overlay?.Hide();
        _boardOverlay?.Hide();
        Laeuft = false;
        Status = Lang.T("Bereit", "Ready", Language);
    }

    public void ToggleRegionSetup()
    {
        EnsureWindows();
        Einrichten = !Einrichten;
        _overlay?.ApplyInteraction();
        if (Einrichten)
        {
            _overlay!.SyncBounds();
            _overlay.Show();
            _regionWindow!.LoadFromSettings();
            _regionWindow.Show();
            Status = Lang.T("Orangen Rahmen um die Rundenanzeige ziehen, dann Fertig", "Place orange frame over round indicator, then Done", Language);
        }
        else
        {
            _regionWindow!.SaveToSettings();
            _regionWindow.Hide();
            if (!Laeuft) _overlay?.Hide();
            Status = Laeuft ? Lang.T("Suche die Rundenanzeige", "Scanning round indicator", Language) : Lang.T("Lage gespeichert", "Position saved", Language);
        }
    }

    public void SaveOverlayBounds(double left, double top, double width, double height)
    {
        Settings.OverlayLeft = left;
        Settings.OverlayTop = top;
        Settings.OverlayWidth = Math.Clamp(width, 280, 1200);
        Settings.OverlayHeight = Math.Clamp(height, 95, 760);
        Settings.Save();
    }

    public void SaveOverlayPosition(double left, double top)
    {
        Settings.OverlayLeft = left;
        Settings.OverlayTop = top;
        Settings.Save();
    }

    private async Task RunScanLoopAsync(CancellationToken ct)
    {
        var debouncer = new Bestaetigung();
        while (!ct.IsCancellationRequested)
        {
            if (!Einrichten)
            {
                try
                {
                    var region = CurrentRegion;
                    Runde? readRound;
                    using (var regionBmp = ScreenService.CaptureRegion(region))
                        readRound = await ScreenService.RecognizeRoundAsync(regionBmp);
                    if (ct.IsCancellationRequested) return;

                    var confirmed = debouncer.Next(readRound);
                    if (confirmed is not null && confirmed != Runde)
                    {
                        await _dispatcher.InvokeAsync(() =>
                        {
                            ApplyRound(confirmed);
                            if (LiveAktiv && AutoBeiRunde)
                                TriggerLiveAnalysis($"Runde {confirmed.Text}", delaySeconds: 0.7);
                        });
                    }

                    if (LiveAktiv)
                    {
                        var screen = ScreenService.ActiveScreen(region);
                        HudStand hud;
                        using (var strip = ScreenService.CaptureShopStrip(screen))
                            hud = await ScreenService.RecognizeShopAndHudAsync(strip, Store);
                        if (ct.IsCancellationRequested) return;
                        await _dispatcher.InvokeAsync(() =>
                        {
                            OcrStand = hud;
                            ShopTreffer = ShopAbgleich.Matches(hud, Comp, PhaseIndex, Store);
                        });
                    }
                }
                catch { if (ct.IsCancellationRequested) return; }
            }
            try { await Task.Delay(1500, ct); } catch (OperationCanceledException) { return; }
        }
    }

    public void ApplyRound(Runde r)
    {
        Runde = r;
        int idx = Comp.IndexForRound(r);
        if (!VonHand) PhaseIndex = idx;
        Status = Lang.T($"Runde {r.Text} erkannt", $"Round {r.Text} detected", Language);
    }

    public void TriggerLiveAnalysis(string reason, double delaySeconds = 0)
    {
        if (!LiveAktiv) return;
        EnsureWindows();
        if (!Laeuft)
        {
            _overlay!.SyncBounds();
            _overlay.Show();
            _overlay.ApplyInteraction();
        }

        _coachCts?.Cancel();
        _coachCts = new CancellationTokenSource();
        var ct = _coachCts.Token;

        CoachFehler = null;
        CoachLaedt = true;
        Status = Lang.T($"Live-Coach ({Provider.Short()}) prüft ({reason})…", $"Live Coach ({Provider.Short()}) checking ({reason})…", Language);

        int targetComp = CompIndex;
        int targetPhase = PhaseIndex;
        var currentRound = Runde;
        var currentHud = OcrStand;
        var histCopy = _history.ToList();
        var chosenProvider = Provider;
        var chosenModel = Modell;
        var keyCopy = ApiKey;
        var langCopy = Language;
        var region = CurrentRegion;

        _ = Task.Run(async () =>
        {
            try
            {
                if (delaySeconds > 0) await Task.Delay(TimeSpan.FromSeconds(delaySeconds), ct);
                var screen = ScreenService.ActiveScreen(region);
                string jpgB64;
                using (var fullBmp = ScreenService.CaptureFullScreen(screen))
                    jpgB64 = ScreenService.EncodeJpegBase64(fullBmp);
                ct.ThrowIfCancellationRequested();

                var req = new CoachRequest(jpgB64, targetComp, targetPhase, currentRound, currentHud, histCopy, chosenProvider, chosenModel, keyCopy, langCopy);
                var result = await _coach.AnalyzeAsync(req, Store, ct);
                ct.ThrowIfCancellationRequested();

                await _dispatcher.InvokeAsync(() =>
                {
                    if (CompIndex != targetComp) { CoachLaedt = false; return; }
                    Rat = result;
                    CoachFehler = null;
                    CoachLaedt = false;

                    if (Runde is null && result.Runde is not null && Runde.Parse(result.Runde) is { } parsed)
                        ApplyRound(parsed);

                    _history.Add($"{result.Runde ?? currentRound?.Text ?? "?"} ({result.StandKurz ?? "-"}) -> {result.Aktion.Title(Language)}");
                    if (_history.Count > 3) _history.RemoveRange(0, _history.Count - 3);

                    var sec = result.DauerMs is int ms ? $" in {ms / 1000.0:0.0}s" : "";
                    Status = $"Live-Coach: {result.Aktion.Title(Language)}{sec}";
                });
            }
            catch (OperationCanceledException) { await _dispatcher.InvokeAsync(() => CoachLaedt = false); }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                await _dispatcher.InvokeAsync(() => { CoachLaedt = false; CoachFehler = ex.Message; Status = ex.Message; });
            }
        }, ct);
    }

    public void HandleHotkey(int id)
    {
        switch (id)
        {
            case 1: VonHand = true; PhaseIndex = Math.Min(PhaseIndex + 1, Comp.Phasen.Count - 1); break;
            case 2: VonHand = true; PhaseIndex = Math.Max(PhaseIndex - 1, 0); break;
            case 3: VonHand = false; if (Runde is not null) PhaseIndex = Comp.IndexForRound(Runde); break;
            case 4: Schmal = !Schmal; break;
            case 5:
                if (Laeuft && _overlay is not null) { if (_overlay.IsVisible) _overlay.Hide(); else _overlay.Show(); }
                break;
            case 6: TogglePivot(); break;
            case 7: TriggerLiveAnalysis(Lang.T("Manuell", "Manual", Language)); break;
            case 8:
                Gesperrt = !Gesperrt;
                Status = Gesperrt
                    ? Lang.T("Overlay gesperrt (klickdurchlässig)", "Overlay locked (click-through)", Language)
                    : Lang.T("Overlay frei verschieb- & skalierbar", "Overlay unlocked (drag & resize)", Language);
                break;
            case 9:
                BoardAktiv = !BoardAktiv;
                Status = BoardAktiv
                    ? Lang.T("4×7 Board-Hex-Overlay aktiv (Ctrl+Alt+B)", "4×7 Board Hex Overlay active (Ctrl+Alt+B)", Language)
                    : Lang.T("4×7 Board-Hex-Overlay ausgeblendet", "4×7 Board Hex Overlay hidden", Language);
                break;
        }
    }

    public void Shutdown()
    {
        Stop();
        _overlay?.Close();
        _regionWindow?.Close();
        _boardOverlay?.Close();
    }

    public void RefreshOverlays()
    {
        _overlay?.RenderState();
        _boardOverlay?.RenderBoard();
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? prop = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(prop);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}
