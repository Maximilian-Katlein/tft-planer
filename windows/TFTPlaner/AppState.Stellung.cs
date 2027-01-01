using System.IO;
using System.Text.Json;

namespace TFTPlaner;

public sealed partial class AppState
{
    private StellungStand? _stellung;
    private StellungTakt _stellungTakt = new();
    private List<(Pixelbild Bild, NormRect Inhalt)> _standbilder = [];
    private StellungRechner? _stellungRechner;
    private string _stellungSchluessel = "";
    private bool _stellungPfeile;
    private DateTime _naechsteLesung = DateTime.MinValue, _naechsterBestand = DateTime.MinValue;
    private static readonly TimeSpan Listenpause = TimeSpan.FromSeconds(2.5), Namenspause = TimeSpan.FromSeconds(1), Bestandspause = TimeSpan.FromSeconds(1.5);

    public IGegnerLeser? GegnerLeser { get; set; }
    public string? StellungOrdner { get; set; }
    public bool RechnerOffen => _stellungRechner?.Offen == true;
    public RechnerAus? StellungGestoert => _stellungRechner?.Grund;

    private StellungStand Stellung => _stellung ??= new(k => Store.UnitOderStart(k)?.Kosten ?? 1);

    private StellungRechner Stellungsrechner
    {
        get
        {
            if (_stellungRechner is not null) return _stellungRechner;
            var ordner = StellungOrdner ?? Path.Combine(Store.ResourcesDir, "stellung");
            var daten = Path.Combine(Store.UserDataDir, "webview2");
            return _stellungRechner = new StellungRechner(() => new WebViewSeite(ordner, daten), () => File.ReadAllText(Path.Combine(ordner, "spiel.json")),
                a => _dispatcher.BeginInvoke(() => UebernimmStellung(a)), g => _dispatcher.BeginInvoke(() => StellungAusgefallen(g)),
                StellungRegeln.Kerne(Environment.ProcessorCount));
        }
    }

    public bool StellungAktiv
    {
        get => Settings.StellungAktiv;
        set
        {
            if (Settings.StellungAktiv == value) return;
            Settings.StellungAktiv = value;
            Settings.Save();
            if (!value) _stellungRechner?.Freigeben();
            _stellung?.Verwerfe();
            _stellung?.NeuRechnen();
            _naechsteLesung = DateTime.MinValue;
            OnPropertyChanged();
            ZeigeStellung();
        }
    }

    public bool GegnerMerken
    {
        get => Settings.GegnerMerken;
        set
        {
            if (Settings.GegnerMerken == value) return;
            Settings.GegnerMerken = value;
            Settings.Save();
            _stellungRechner?.Stopp();
            _stellung?.Vergiss();
            _stellungTakt = new();
            _naechsteLesung = DateTime.MinValue;
            OnPropertyChanged();
            ZeigeStellung();
        }
    }

    public StellungRat? StellungRat => Laeuft && LiveAktiv && StellungAktiv ? _stellung?.Rat : null;

    public StellungKarte? StellungKarte => Laeuft && LiveAktiv && GegnerMerken ? _stellung?.Karte : null;

    private List<HexPlatz>? StellungFelder()
    {
        if (StellungRat is null || _stellung?.Vorrang is not { Count: > 0 } felder) return null;
        var rollen = (Rat is { Aufstellung.Count: > 0 } r ? r.Aufstellung : Comp.CurrentLayout(PhaseIndex)).GroupBy(p => p.Bild).ToDictionary(g => g.Key, g => g.First().Rolle);
        return felder.Select(f => f.Unit is { } u && Store.UnitOderStart(u) is { } info
            ? new HexPlatz(info.Name, info.Bild, info.Kosten, f.Row, f.Col, rollen.GetValueOrDefault(info.Bild, "support"), f.Sterne <= 0 ? 2 : f.Sterne)
            : null).OfType<HexPlatz>().ToList();
    }

    private StellungUmfeld Stellungsumfeld(Runde runde, bool rechnen) => new(runde, OcrStand?.Level ?? Rat?.Level, HpJetzt, OcrStand?.Gold,
        _augments.Genommen.Select(a => a.Info.Key).ToList(), GegnerMerken, rechnen ? StellungFeld.Aus(Store.AlleComps, runde, Rang) : [], rechnen);

    public async Task LadeGegnerLeserAsync()
    {
        var ordner = StellungOrdner ?? Path.Combine(Store.ResourcesDir, "stellung");
        var leser = await Task.Run(() => GegnerSeher.Lade(ordner, () => Store.ItemLeser,
            Store.Strategie.Units.Values.Select(u => u.Name).Concat(Store.AllUnits.Select(u => u.Name)), LiesWoerter, Prognosemodell?.Zahlen, Store.Strategie.Units.Select(u => (u.Key, u.Value.Name)).ToList()));
        GegnerLeser ??= leser;
    }

    public IReadOnlyList<IReadOnlyList<Wort>> LiesWoerter(Pixelbild teil)
    {
        using var bild = new System.Drawing.Bitmap(teil.Width, teil.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        var daten = bild.LockBits(new System.Drawing.Rectangle(0, 0, teil.Width, teil.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            var punkte = teil.Punkte;
            var bytes = new byte[daten.Stride * teil.Height];
            for (int y = 0; y < teil.Height; y++)
                for (int x = 0, o = y * daten.Stride; x < teil.Width; x++, o += 4)
                {
                    var c = punkte[y * teil.Width + x];
                    (bytes[o], bytes[o + 1], bytes[o + 2], bytes[o + 3]) = (c.B, c.G, c.R, 255);
                }
            System.Runtime.InteropServices.Marshal.Copy(bytes, 0, daten.Scan0, bytes.Length);
        }
        finally { bild.UnlockBits(daten); }
        var gelesen = ScreenService.HpWoerterAsync(bild, 2).GetAwaiter().GetResult();
        return ListenLeser.Zeilenweise(gelesen, teil.Width, teil.Height);
    }

    private async Task BewacheStellungAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var pause = StellungTakt.Ruhe;
            try { pause = await StellungsschrittAsync(ct); }
            catch (Exception) { if (ct.IsCancellationRequested) return; }
            try { await Task.Delay(pause, ct); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task<TimeSpan> StellungsschrittAsync(CancellationToken ct)
    {
        bool merken = GegnerMerken, rechnen = StellungAktiv && StellungGestoert is null, prognose = PrognoseAktiv, bestand = MitEngine;
        if (GegnerLeser is not { } leser || !(merken || rechnen || prognose || bestand) || !LiveAktiv || Einrichten || Runde is not { } runde || !Partien.Laeuft)
        {
            if (!Partien.Laeuft || !(merken || rechnen) || !LiveAktiv)
            {
                _stellungRechner?.Freigeben();
                _stellung?.Verwerfe();
                _stellung?.NeuRechnen();
                ZeigeStellung();
            }
            ZeigePrognose();
            return StellungTakt.Ruhe;
        }
        var region = CurrentRegion;
        bool eigene = rechnen || bestand && DateTime.UtcNow >= _naechsterBestand;
        bool faellig = eigene || DateTime.UtcNow >= _naechsteLesung || !StellungRegeln.Kampfrunde(runde) || StellungKarte is null;
        var takt = _stellungTakt;
        var gehalten = _standbilder;
        var namen = _stellung is { NameFehlt: true } offen ? offen.Namenliste : null;
        string? name = null, gegnername = null;
        NeueListenrunde(runde);
        var lobbynamen = prognose && merken ? Namensliste : null;
        bool eigeneListe = prognose && _kampfGesehen != runde && DateTime.UtcNow >= _naechsteListe;
        int gelesenBisher = _listen;
        bool listeVersucht = false, nameVersucht = false;
        IReadOnlyList<ListenZeile>? liste = null;
        var (blick, schritt, pause, bilder) = await Task.Run<(GegnerBlick, TaktSchritt, TimeSpan, List<GegnerBild>)>(async () =>
        {
            using var aufnahme = await GameWindow.CaptureAsync(region, ScreenService);
            if (aufnahme is null || ScreenService.IsBlack(aufnahme.Bild)) return (default, TaktSchritt.Nichts, StellungTakt.Ruhe, []);
            var img = ScreenService.ToImage(aufnahme.Bild);
            bool behalten = false;
            try
            {
                var inhalt = SpielFeld.Inhalt(img.Width, img.Height);
                var blick = leser.Blick(img, inhalt);
                var (schritt, pause) = takt.Weiter(runde, blick, merken, DateTime.UtcNow);
                if (schritt == TaktSchritt.Halten)
                {
                    while (gehalten.Count > (takt.Frisch ? 0 : 1))
                    {
                        gehalten[^1].Bild.Dispose();
                        gehalten.RemoveAt(gehalten.Count - 1);
                    }
                    gehalten.Add((img, inhalt));
                    behalten = true;
                    return (blick, schritt, pause, []);
                }
                if (namen is not null && blick.Phase == GegnerPhase.Kampf) name = leser.Name(img, inhalt, namen);
                if (name is null && lobbynamen is not null && blick.Phase == GegnerPhase.Kampf)
                {
                    nameVersucht = true;
                    try { gegnername = leser.Name(img, inhalt, lobbynamen); } catch (Exception) { }
                }
                if (schritt == TaktSchritt.Nichts && !takt.Fertig) return (blick, schritt, pause, []);
                var gelesen = new List<GegnerBild>();
                if (schritt == TaktSchritt.Planung && faellig && (eigene || merken) && leser.Lies(img, inhalt, eigene, merken) is { } bild) gelesen.Add(bild);
                if (schritt == TaktSchritt.Planung && eigeneListe && PrognoseRegeln.ListeFaellig(prognose, merken, blick.Phase, gelesenBisher))
                {
                    listeVersucht = true;
                    try { liste = leser.Liste(img, inhalt); } catch (Exception) { }
                }
                if (schritt == TaktSchritt.Auswerten)
                    foreach (var (b, i) in Enumerable.Reverse(gehalten))
                        if (leser.Lies(b, i, prognose, merken) is { } start) gelesen.Add(start);
                foreach (var (b, _) in gehalten) b.Dispose();
                gehalten.Clear();
                return (blick, schritt, pause, gelesen);
            }
            finally { if (!behalten) img.Dispose(); }
        }, ct);
        if (ct.IsCancellationRequested || takt != _stellungTakt || runde != Runde || merken != GegnerMerken || rechnen != (StellungAktiv && StellungGestoert is null) || prognose != PrognoseAktiv || !LiveAktiv) return pause;
        _inPlanung = blick.ImSpiel && blick.Phase is GegnerPhase.Planung or GegnerPhase.PlanungEnde;
        SetzeKampf(blick.ImSpiel && blick.Phase == GegnerPhase.Kampf ? true : blick.ImSpiel && _inPlanung ? false : ImKampf && runde == _kampfRunde, runde);
        if (listeVersucht)
        {
            _listen++;
            _naechsteListe = DateTime.UtcNow + PrognoseRegeln.Listenpause;
        }
        if (nameVersucht) _namensversuche++;
        var stand = Stellung;
        if (schritt == TaktSchritt.Auswerten) foreach (var b in bilder)
            {
                stand.Kampf(b, runde, merken);
                Rekorder.Gegner(runde, b.Gegner);
            }
        if (stand.KampfGelesen) takt.Abschluss();
        if (takt.Fertig) stand.Abschliessen();
        if (name is not null) stand.Benenne(name);
        if (blick.Phase == GegnerPhase.Kampf)
        {
            _stellungRechner?.Stopp();
            stand.Verwerfe();
        }
        else if (bilder.Count > 0 && schritt == TaktSchritt.Planung)
        {
            _naechsteLesung = DateTime.UtcNow + Listenpause;
            if (bestand) bilder[0] = _bestand.Zugesagt(bilder[0], runde, _einkauf.Gekauft);
            if (eigene && bestand) _naechsterBestand = DateTime.UtcNow + (MerkeBestand(bilder[0], runde) ? Bestandspause : Listenpause);
            if (!rechnen) bilder[0] = bilder[0] with { Eigene = [], Bank = [] };
            if (stand.Planung(bilder[0], Stellungsumfeld(runde, rechnen)) is { } anfrage) Stellungsrechner.Rechne(anfrage);
        }
        ZeigeStellung();
        if (prognose) await PrognoseschrittAsync(runde, blick, schritt, bilder, liste, gegnername ?? name, ct);
        if (stand.NameFehlt && blick.Phase == GegnerPhase.Kampf) return pause < Namenspause ? pause : Namenspause;
        return schritt == TaktSchritt.Planung && StellungRat is { Passt: false } ? StellungTakt.Schnell : pause;
    }

    private void UebernimmStellung(StellungAntwort antwort)
    {
        if (StellungRat is null && !(Laeuft && LiveAktiv && StellungAktiv)) return;
        if (_stellung?.Antwort(antwort) == true) ZeigeStellung();
    }

    private void StellungAusgefallen(RechnerAus grund)
    {
        _stellung?.Verwerfe();
        Status = StellungTexte.Aus(grund, Language);
        ZeigeStellung();
    }

    private void ZeigeStellung()
    {
        var rat = StellungRat;
        var schluessel = (rat is null ? "" : rat.Schluessel + JsonSerializer.Serialize(_stellung?.Vorrang)) + "|" + StellungKarte?.Schluessel;
        if (schluessel == _stellungSchluessel) return;
        _stellungSchluessel = schluessel;
        bool pfeile = rat is { Passt: false };
        bool wechsel = pfeile != _stellungPfeile;
        _stellungPfeile = pfeile;
        OnPropertyChanged(nameof(StellungRat));
        RefreshOverlays();
        if (wechsel && _boardOverlay is not null && Laeuft) UpdateBoardVisibility();
    }

    private void VergissStellung()
    {
        VergissPrognose();
        _stellungRechner?.Freigeben();
        _stellung?.Vergiss();
        _stellungTakt = new();
        _standbilder = [];
        ZeigeStellung();
    }
}
