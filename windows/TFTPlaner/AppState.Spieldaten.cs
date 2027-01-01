namespace TFTPlaner;

public sealed partial class AppState
{
    private DatenVersand? _versand;
    private bool _loeschtDaten;
    private Task<Sendung>? _sendung;

    public DatenVersand Versand { get => _versand ??= new(Partien.Ordner, Spieldaten.Adresse); set => _versand = value; }
    public bool TeilenMoeglich => Versand.Moeglich;
    public bool TeilenFragen => TeilenMoeglich && Settings.Teilen is null;
    public string? TeilenMeldung { get; private set; }
    public bool LoeschtDaten => _loeschtDaten;

    public bool Teilen
    {
        get => TeilenMoeglich && Settings.Teilen == true;
        set
        {
            if (Settings.Teilen == value) return;
            Settings.Teilen = value;
            if (value)
            {
                Settings.TeilenAb = DateTime.Now;
                Settings.Installation ??= Guid.NewGuid().ToString();
            }
            Settings.Save();
            MeldeTeilen(null);
        }
    }

    private void MeldeTeilen(string? text)
    {
        TeilenMeldung = text;
        OnPropertyChanged(nameof(Teilen));
    }

    private DatenPartie? Datensatz(Partie p) => Rekorder.Lade(p.Id) is { } m && Guid.TryParse(p.Id, out _)
        ? Spieldaten.Baue(p, m, Store, Settings.Installation ?? Guid.Empty.ToString(), Updater.DieseVersion.ToString(3), Language, Settings.Rang) : null;

    private void NotiereZug()
    {
        if (!MitEngine || Runde is not { } runde || Zugplan is not { Warten: null } plan || plan.Runde != runde || _engineStand is not { Rechnung: { } rat, Lage: { } lage }) return;
        Rekorder.Zug(runde, plan, rat.Anteil, lage, ItemLage?.Lager ?? [], _augments.Genommen.Select(a => a.Info.Key));
    }

    public async Task BewacheVersandAsync(TimeSpan? takt = null)
    {
        int fehler = 0;
        while (!_ende.IsCancellationRequested)
        {
            var pause = takt ?? TimeSpan.FromSeconds(30);
            if (Teilen && !_loeschtDaten && Settings.TeilenAb is { } ab && Versand.Faellig(Partien.Partien, Partien.Aktive?.Id, ab, DateTime.Now) is { } p)
            {
                var install = Settings.Installation;
                _sendung = VersendeAsync(p);
                var ergebnis = await _sendung;
                if (ergebnis == Sendung.Spaeter) pause *= Math.Min(60, 1 << Math.Min(6, fehler++));
                else
                {
                    fehler = 0;
                    if (install == Settings.Installation) Versand.Merke(p);
                }
            }
            try { await Task.Delay(pause, _ende.Token); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task<Sendung> VersendeAsync(Partie p)
    {
        try { return Datensatz(p) is { } d ? await Task.Run(() => Versand.SendeAsync(d, _ende.Token)) : Sendung.Abgelehnt; }
        catch (Exception) when (!_ende.IsCancellationRequested) { return Sendung.Abgelehnt; }
        catch (OperationCanceledException) { return Sendung.Spaeter; }
    }

    public async Task LoescheGesendetesAsync()
    {
        if (_loeschtDaten || Settings.Installation is not { } install) return;
        _loeschtDaten = true;
        MeldeTeilen(Lang.T("Deine Daten werden gelöscht…", "Deleting your data…", Language));
        if (_sendung is { } laufend) await laufend;
        bool weg = await Task.Run(() => Versand.LoescheAsync(install, _ende.Token));
        _loeschtDaten = false;
        if (weg)
        {
            (Settings.Teilen, Settings.Installation, Settings.TeilenAb) = (false, null, null);
            Settings.Save();
            Versand.Vergiss();
        }
        MeldeTeilen(weg ? Lang.T("Alles gelöscht, es wird nichts mehr gesendet", "Everything deleted, nothing is sent any more", Language)
            : Lang.T("Löschen hat nicht geklappt, bitte später noch einmal", "Deleting did not work, please try again later", Language));
    }

    public async Task<string?> ZeigeSpieldatenAsync()
    {
        var saetze = Partien.Partien.Where(p => p.Zaehlt()).Take(20).Select(Datensatz).OfType<DatenPartie>().ToList();
        if (saetze.Count > 0 && await Task.Run(() => Versand.Zeige(saetze))) return Versand.Ordner;
        MeldeTeilen(Lang.T("Noch keine aufgezeichnete Partie", "No recorded match yet", Language));
        return null;
    }
}
