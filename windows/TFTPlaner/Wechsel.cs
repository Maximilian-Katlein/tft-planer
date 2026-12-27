using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed record Wechsel(int Anfang, int Von, int Zu, string Runde, DateTime Zeit)
{
    [JsonIgnore]
    public int Stage => TFTPlaner.Runde.Parse(Runde)?.Stage ?? 0;

    public bool Gilt(int comps, DateTime? jetzt = null) =>
        ((jetzt ?? DateTime.UtcNow) - Zeit).TotalSeconds < 3600
        && new[] { Anfang, Von, Zu }.All(i => i >= 0 && i < comps) && Von != Zu;

    public string Zeile(IReadOnlyList<Comp> comps) =>
        $"PLANWECHSEL: Auf {Runde} von {comps[Von].Name} auf {comps[Zu].Name} gewechselt. Der Wechsel ist entschieden und gilt bis zum Ende der Partie.\n"
        + $"Führe ihn jede Runde ein Stück weiter: Units, Items, Level und Rollen für {comps[Zu].Name}. Alte Units sind nur Übergang: erst ersetzen, dann verkaufen. Eine alte Unit mit drei Sternen bleibt auf dem Board. Rolle und kaufe nicht mehr für {comps[Von].Name}.";

    public string Hinweis(IReadOnlyList<Comp> comps, AppLanguage lang) => Lang.T(
        $"Gewechselt auf {Runde}, vorher {comps[Von].For(lang).Name} · Ctrl+Alt+P zurück",
        $"Pivoted at {Runde} from {comps[Von].For(lang).Name} · Ctrl+Alt+P to undo", lang);
}

public sealed class PivotVerlauf
{
    private readonly HashSet<int> _verlassen = [];

    public Wechsel? Aktiv { get; private set; }

    public static int? Ziel(LiveRat rat, int jetzt, int comps) =>
        rat.Pivot.Empfohlen && rat.PivotCompIndex is int i && i >= 0 && i < comps && i != jetzt ? i : null;

    public void Lade(Wechsel wechsel)
    {
        Aktiv = wechsel;
        _verlassen.Clear();
        _verlassen.UnionWith([wechsel.Anfang, wechsel.Von]);
    }

    public void Vergiss()
    {
        Aktiv = null;
        _verlassen.Clear();
    }

    public bool VonSelbst(int ziel, Runde? runde) =>
        runde is not null && !_verlassen.Contains(ziel) && Aktiv?.Stage != runde.Stage;

    public void Gewechselt(int von, int zu, string runde, DateTime zeit)
    {
        _verlassen.Add(von);
        Aktiv = new Wechsel(Aktiv?.Anfang ?? von, von, zu, runde, zeit);
    }

    public int? Zurueck(int jetzt)
    {
        if (Aktiv is not { } w) return null;
        _verlassen.Add(jetzt);
        _verlassen.Remove(w.Von);
        Aktiv = w.Von == w.Anfang ? null : w with { Von = w.Anfang, Zu = w.Von };
        return w.Von;
    }

    public static bool NeuePartie(Runde neu, Runde? alt, Wechsel? wechsel)
    {
        int vorher = Math.Max(alt?.Stage ?? 0, wechsel?.Stage ?? 0);
        return (neu.Stage == 1 && vorher > 1) || (neu.Stage == 2 && vorher >= 4);
    }
}
