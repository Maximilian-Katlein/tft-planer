namespace TFTPlaner;

public sealed partial class AppState
{
    private Bestand _bestand = new();
    private (object? Rat, object? Stand, object? Items, int Comp, int Phase, AppLanguage Sprache, string? Hinweis, Zugplan Plan)? _zugMerker;

    public EigenerStand? EigenerStand => MitEngine ? _bestand.Gueltig(Runde) : null;

    public Zugplan? Zugplan
    {
        get
        {
            if (!MitEngine || !LiveAktiv || VonHand || _engineStand.Rechnung is not { } rat || _engineStand.Lage is not { } lage || Runde is not { } runde || lage.Runde != runde) return null;
            var stand = EigenerStand;
            var items = ItemLage;
            var hinweis = Zughinweis(rat);
            if (_zugMerker is { } m && ReferenceEquals(m.Rat, rat) && ReferenceEquals(m.Stand, stand) && ReferenceEquals(m.Items, items) && (m.Comp, m.Phase, m.Sprache, m.Hinweis) == (CompIndex, PhaseIndex, Language, hinweis)) return m.Plan;
            var plan = ZugPlaner.Baue(new ZugFrage(rat, lage, Comp.For(Language), CompIndex, PhaseIndex, stand, BrettKenntnis?.Sicher ?? [], items, ItemRat, hinweis), Store);
            _zugMerker = (rat, stand, items, CompIndex, PhaseIndex, Language, hinweis, plan);
            return plan;
        }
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
        if (Rat?.Pivot.Empfohlen == true) return Lang.T($"Neuer Plan: {Comp.For(Language).Name}", $"New plan: {Comp.For(Language).Name}", Language);
        if (RivalenWarnung is { Rat: RivalenRat.Wechseln } rivalen) return rivalen.Titel(Language);
        return Freischaltungen.FirstOrDefault() is { } tipp
            ? Lang.T($"{tipp.Unit.Name} freischalten: {tipp.Text(Language, Store)}", $"Unlock {tipp.Unit.Name}: {tipp.Text(Language, Store)}", Language) : null;
    }

    private bool MerkeBestand(GegnerBild bild, Runde runde)
    {
        if (!MitEngine || !_bestand.Merke(bild, runde, OcrStand?.Level, _einkauf.Gekauft)) return MitEngine && _bestand.Unsicher;
        OnPropertyChanged(nameof(EigenerStand));
        EngineAnstossen();
        RefreshOverlays();
        if (_boardOverlay is not null && Laeuft) UpdateBoardVisibility();
        return true;
    }
}
