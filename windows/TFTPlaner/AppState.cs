using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Forms;
using Clipboard = System.Windows.Clipboard;
using Dispatcher = System.Windows.Threading.Dispatcher;

namespace TFTPlaner;

public sealed class AppState : INotifyPropertyChanged
{
    public DataStore Store { get; }
    public ScreenService ScreenService { get; }
    public AppSettings Settings { get; }
    private readonly ClaudeCoach _coach = new();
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
    private CoachModell _modell;
    private List<UnitInfo> _shopTreffer = new();
    private HudStand? _ocrStand;
    private LiveRat? _rat;
    private bool _coachLaedt;
    private string? _coachFehler;

    private int? _vorPivot;
    private CancellationTokenSource? _loopCts;
    private CancellationTokenSource? _coachCts;
    private readonly List<string> _history = new();

    private OverlayWindow? _overlay;
    private RegionWindow? _regionWindow;

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppState(DataStore store, ScreenService screenService, AppSettings settings, Dispatcher dispatcher)
    {
        Store = store;
        ScreenService = screenService;
        Settings = settings;
        _dispatcher = dispatcher;

        _compIndex = Math.Clamp(settings.CompIndex, 0, Math.Max(0, store.Plan.Comps.Count - 1));
        _skala = Math.Clamp(settings.Skala <= 0 ? 0.9 : settings.Skala, 0.5, 1.4);
        _liveAktiv = settings.LiveAktiv;
        _autoBeiRunde = settings.AutoBeiRunde;
        _gesperrt = settings.Gesperrt;
        _modell = settings.Modell.Equals("haiku", StringComparison.OrdinalIgnoreCase) ? CoachModell.Haiku : CoachModell.Sonnet;
    }

    public Comp Comp => Store.Plan.Comps[_compIndex];
    public Phase CurrentPhase => Comp.Phasen[Math.Clamp(_phaseIndex, 0, Comp.Phasen.Count - 1)];

    public int CompIndex
    {
        get => _compIndex;
        set
        {
            if (Set(ref _compIndex, Math.Clamp(value, 0, Store.Plan.Comps.Count - 1)))
            {
                OnPropertyChanged(nameof(Comp));
                OnPropertyChanged(nameof(CurrentPhase));
                RefreshOverlay();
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
                RefreshOverlay();
            }
        }
    }

    public Runde? Runde
    {
        get => _runde;
        private set { if (Set(ref _runde, value)) RefreshOverlay(); }
    }

    public bool VonHand
    {
        get => _vonHand;
        private set { if (Set(ref _vonHand, value)) RefreshOverlay(); }
    }

    public bool Schmal
    {
        get => _schmal;
        set { if (Set(ref _schmal, value)) { RefreshOverlay(); _overlay?.SyncBounds(); } }
    }

    public bool Laeuft
    {
        get => _laeuft;
        private set => Set(ref _laeuft, value);
    }

    public bool Einrichten
    {
        get => _einrichten;
        private set => Set(ref _einrichten, value);
    }

    public bool Kopiert
    {
        get => _kopiert;
        private set => Set(ref _kopiert, value);
    }

    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    public double Skala
    {
        get => _skala;
        set
        {
            var clamped = Math.Clamp(value, 0.5, 1.4);
            if (Math.Abs(_skala - clamped) > 0.001)
            {
                _skala = clamped;
                Settings.Skala = clamped;
                Settings.Save();
                OnPropertyChanged();
                _overlay?.SyncBounds();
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
                RefreshOverlay();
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
                RefreshOverlay();
                _overlay?.SyncBounds();
            }
        }
    }

    public bool AutoBeiRunde
    {
        get => _autoBeiRunde;
        set
        {
            if (Set(ref _autoBeiRunde, value))
            {
                Settings.AutoBeiRunde = value;
                Settings.Save();
                RefreshOverlay();
            }
        }
    }

    public CoachModell Modell
    {
        get => _modell;
        set
        {
            if (Set(ref _modell, value))
            {
                Settings.Modell = value.CliName();
                Settings.Save();
                RefreshOverlay();
            }
        }
    }

    public List<UnitInfo> ShopTreffer
    {
        get => _shopTreffer;
        private set { if (Set(ref _shopTreffer, value)) RefreshOverlay(); }
    }

    public HudStand? OcrStand
    {
        get => _ocrStand;
        private set { if (Set(ref _ocrStand, value)) RefreshOverlay(); }
    }

    public LiveRat? Rat
    {
        get => _rat;
        private set { if (Set(ref _rat, value)) RefreshOverlay(); }
    }

    public bool CoachLaedt
    {
        get => _coachLaedt;
        private set { if (Set(ref _coachLaedt, value)) RefreshOverlay(); }
    }

    public string? CoachFehler
    {
        get => _coachFehler;
        private set { if (Set(ref _coachFehler, value)) RefreshOverlay(); }
    }

    public (double Width, double Height) OverlayBaseSize =>
        Schmal ? (500, LiveAktiv ? 81 : 40) : (680, LiveAktiv ? 239 : 126);

    public Rectangle CurrentRegion => new(Settings.RegionX, Settings.RegionY, Math.Max(40, Settings.RegionW), Math.Max(20, Settings.RegionH));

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
            {
                target = idx;
            }
            CompIndex = target;
        }
        Kopiert = false;
        PhaseIndex = Comp.IndexForRound(stand);
        Rat = null;
        CoachFehler = null;
        if (OcrStand is not null)
            ShopTreffer = ShopAbgleich.Matches(OcrStand, Comp, PhaseIndex, Store);
    }

    public void CopyTeamCode()
    {
        Clipboard.SetText(Comp.Code);
        Kopiert = true;
    }

    private void EnsureWindows()
    {
        if (_overlay is null)
        {
            _overlay = new OverlayWindow(this);
        }
        if (_regionWindow is null)
        {
            _regionWindow = new RegionWindow(this);
        }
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
        RefreshOverlay();

        Status = LiveAktiv ? "Suche Runde & Shop (Live-Coach aktiv)" : "Suche die Rundenanzeige";

        _loopCts?.Cancel();
        _loopCts = new CancellationTokenSource();
        _ = RunScanLoopAsync(_loopCts.Token);
    }

    public void Stop()
    {
        if (Einrichten) ToggleRegionSetup();
        _loopCts?.Cancel();
        _loopCts = null;
        _coachCts?.Cancel();
        _coachCts = null;
        _coach.CancelRunning();
        CoachLaedt = false;
        _overlay?.Hide();
        Laeuft = false;
        Status = "Bereit";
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
            Status = "Orangen Rahmen um die Rundenanzeige ziehen, dann Fertig";
        }
        else
        {
            _regionWindow!.SaveToSettings();
            _regionWindow.Hide();
            if (!Laeuft) _overlay?.Hide();
            Status = Laeuft ? "Suche die Rundenanzeige" : "Lage gespeichert";
        }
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
                    {
                        readRound = await ScreenService.RecognizeRoundAsync(regionBmp);
                    }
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
                        {
                            hud = await ScreenService.RecognizeShopAndHudAsync(strip, Store);
                        }
                        if (ct.IsCancellationRequested) return;
                        await _dispatcher.InvokeAsync(() =>
                        {
                            OcrStand = hud;
                            ShopTreffer = ShopAbgleich.Matches(hud, Comp, PhaseIndex, Store);
                        });
                    }
                }
                catch
                {
                    if (ct.IsCancellationRequested) return;
                }
            }

            try { await Task.Delay(1500, ct); } catch (OperationCanceledException) { return; }
        }
    }

    public void ApplyRound(Runde r)
    {
        Runde = r;
        int idx = Comp.IndexForRound(r);
        if (!VonHand) PhaseIndex = idx;
        Status = $"Runde {r.Text} erkannt";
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
        Status = $"Live-Coach ({Modell.Title()}) prüft ({reason})…";

        int targetComp = CompIndex;
        int targetPhase = PhaseIndex;
        var currentRound = Runde;
        var currentHud = OcrStand;
        var histCopy = _history.ToList();
        var chosenModel = Modell;
        var region = CurrentRegion;

        _ = Task.Run(async () =>
        {
            try
            {
                if (delaySeconds > 0)
                    await Task.Delay(TimeSpan.FromSeconds(delaySeconds), ct);

                var screen = ScreenService.ActiveScreen(region);
                string jpgB64;
                using (var fullBmp = ScreenService.CaptureFullScreen(screen))
                {
                    jpgB64 = ScreenService.EncodeJpegBase64(fullBmp);
                }
                ct.ThrowIfCancellationRequested();

                var req = new CoachRequest(jpgB64, targetComp, targetPhase, currentRound, currentHud, histCopy, chosenModel);
                var result = await _coach.AnalyzeAsync(req, Store.Plan, ct);
                ct.ThrowIfCancellationRequested();

                await _dispatcher.InvokeAsync(() =>
                {
                    if (CompIndex != targetComp)
                    {
                        CoachLaedt = false;
                        return;
                    }
                    Rat = result;
                    CoachFehler = null;
                    CoachLaedt = false;

                    if (Runde is null && result.Runde is not null)
                    {
                        var parsed = Runde.Parse(result.Runde);
                        if (parsed is not null) ApplyRound(parsed);
                    }

                    var entry = $"{result.Runde ?? currentRound?.Text ?? "?"} ({result.StandKurz ?? "-"}) -> {result.Aktion.Title()}";
                    _history.Add(entry);
                    if (_history.Count > 3) _history.RemoveRange(0, _history.Count - 3);

                    var sec = result.DauerMs is int ms ? $" in {ms / 1000.0:0.0}s" : "";
                    Status = $"Live-Coach: {result.Aktion.Title()}{sec}";
                });
            }
            catch (OperationCanceledException)
            {
                await _dispatcher.InvokeAsync(() => CoachLaedt = false);
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                await _dispatcher.InvokeAsync(() =>
                {
                    CoachLaedt = false;
                    CoachFehler = ex.Message;
                    Status = ex.Message;
                });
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
                if (Laeuft && _overlay is not null)
                {
                    if (_overlay.IsVisible) _overlay.Hide(); else _overlay.Show();
                }
                break;
            case 6: TogglePivot(); break;
            case 7: TriggerLiveAnalysis("Manuell"); break;
            case 8:
                Gesperrt = !Gesperrt;
                Status = Gesperrt ? "Overlay gesperrt (klickdurchlässig)" : "Overlay frei verschieb- & skalierbar";
                break;
        }
    }

    public void Shutdown()
    {
        Stop();
        _overlay?.Close();
        _regionWindow?.Close();
    }

    public void RefreshOverlay() => _overlay?.RenderState();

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
