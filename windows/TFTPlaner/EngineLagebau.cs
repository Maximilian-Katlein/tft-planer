namespace TFTPlaner;

public sealed record EngineEingabe(Runde? Runde, HudStand? Hud, int? Hp, int? Serie, BrettKenntnis? Brett, IReadOnlyDictionary<string, int> Kopien, IReadOnlyDictionary<string, int> Gesehen,
    ItemLage? Items, FigurenStand? Figuren, XpGedaechtnis? Merker = null, EigenerStand? Stand = null, IReadOnlyDictionary<string, int>? Fertig = null);

public static class EngineLagebau
{
    private const double BrettSchwelle = .25;
    private const int BrettAlter = 7;

    public static EngineLage? Baue(EngineEingabe e, Engine engine, ItemBuch buch, Func<string, string> schluessel)
    {
        if (e.Runde is not { } runde || e.Hud is not { Level: int level, Gold: int gold } hud) return null;
        var kenntnis = e.Brett is { } b && Engine.Zeit(runde) - Engine.Zeit(b.Runde) is >= 0 and <= BrettAlter ? b : null;
        var brett = kenntnis?.Units.Where(u => u.Value > BrettSchwelle).ToDictionary(u => u.Key, u => u.Value) ?? [];
        var traits = new Dictionary<string, int>();
        foreach (var t in kenntnis?.Traits ?? [])
            if (t.Zahl is int zahl) traits[t.Name] = zahl;
        var items = (e.Items?.Lager ?? []).Concat((e.Items?.Traeger ?? []).SelectMany(t => t.Items)).ToList();
        int? figuren = e.Figuren is { } f && f.Runde.CompareTo(runde) == 0 && Math.Min(f.Sterne.Count, level + 1) is var z && z >= level - 2 ? z : null;
        var kopien = Umgeschluesselt(e.Kopien, schluessel);
        if (e.Stand is { } stand && Bestand.Verlaesslich(stand))
        {
            brett = stand.Brett.Select(f => f.Unit).OfType<string>().Where(u => engine.Kosten(u) > 0).Distinct().ToDictionary(u => u, _ => 1.0);
            kopien = Bestand.Kopien(stand).Where(k => engine.Kosten(k.Key) > 0).ToDictionary(k => k.Key, k => k.Value);
            figuren = Math.Min(stand.Brett.Count, level + 1);
        }
        else if (e.Stand is { } teils) Mindestens(Bestand.Kopien(teils));
        Mindestens(e.Fertig ?? new Dictionary<string, int>());

        void Mindestens(IReadOnlyDictionary<string, int> werte)
        {
            foreach (var (u, n) in werte)
                if (engine.Kosten(u) > 0) kopien[u] = Math.Max(kopien.GetValueOrDefault(u), n);
        }
        return new EngineLage(level, e.Merker is { } merker ? merker.Stand(level, hud.Xp, runde) : hud.Xp, gold, e.Hp ?? engine.MittlereHp(runde) ?? 100, e.Serie, brett, traits, kopien, Umgeschluesselt(e.Gesehen, schluessel),
            items.Where(buch.IstKomponente).ToList(), items.Where(i => !buch.IstKomponente(i) && !buch.IstWerkzeug(i)).Select(buch.ZaehltAls).ToList(),
            figuren, runde, Shop(hud, schluessel), kopien);
    }

    private static Dictionary<string, int> Umgeschluesselt(IReadOnlyDictionary<string, int> werte, Func<string, string> schluessel)
    {
        var aus = new Dictionary<string, int>();
        foreach (var (k, v) in werte)
            aus[schluessel(k)] = aus.GetValueOrDefault(schluessel(k)) + v;
        return aus;
    }

    private static List<string?> Shop(HudStand hud, Func<string, string> schluessel)
    {
        var rest = hud.ShopAlle.ToList();
        var plaetze = new string?[5];
        for (int i = 0; i < plaetze.Length && i < (hud.Plaetze?.Count ?? 0); i++)
            if (hud.Plaetze![i] is { } k && rest.Remove(k)) plaetze[i] = k;
        for (int i = 0; i < plaetze.Length && rest.Count > 0; i++)
            if (plaetze[i] is null)
            {
                plaetze[i] = rest[0];
                rest.RemoveAt(0);
            }
        return plaetze.Select(k => k is null ? null : schluessel(k)).ToList();
    }

    public static string Schluessel(string champion, Engine engine, Comp comp, DataStore store)
    {
        if (engine.Kosten(champion) > 0) return champion;
        var eigene = comp.Board.Concat(comp.Phasen.SelectMany(p => p.Board)).FirstOrDefault(u => TextUtil.Key(u.Name) == champion);
        return eigene?.Bild ?? store.UnitOderStart(champion)?.Bild ?? champion;
    }

    public static double Augmentmalus(string runde) => Runde.Parse(runde) is not { } r || r.Stage <= 2 ? 1.0 : r.Stage == 3 ? .6 : .3;

    public static Dictionary<string, double> Bonus(IReadOnlyList<GewaehltesAugment> genommen, IReadOnlyList<Comp> comps, StrategieBasis basis)
    {
        var bonus = new Dictionary<string, double>();
        var sicher = genommen.Where(g => g.Sicher).ToList();
        if (sicher.Count == 0) return bonus;
        foreach (var c in comps)
        {
            if (c.Quelle is not { } q) continue;
            var zuege = sicher.Select(g => (Zug: AugmentPlaner.Zug(g.Info, c, basis), Malus: Augmentmalus(g.Runde))).ToList();
            if (zuege.Any(z => z.Zug < 0)) bonus[q] = -zuege.Where(z => z.Zug < 0).Max(z => z.Malus);
            else if (zuege.Any(z => z.Zug > 0)) bonus[q] = .6;
        }
        return bonus;
    }
}

public sealed class XpGedaechtnis
{
    private (int Level, int Xp, int Zeit)? _gelesen;
    private (int Level, int Zeit)? _aufstieg;

    private static int Zeit(Runde r) => r.Stage < 2 ? r.Round : 4 + (r.Stage - 2) * 7 + r.Round;

    public int? Stand(int level, int? gelesen, Runde runde)
    {
        if (level < 2 || level >= Engine.XpBedarf.Length) return gelesen;
        int voll = Engine.XpBedarf[level], jetzt = Zeit(runde);
        if (gelesen is int x)
        {
            (_gelesen, _aufstieg) = ((level, x, jetzt), null);
            return x;
        }
        if (_gelesen is not { } g || level < g.Level) return voll / 2;
        if (level == g.Level) return Math.Min(voll - 1, g.Xp + 2 * Math.Max(0, jetzt - g.Zeit));
        if (_aufstieg is not { } a || a.Level != level) _aufstieg = a = (level, jetzt);
        return Math.Min(voll - 1, 2 * Math.Max(0, jetzt - a.Zeit));
    }
}

public sealed class EngineHud
{
    private const int SprungRunter = 10, SprungRauf = 20, Bestaetigung = 10;
    private static readonly TimeSpan Warten = TimeSpan.FromSeconds(2.5);

    private HudStand? _vorher;
    private DateTime _seit;
    private int? _anwaerter;
    private bool _goldOffen, _shopOffen;

    public HudStand? Stand { get; private set; }

    public void Lies(HudStand hud)
    {
        var alt = Stand;
        if (!_goldOffen && hud.Gold is int neu && alt?.Gold is int bisher && (bisher - neu > SprungRunter || neu - bisher > SprungRauf))
        {
            bool bestaetigt = _anwaerter is int a && (Math.Abs(neu - a) <= Bestaetigung || (a < bisher ? neu < a : neu > a));
            if (!bestaetigt)
            {
                _anwaerter = neu;
                return;
            }
        }
        if (hud.Gold is not null) (_anwaerter, _goldOffen) = (null, false);
        bool shopAusRunde = !_shopOffen;
        if (hud.ShopAlle.Count > 0) _shopOffen = false;
        if (alt is null)
        {
            Stand = hud;
            return;
        }
        int? level = hud.Level ?? alt.Level, gold = hud.Gold ?? alt.Gold;
        bool shopFehlt = shopAusRunde && hud.ShopAlle.Count == 0 && gold == alt.Gold;
        Stand = hud with
        {
            Level = level, Gold = gold, Xp = hud.Xp,
            ShopAlle = shopFehlt ? alt.ShopAlle : hud.ShopAlle, Plaetze = shopFehlt ? alt.Plaetze : hud.Plaetze
        };
    }

    public void NeueRunde(DateTime jetzt)
    {
        (_vorher, _seit, _anwaerter, _goldOffen, _shopOffen) = (Stand, jetzt, null, true, true);
    }

    public bool Frisch(DateTime jetzt) =>
        !_goldOffen && (_vorher is null || Stand is null || jetzt - _seit >= Warten
            || Stand.Gold != _vorher.Gold && Stand.ShopAlle.Count > 0 && !Stand.ShopAlle.SequenceEqual(_vorher.ShopAlle));
}

public sealed class RivalenMalus
{
    private const double Abzug = .3;
    private readonly HashSet<string> _gemieden = [];

    public void Wende(Dictionary<string, double> bonus, RivalenWarnung? warnung, string? quelle)
    {
        if (warnung?.Rat == RivalenRat.Wechseln && quelle is not null) _gemieden.Add(quelle);
        foreach (var q in _gemieden)
            bonus[q] = Math.Max(-1.0, bonus.GetValueOrDefault(q) - Abzug);
    }
}
