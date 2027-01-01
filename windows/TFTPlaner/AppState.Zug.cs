namespace TFTPlaner;

public enum Leseart { Laeuft, Erkannt, Nichts }

public sealed record GeleseneFigur(string Name, int Sterne, int Row, int Col, int? Bank, Leseart Art = Leseart.Erkannt);

public sealed class Klicktaste
{
    private bool _unten;

    public bool Neu(short zustand)
    {
        bool jetzt = (zustand & 0x8000) != 0, klick = (zustand & 1) != 0 || jetzt && !_unten;
        _unten = jetzt;
        return klick;
    }
}

public sealed partial class AppState
{
    private Bestand _bestand = new();
    private readonly Kader _kader = new();
    private (object? Rat, object? Stand, object? Items, int Comp, int Phase, AppLanguage Sprache, string Zusatz, MitZug? Mit, Zugplan Plan)? _zugMerker;

    public EigenerStand? EigenerStand => MitEngine ? _bestand.Gueltig(Runde) : null;

    public Zugplan? Zugplan
    {
        get
        {
            if (Zugfrage() is not { } f) return null;
            var zusatz = string.Join('|', [f.Hinweis, .. (f.Schutz ?? new HashSet<string>()).Order(StringComparer.Ordinal), "", .. (f.Gesperrt ?? new HashSet<string>()).Order(StringComparer.Ordinal)]);
            if (_zugMerker is { } m && ReferenceEquals(m.Rat, f.Rat) && ReferenceEquals(m.Stand, f.Stand) && ReferenceEquals(m.Items, f.Items) && ReferenceEquals(m.Mit, f.Mit) && (m.Comp, m.Phase, m.Sprache, m.Zusatz) == (CompIndex, PhaseIndex, Language, zusatz)) return m.Plan;
            var plan = ZugPlaner.Baue(f, Store);
            _zugMerker = (f.Rat, f.Stand, f.Items, CompIndex, PhaseIndex, Language, zusatz, f.Mit, plan);
            return plan;
        }
    }

    private ZugFrage? Zugfrage()
    {
        if (!MitEngine || !LiveAktiv || VonHand || _engineStand.Rechnung is not { } rat || _engineStand.Lage is not { } lage || Runde is not { } runde || lage.Runde != runde) return null;
        var zu = Freischaltungen;
        return new ZugFrage(rat, lage, Comp.For(Language), CompIndex, PhaseIndex, EigenerStand, BrettKenntnis?.Sicher ?? [], ItemLage, ItemRat, Zughinweis(rat), MitZug,
            Verkaufsschutz(rat, runde, zu), zu.Select(t => t.Unit.Bild).ToHashSet());
    }

    public bool Zugmarken
    {
        get => !Settings.ZugmarkenAus;
        set
        {
            if (Settings.ZugmarkenAus != value) return;
            Settings.ZugmarkenAus = !value;
            Settings.Save();
            OnPropertyChanged(nameof(Zugmarken));
            UpdateBoardVisibility();
        }
    }

    public bool Brettmarken
    {
        get => MitEngine ? Zugmarken : BoardAktiv;
        set { if (MitEngine) Zugmarken = value; else BoardAktiv = value; }
    }

    private bool VorDemSpiel => Runde is null && !VonHand && _spiel is null;

    public Zugplan? Brettansicht
    {
        get
        {
            if (MitEngine)
            {
                if (!Zugmarken || Zuganzeige is not { } plan) return null;
                return plan.Warten is not null && VorDemSpiel ? plan with { Stellen = ZugPlaner.Zielfelder(Comp.For(Language).CurrentLayout(Comp.Phasen.Count - 1)) } : plan;
            }
            var felder = BoardAktiv ? ZugPlaner.Zielfelder(CurrentBoardLayout) : [];
            var marken = Verkauf.Where(v => VerkaufSichtbar.Contains(v.Platz)).ToList();
            return felder.Count == 0 && marken.Count == 0 ? null : ZugPlaner.Zielbild(felder, marken);
        }
    }

    public Zugplan? Zuganzeige
    {
        get
        {
            if (!MitEngine) return null;
            if (Zugplan is { } plan) return plan;
            var comp = Comp.For(Language);
            var stand = EigenerStand;
            var runde = VonHand && Runde.Parse(CurrentPhase.Ab) is { } ab ? ab : Runde ?? new Runde(2, 1);
            var warten = EngineFehlt ? new ZugWarten("Engine", Lang.T("Daten fehlen, bitte neu installieren", "Data missing, please reinstall", Language))
                : VonHand ? new ZugWarten(CurrentPhase.Ab, Lang.TranslateAction(CurrentPhase.Aktion, Language))
                : Runde is null || !LiveAktiv ? new ZugWarten("Engine", Lang.T("wartet auf dein Spiel", "waiting for your game", Language))
                : new ZugWarten(Runde.Text, Lang.T("liest Shop und Gold", "reading shop and gold", Language));
            bool offen = !VonHand && !EngineFest && (_engineStand.Rechnung?.Offen ?? runde.Stage <= 2);
            var hinweis = !VonHand && _engineStand.Rechnung is { } rat ? Zughinweis(rat) : null;
            return ZugPlaner.Warte(comp, CompIndex, PhaseIndex, runde, stand, offen, VonHand, warten, hinweis);
        }
    }

    private string? Zughinweis(VerlaufRat rat)
    {
        var aus = new List<string>();
        if (Rat?.Pivot.Empfohlen == true) aus.Add(Lang.T($"Neuer Plan: {Comp.For(Language).Name}", $"New plan: {Comp.For(Language).Name}", Language));
        else if (RivalenWarnung is { Rat: RivalenRat.Wechseln } wechsel) aus.Add(wechsel.Kurz(Language));
        if (Freischaltungen.FirstOrDefault() is { } tipp)
            aus.Add(Lang.T($"{tipp.Unit.Name} freischalten: {tipp.Text(Language, Store)}", $"Unlock {tipp.Unit.Name}: {tipp.Text(Language, Store)}", Language));
        if (RivalenWarnung is { Rat: not RivalenRat.Wechseln } rivalen) aus.Add(rivalen.Kurz(Language));
        if (Runde is { } jetzt && Augments.LastOrDefault() is { Sicher: false } augment && Runde.Parse(augment.Runde) is { } bei && bei.Stage == jetzt.Stage)
            aus.Add(Lang.T($"Augment {augment.Info.Name}? Alt+A zum Ändern", $"Augment {augment.Info.Name}? Alt+A to change", Language));
        if (Werkzeuge.FirstOrDefault() is { } werkzeug) aus.Add(werkzeug.Text);
        return aus.Count == 0 ? null : string.Join("\n", aus.Take(Hinweise));
    }

    private const int Hinweise = 2;
    private Runde? _kampfRunde;

    public bool ImKampf { get; private set; }

    private void SetzeKampf(bool kampf, Runde runde)
    {
        if (kampf) _kampfRunde = runde;
        if (ImKampf == kampf) return;
        ImKampf = kampf;
        if (_boardOverlay is not null && Laeuft) UpdateBoardVisibility();
    }

    private HashSet<string> Verkaufsschutz(VerlaufRat rat, Runde runde, IReadOnlyList<FreischaltTipp> zu)
    {
        var schutz = Freischalt.Schutz(zu);
        foreach (var (unit, n) in _einkauf.Kopien) if (n > _kopienRundenStart.GetValueOrDefault(unit)) schutz.Add(unit);
        if (rat.Offen && runde.Stage <= 3)
            foreach (var k in rat.Kompass)
                if (Store.Plan.Comps.Find(c => c.Quelle == k.Comp) is { Phasen.Count: > 0 } c) schutz.UnionWith(c.Phasen[c.IndexForRound(runde)].Board.Select(u => u.Bild));
        return schutz;
    }

    private const int Leseversuche = 14, AlteTafelAb = 5;
    private int _klicknummer, _letzteTafelVon;
    private TafelFigur? _letzteTafel;
    private static readonly TimeSpan Anzeigedauer = TimeSpan.FromSeconds(2.5);

    public GeleseneFigur? Gelesen { get; private set; }
    public EigenerStand? Bestandsblick => _bestand.Stand;

    public bool TafelAktiv
    {
        get => !Settings.TafelAus;
        set
        {
            if (Settings.TafelAus != value) return;
            Settings.TafelAus = !value;
            Settings.Save();
            OnPropertyChanged();
        }
    }

    private bool TafelBereit => TafelAktiv && MitEngine && Laeuft && LiveAktiv && !Einrichten && !BoardKalibrieren && !ImKampf && GegnerLeser is not null && _spiel is not null;

    private async Task AchteAufRechtsklickAsync(CancellationToken ct)
    {
        var taste = new Klicktaste();
        while (!ct.IsCancellationRequested)
        {
            bool bereit = TafelBereit, klick = taste.Neu(NativeWin32.RechteTaste());
            if (klick && bereit && NativeWin32.Zeiger() is { } p) _ = _dispatcher.BeginInvoke(() => _ = LiesTafelAsync(p, ct));
            try { await Task.Delay(bereit ? 15 : 100, ct); } catch (OperationCanceledException) { return; }
        }
    }

    private Task<T?> AusSpielbildAsync<T>(Rectangle region, Func<Pixelbild, NormRect, T?> lies, CancellationToken ct) where T : class => Task.Run(async () =>
    {
        try
        {
            using var aufnahme = await GameWindow.CaptureAsync(region, ScreenService);
            if (aufnahme is null || ScreenService.IsBlack(aufnahme.Bild)) return null;
            using var img = ScreenService.ToImage(aufnahme.Bild);
            return lies(img, SpielFeld.Inhalt(img.Width, img.Height));
        }
        catch (Exception e) when (IsCaptureError(e)) { return null; }
    }, ct);

    public async Task LiesTafelAsync(System.Drawing.Point klick, CancellationToken ct)
    {
        if (!TafelBereit || _spiel is not { } spiel || Runde is not { } runde || GegnerLeser is not { } leser) return;
        var inhalt = SpielFeld.Inhalt(spiel.Width, spiel.Height);
        double x = ((klick.X - spiel.Left) / (double)spiel.Width - inhalt.X) / inhalt.W * 1920, y = ((klick.Y - spiel.Top) / (double)spiel.Height - inhalt.Y) / inhalt.H * 1080;
        var plaetze = TFTPlaner.GegnerLeser.Plaetze(x, y);
        if (plaetze.Count == 0) return;
        int nummer = ++_klicknummer;
        var region = CurrentRegion;
        try
        {
            var brett = AusSpielbildAsync(region, (img, feld) => leser.Lies(img, feld, true, false), ct);
            TafelFigur? vorher = null, tafel = null;
            bool neu = false;
            for (int versuch = 0; versuch < Leseversuche && tafel is null; versuch++)
            {
                await Task.Delay(versuch == 0 ? 60 : 90, ct);
                if (runde != Runde || !TafelBereit) return;
                var (alte, bisher) = (_letzteTafel, vorher);
                if (nummer != _klicknummer)
                {
                    if (bisher is not null && !bisher.Gleich(alte)) (tafel, neu) = (bisher, true);
                    break;
                }
                var gelesen = await AusSpielbildAsync(region, leser.Tafel, ct);
                if (gelesen is not null && gelesen.Gleich(bisher) && (versuch >= AlteTafelAb || !gelesen.Gleich(alte))) (tafel, neu) = (gelesen, !gelesen.Gleich(alte));
                vorher = gelesen ?? vorher;
                if (versuch == 1 && tafel is null && brett.IsCompleted && await brett is { } da && Bestand.Getroffen(da, plaetze) is { } ring) ZeigeGelesen(ring);
            }
            if (await brett is not { Phase: GegnerPhase.Planung or GegnerPhase.PlanungEnde } bild || runde != Runde) return;
            var getroffen = Bestand.Getroffen(bild, plaetze);
            if (tafel is null)
            {
                if (nummer == _klicknummer && getroffen is not null) await ZeigeGelesenAsync(getroffen with { Art = Leseart.Nichts }, ct);
                return;
            }
            if (getroffen is null && !neu) return;
            if (nummer >= _letzteTafelVon) (_letzteTafel, _letzteTafelVon) = (tafel, nummer);
            bild = Bestand.Ergaenzt(bild, tafel, plaetze);
            var gedacht = _bestand.Stand;
            if (_bestand.Bestaetige(bild, tafel, plaetze, runde, _einkauf.Gekauft) is not { } ort)
            {
                if (getroffen is not null && nummer == _klicknummer) await ZeigeGelesenAsync(getroffen with { Art = Leseart.Nichts }, ct);
                return;
            }
            Rekorder.Korrektur(runde, ort.Bank is { } sitz ? gedacht?.Bank.FirstOrDefault(b => b.Platz == sitz)?.Unit : gedacht?.Brett.FirstOrDefault(f => f.Row == ort.Row && f.Col == ort.Col)?.Unit, ort.Unit, ort.Sterne, ort.Bank is not null);
            MerkeBestand(MitKader(bild, runde), runde);
            await ZeigeGelesenAsync(new GeleseneFigur(Store.UnitOderStart(ort.Unit)?.Name ?? ort.Unit, ort.Sterne, ort.Row, ort.Col, ort.Bank), ct);
        }
        catch (OperationCanceledException) { }
    }

    private void ZeigeGelesen(GeleseneFigur figur)
    {
        Gelesen = figur;
        UpdateBoardVisibility();
    }

    private async Task ZeigeGelesenAsync(GeleseneFigur figur, CancellationToken ct)
    {
        ZeigeGelesen(figur);
        try { await Task.Delay(Anzeigedauer, ct); } catch (OperationCanceledException) { }
        if (!ReferenceEquals(Gelesen, figur)) return;
        Gelesen = null;
        if (Laeuft) UpdateBoardVisibility();
    }

    private GegnerBild MitKader(GegnerBild bild, Runde runde)
    {
        var brett = _brett.Kenntnis;
        return _kader.Lies(_bestand.Zugesagt(bild, runde, _einkauf.Gekauft), runde, new KaderWissen(_einkauf.Kopien, _einkauf.Gesehen, brett?.Units ?? KaderWissen.Leer.Brett, brett?.Ganz == true,
            u => Store.UnitOderStart(u)?.Kosten ?? 0, OcrStand?.Level ?? Rat?.Level));
    }

    private bool MerkeBestand(GegnerBild bild, Runde runde)
    {
        if (!MitEngine || !_bestand.Merke(bild, runde, OcrStand?.Level, _einkauf.Gekauft)) return MitEngine && _bestand.Unsicher;
        if (EigenerStand is { } eigen) Rekorder.Bestand(runde, eigen);
        OnPropertyChanged(nameof(EigenerStand));
        EngineAnstossen();
        RefreshOverlays();
        if (_boardOverlay is not null && Laeuft) UpdateBoardVisibility();
        return true;
    }
}
