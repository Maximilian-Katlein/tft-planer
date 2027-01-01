using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows;
using Clipboard = System.Windows.Clipboard;
using Dispatcher = System.Windows.Threading.Dispatcher;

namespace TFTPlaner;

public enum Seite { Comps, Partien, Chancen, Analyse, Einstellungen }

public sealed partial class AppState : INotifyPropertyChanged
{
    public DataStore Store { get; }
    public ScreenService ScreenService { get; }
    public AppSettings Settings { get; }
    private readonly ClaudeCoach _coach = new();
    private readonly ClaudeCoach _spaeher = new();
    private StartLage? _startLage;
    private List<Sichtung> _sichtungen = [];
    private bool _compFest;
    private int _partie;
    private int? _startStimme;
    private PlanStimmen _planStimmen = new();
    private (Runde Runde, int Zahl, DateTime Zeit)? _gespaeht;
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
    private double _deckkraft;
    private readonly Lesespeicher<Runde?> _rundenLeser = new();
    private readonly Lesespeicher<HudStand> _shopLeser = new();
    private HudStand? _hudAlteRunde;
    private readonly PlatzTakt _platzTakt = new();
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

    private Rang _rang;
    private CoachStil _coachStil;
    private CoachModell _metaModell;
    private Seite _seite;
    private Rectangle? _spiel;
    private NormRect? _spielFlaeche;
    private Einkauf _einkauf = new();
    private SerieGedaechtnis _serieGedaechtnis = new();
    private Serie? _serie;
    private DateTime _serieGeprueft;
    private ItemGedaechtnis _gedaechtnis;
    private string _itemSchluessel = "";
    private AugmentGedaechtnis _augments = new();
    private Rectangle? _augmentFeld;
    private List<Verkauf> _verkauf = [];
    private HashSet<int> _verkaufSichtbar = [];
    private BankStand? _bankVorlage;
    private CancellationTokenSource? _bankCts;

    private readonly PivotVerlauf _pivot = new();
    private CancellationTokenSource? _loopCts;
    private CancellationTokenSource? _coachCts;
    private readonly List<string> _history = new();
    private int _coachRun;
    private int? _lastHp;
    private LiveRat? _teilRat;
    private string? _sofortTipp;

    private readonly List<OverlayWindow> _leisten = new();
    private bool LeisteSichtbar => _leisten.Any(w => w.IsVisible);
    private RegionWindow? _regionWindow;
    private BoardOverlayWindow? _boardOverlay;

    public event PropertyChangedEventHandler? PropertyChanged;

    public PartienSpeicher Partien { get; }
    public Rekorder Rekorder { get; }
    public AnalyseSpeicher Analysen { get; }
    public FilmRekorder Film { get; }
    private bool _bewacht;
    private readonly AnalyseAgent _analyseAgent = new();
    private readonly CancellationTokenSource _ende = new();

    public AppState(DataStore store, ScreenService screenService, AppSettings settings, Dispatcher dispatcher, PartienSpeicher partien)
    {
        Partien = partien;
        Partien.Geaendert += () => OnPropertyChanged(nameof(Partien));
        Store = store;
        _gedaechtnis = new(store.Items);
        Rekorder = new(partien.Ordner, store, partien.Entferner);
        Analysen = new(partien.Ordner);
        Analysen.Geaendert += () => OnPropertyChanged(nameof(Analysen));
        Film = new(partien.Ordner) { OhneGpu = settings.FilmOhneGpu };
        Film.Geaendert += () => OnPropertyChanged(nameof(Film));
        Rekorder.BeiSchluss = Film.Beende;
        Update.Geaendert += () => dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(Update)));
        ScreenService = screenService;
        Settings = settings;
        _dispatcher = dispatcher;

        _coachStil = CoachStilExtensions.Parse(settings.CoachStil);
        store.Waehle(_coachStil);
        var (index, gemerkt) = Planwahl.Lade(settings, store.Plan, MitEngine);
        _compIndex = index;
        if (!settings.SchriftNeu) { settings.Skala = Math.Max(1.1, settings.Skala); settings.OverlayHeight = Math.Max(385, settings.OverlayHeight); settings.SchriftNeu = true; }
        _skala = Math.Clamp(settings.Skala, OverlayStil.SchriftMin, OverlayStil.SchriftMax);
        _deckkraft = Math.Clamp(settings.Deckkraft, 0, 1);
        _liveAktiv = settings.LiveAktiv;
        _autoBeiRunde = settings.AutoBeiRunde;
        _gesperrt = settings.Gesperrt;
        _boardAktiv = settings.BoardAktiv;
        _provider = AboAnbieterExtensions.Parse(settings.Anbieter);
        _modell = settings.Modell.Equals("haiku", StringComparison.OrdinalIgnoreCase) ? CoachModell.Haiku : CoachModell.Sonnet;
        _language = settings.Sprache.Equals("en", StringComparison.OrdinalIgnoreCase) ? AppLanguage.En : AppLanguage.De;
        _apiKey = settings.ApiKey ?? "";
        _boardTrapez = settings.BoardTrapez ?? BoardTrapez.Standard();
        _rang = RangExtensions.Parse(settings.Rang);
        _metaModell = settings.MetaModell.Equals("sonnet", StringComparison.OrdinalIgnoreCase) ? CoachModell.Sonnet : CoachModell.Opus;
        if (gemerkt is not null) _pivot.Lade(gemerkt);
        _wechselVonFrueher = MitEngine && gemerkt is not null;
        _status = store.PlanErneuert ? Lang.T("Neue geprüfte Comps geladen, dein alter Meta-Check ist gesichert", "New checked comps loaded, your old meta check is backed up", _language) : Lang.T("Bereit", "Ready", _language);
    }

    public Wechsel? Wechsel => _pivot.Aktiv;
    public Comp Comp => Store.Plan.Comps[Math.Clamp(_compIndex, 0, Store.Plan.Comps.Count - 1)];
    public Phase CurrentPhase => Comp.Phasen[Math.Clamp(_phaseIndex, 0, Comp.Phasen.Count - 1)];

    public List<HexPlatz> CurrentBoardLayout =>
        StellungFelder() ?? (Rat is not null && Rat.Aufstellung.Count > 0 ? Rat.Aufstellung : Comp.CurrentLayout(PhaseIndex));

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
    public bool Schmal { get => _schmal; set { if (Set(ref _schmal, value)) { SyncLeisten(); } } }
    public bool Laeuft { get => _laeuft; private set => Set(ref _laeuft, value); }
    public bool Einrichten { get => _einrichten; private set => Set(ref _einrichten, value); }
    public bool Kopiert { get => _kopiert; private set => Set(ref _kopiert, value); }
    public string Status { get => _status; set => Set(ref _status, value); }

    public double Skala
    {
        get => _skala;
        set
        {
            var clamped = Math.Clamp(value, OverlayStil.SchriftMin, OverlayStil.SchriftMax);
            if (Math.Abs(_skala - clamped) > 0.001)
            {
                _skala = clamped;
                Settings.Skala = clamped;
                Settings.Save();
                OnPropertyChanged();
                RefreshOverlays();
                if (Schmal) SyncLeisten();
            }
        }
    }

    public double Deckkraft
    {
        get => _deckkraft;
        set
        {
            if (!Set(ref _deckkraft, Math.Clamp(value, 0, 1))) return;
            Settings.Deckkraft = _deckkraft;
            Settings.Save();
            RefreshOverlays();
        }
    }

    public Einkaufsliste Einkaufsliste
    {
        get
        {
            var r = TeilRat ?? Rat;
            int? nr = r is null ? null : StartLage is null ? OffenerPivot(r) : r.Start?.Comp;
            var ziel = nr is int n && n >= 0 && n < Store.Plan.Comps.Count ? Store.Plan.Comps[n] : null;
            IReadOnlyList<UnitInfo> treffer = ziel is not null && OcrStand is { } h
                ? ShopAbgleich.Matches(h, ziel, Runde is null ? 0 : ziel.IndexForRound(Runde), Store)
                : StartLage?.Kaeufe ?? ShopTreffer;
            var b = ziel is null && StartLage is null ? BrettLage : null;
            return Einkaufsliste.Bilde(r, OcrStand?.ShopAlle ?? [], [.. treffer, .. b?.Kaeufe ?? []], ziel ?? (StartLage is null ? Comp : null), Store, b?.Erlaubt);
        }
    }

    private FigurenStand? _figuren;
    private List<int> _figurenNeu = [];
    private BrettGedaechtnis _brett = new();

    public BrettKenntnis? BrettKenntnis => _brett.Kenntnis;

    public void MerkeBrett(TraitLesung? lesung, bool eigen)
    {
        if (lesung is null || Runde is not { } runde || (OcrStand?.Level ?? Rat?.Level) is not int level) return;
        var vorher = _brett.Kenntnis;
        var embleme = BrettLoeser.Embleme((ItemLage?.Traeger ?? []).Where(t => t.Bankplatz is null).Select(t => t.Items), Store.TraitLeser.Embleme);
        var wissen = new BrettWissen(_einkauf.Kopien, (ItemLage?.Traeger ?? []).Where(t => t.Sicher).Select(t => t.Unit).OfType<string>().ToList(), _einkauf.Gesehen, embleme);
        int? figuren = _figuren is { } f && f.Runde.CompareTo(runde) == 0 && Math.Min(f.Sterne.Count, level + 1) is var z && z >= level - 2 ? z : null;
        _brett.Neu(lesung, level, runde, Environment.TickCount64 / 1000.0, eigen, wissen, Store.Traits, Store.Strategie.Units.ToDictionary(u => u.Key, u => u.Value.Kosten), figuren);
        if (ReferenceEquals(vorher, _brett.Kenntnis)) return;
        OnPropertyChanged(nameof(BrettKenntnis));
        RefreshOverlays();
        EngineAnstossen();
    }

    private async Task<TraitLesung?> LiesTraitsAsync(System.Drawing.Bitmap tafel, Pixelbild img)
    {
        try
        {
            var inhalt = SpielFeld.Inhalt(img.Width, img.Height);
            var zeilen = await ScreenService.RecognizeTraitsAsync(tafel, img.Width, img.Height, inhalt);
            return Store.TraitLeser.Lies(img, inhalt, zeilen, Store.Traits);
        }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }

    public BrettLage? BrettLage
    {
        get
        {
            if (Runde is not { } runde || (OcrStand?.Level ?? Rat?.Level) is not int level) return null;
            return BrettPlaner.Lage(new BrettFrage(Comp, PhaseIndex, runde, level, OcrStand?.Gold, BrettPlaner.Bestand(ItemLage, _einkauf.Kopien, _brett.Sicher(runde)), BrettPlaner.Frisch(_figuren, runde),
                OcrStand?.ShopAlle ?? [], _einkauf.Gesehen.ToList(), ItemLage, Serie), Store);
        }
    }

    private int? OffenerPivot(LiveRat r) =>
        r.Pivot.Empfohlen && r.PivotCompIndex is int i && i >= 0 && i < Store.Plan.Comps.Count && i != CompIndex ? i : null;

    private HashSet<string> _ratShop = [];
    private bool _ratShopOffen;

    private void MerkeRatShop(IReadOnlyCollection<string> shop)
    {
        if (!_ratShopOffen || shop.Count == 0) return;
        _ratShopOffen = false;
        _ratShop = [.. _ratShop, .. shop];
        if (CoachLaedt) { if (TeilRat is { } t) TeilRat = t with { ShopVorher = _ratShop }; }
        else if (Rat is { } r) Rat = r with { ShopVorher = _ratShop };
    }

    public List<FreischaltTipp> Freischaltungen => StartLage is not null ? [] : Freischalt.Offen(Comp, PhaseIndex, OcrStand?.Level ?? (TeilRat ?? Rat)?.Level, Runde,
        [.. _einkauf.Gesehen, .. (ItemLage?.Traeger ?? []).Where(t => t.Sicher).Select(t => t.Unit).OfType<string>(), .. ((TeilRat ?? Rat)?.Bank ?? []).OfType<BankPlatz>().Select(b => Store.FindUnit(b.Unit)?.Bild).OfType<string>()], _einkauf.Gekauft.ToList(), Store);

    public List<UnitInfo> Fehlt => (TeilRat ?? Rat) is { } r && OffenerPivot(r) is null
        ? Comp.Fehlend(r.Fehlt, OcrStand?.Level ?? r.Level, PhaseIndex, Store, _einkauf.Gekauft.Except(r.GekauftVorher).ToHashSet())
        : [];

    public bool Gesperrt
    {
        get => _gesperrt;
        set
        {
            if (Set(ref _gesperrt, value))
            {
                Settings.Gesperrt = value;
                Settings.Save();
                foreach (var w in _leisten) w.ApplyInteraction();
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
                if (value) { WarmCoach(); EngineAnstossen(); }
                else _ = Task.Run(_coach.CoolDown);
                ZeigeStellung();
                RefreshOverlays();
                if (LeisteSichtbar) ZeigeLeisten();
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

    public CoachModell MetaModell
    {
        get => _metaModell;
        set { if (Set(ref _metaModell, value)) { Settings.MetaModell = value == CoachModell.Sonnet ? "sonnet" : "opus"; Settings.Save(); } }
    }

    public bool ClaudeAktiv => Provider == AboAnbieter.Claude || (Provider == AboAnbieter.Api && ApiKey.Trim().StartsWith("sk-ant-", StringComparison.Ordinal));

    public Rang Rang
    {
        get => _rang;
        set { if (Set(ref _rang, value)) { Settings.Rang = value.Key(); Settings.Save(); WarmCoach(); } }
    }

    public CoachStil CoachStil
    {
        get => _coachStil;
        set
        {
            if (_coachStil == value) return;
            if (MitEngine || value == CoachStil.Engine) SchalteCoach(value);
            else _coachStil = value;
            Settings.CoachStil = value.Key();
            Settings.Save();
            SofortTipp = null;
            OnPropertyChanged();
            WarmCoach();
        }
    }

    public WissensBasis CoachWissen => Store.WissenFuer(CoachStil);

    public bool AnalyseAktiv
    {
        get => Settings.AnalyseAktiv;
        set { if (Settings.AnalyseAktiv == value) return; Settings.AnalyseAktiv = value; if (value) Settings.AnalyseAb = DateTime.Now; Settings.Save(); OnPropertyChanged(nameof(Analysen)); }
    }

    public bool VideoAktiv
    {
        get => Settings.VideoAktiv;
        set
        {
            if (Settings.VideoAktiv == value) return;
            Settings.VideoAktiv = value;
            Settings.Save();
            if (!value) Film.Beende();
            OnPropertyChanged(nameof(Film));
        }
    }

    public int VideosFuer
    {
        get => Math.Max(1, Settings.VideosFuer);
        set
        {
            if (Settings.VideosFuer == value) return;
            Settings.VideosFuer = value;
            Settings.Save();
            Rekorder.RaeumeAuf(Partien.Partien, VideosFuer);
            OnPropertyChanged(nameof(Film));
        }
    }

    private async Task FilmeAsync(IntPtr fenster, int prozess)
    {
        if (await Film.PflegeAsync(fenster, prozess, Language) is { } teil) Rekorder.Film(teil);
    }

    public void BeendePartie()
    {
        VergissStellung();
        Partien.Beenden();
        SchliesseMitschnitt();
    }

    private void SchliesseMitschnitt()
    {
        Rekorder.Schliesse();
        Rekorder.RaeumeAuf(Partien.Partien, VideosFuer);
        OnPropertyChanged(nameof(Analysen));
    }

    public void LoeschePartie(string id)
    {
        Partien.Loesche(id);
        Rekorder.Loesche(id);
        Analysen.Loesche(id);
    }

    public async Task BewacheAnalysenAsync(TimeSpan? takt = null)
    {
        if (_bewacht) return;
        _bewacht = true;
        while (!_ende.IsCancellationRequested)
        {
            if (AnalyseAktiv && !Partien.Laeuft && !Analysen.Beschaeftigt && IsProviderReady(Provider)
                && Analysen.Faellig(Partien, Rekorder, ab: Settings.AnalyseAb) is { } p) await AnalysiereAsync(p);
            try { await Task.Delay(takt ?? TimeSpan.FromSeconds(15), _ende.Token); } catch (OperationCanceledException) { return; }
        }
    }

    public async Task AnalysiereAsync(Partie p)
    {
        if (Analysen.Beschaeftigt || Rekorder.Lade(p.Id) is not { } m) return;
        Analysen.Laufend = p.Id;
        try
        {
            var (plan, wissen, anbieter, key, rang) = (Store.PlanFuer(p.Coach() ?? CoachStil.Normal), Store.Wissen, Provider, ApiKey, Rang);
            await Film.Fertigstellung;
            var bilder = await Task.Run(() => FilmBilder.Boegen(m, Film.Ordner, Rekorder.BildPfad) ?? Rekorder.BildBogen(m));
            if (bilder is { VideoSchwarz: true } && !Settings.FilmOhneGpu)
            {
                Film.OhneGpu = Settings.FilmOhneGpu = true;
                Settings.Save();
            }
            Analysen.Merke(await Task.Run(() => _analyseAgent.AnalysiereAsync(p, m, bilder, plan, wissen, anbieter, key, rang)));
        }
        catch (Exception e) { Analysen.Gescheitert(p.Id, CoachException.Describe(e, Language)); }
        finally { Analysen.Laufend = null; }
    }

    public Seite Seite { get => _seite; set => Set(ref _seite, value); }
    public IReadOnlyList<Verkauf> Verkauf => _verkauf;
    public IReadOnlySet<int> VerkaufSichtbar => _verkaufSichtbar;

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
                else if (Runde is { } r) Status = Lang.T($"Runde {r.Text} erkannt", $"Round {r.Text} detected", value);
                ZeigeEngineRat();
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
    public Serie? Serie { get => _serie; private set { if (Set(ref _serie, value)) RefreshOverlays(); } }
    public HudStand? OcrStand { get => _ocrStand; private set { if (Set(ref _ocrStand, value)) RefreshOverlays(); } }
    public LiveRat? Rat { get => _rat; private set { if (Set(ref _rat, value)) RefreshOverlays(); } }
    public LiveRat? TeilRat { get => _teilRat; private set { if (Set(ref _teilRat, value)) RefreshOverlays(); } }
    public string? SofortTipp { get => _sofortTipp; private set { if (Set(ref _sofortTipp, value)) RefreshOverlays(); } }
    public bool CoachLaedt { get => _coachLaedt; private set { if (Set(ref _coachLaedt, value)) RefreshOverlays(); } }
    public string? CoachFehler { get => _coachFehler; private set { if (Set(ref _coachFehler, value)) RefreshOverlays(); } }

    public (double Width, double Height) OverlayBaseSize =>
        Schmal ? (500, LiveAktiv ? 81 : 40) : (680, LiveAktiv ? 239 : 126);

    public Rectangle CurrentRegion
    {
        get
        {
            if (Settings.RegionManuell == true || _spiel is not { } g)
                return new(Settings.RegionX, Settings.RegionY, Math.Max(40, Settings.RegionW), Math.Max(20, Settings.RegionH));
            var r = SpielFeld.Runde(g.Width, g.Height);
            return new(g.X + (int)(r.X * g.Width), g.Y + (int)(r.Y * g.Height), Math.Max(40, (int)(r.W * g.Width)), Math.Max(20, (int)(r.H * g.Height)));
        }
    }

    public Rectangle? Spielfenster => _spiel;

    public System.Windows.Forms.Screen BoardScreen => _spiel is { } g ? System.Windows.Forms.Screen.FromRectangle(g) : ScreenService.ActiveScreen(CurrentRegion);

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
        Settings.BoardManuell = false;
        Settings.BoardBezug = null;
        BoardTrapez = BoardTrapez.Standard().PlacedOn(_spielFlaeche ?? NormRect.Full);
    }

    public void BoardVonHand()
    {
        Settings.BoardManuell = true;
        Settings.BoardBezug = _spielFlaeche;
        SaveBoardTrapez();
    }

    public void MerkeSpiel(Rectangle? rahmen)
    {
        if (rahmen is not { } g || g == _spiel) return;
        _spiel = g;
        var s = System.Windows.Forms.Screen.FromRectangle(g).Bounds;
        var fenster = new NormRect((g.X - s.X) / (double)s.Width, (g.Y - s.Y) / (double)s.Height, g.Width / (double)s.Width, g.Height / (double)s.Height);
        var flaeche = SpielFeld.Inhalt(g.Width, g.Height).Within(fenster);
        _spielFlaeche = flaeche;
        if (!BoardKalibrieren)
        {
            var neu = SpielFeld.Lege(BoardTrapez, Settings.BoardManuell == true, Settings.BoardBezug, flaeche);
            Settings.BoardManuell = neu.Manuell;
            Settings.BoardBezug = neu.Bezug;
            BoardTrapez = neu.Trapez;
        }
        if (_boardOverlay?.IsVisible == true) UpdateBoardVisibility();
    }

    public ItemLage? ItemLage => _gedaechtnis.Bekannt;
    public ItemRat? ItemRat => VonHand || StartLage is { Festgelegt: false } || ItemLage is not { } lage ? null : ItemPlaner.Rat(Comp, PhaseIndex, lage, Store);

    public IReadOnlyList<WerkzeugTipp> Werkzeuge => ItemLage is { } lage && ItemRat is { } rat ? ItemPlaner.Werkzeuge(lage, rat, Comp, _einkauf.Gekauft, Store, Language) : [];

    public void MerkeItems(ItemStand? stand)
    {
        if (stand is null) return;
        _gedaechtnis.Neu(stand, Comp, PhaseIndex);
        ItemsGeaendert();
        MerkeFiguren(stand, false);
    }

    private void MerkeFiguren(ItemStand? stand, bool sofort)
    {
        if (Runde is not { } runde || stand is not { ImSpiel: true, Kampf: false, Sterne.Count: >= 3 }) return;
        var sterne = stand.Sterne.Order().ToList();
        bool neu = _figuren is null || _figuren.Runde.CompareTo(runde) != 0 || !_figuren.Sterne.SequenceEqual(sterne);
        if (neu && (sofort || sterne.SequenceEqual(_figurenNeu)))
        {
            _figuren = new FigurenStand(sterne, runde);
            RefreshOverlays();
            EngineAnstossen();
        }
        _figurenNeu = sterne;
    }

    private void ItemsGeaendert()
    {
        var neu = ItemLage?.Schluessel ?? "";
        if (neu == _itemSchluessel) return;
        _itemSchluessel = neu;
        OnPropertyChanged(nameof(ItemLage));
        RefreshOverlays();
        EngineAnstossen();
    }

    private void VergissItems()
    {
        _gedaechtnis = new(Store.Items);
        ItemsGeaendert();
    }

    private void LoescheVerkauf()
    {
        _bankCts?.Cancel();
        _bankCts = null;
        _bankVorlage = null;
        if (_verkauf.Count == 0 && _verkaufSichtbar.Count == 0) return;
        _verkauf = [];
        _verkaufSichtbar = [];
        VerkaufGeaendert();
    }

    public void SetzeVerkauf(List<Verkauf> neu, BankStand vorlage)
    {
        LoescheVerkauf();
        if (neu.Count == 0) return;
        _verkauf = neu;
        _bankVorlage = vorlage;
        VerkaufGeaendert();
        if (!Laeuft) return;
        _bankCts = new CancellationTokenSource();
        _ = BewacheBankAsync(_bankCts.Token);
    }

    public void ZeigeVerkauf(BankStand? stand)
    {
        var neu = stand is null || _bankVorlage is not { } alt ? [] : _verkauf.Select(v => v.Platz).Where(p => Bank.Unveraendert(p, alt, stand)).ToHashSet();
        if (neu.SetEquals(_verkaufSichtbar)) return;
        _verkaufSichtbar = neu;
        VerkaufGeaendert();
    }

    private void VerkaufGeaendert()
    {
        OnPropertyChanged(nameof(Verkauf));
        RefreshOverlays();
        if (_boardOverlay is not null) UpdateBoardVisibility();
    }

    private async Task BewacheBankAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var region = CurrentRegion;
            BankStand? stand = null;
            try
            {
                stand = await Task.Run(async () =>
                {
                    using var bild = await GameWindow.CaptureAsync(region, ScreenService);
                    if (bild is null) return null;
                    using var img = ScreenService.ToImage(bild.Bild);
                    return Bank.Lesen(img, SpielFeld.Inhalt(img.Width, img.Height));
                }, ct);
            }
            catch (Exception e) when (IsCaptureError(e)) { }
            if (ct.IsCancellationRequested) return;
            ZeigeVerkauf(stand);
            try { await Task.Delay(800, ct); } catch (OperationCanceledException) { return; }
        }
    }

    private static bool IsCaptureError(Exception e) => e is OperationCanceledException or Win32Exception or System.Runtime.InteropServices.ExternalException or ArgumentException or InvalidOperationException;

    private async Task TrackGameAsync(CancellationToken ct)
    {
        Runde? last = null;
        DateTime? missing = null;
        while (true)
        {
            try { await Task.Delay(4000, ct); } catch (OperationCanceledException) { return; }
            if (Runde is { } r && r != last)
            {
                last = r;
                Partien.NeueRunde(r, Comp, Store.Plan.Patch, OcrStand?.Level, HpJetzt, stil: CoachStil);
            }
            Rekorder.Verbinde(Partien.Aktive);
            if (!Partien.Laeuft) continue;
            var rundeImBild = Runde;
            var region = CurrentRegion;
            var comp = Comp;
            bool faellig = Partien.BildFaellig(comp), spaet = Partien.Aktive?.Stage >= 3, erwartet = Partien.PlatzErwartet;
            (bool Da, int? Platz, byte[]? Jpg, ItemStand? Items, Pixelbild? Bild, TraitLesung? Traits) hit = default;
            try
            {
                hit = await Task.Run<(bool, int?, byte[]?, ItemStand?, Pixelbild?, TraitLesung?)>(async () =>
                {
                    using var bild = await GameWindow.CaptureAsync(region, ScreenService);
                    if (bild is null || ScreenService.IsBlack(bild.Bild)) return (false, null, null, null, null, null);
                    var img = ScreenService.ToImage(bild.Bild);
                    var items = Store.ItemLeser.Lesen(img, SpielFeld.Inhalt(img.Width, img.Height));
                    int? platz = spaet && _platzTakt.Faellig(items?.ImSpiel, erwartet) ? await ScreenService.RecognizePlacementAsync(bild.Bild) : null;
                    var jpg = platz is null && !faellig ? null : ScreenService.EncodeJpeg(img);
                    bool ruhig = items is { ImSpiel: true, Kampf: false }, behalten = ruhig || items is { ImSpiel: true, Kampf: true };
                    TraitLesung? traits = null;
                    if (ruhig && rundeImBild is not null)
                    {
                        using var tafel = ScreenService.Tafel(bild.Bild, SpielFeld.Inhalt(img.Width, img.Height));
                        if (tafel is not null) traits = await LiesTraitsAsync(tafel, img);
                    }
                    if (!behalten) img.Dispose();
                    return (true, platz, jpg, items, behalten ? img : null, traits);
                }, ct);
            }
            catch (Exception e) when (IsCaptureError(e)) { }
            if (ct.IsCancellationRequested) { hit.Bild?.Dispose(); return; }
            if (!hit.Da)
            {
                missing ??= DateTime.Now;
                if (DateTime.Now - missing > TimeSpan.FromSeconds(180)) { BeendePartie(); missing = null; }
                continue;
            }
            missing = null;
            Partien.Gesehen();
            if (VideoAktiv && Rekorder.Id is not null && GameWindow.FindWindow() is { } spiel) _ = FilmeAsync(spiel.Handle, spiel.Pid);
            MerkeItems(hit.Items);
            if (rundeImBild == Runde) MerkeBrett(hit.Traits, true);
            if (hit.Items is not null)
            {
                Rekorder.Items(ItemLage);
                Rekorder.Kampf(hit.Items.Kampf, rundeImBild);
                if (hit.Items.Kampf && rundeImBild == Runde) Spaehe();
            }
            if (hit.Bild is { } feld) Rekorder.Bild(feld, rundeImBild == Runde ? rundeImBild : null, hit.Items?.Kampf == true);
            if (hit.Platz is null && faellig && hit.Jpg is { } jpg) Partien.MerkeBild(jpg, comp);
            Partien.Gelesen(hit.Platz, () => hit.Jpg);
            if (!Partien.Laeuft) SchliesseMitschnitt();
        }
    }

    public Updater Update { get; } = Updater.FuerDieseApp();
    private DateTime? _updateGesucht;

    public bool AutoUpdate
    {
        get => Settings.AutoUpdate;
        set
        {
            if (Settings.AutoUpdate == value) return;
            Settings.AutoUpdate = value;
            Settings.Save();
            OnPropertyChanged(nameof(Update));
        }
    }

    public bool IstFest(Comp c) => c.Quelle is not null && Settings.FesteComps.Contains(c.Quelle);

    public void SchalteFest(Comp c)
    {
        if (c.Quelle is null) return;
        if (!Settings.FesteComps.Remove(c.Quelle)) Settings.FesteComps.Add(c.Quelle);
        Settings.Save();
        OnPropertyChanged(nameof(Comp));
    }

    public async Task BewacheUpdatesAsync()
    {
        while (!_ende.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(_updateGesucht is null ? 10 : 60), _ende.Token); } catch (OperationCanceledException) { return; }
            if (Partien.Laeuft)
            {
                if (Update.Beschaeftigt) { Update.Unterbrich(); _updateGesucht = null; }
                continue;
            }
            if (!AutoUpdate || _updateGesucht is { } z && DateTime.Now - z < TimeSpan.FromMinutes(30)) continue;
            _updateGesucht = DateTime.Now;
            await Update.SucheAsync(vonHand: false);
        }
    }

    public void UpdateBeimBeenden(bool neustart)
    {
        Update.Unterbrich();
        if (!Update.Bereit || !neustart && !AutoUpdate) return;
        Update.Einspielen(neustart);
    }

    public bool CompSuche
    {
        get => Settings.CompSuche;
        set
        {
            if (Settings.CompSuche == value) return;
            Settings.CompSuche = value;
            Settings.Save();
            OnPropertyChanged();
            PruefeStart();
            ZeigeEngineRat();
            EngineAnstossen();
        }
    }

    public StartLage? StartLage => _startLage;
    public IReadOnlyList<Sichtung> Sichtungen => _sichtungen;
    public string? SpaeherFehler { get; private set; }

    public RivalenWarnung? RivalenWarnung => _startLage is null || _compFest
        ? Rivalen.Warnung(_sichtungen, Comp, Runde, OcrStand?.Gold, Wechsel is not null) is { } w ? w with { Ziel = Ausweg } : null
        : null;

    private int Ausweg => AugmentPlaner.Ausweg(Augments, Store.Plan.Comps, CompIndex, Store.Strategie, BauartGesperrt);

    private List<string> Gebaut => Bauart.Gebaut((ItemLage?.Lager ?? []).Concat((ItemLage?.Traeger ?? []).SelectMany(t => t.Items)), EigenerStand, Store.Items);

    private List<int> BauartGesperrt => Bauart.Gesperrt(Gebaut, Store.Plan.Comps, CompIndex, Store.Traits.Rollen);

    public IReadOnlyList<GewaehltesAugment> Augments => _augments.Genommen;

    public IReadOnlyList<AugmentUrteil> AugmentWahl => Bewerte(_augments.Angebot);

    private List<AugmentUrteil> Bewerte(IReadOnlyList<AugmentKarte> karten) => karten.Count == 0 ? []
        : AugmentPlaner.Bewerte(karten, Runde, Store.Plan.Comps, _startLage?.Passung ?? [], CompIndex, _compFest || !CompSuche, Store.Strategie);

    private LiveRat Saeubere(LiveRat r)
    {
        var ohne = AugmentPlaner.OhneWiderspruch(Freischalt.Saeubere(ItemSperre.Saeubere(r, Comp, ItemLage, Store, Language), Freischaltungen, Store), Augments, Store.Plan.Comps, CompIndex, Runde, Store.Strategie, Language);
        return Bauart.OhneWiderspruch(ohne, Gebaut, Store.Plan.Comps, CompIndex, Store, Language);
    }

    public List<StartPassung> Bindung => StartPlaner.Passung(Store.Plan.Comps, _einkauf.Gekauft.ToList(), [], StartPlaner.Komponenten(ItemLage, Store.Items), _augments.Genommen, Store.Strategie);

    private bool Bleibt(int ziel)
    {
        var bindung = Bindung;
        return Planbindung.Gebunden(CompIndex, bindung) && !Planbindung.KlarBesser(ziel, CompIndex, bindung);
    }

    private LiveRat PruefePlan(LiveRat rat, bool zaehle)
    {
        if (_startLage is not null || Runde is not { } runde) return rat;
        var ziel = PivotVerlauf.Ziel(rat, CompIndex, Store.Plan.Comps.Count);
        int stimmen = ziel is int z ? _planStimmen.Mit(z, runde.Text) : 0;
        if (zaehle) _planStimmen.Merke(ziel, runde.Text);
        if (ziel is not int neu) return rat;
        var bindung = Bindung;
        return stimmen >= Planbindung.Noetig(neu, CompIndex, bindung, _compFest, RivalenWarnung?.Rat == RivalenRat.Wechseln)
            ? rat : Planbindung.Halte(rat, CompIndex, neu, bindung, Store.Plan.Comps, Store, Language, BrettLage?.Erlaubt);
    }

    public void MerkeAugments(Runde runde, IReadOnlyList<AugmentKarte> karten)
    {
        int vorher = _augments.Genommen.Count;
        if (!_augments.Neu(runde, karten, k => Bewerte(k).FirstOrDefault()?.Karte.Info)) return;
        AugmentsGeaendert(_augments.Genommen.Count > vorher);
    }

    public void AugmentWeiter()
    {
        if (_augments.Weiter()) AugmentsGeaendert(true);
    }

    private void AugmentsGeaendert(bool gewaehlt)
    {
        PruefeStart();
        if (gewaehlt && Wechsel is null && _startLage is { Festgelegt: false } l && AugmentPlaner.Folge(_augments.Genommen, Store.Plan.Comps, l.Passung, CompIndex, Store.Strategie) is int ziel && !Bleibt(ziel))
        {
            StelleUm(ziel);
            Settings.CompIndex = CompIndex;
            Settings.Save();
        }
        OnPropertyChanged(nameof(Augments));
        RefreshOverlays();
        EngineAnstossen();
        if (gewaehlt && LiveAktiv) TriggerLiveAnalysis("Augment");
    }

    private async Task AchteAufKlickAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (_augmentFeld is { } s && NativeWin32.Klickpunkt() is { } p)
                _ = _dispatcher.BeginInvoke(() => _augments.Klick((p.X - s.Left) / (double)s.Width, (p.Y - s.Top) / (double)s.Height));
            try { await Task.Delay(_augmentFeld is null ? 400 : 30, ct); } catch (OperationCanceledException) { return; }
        }
    }

    public void PruefeStart()
    {
        bool fest = _compFest || !CompSuche;
        var neu = !MitEngine && StartPlaner.Frueh(Runde, fest) && Wechsel is null
            ? StartPlaner.Lage(Store.Plan.Comps, Store, Store.Wissen.ForPlan(Store.Plan.Patch).Starter ?? [], _einkauf.Gekauft.ToList(), OcrStand?.ShopAlle ?? [], ItemLage, fest ? CompIndex : null, _augments.Genommen)
            : null;
        if (neu?.Schluessel == _startLage?.Schluessel) return;
        _startLage = neu;
        OnPropertyChanged(nameof(StartLage));
        RefreshOverlays();
    }

    public bool UebernimmStart(LiveRat rat)
    {
        if (_startLage is not { Festgelegt: false } lage || rat.Start?.Comp is not int ziel || ziel < 0 || ziel >= Store.Plan.Comps.Count) return false;
        if (AugmentPlaner.Gesperrt(Augments, Store.Plan.Comps, CompIndex, Store.Strategie).Contains(ziel) || BauartGesperrt.Contains(ziel)) return false;
        bool sicher = StartPlaner.Traegt(ziel, lage) || _startStimme == ziel;
        _startStimme = ziel;
        if (!sicher || ziel == CompIndex || Bleibt(ziel)) return false;
        StelleUm(ziel);
        Settings.CompIndex = CompIndex;
        Settings.Save();
        return true;
    }

    public void Gesichtet(Sichtung s)
    {
        _sichtungen = Rivalen.Merke(s, _sichtungen);
        OnPropertyChanged(nameof(Sichtungen));
        RefreshOverlays();
        EngineAnstossen();
    }

    private void Spaehe()
    {
        if (!LiveAktiv || Runde is not { } runde || !Rivalen.Faellig(runde, Comp) || !IsProviderReady(Provider)) return;
        var (zahl, zeit) = _gespaeht is { } g && g.Runde == runde ? (g.Zahl, g.Zeit) : (0, DateTime.MinValue);
        if (zahl >= 2 || DateTime.UtcNow - zeit <= TimeSpan.FromSeconds(15)) return;
        _gespaeht = (runde, zahl + 1, DateTime.UtcNow);
        _ = SpaeheAsync(runde, Comp, Provider, Modell, ApiKey, CurrentRegion, _ende.Token);
    }

    private async Task SpaeheAsync(Runde runde, Comp comp, AboAnbieter anbieter, CoachModell modell, string key, Rectangle region, CancellationToken ct)
    {
        int partie = _partie;
        try
        {
            var jpeg = await Task.Run(async () =>
            {
                using var bild = await GameWindow.CaptureAsync(region, ScreenService);
                if (bild is null || ScreenService.IsBlack(bild.Bild)) return null;
                var faden = System.Threading.Thread.CurrentThread;
                var rang = faden.Priority;
                faden.Priority = System.Threading.ThreadPriority.BelowNormal;
                try
                {
                    using var img = ScreenService.ToImage(bild.Bild);
                    using var bogen = Rivalen.Bogen(img, SpielFeld.Inhalt(img.Width, img.Height), comp, Store);
                    return Convert.ToBase64String(ScreenService.EncodeJpeg(bogen, 1920, 80));
                }
                finally { faden.Priority = rang; }
            }, ct);
            if (jpeg is null) return;
            var frage = $"Runde {runde.Text}. Gesucht: {string.Join(", ", Rivalen.Kern(comp).Select(u => u.Name))}.";
            var antwort = await Task.Run(() => _spaeher.SiehAsync(anbieter, modell, key, Rivalen.Auftrag, frage, jpeg, ct), ct);
            if (partie != _partie) return;
            if (Rivalen.Lies(antwort, runde, comp, Store) is { } s && comp.Name == Comp.Name) Gesichtet(s);
            SpaeherFehler = null;
        }
        catch (Exception e) { SpaeherFehler = e.Message; }
    }

    private void VergissPartie()
    {
        _compFest = false;
        _vonHandGewechselt = false;
        _startStimme = null;
        _planStimmen = new();
        _startLage = null;
        _sichtungen = [];
        _augments = new();
        _augmentFeld = null;
        _gespaeht = null;
        _partie++;
        _spaeher.CancelRunning();
        OnPropertyChanged(nameof(StartLage));
        OnPropertyChanged(nameof(Sichtungen));
    }

    public void SelectComp(int index)
    {
        _compFest = Runde is not null;
        _pivot.Vergiss();
        _vonHandGewechselt = false;
        _engineStand.Quittiere();
        CompIndex = index;
        MerkeIndex();
        if (MitEngine) _engineAnfang = Comp.Quelle;
        Kopiert = false;
        PhaseIndex = Runde is not null ? Comp.IndexForRound(Runde) : 0;
        VonHand = false;
        if (!MitEngine) Rat = null;
        LoescheVerkauf();
        CoachFehler = null;
        if (OcrStand is not null)
            ShopTreffer = ShopAbgleich.Matches(OcrStand, Comp, PhaseIndex, Store);
        PruefeStart();
        ZeigeEngineRat();
        EngineAnstossen();
    }

    public void TogglePivot()
    {
        if (MitEngine)
        {
            SchalteEnginePivot();
            return;
        }
        int count = Store.Plan.Comps.Count;
        if (Rat is not null && PivotVerlauf.Ziel(Rat, CompIndex, count) is int ziel) Wechsle(ziel);
        else if (_pivot.Zurueck(CompIndex) is int alt)
        {
            StelleUm(alt);
            MerkeWechsel();
        }
        else Wechsle(Ausweg);
        Rat = null;
        LoescheVerkauf();
        CoachFehler = null;
        if (OcrStand is not null)
            ShopTreffer = ShopAbgleich.Matches(OcrStand, Comp, PhaseIndex, Store);
    }

    private void StelleUm(int ziel)
    {
        _planStimmen = new();
        var ab = Runde.FromPhase(CurrentPhase.Ab) ?? new Runde(2, 1);
        var stand = VonHand ? ab : (Runde ?? ab);
        CompIndex = ziel;
        Kopiert = false;
        PhaseIndex = Comp.IndexForRound(stand);
        if (OcrStand is not null)
            ShopTreffer = ShopAbgleich.Matches(OcrStand, Comp, PhaseIndex, Store);
    }

    private void Wechsle(int ziel)
    {
        int von = CompIndex;
        if (ziel == von) return;
        StelleUm(ziel);
        _pivot.Gewechselt(von, ziel, Runde?.Text ?? CurrentPhase.Ab, DateTime.UtcNow);
        MerkeWechsel();
    }

    private bool UebernimmPivot(LiveRat rat)
    {
        if (PivotVerlauf.Ziel(rat, CompIndex, Store.Plan.Comps.Count) is not int ziel || !_pivot.VonSelbst(ziel, Runde)) return false;
        Wechsle(ziel);
        return true;
    }

    private void MerkeWechsel()
    {
        if (Planwahl.Gespeichert(Settings, MitEngine) != Wechsel)
        {
            Planwahl.MerkeWechsel(Settings, MitEngine, Wechsel);
            Settings.Save();
        }
        OnPropertyChanged(nameof(Wechsel));
        RefreshOverlays();
    }

    private void MerkeSerie(Serie? neu)
    {
        if (neu is null || !_serieGedaechtnis.Gilt(neu, Runde)) return;
        Serie = neu;
        Rekorder.Serie(neu);
    }

    private void NeuePartie()
    {
        if (Wechsel is { } w && w.Anfang >= 0 && w.Anfang < Store.Plan.Comps.Count) CompIndex = w.Anfang;
        _pivot.Vergiss();
        _history.Clear();
        _lastHp = null;
        _einkauf = new();
        _serieGedaechtnis = new();
        _brett = new();
        OnPropertyChanged(nameof(BrettKenntnis));
        _figuren = null;
        _figurenNeu = [];
        Serie = null;
        VergissItems();
        VergissPartie();
        Rat = null;
        MerkeWechsel();
        VergissEngine();
        VergissStellung();
    }

    public void CopyTeamCode() { Clipboard.SetText(Comp.Code); Kopiert = true; }

    private void EnsureWindows()
    {
        if (_leisten.Count == 0) _leisten.AddRange([new(this, OverlayTeil.Coach), new(this, OverlayTeil.Plan)]);
        _regionWindow ??= new RegionWindow(this);
        _boardOverlay ??= new BoardOverlayWindow(this);
    }

    public NormRect SpielFlaeche => _spielFlaeche ?? NormRect.Full;

    public void UpdateBoardVisibility()
    {
        EnsureWindows();
        _boardOverlay!.FitToActiveScreen();
        _boardOverlay.ApplyInteraction();
        _boardOverlay.RenderBoard();
        if ((Laeuft && (Brettmarken || !MitEngine && _verkaufSichtbar.Count > 0 || StellungRat is { Passt: false } || Gelesen is not null)) || BoardKalibrieren)
        {
            _boardOverlay.Show();
            if (Laeuft) foreach (var w in _leisten.Where(w => w.IsVisible)) w.Topmost = true;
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
            Status = Lang.T("4 orange Ecken aufs 4×7 Board ziehen oder Auto klicken", "Drag 4 orange corners onto your 4×7 board or click Auto", Language);
        }
        else
        {
            SaveBoardTrapez();
            Status = Lang.T("Board-Position gespeichert (Alt+B)", "Board position saved (Alt+B)", Language);
        }
        UpdateBoardVisibility();
    }

    public void DetectBoardViaVision()
    {
        if (GameWindow.FindBounds() is not { } game)
        {
            Status = Lang.T("TFT-Fenster nicht gefunden, deine Kalibrierung bleibt. Im Spiel erneut versuchen.", "TFT window not found, your calibration stays. Try again in game.", Language);
            return;
        }
        MerkeSpiel(game);
        ResetBoardTrapez();
        BoardAktiv = true;
        UpdateBoardVisibility();
        Status = Lang.T("Board am Spielfenster ausgerichtet", "Board aligned with the game window", Language);
    }

    public void RunMetaResearchAgent()
    {
        if (MetaLaedt) return;
        MetaLaedt = true;
        MetaStatus = Lang.T($"Starte Meta-Research-Agent ({Provider.Title()})…", $"Starting Meta Research Agent ({Provider.Title()})…", Language);
        var p = Provider;
        var m = ClaudeAktiv ? MetaModell : Modell;
        var rang = Rang;
        var k = ApiKey;
        var l = Language;
        var fest = Settings.FesteComps.ToArray();

        _ = Task.Run(async () =>
        {
            try
            {
                var newPlan = await _metaAgent.UpdateMetaAsync(Store, p, m, k, l, rang, fest,
                    msg => _dispatcher.InvokeAsync(() => { if (MetaLaedt) MetaStatus = msg; }), CancellationToken.None);
                await _dispatcher.InvokeAsync(() =>
                {
                    var before = Comp.Name;
                    var alt = Store.AlterPlan;
                    Store.SaveUserPlan(newPlan);
                    AlterPlanGeaendert(alt, before);
                    MetaLaedt = false;
                    MetaStatus = Lang.T($"Aktualisiert von {newPlan.Quelle}: Patch {newPlan.Patch} ({newPlan.Comps.Count} Comps, Stand {newPlan.Stand})",
                        $"Updated from {newPlan.Quelle}: Patch {newPlan.Patch} ({newPlan.Comps.Count} comps, {newPlan.Stand})", Language);
                    Status = Lang.T($"Meta aktualisiert (Patch {newPlan.Patch})", $"Meta updated (patch {newPlan.Patch})", Language);
                });
            }
            catch (Exception ex)
            {
                await _dispatcher.InvokeAsync(() => { MetaLaedt = false; MetaStatus = CoachException.Describe(ex, Language); Status = MetaStatus; });
            }
        });
    }

    public void RestoreDefaultMeta()
    {
        var before = Comp.Name;
        var alt = Store.AlterPlan;
        Store.RestoreDefaultPlan();
        AlterPlanGeaendert(alt, before);
        MetaStatus = Lang.T($"Standard-Meta wiederhergestellt (Patch {Store.AlterPlan.Patch})", $"Default meta restored (Patch {Store.AlterPlan.Patch})", Language);
        Status = MetaStatus;
    }

    private void AlterPlanGeaendert(Plan vorher, string comp)
    {
        if (!MitEngine)
        {
            PlanChanged(comp);
            return;
        }
        ScreenService.ClearImageCache();
        Planwahl.NachUpdate(Settings, vorher, Store.AlterPlan);
        Settings.Save();
        RefreshOverlays();
    }

    private void PlanChanged(string previousComp)
    {
        bool wasChecking = CoachLaedt;
        AbortCoach();
        ScreenService.ClearImageCache();
        _pivot.Vergiss();
        MerkeWechsel();
        int same = Store.Plan.Comps.FindIndex(c => c.Name == previousComp);
        CompIndex = same >= 0 ? same : Math.Min(CompIndex, Store.Plan.Comps.Count - 1);
        Settings.CompIndex = CompIndex;
        Settings.Save();
        VonHand = false;
        PhaseIndex = Runde is not null ? Comp.IndexForRound(Runde) : 0;
        Rat = null;
        _startStimme = null;
        _sichtungen = [];
        LoescheVerkauf();
        Kopiert = false;
        ShopTreffer = OcrStand is null ? new() : ShopAbgleich.Matches(OcrStand, Comp, PhaseIndex, Store);
        OnPropertyChanged(nameof(Comp));
        OnPropertyChanged(nameof(CurrentPhase));
        PruefeStart();
        RefreshOverlays();
        if (wasChecking && LiveAktiv) TriggerLiveAnalysis("Meta");
    }

    private void AbortCoach()
    {
        _coachRun++;
        _coachCts?.Cancel();
        _coachCts = null;
        CoachLaedt = false;
        TeilRat = null;
        SofortTipp = null;
    }

    public void Start()
    {
        if (Wechsel is { } w && !w.Gilt(Store.Plan.Comps.Count)) NeuePartie();
        EnsureWindows();
        Runde = null;
        VonHand = false;
        PhaseIndex = 0;
        Rat = null;
        ShopTreffer = new();
        OcrStand = null;
        _hudAlteRunde = null;
        CoachFehler = null;
        _history.Clear();
        _lastHp = null;
        _einkauf = new();
        _serieGedaechtnis = new();
        _brett = new();
        OnPropertyChanged(nameof(BrettKenntnis));
        _figuren = null;
        _figurenNeu = [];
        Serie = null;
        VergissItems();
        VergissPartie();
        VergissEngine();
        VergissStellung();
        _engineAnfang = MitEngine ? Planwahl.Anfang(Settings, Store.Plan, _uebernommen) : null;
        _spiel = null;
        LoescheVerkauf();
        Laeuft = true;

        ZeigeLeisten();
        UpdateBoardVisibility();
        RefreshOverlays();

        Status = !ScreenService.OcrReady
            ? Lang.T("Windows-Texterkennung fehlt: in den Windows-Einstellungen unter Sprache „Englisch (USA)“ hinzufügen, dann App neu starten.", "Windows text recognition is missing: add English (United States) under Language in Windows Settings, then restart the app.", Language)
            : LiveAktiv
            ? Lang.T("Suche Runde & Shop (Live-Coach aktiv)", "Scanning round & shop (Live Coach active)", Language)
            : Lang.T("Suche die Rundenanzeige", "Scanning round indicator", Language);

        _loopCts?.Cancel();
        _loopCts = new CancellationTokenSource();
        _ = RunScanLoopAsync(_loopCts.Token);
        _ = TrackGameAsync(_loopCts.Token);
        _ = BewacheStellungAsync(_loopCts.Token);
        var klickCt = _loopCts.Token;
        _ = Task.Run(() => AchteAufKlickAsync(klickCt));
        _ = Task.Run(() => AchteAufRechtsklickAsync(klickCt));
        WarmCoach();
    }

    private void WarmCoach()
    {
        if (!Laeuft || !LiveAktiv || Provider != AboAnbieter.Claude) return;
        var (model, plan, lang, wissen, rang) = (Modell, Store.Plan, Language, CoachWissen, Rang);
        if (MitEngine)
        {
            var system = MitSystem();
            _ = Task.Run(() => _mitCoach.MitspielerWarm(model, system));
            return;
        }
        _ = Task.Run(() => _coach.WarmUp(model, plan, lang, wissen, rang, ItemSperre.Block(plan.Comps, Store)));
    }

    public void Stop()
    {
        if (Einrichten) ToggleRegionSetup();
        if (BoardKalibrieren) ToggleBoardCalibration();
        _loopCts?.Cancel();
        _loopCts = null;
        AbortCoach();
        _coach.CancelRunning();
        _coach.CoolDown();
        VergissMitspieler();
        _spaeher.CancelRunning();
        _rechner?.Vergiss();
        VergissStellung();
        LoescheVerkauf();
        BeendePartie();
        VersteckeLeisten();
        _boardOverlay?.Hide();
        Laeuft = false;
        Status = Lang.T("Bereit", "Ready", Language);
    }

    public void ToggleRegionSetup()
    {
        EnsureWindows();
        Einrichten = !Einrichten;
        foreach (var w in _leisten) w.ApplyInteraction();
        if (Einrichten)
        {
            ZeigeLeisten();
            _regionWindow!.LoadFromSettings();
            _regionWindow.Show();
            Status = Lang.T("Orangen Rahmen um die Rundenanzeige ziehen, dann Fertig", "Place orange frame over round indicator, then Done", Language);
        }
        else
        {
            Settings.RegionManuell = true;
            _regionWindow!.SaveToSettings();
            _regionWindow.Hide();
            if (!Laeuft) VersteckeLeisten();
            Status = Laeuft ? Lang.T("Suche die Rundenanzeige", "Scanning round indicator", Language) : Lang.T("Lage gespeichert", "Position saved", Language);
        }
    }

    public Lage? CoachRechteck => _leisten.FirstOrDefault(w => w.Teil == OverlayTeil.Coach && w.IsVisible)?.Rechteck;

    private void SyncLeisten() { foreach (var w in _leisten) w.SyncBounds(); }

    private void VersteckeLeisten() { foreach (var w in _leisten) w.Hide(); }

    private void ZeigeLeisten()
    {
        foreach (var w in _leisten.AsEnumerable().Reverse())
        {
            if (w.Teil == OverlayTeil.Coach && !LiveAktiv) { w.Hide(); continue; }
            w.SyncBounds();
            w.Show();
            w.ApplyInteraction();
        }
        foreach (var w in _leisten.Where(w => w.Teil == OverlayTeil.Plan)) w.RenderState();
    }

    public Lage OverlayLage(OverlayTeil teil)
    {
        var s = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        var coach = new Lage(Settings.OverlayLeft ?? s.Left + 68, Settings.OverlayTop ?? s.Top + 42, Fensterlage.Breite(Settings.OverlayWidth <= 0 ? 650 : Settings.OverlayWidth), Fensterlage.Hoehe(Settings.OverlayHeight <= 0 ? 385 : Settings.OverlayHeight));
        if (teil == OverlayTeil.Coach) return coach;
        if (Settings is not { PlanLeft: { } x, PlanTop: { } y, PlanWidth: > 0, PlanHeight: > 0 })
        {
            var l = Fensterlage.Plan(coach, new Lage(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight), Skala);
            (Settings.PlanLeft, Settings.PlanTop, Settings.PlanWidth, Settings.PlanHeight) = (l.X, l.Y, l.B, l.H);
            Settings.Save();
            return l;
        }
        return new Lage(x, y, Fensterlage.Breite(Settings.PlanWidth), Fensterlage.Hoehe(Settings.PlanHeight));
    }

    public void SaveOverlayBounds(OverlayTeil teil, double left, double top, double width, double height)
    {
        if (Schmal) width = OverlayLage(teil).B;
        if (teil == OverlayTeil.Coach)
            (Settings.OverlayLeft, Settings.OverlayTop, Settings.OverlayWidth, Settings.OverlayHeight) = (left, top, Fensterlage.Breite(width), Fensterlage.Hoehe(height));
        else
            (Settings.PlanLeft, Settings.PlanTop, Settings.PlanWidth, Settings.PlanHeight) = (left, top, Fensterlage.Breite(width), Fensterlage.Hoehe(height));
        Settings.Save();
    }

    private async Task RunScanLoopAsync(CancellationToken ct)
    {
        var debouncer = new Bestaetigung();
        while (!ct.IsCancellationRequested)
        {
            var pause = TimeSpan.FromMilliseconds(1500);
            if (!Einrichten)
            {
                try
                {
                    var game = await Task.Run(GameWindow.FindBounds, ct);
                    MerkeSpiel(game);
                    var region = CurrentRegion;
                    Runde? readRound;
                    using (var regionBmp = ScreenService.CaptureRegion(region))
                        readRound = await _rundenLeser.LiesAsync(ScreenService.Grau(regionBmp), DateTime.Now, () => ScreenService.RecognizeRoundAsync(regionBmp));
                    if (ct.IsCancellationRequested) return;

                    var confirmed = debouncer.Next(readRound);
                    bool wechselt = confirmed is not null && confirmed != Runde;
                    pause = debouncer.Pause(Runde, wechselt);
                    if (confirmed is not null && wechselt)
                    {
                        await _dispatcher.InvokeAsync(() =>
                        {
                            ApplyRound(confirmed);
                            if (LiveAktiv && AutoBeiRunde)
                                TriggerLiveAnalysis(Lang.T($"Runde {confirmed.Text}", $"Round {confirmed.Text}", Language), delaySeconds: 1.0);
                        });
                    }

                    if (LiveAktiv && Runde is { } ar && (AugmentLeser.IstRunde(ar) || _augments.Angebot.Count > 0))
                    {
                        var spiel = game ?? ScreenService.ActiveScreen(region).Bounds;
                        var karten = await ScreenService.RecognizeAugmentsAsync(spiel, Store.Strategie);
                        if (ct.IsCancellationRequested) return;
                        await _dispatcher.InvokeAsync(() =>
                        {
                            MerkeAugments(ar, karten);
                            _augmentFeld = _augments.Angebot.Count > 0 ? spiel : null;
                        });
                        if (karten.Count > 0) pause = TimeSpan.FromMilliseconds(500);
                    }

                    if (LiveAktiv)
                    {
                        LiesEngineHp(game ?? ScreenService.ActiveScreen(region).Bounds);
                        HudStand hud;
                        Serie? serie = null;
                        using (var strip = ScreenService.CaptureShopStrip(game ?? ScreenService.ActiveScreen(region).Bounds))
                        {
                            hud = await _shopLeser.LiesAsync(ScreenService.Grau(strip), DateTime.Now, () => ScreenService.RecognizeShopAndHudAsync(strip, Store, MitEngine));
                            if ((hud.Level is not null || hud.Gold is not null) && DateTime.Now - _serieGeprueft > TimeSpan.FromSeconds(5))
                            {
                                using var farbig = ScreenService.ToImage(strip);
                                serie = await ScreenService.RecognizeStreakAsync(strip, farbig, SerieLeser.Streifen);
                                if (serie is not null) _serieGeprueft = DateTime.Now;
                            }
                        }
                        if (ct.IsCancellationRequested) return;
                        await _dispatcher.InvokeAsync(() =>
                        {
                            _einkauf.Neu(hud.ShopAlle);
                            Rekorder.Hud(hud);
                            MerkeSerie(serie);
                            MerkeRatShop(hud.ShopAlle);
                            LiesEngineHud(hud);
                            if (!hud.Gleicht(OcrStand)) OcrStand = hud;
                            if (readRound == Runde) _hudAlteRunde = hud;
                            var treffer = ShopAbgleich.Matches(hud, Comp, PhaseIndex, Store);
                            if (!treffer.SequenceEqual(ShopTreffer)) ShopTreffer = treffer;
                            PruefeStart();
                            EngineAnstossen();
                        });
                    }
                }
                catch { if (ct.IsCancellationRequested) return; }
            }
            try { await Task.Delay(pause, ct); } catch (OperationCanceledException) { return; }
        }
    }

    public void ApplyRound(Runde r)
    {
        if (r != Runde) LoescheVerkauf();
        if (PivotVerlauf.NeuePartie(r, Runde, Wechsel)) NeuePartie();
        if (r != Runde)
        {
            _engineHud.NeueRunde(DateTime.UtcNow);
            _engineStand.NeueRunde();
            _hpTakt.NeueRunde(DateTime.UtcNow);
            _kopienRundenStart = new(_einkauf.Kopien);
            if (MitEngine) VonHand = false;
        }
        Runde = r;
        _stellung?.NeueRunde(r);
        ZeigeStellung();
        PrognoseNeueRunde(r);
        Rekorder.NeueRunde(r, Comp);
        int idx = Comp.IndexForRound(r);
        if (!VonHand) PhaseIndex = idx;
        PruefeStart();
        Status = Lang.T($"Runde {r.Text} erkannt", $"Round {r.Text} detected", Language);
    }

    private async Task<HudStand?> WarteAufShopAsync(TimeSpan hoechstens, HudStand? alt, HudStand? vorher, Rectangle region, CancellationToken ct)
    {
        var uhr = System.Diagnostics.Stopwatch.StartNew();
        var leser = new Lesespeicher<HudStand>();
        while (hoechstens - uhr.Elapsed is var rest && rest > TimeSpan.FromMilliseconds(20))
        {
            await Task.Delay(rest < TimeSpan.FromMilliseconds(200) ? rest : TimeSpan.FromMilliseconds(200), ct);
            if (alt is null || hoechstens - uhr.Elapsed < TimeSpan.FromMilliseconds(100)) continue;
            HudStand hud;
            try
            {
                using var strip = ScreenService.CaptureShopStrip(GameWindow.FindBounds() ?? ScreenService.ActiveScreen(region).Bounds);
                hud = await leser.LiesAsync(ScreenService.Grau(strip), DateTime.Now, () => ScreenService.RecognizeShopAndHudAsync(strip, Store, MitEngine));
            }
            catch (Exception e) when (e is not OperationCanceledException) { continue; }
            if (hud.Steht(vorher, alt)) return hud;
            vorher = hud;
        }
        return null;
    }

    public void TriggerLiveAnalysis(string reason, double delaySeconds = 0)
    {
        if (!LiveAktiv) return;
        EnsureWindows();
        if (!Laeuft)
        {
            ZeigeLeisten();
        }

        AbortCoach();
        if (MitEngine)
        {
            FrageEngineKi(reason, delaySeconds);
            return;
        }
        _coachCts = new CancellationTokenSource();
        var ct = _coachCts.Token;
        int run = _coachRun;
        int targetComp = CompIndex;
        var region = CurrentRegion;
        var (hudAlt, hudVorher) = (_hudAlteRunde, OcrStand);

        CoachFehler = null;
        CoachLaedt = true;
        Status = Lang.T($"Live-Coach ({Provider.Short()}) prüft ({reason})…", $"Live Coach ({Provider.Short()}) checking ({reason})…", Language);
        if (Runde is not null && Rat?.Runde != Runde.Text)
            SofortTipp = Wissen.Instant(SpielLage.For(Runde, OcrStand?.Level, OcrStand?.Gold, _lastHp, Comp, Serie), CoachWissen.ForPlan(Store.Plan.Patch).ForRank(Rang))?.Text(Language);

        bool Current() => run == _coachRun && CompIndex == targetComp;

        _ = Task.Run(async () =>
        {
            try
            {
                if (delaySeconds > 0 && await WarteAufShopAsync(TimeSpan.FromSeconds(delaySeconds), hudAlt, hudVorher, region, ct) is { } neu)
                    await _dispatcher.InvokeAsync(() => { if (Current() && !neu.Gleicht(OcrStand)) OcrStand = neu; });
                using var bild = await GameWindow.CaptureForCoachAsync(region, ScreenService);
                using var img = ScreenService.ToImage(bild.Bild);
                var jpegLauf = Task.Run(() => Convert.ToBase64String(ScreenService.EncodeJpeg(img)));
                var itemLauf = Task.Run(() => Store.ItemLeser.Lesen(img, SpielFeld.Inhalt(img.Width, img.Height)));
                using var tafel = ScreenService.Tafel(bild.Bild, SpielFeld.Inhalt(img.Width, img.Height));
                var tafelLauf = tafel is null ? Task.FromResult<TraitLesung?>(null) : Task.Run(() => LiesTraitsAsync(tafel, img));
                var serieLauf = ScreenService.RecognizeStreakAsync(bild.Bild, img);
                await Task.WhenAll(jpegLauf, itemLauf, serieLauf, tafelLauf);
                var (jpgB64, items, serie) = (jpegLauf.Result, itemLauf.Result, serieLauf.Result);
                var aufnahme = Bank.Aufnahme(img, SpielFeld.Inhalt(img.Width, img.Height));
                using var streifen = aufnahme?.Streifen;
                var stand = aufnahme?.Stand;
                ct.ThrowIfCancellationRequested();

                HashSet<string> gekauft = [];
                List<Traeger> gefragt = [];
                var req = await _dispatcher.InvokeAsync(() =>
                {
                    gekauft = [.. _einkauf.Gekauft];
                    _ratShop = [.. OcrStand?.ShopAlle ?? []];
                    _ratShopOffen = true;
                    MerkeItems(items);
                    MerkeFiguren(items, true);
                    MerkeBrett(tafelLauf.Result, items is { ImSpiel: true, Kampf: false });
                    if (OcrStand is not null) MerkeSerie(serie);
                    gefragt = items is null ? [] : _gedaechtnis.Fraglich;
                    var bank = aufnahme is null ? null : new BankAnfrage(aufnahme.Streifen, img, aufnahme.Stand, gekauft);
                    return new CoachRequest(jpgB64, targetComp, PhaseIndex, Runde, OcrStand, _history.ToList(), Provider, Modell, ApiKey, Language, _lastHp, Rat, Rang, bank, Wechsel, ItemLage, gefragt, Fehlt, StartLage, RivalenWarnung, [.. _augments.Genommen], AugmentWahl, Bindung, CoachStil, Freischaltungen, Serie, BrettLage);
                });
                var result = await _coach.AnalyzeAsync(req, Store, ct,
                    teil => _dispatcher.InvokeAsync(() => { if (Current() && CoachLaedt) TeilRat = PruefePlan(Saeubere(teil), false) with { ShopVorher = _ratShop }; }));

                await _dispatcher.InvokeAsync(() =>
                {
                    if (!Current()) return;
                    result = PruefePlan(Saeubere(result), true);
                    SofortTipp = null;
                    Rat = result with { GekauftVorher = gekauft, ShopVorher = _ratShop };
                    TeilRat = null;
                    if (result.Traeger.Count > 0)
                    {
                        _gedaechtnis.Benannt(gefragt, result.Traeger, Store.ChampionKey);
                        ItemsGeaendert();
                    }
                    CoachFehler = null;
                    if (stand is not null)
                    {
                        var geschuetzt = ClaudeCoach.Schutz(Comp, req.ActivePhaseIndex, result, Store.Plan.Comps);
                        if (req.Start is { } start) geschuetzt.UnionWith(StartPlaner.Schutz(start, Store.Plan.Comps));
                        geschuetzt.UnionWith(Freischalt.Schutz(req.Gesperrt));
                        geschuetzt.UnionWith(req.Brett?.Schutz ?? []);
                        SetzeVerkauf(Bank.Pruefe(result.Verkaufen, result.Bank, gekauft, geschuetzt, stand, Store.ChampionKey), stand);
                        ZeigeVerkauf(stand);
                    }
                    _lastHp = result.Hp ?? _lastHp;

                    if (Runde is null && result.Runde is not null && Runde.Parse(result.Runde) is { } parsed)
                        ApplyRound(parsed);

                    var auf = (StartLage is null ? UebernimmPivot(result) : UebernimmStart(result)) ? $" auf {Comp.Name}" : "";
                    Rekorder.Rat(result, req.DetectedRound, Comp);
                    _history.Add($"{result.Runde ?? req.DetectedRound?.Text ?? "?"} ({result.StandKurz ?? "-"}) -> {result.Aktion.Title(Language)}{auf}");
                    if (_history.Count > 3) _history.RemoveRange(0, _history.Count - 3);

                    var sec = result.DauerMs is int ms ? $" in {ms / 1000.0:0.0}s" : "";
                    Status = Lang.T("Live-Coach: ", "Live coach: ", Language) + result.Aktion.Title(Language) + sec;
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                await _dispatcher.InvokeAsync(() =>
                {
                    if (run != _coachRun) return;
                    CoachFehler = CoachException.Describe(ex, Language);
                    Status = CoachFehler;
                });
            }
            finally
            {
                await _dispatcher.InvokeAsync(() =>
                {
                    if (run != _coachRun) return;
                    CoachLaedt = false;
                    TeilRat = null;
                    SofortTipp = null;
                    WarmCoach();
                });
            }
        });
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
                if (Laeuft) { if (LeisteSichtbar) VersteckeLeisten(); else ZeigeLeisten(); }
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
                Brettmarken = !Brettmarken;
                Status = MitEngine
                    ? Brettmarken
                        ? Lang.T("Marken im Spiel an (Alt+B)", "Marks in the game on (Alt+B)", Language)
                        : Lang.T("Marken im Spiel aus (Alt+B)", "Marks in the game off (Alt+B)", Language)
                    : Brettmarken
                    ? Lang.T("4×7 Board-Hex-Overlay aktiv (Alt+B)", "4×7 Board Hex Overlay active (Alt+B)", Language)
                    : Lang.T("4×7 Board-Hex-Overlay ausgeblendet", "4×7 Board Hex Overlay hidden", Language);
                break;
            case 10: AugmentWeiter(); break;
        }
    }

    public void Shutdown()
    {
        _ende.Cancel();
        _analyseAgent.Abbrechen();
        Film.BeendeSofort();
        Stop();
        foreach (var w in _leisten) w.Close();
        _regionWindow?.Close();
        _boardOverlay?.Close();
    }

    public void RefreshOverlays()
    {
        foreach (var w in _leisten) w.RenderState();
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
