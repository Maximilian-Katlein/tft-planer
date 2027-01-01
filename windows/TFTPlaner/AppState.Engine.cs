using System.Drawing;

namespace TFTPlaner;

public sealed partial class AppState
{
    private EngineHud _engineHud = new();
    private XpGedaechtnis _xpGedaechtnis = new();
    private HpGedaechtnis _hpGedaechtnis = new();
    private HpTakt _hpTakt = new();
    private Task? _hpLauf;
    private readonly EngineStand _engineStand = new();
    private Engine? _engineKern;
    private EngineTexte? _engineTexte;
    private EngineRechner? _rechner;
    private bool _engineGeladen;
    private bool _vonHandGewechselt;
    private bool _wechselVonFrueher;
    private string? _engineAnfang;
    private string? _uebernommen;
    private RivalenMalus _rivalenMalus = new();
    private Dictionary<string, int> _kopienRundenStart = [];
    private (string Runde, string? Schritt)? _engineNotiert;

    public bool MitEngine => _coachStil == CoachStil.Engine;
    public bool EngineFehlt => MitEngine && _engineGeladen && _rechner is null;
    public string? EngineKiFehler => _engineStand.Fehler;
    public VerlaufRat? EngineRechnung => _engineStand.Rechnung;

    private bool EngineFest => _compFest || !CompSuche;

    private int? HpJetzt => MitEngine ? _hpGedaechtnis.Stand ?? _lastHp : _lastHp;

    private EngineRechner? Rechner
    {
        get
        {
            if (_engineGeladen) return _rechner;
            _engineGeladen = true;
            _engineKern = Engine.Lade(Store.ResourcesDir);
            _engineTexte = _engineKern is null ? null : EngineTexte.Lade(Store.ResourcesDir, _engineKern);
            if (_engineKern is not null && _engineTexte is not null)
                _rechner = new EngineRechner(_engineKern, e => _dispatcher.BeginInvoke(() => Uebernimm(e)),
                    f => _dispatcher.BeginInvoke(() => Status = "Engine: " + f.Message));
            return _rechner;
        }
    }

    private void LiesEngineHud(HudStand hud)
    {
        var alt = _engineHud.Stand;
        _engineHud.Lies(hud);
        if (_engineHud.Stand is { } neu && (alt is null || alt.Gold != neu.Gold || alt.Level != neu.Level || !alt.ShopAlle.SequenceEqual(neu.ShopAlle))) _naechsterBestand = DateTime.MinValue;
    }

    private void LiesEngineHp(Rectangle spiel)
    {
        if (!MitEngine || !ScreenService.OcrReady || _hpLauf is { IsCompleted: false } || !_hpTakt.Faellig(DateTime.UtcNow)) return;
        var bild = ScreenService.CaptureRegion(ScreenService.HpFeld(spiel));
        _hpLauf = MerkeHpAsync(bild, _hpGedaechtnis);
    }

    private async Task MerkeHpAsync(Bitmap bild, HpGedaechtnis gedaechtnis)
    {
        int? hp;
        using (bild) hp = await Task.Run(() => ScreenService.RecognizeHpAsync(bild));
        await _dispatcher.InvokeAsync(() =>
        {
            if (gedaechtnis != _hpGedaechtnis) return;
            var alt = gedaechtnis.Stand;
            if (gedaechtnis.Merke(hp) != alt) EngineAnstossen();
        });
    }

    private Task EngineAnstossen()
    {
        if (!MitEngine || !LiveAktiv || Rechner is not { } rechner || _engineKern is not { } kern || !_engineHud.Frisch(DateTime.UtcNow)) return Task.CompletedTask;
        var comp = Comp;
        var eingabe = new EngineEingabe(Runde, _engineHud.Stand, HpJetzt, Serie?.Wert, BrettKenntnis, _einkauf.Kopien, _einkauf.GesehenZahl, ItemLage, _figuren, _xpGedaechtnis, EigenerStand, _bestand.Fertig);
        if (EngineLagebau.Baue(eingabe, kern, Store.Items, k => EngineLagebau.Schluessel(k, kern, comp, Store)) is not { } lage) return Task.CompletedTask;
        var bonus = EngineLagebau.Bonus(Augments, Store.Plan.Comps, Store.Strategie);
        _rivalenMalus.Wende(bonus, RivalenWarnung, comp.Quelle);
        Bauart.Wende(bonus, Gebaut, Store.Plan.Comps, comp.Quelle, lage.Runde, Store.Traits.Rollen);
        return rechner.Rechne(new EngineAnfrage(lage, bonus, EngineFest ? comp.Quelle : null, HpJetzt, _engineAnfang));
    }

    private void Uebernimm(EngineErgebnis e)
    {
        if (!MitEngine || _rechner is null || !_rechner.Aktuell(e.Stand) || e.Anfrage.Fest != (EngineFest ? Comp.Quelle : null)) return;
        bool gewechselt = _engineStand.Setze(e, e.Anfrage.Fest is not null);
        int ziel = Store.Plan.Comps.FindIndex(c => c.Quelle == e.Rat.Comp);
        if (ziel >= 0 && ziel != CompIndex)
        {
            LoescheVerkauf();
            if (!gewechselt || _wechselVonFrueher) _pivot.Vergiss();
            _wechselVonFrueher = false;
            if (gewechselt) Wechsle(ziel);
            else
            {
                StelleUm(ziel);
                MerkeWechsel();
            }
        }
        if (ziel >= 0 && Settings.EngineComp != e.Rat.Comp) MerkeIndex();
        ZeigeEngineRat();
        NotiereZug();
        FrageMitspieler();
        if (Rat is { Rechnung: not null } rat && Runde is { } runde && _engineNotiert != (runde.Text, rat.Schritt))
        {
            _engineNotiert = (runde.Text, rat.Schritt);
            Rekorder.Rat(rat, runde, Comp);
        }
    }

    private void ZeigeEngineRat()
    {
        if (!MitEngine || _engineTexte is null) return;
        if (_engineStand.Rat(new EngineKontext(Store, _engineTexte, Language, CompIndex, EngineFest)) is not { } rat) return;
        if (!EngineRat.Gleich(Rat, rat)) Rat = rat;
        var bleibt = EngineRat.OhneKaeufe(_verkauf, rat.Rechnung, Store);
        if (bleibt.Count == _verkauf.Count) return;
        if (bleibt.Count == 0)
        {
            LoescheVerkauf();
            return;
        }
        _verkauf = bleibt;
        _verkaufSichtbar.IntersectWith(bleibt.Select(v => v.Platz));
        VerkaufGeaendert();
    }

    private void MerkeIndex()
    {
        _uebernommen = null;
        Planwahl.Merke(Settings, Store.Plan, MitEngine, CompIndex);
        Settings.Save();
    }

    private void VergissEngine()
    {
        _engineHud = new();
        _xpGedaechtnis = new();
        _hpGedaechtnis = new();
        _hpTakt = new();
        _engineStand.Vergiss();
        _bestand.Vergiss();
        _kader.Vergiss();
        _zugMerker = null;
        _rechner?.Vergiss();
        _engineNotiert = null;
        _vonHandGewechselt = false;
        _kopienRundenStart = [];
        _engineAnfang = null;
        _rivalenMalus = new();
        VergissMitspieler();
    }

    private void SchalteCoach(CoachStil neu)
    {
        var bisher = Comp;
        bool fest = _compFest;
        AbortCoach();
        LoescheVerkauf();
        Store.Waehle(neu);
        _coachStil = neu;
        _compIndex = Planwahl.Umschalten(Settings, bisher, Store.Plan, MitEngine);
        _pivot.Vergiss();
        _planStimmen = new();
        _startLage = null;
        _startStimme = null;
        _compFest = Planwahl.BleibtFest(fest, bisher, Comp);
        _sichtungen = [];
        var (hud, xp, hp) = (_engineHud, _xpGedaechtnis, _hpGedaechtnis);
        VergissEngine();
        (_engineHud, _xpGedaechtnis, _hpGedaechtnis) = (hud, xp, hp);
        _uebernommen = MitEngine && Comp.Quelle == bisher.Quelle ? bisher.Quelle : null;
        _engineAnfang = MitEngine ? Planwahl.Anfang(Settings, Store.Plan, _uebernommen) : null;
        _rat = null;
        _coachFehler = null;
        _vonHand = false;
        _phaseIndex = Runde is null ? 0 : Comp.IndexForRound(Runde);
        _kopiert = false;
        _shopTreffer = OcrStand is null ? [] : ShopAbgleich.Matches(OcrStand, Comp, PhaseIndex, Store);
        foreach (var name in new[] { nameof(CompIndex), nameof(Comp), nameof(PhaseIndex), nameof(CurrentPhase), nameof(VonHand), nameof(Wechsel), nameof(StartLage), nameof(Sichtungen), nameof(Rat), nameof(CoachFehler), nameof(ShopTreffer), nameof(Kopiert) })
            OnPropertyChanged(name);
        PruefeStart();
        EngineAnstossen();
        RefreshOverlays();
        if (_boardOverlay is not null && Laeuft) UpdateBoardVisibility();
    }

    private void SchalteEnginePivot()
    {
        _engineStand.Quittiere();
        if (_vonHandGewechselt)
        {
            _vonHandGewechselt = false;
            _compFest = false;
            _pivot.Vergiss();
            MerkeWechsel();
        }
        else
        {
            if (_pivot.Zurueck(CompIndex) is int alt)
            {
                StelleUm(alt);
                MerkeWechsel();
            }
            else Wechsle(Ausweg);
            _compFest = true;
            _vonHandGewechselt = true;
        }
        MerkeIndex();
        LoescheVerkauf();
        ZeigeEngineRat();
        EngineAnstossen();
    }

    public void WaehleRichtung(int index)
    {
        if (!MitEngine || index < 0 || index >= Store.Plan.Comps.Count) return;
        _engineStand.Quittiere();
        if (_compFest && index == CompIndex) _compFest = false;
        else
        {
            _compFest = true;
            _pivot.Vergiss();
            if (index != CompIndex) StelleUm(index);
            MerkeWechsel();
            MerkeIndex();
            LoescheVerkauf();
        }
        _vonHandGewechselt = false;
        ZeigeEngineRat();
        EngineAnstossen();
    }

    private void FrageEngineKi(string reason, double delaySeconds)
    {
        EngineAnstossen();
        if (Rechner is not { } rechner) return;
        if (!IsProviderReady(Provider))
        {
            Status = Lang.T("Keine KI eingerichtet, die Engine rechnet allein", "No AI set up, the engine works on its own", Language);
            return;
        }
        _coachCts = new CancellationTokenSource();
        var ct = _coachCts.Token;
        int run = _coachRun;
        var region = CurrentRegion;
        var (hudAlt, hudVorher) = (_hudAlteRunde, OcrStand);
        Status = Lang.T($"KI ergänzt Details ({reason})…", $"AI adding details ({reason})…", Language);

        _ = Task.Run(async () =>
        {
            try
            {
                if (delaySeconds > 0 && await WarteAufShopAsync(TimeSpan.FromSeconds(delaySeconds), hudAlt, hudVorher, region, ct) is { } neu)
                    await _dispatcher.InvokeAsync(() =>
                    {
                        if (run != _coachRun) return;
                        LiesEngineHud(neu);
                        if (!neu.Gleicht(OcrStand)) OcrStand = neu;
                    });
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

                await _dispatcher.InvokeAsync(() =>
                {
                    MerkeItems(items);
                    MerkeFiguren(items, true);
                    MerkeBrett(tafelLauf.Result, items is { ImSpiel: true, Kampf: false });
                    if (OcrStand is not null) MerkeSerie(serie);
                });
                for (int i = 0; i < 30 && !await _dispatcher.InvokeAsync(() => _engineHud.Frisch(DateTime.UtcNow)); i++) await Task.Delay(100, ct);
                await _dispatcher.InvokeAsync(() => { EngineAnstossen(); });
                await rechner.RuheAsync();

                List<Traeger> gefragt = [];
                HashSet<string> rundeGekauft = [];
                var auftrag = await _dispatcher.InvokeAsync(() =>
                {
                    if (run == _coachRun && MitEngine && EigenerStand is { } eigen && Bestand.Verlaesslich(eigen))
                    {
                        FrageMitspieler();
                        if (!MitspielerDenkt) Status = Lang.T("KI spielt mit", "AI is playing along", Language);
                        return null;
                    }
                    if (run != _coachRun || !MitEngine) return ((CoachRequest Req, LiveRat? Vorgabe, HashSet<string> Schutz, string Runde, string Comp)?)null;
                    gefragt = items is null ? [] : _gedaechtnis.Fraglich;
                    rundeGekauft = _einkauf.Kopien.Where(k => k.Value > _kopienRundenStart.GetValueOrDefault(k.Key)).Select(k => k.Key).ToHashSet();
                    var vorgabe = Rat is { Rechnung: not null } r ? r : null;
                    var bank = aufnahme is null ? null : new BankAnfrage(aufnahme.Streifen, img, aufnahme.Stand, rundeGekauft);
                    var req = new CoachRequest(jpgB64, CompIndex, PhaseIndex, Runde, OcrStand, _history.ToList(), Provider, Modell, ApiKey, Language, _lastHp, vorgabe, Rang, bank, Wechsel, ItemLage, gefragt, Fehlt, null, RivalenWarnung, [.. _augments.Genommen], AugmentWahl, Bindung, CoachStil, Freischaltungen, Serie, BrettLage);
                    var schutz = EngineKi.Schutz(vorgabe, PhaseIndex, Runde, Store.Plan.Comps, CompIndex, rundeGekauft, req.Gesperrt, req.Brett);
                    return (req, vorgabe, schutz, Runde?.Text ?? "", Comp.Name);
                });
                if (auftrag is not { } a) return;
                var result = await _coach.AnalyzeEngineAsync(a.Req, a.Vorgabe, a.Schutz, Store, ct);

                await _dispatcher.InvokeAsync(() =>
                {
                    if (run != _coachRun || !MitEngine) return;
                    if (Runde is { } runde && runde.Text == a.Runde && Comp.Name == a.Comp && Comp.Quelle is { } quelle)
                    {
                        var sauber = Freischalt.Saeubere(ItemSperre.Saeubere(result, Comp, ItemLage, Store, Language), Freischaltungen, Store);
                        _engineStand.Details(sauber, runde, quelle);
                        if (sauber.Traeger.Count > 0)
                        {
                            _gedaechtnis.Benannt(gefragt, sauber.Traeger, Store.ChampionKey);
                            ItemsGeaendert();
                        }
                        if (stand is not null)
                        {
                            SetzeVerkauf(Bank.Pruefe(result.Verkaufen, result.Bank, rundeGekauft, a.Schutz, stand, Store.ChampionKey), stand);
                            ZeigeVerkauf(stand);
                        }
                        ZeigeEngineRat();
                    }
                    EngineAnstossen();
                    var sec = result.DauerMs is int ms ? $" in {ms / 1000.0:0.0}s" : "";
                    Status = Lang.T("KI-Details", "AI details", Language) + sec;
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                await _dispatcher.InvokeAsync(() =>
                {
                    if (run != _coachRun) return;
                    var text = CoachException.Describe(ex, Language);
                    _engineStand.Gescheitert(text);
                    Status = Lang.T("KI-Details fehlen: ", "AI details missing: ", Language) + text;
                    RefreshOverlays();
                });
            }
            finally
            {
                await _dispatcher.InvokeAsync(() => { if (run == _coachRun) WarmCoach(); });
            }
        });
    }
}
