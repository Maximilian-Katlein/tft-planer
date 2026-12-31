using System.IO;

namespace TFTPlaner;

public sealed partial class AppState
{
    private Lazy<PrognoseModell?>? _prognoseModell;
    private readonly PrognoseStand _lobby = new();
    private Prognose? _prognose;
    private PrognoseKampf? _kampfchance;
    private GegnerBild? _startbrett;
    private readonly List<string> _gegnernamen = [];
    private Runde? _listenRunde, _planungGelesen, _kampfGesehen;
    private int _listen, _namensversuche;
    private DateTime _naechsteListe = DateTime.MinValue;
    private string _lageSchluessel = "", _prognoseSchluessel = "";

    public PrognoseModell? Prognosemodell =>
        (_prognoseModell ??= new(() => PrognoseModell.Lade(Path.Combine(Store.ResourcesDir, "prognose.json")))).Value;

    public bool Gewinnchancen
    {
        get => Settings.Gewinnchancen;
        set
        {
            if (Settings.Gewinnchancen == value) return;
            Settings.Gewinnchancen = value;
            Settings.Save();
            VergissPrognose();
            _naechsteLesung = DateTime.MinValue;
            if (!value && Seite == Seite.Chancen) Seite = Seite.Comps;
            OnPropertyChanged();
            RefreshOverlays();
        }
    }

    public Prognose? Gewinnchance => Laeuft && LiveAktiv && Gewinnchancen && Partien.Laeuft ? _prognose : null;

    public PrognoseKampf? Kampfchance => Gewinnchance is not null && _kampfchance is { } k && k.Runde == Runde ? k : null;

    public IReadOnlyList<PrognosePunkt> Prognoseverlauf => Partien.Aktive?.Prognose ?? [];

    private bool PrognoseAktiv => Gewinnchancen && Prognosemodell is not null;

    private void NeueListenrunde(Runde runde)
    {
        if (runde == _listenRunde) return;
        _listenRunde = runde;
        _listen = 0;
        _namensversuche = 0;
        _naechsteListe = DateTime.MinValue;
        _gegnernamen.Clear();
        _startbrett = null;
    }

    private void PrognoseNeueRunde(Runde runde)
    {
        if (_lobby.NeueRunde(runde)) VergissPrognose();
        if (_prognose is { } p && p.Runde != runde) _prognose = p.OhneKampf(runde);
        ZeigePrognose();
    }

    private IReadOnlyList<ListenZeile>? Namensliste =>
        _kampfchance?.Runde != _listenRunde && _namensversuche < PrognoseRegeln.Namensversuche && _lobby.Namenliste is { Count: > 0 } liste ? liste : null;

    private async Task PrognoseschrittAsync(Runde runde, GegnerBlick blick, TaktSchritt schritt, IReadOnlyList<GegnerBild> bilder, IReadOnlyList<ListenZeile>? liste, string? name, CancellationToken ct)
    {
        try
        {
            if (Prognosemodell is not { } modell) return;
            if (name is not null) _gegnernamen.Add(name);
            if (schritt == TaktSchritt.Auswerten)
            {
                _gegnernamen.AddRange(bilder.Select(b => b.Gegnername).OfType<string>());
                _startbrett = PrognoseStand.Startbrett(bilder) ?? _startbrett;
            }
            if (blick.Phase == GegnerPhase.Kampf || schritt == TaktSchritt.Auswerten)
            {
                if (_planungGelesen == runde) _kampfGesehen = runde;
                MerkeKampfchance(modell, runde);
            }
            else if (schritt == TaktSchritt.Planung && _kampfGesehen != runde && (liste ?? bilder.FirstOrDefault()?.Liste) is { Count: > 0 } zeilen && _lobby.Lies(zeilen, runde))
            {
                _planungGelesen = runde;
                SpeicherePrognose(null);
                await RechnePrognoseAsync(modell, runde, ct);
            }
            ZeigePrognose();
        }
        catch (Exception) { }
    }

    private void MerkeKampfchance(PrognoseModell modell, Runde runde)
    {
        if (_lobby.Kampf(modell, runde, _gegnernamen, _startbrett) is not { } neu) return;
        if (_kampfchance is { Brett: true } alt && alt.Runde == runde && !neu.Brett) return;
        if (neu == _kampfchance) return;
        _kampfchance = neu;
        SpeicherePrognose(new PrognosePunkt(runde.Text, Chance: neu.Chance));
    }

    private async Task RechnePrognoseAsync(PrognoseModell modell, Runde runde, CancellationToken ct)
    {
        if (_lobby.Lage(runde) is not { } lage) return;
        var schluessel = lage.Schluessel;
        if (schluessel == _lageSchluessel && _prognose?.Runde == runde && _prognose.Kampfrunde == StellungRegeln.Kampfrunde(runde)) return;
        int faeden = Math.Min(2, StellungRegeln.Kerne(Environment.ProcessorCount));
        var ergebnis = await Task.Run(() => PrognoseStand.Rechne(modell, lage, [], faeden, ct), ct);
        if (ct.IsCancellationRequested || !Gewinnchancen || runde != Runde || _lobby.Leer) return;
        _lageSchluessel = schluessel;
        SpeicherePrognose(new PrognosePunkt(runde.Text, ergebnis.Top4, ergebnis.Sieg, ergebnis.Platz, ergebnis.Gesamt));
        _prognose = ergebnis with { Verlauf = [.. Prognoseverlauf] };
    }

    private void SpeicherePrognose(PrognosePunkt? punkt) =>
        Partien.MerkePrognose(punkt, r => PrognoseRunden.Index(r) is int i ? _lobby.Gewonnen(i) : null);

    private void ZeigePrognose()
    {
        var p = Gewinnchance;
        var schluessel = p is null ? "" : string.Join("|", p.Runde.Text, _lageSchluessel, p.Gesamt, p.Top4, Kampfchance, _kampfGesehen == Runde);
        if (schluessel == _prognoseSchluessel) return;
        _prognoseSchluessel = schluessel;
        OnPropertyChanged(nameof(Gewinnchance));
        RefreshOverlays();
    }

    private void VergissPrognose()
    {
        _lobby.Leeren();
        _prognose = null;
        _kampfchance = null;
        _startbrett = null;
        _gegnernamen.Clear();
        _listenRunde = null;
        _planungGelesen = null;
        _kampfGesehen = null;
        _listen = 0;
        _namensversuche = 0;
        _naechsteListe = DateTime.MinValue;
        _lageSchluessel = "";
        ZeigePrognose();
    }
}
