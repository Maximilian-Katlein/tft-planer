using System.Text.Json;

namespace TFTPlaner;

public sealed record EngineKauf(UnitInfo Unit, string? Zusatz, bool Jetzt);

public sealed record EngineRichtung(int Index, UnitInfo? Carry, string Name, double Anteil, bool Fest);

public sealed record EngineAnsicht(string Titel, IReadOnlyList<EngineKauf> Kaeufe, IReadOnlyList<string> Gruende, string? Beleg, IReadOnlyList<EngineRichtung> Richtungen, bool Offen);

public sealed record Brettkachel(UnitInfo Unit, int Sterne, bool Da, bool Kaufen);

public sealed record EngineKontext(DataStore Store, EngineTexte Texte, AppLanguage Sprache, int CompIndex, bool Fest)
{
    public string? CompName(string quelle) => Store.Plan.Comps.FirstOrDefault(c => c.Quelle == quelle)?.For(Sprache).Name;
}

public static class EngineRat
{
    private const int BelegAb = 12;
    private const int MaxKaeufe = 3;
    private const int MaxKacheln = 6;

    public static LiveRat Baue(VerlaufRat r, EngineLage lage, int? hp, string? von, EngineKontext k)
    {
        var comps = k.Store.Plan.Comps;
        var zug = k.Texte.Zug(r.Zug, r.Boden, r.Teil, k.Sprache) ?? r.Zug;
        var jetzt = r.Karten.Where(x => !x.Spaeter).GroupBy(x => x.Unit).Take(MaxKaeufe).ToList();
        var kaeufe = jetzt.Select(g => new EngineKauf(Unit(g.Key, k.Store), g.Count() > 1 ? $"{g.Count()}×" : null, true)).ToList();
        foreach (var karte in r.Karten.Where(x => x.Spaeter))
        {
            var unit = Unit(karte.Unit, k.Store);
            if (kaeufe.Any(x => x.Unit.Bild == unit.Bild)) continue;
            if (r.Zug == "SPAREN" && unit.Kosten == lage.Gold + 1) kaeufe.Add(new(unit, Lang.T("nach dem Kampf", "after the fight", k.Sprache), false));
        }
        var gruende = Gruende(r, von is not null, k);
        var ablauf = kaeufe.Where(x => x.Jetzt).Select(x => $"KAUFEN {x.Unit.Name}").ToList();
        if (r.Zug is "LEVEL" or "LEVEL_ROLLEN") ablauf.Add($"LEVEL {r.Ziellevel}");
        if (r.Zug == "XP_TEIL" && r.Teil > 0) ablauf.Add($"XP {r.Teil}");
        if (r.Zug is "ROLLEN" or "LEVEL_ROLLEN") ablauf.Add($"ROLLEN {r.Boden}");
        else ablauf.Add($"SPAREN {Sparziel(r, lage, jetzt.SelectMany(g => g).Sum(x => Unit(x.Unit, k.Store).Kosten))}");

        var richtungen = Richtungen(r, k);
        bool wechsel = von is not null;
        string grund = wechsel ? Wechselgrund(r, von!, k) : "";
        var aktion = r.Zug switch
        {
            "LEVEL" or "LEVEL_ROLLEN" or "XP_TEIL" => LiveAktion.Leveln,
            "ROLLEN" => LiveAktion.Rollen,
            _ => jetzt.Count > 0 ? LiveAktion.Kaufen : LiveAktion.Halten
        };
        var ansicht = new EngineAnsicht(r.Zug == "LEVEL" ? $"{zug}, Level {r.Ziellevel}" : zug, kaeufe, gruende, Beleg(r, k), richtungen, lage.Runde.Stage == 2);
        return new LiveRat(aktion, lage.Runde.Text, lage.Level, lage.Gold, hp, kaeufe.Where(x => x.Jetzt).Select(x => x.Unit.Name).ToList(), string.Join(". ", gruende), null, null, [],
            new PivotHinweis(wechsel, wechsel ? comps[k.CompIndex].For(k.Sprache).Name : null, grund), wechsel ? k.CompIndex : null, null)
        {
            Schritt = zug, Ablauf = ablauf, Rechnung = ansicht
        };
    }

    private static UnitInfo Unit(string schluessel, DataStore store) => store.UnitOderStart(schluessel) ?? new UnitInfo(schluessel, schluessel, 1);

    private static int Sparziel(VerlaufRat r, EngineLage lage, int kaeufe) => Sparziel(r, Math.Max(0, lage.Gold - r.Noch - 4 * r.Teil - kaeufe));

    public static int Sparziel(VerlaufRat r, int rest)
    {
        var ziel = r.Marker.FirstOrDefault(m => m.Id == "gold_ziel");
        int hoechstens = ziel is null ? 50 : ziel.Werte.TryGetValue("ziel", out var z) ? Convert.ToInt32(z, System.Globalization.CultureInfo.InvariantCulture) : 85;
        return Math.Min(hoechstens, (rest / 10 + 1) * 10);
    }

    private static string[] Richtung(string zug) => zug switch
    {
        "SPAREN" => ["SPAREN"],
        "LEVEL" or "XP_TEIL" => ["LEVEL"],
        "ROLLEN" => ["ROLLEN"],
        "LEVEL_ROLLEN" => ["LEVEL", "ROLLEN"],
        _ => []
    };

    public static IReadOnlyList<EngineMarker> Passende(VerlaufRat r, bool wechsel)
    {
        var richtungen = Richtung(r.Zug).Concat(wechsel ? ["WECHSELN"] : []).ToHashSet();
        var passend = r.Marker.Where(m => richtungen.Contains(m.Richtung) && (m.Id != "items_falsch" || Equals(m.Werte.GetValueOrDefault("comp"), r.Comp))).OrderByDescending(m => m.Staerke).Take(2).ToList();
        return passend.Count > 0 ? passend : r.Marker.Where(m => m.Id is "richtung_klar" or "carry_da").OrderByDescending(m => m.Staerke).Take(2).ToList();
    }

    private static List<string> Gruende(VerlaufRat r, bool wechsel, EngineKontext k) =>
        Passende(r, wechsel).Select(m => k.Texte.Satz(m, k.Sprache, k.CompName)).OfType<string>().ToList();

    private static string Wechselgrund(VerlaufRat r, string von, EngineKontext k)
    {
        var marker = r.Marker.FirstOrDefault(m => m.Richtung == "WECHSELN" && m.Id == "richtung_dreht")
            ?? new EngineMarker("richtung_dreht", 0, "WECHSELN", new Dictionary<string, object> { ["nach"] = r.Comp, ["von"] = von });
        return k.Texte.Satz(marker, k.Sprache, k.CompName) ?? "";
    }

    public static string? Beleg(VerlaufRat r, EngineKontext k)
    {
        if (r.Erledigt || r.Faelle.N < BelegAb || EngineTexte.Anteil(r.Zug, r.Faelle) is not { } a) return null;
        int prozent = a.Id == "BELEG_ROLL" ? 30 : 50;
        return a.Zahl * 100 >= prozent * r.Faelle.N ? k.Texte.Beleg(r.Zug, r.Faelle, k.Sprache) : null;
    }

    private static List<EngineRichtung> Richtungen(VerlaufRat r, EngineKontext k)
    {
        var comps = k.Store.Plan.Comps;
        EngineRichtung? Zeile(string quelle, double anteil)
        {
            int i = comps.FindIndex(c => c.Quelle == quelle);
            if (i < 0) return null;
            var comp = comps[i].For(k.Sprache);
            return new EngineRichtung(i, comp.Items.Count > 0 ? comp.Items[0].Unit : null, comp.Name, anteil, k.Fest && quelle == r.Comp);
        }
        var liste = r.Kompass.Select(a => Zeile(a.Comp, a.Wert)).OfType<EngineRichtung>().ToList();
        if (liste.Count > 0 && r.Kompass.All(a => a.Comp != r.Comp) && Zeile(r.Comp, r.Anteil) is { } eigene) liste[^1] = eigene;
        return liste;
    }

    public static List<Brettkachel> Brettkacheln(BrettLage brett, EngineAnsicht? ansicht, DataStore store)
    {
        var kaufen = (ansicht?.Kaeufe ?? []).Where(x => x.Jetzt).Select(x => x.Unit.Bild).ToHashSet();
        var alle = new List<Brettkachel>();
        foreach (var b in brett.Jetzt)
            if (store.UnitOderStart(b.Bild) is { } u)
            {
                bool da = brett.Besitz.Contains(b.Bild);
                alle.Add(new Brettkachel(u, b.Sterne, da, !da && kaufen.Contains(u.Bild)));
            }
        return alle.Count > MaxKacheln ? alle.Where(x => x.Da || x.Kaufen).ToList() : alle;
    }

    public static List<Verkauf> OhneKaeufe(IReadOnlyList<Verkauf> verkauf, EngineAnsicht? ansicht, DataStore store)
    {
        var kaufen = (ansicht?.Kaeufe ?? []).SelectMany(x => new[] { store.ChampionKey(x.Unit.Name), x.Unit.Bild }).OfType<string>().ToHashSet();
        return verkauf.Where(v => store.ChampionKey(v.Unit) is not { } k || !kaufen.Contains(k)).ToList();
    }

    public static string Rivalentext(RivalenWarnung warnung, VerlaufRat? r, Comp comp, IReadOnlyList<Comp> comps, AppLanguage lang)
    {
        var name = comp.For(lang).Name;
        var carry = Rivalen.Kern(comp).FirstOrDefault()?.Name ?? name;
        var text = warnung.Gegner > 1
            ? Lang.T($"{warnung.Gegner} Gegner spielen {name}.", $"{warnung.Gegner} rivals are playing {name}.", lang)
            : Lang.T($"Ein Gegner spielt {name}.", $"A rival is playing {name}.", lang);
        text += " " + Lang.T($"Deine Chance auf {carry} sinkt.", $"Your chance of hitting {carry} drops.", lang);
        if (warnung.Rat == RivalenRat.Wechseln
            && r?.Kompass.Where(a => a.Comp != comp.Quelle).Select(a => comps.FirstOrDefault(c => c.Quelle == a.Comp)).OfType<Comp>().FirstOrDefault() is { } andere)
            text += $" Alternative: {andere.For(lang).Name}.";
        if (warnung.Rat == RivalenRat.Rollen && r?.Zug is "ROLLEN" or "LEVEL_ROLLEN")
            text += " " + Lang.T("Rolle jetzt.", "Roll now.", lang);
        return text;
    }

    public static LiveRat MitKi(LiveRat engine, LiveRat? ki) => ki is null ? engine : engine with
    {
        Bank = ki.Bank, Verkaufen = ki.Verkaufen, Traeger = ki.Traeger, Fehlt = ki.Fehlt, ItemsTipp = ki.ItemsTipp, BoardTipp = ki.BoardTipp, Aufstellung = ki.Aufstellung
    };

    public static bool Gleich(LiveRat? a, LiveRat? b) => ReferenceEquals(a, b) || a is not null && b is not null && JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);
}

public sealed class EngineStand
{
    private VerlaufRat? _rechnung;
    private EngineLage? _lage;
    private int? _hp;
    private (string Comp, Runde Runde)? _wechsel;
    private (LiveRat Rat, Runde Runde, string Comp)? _ki;

    public VerlaufRat? Rechnung => _rechnung;
    public EngineLage? Lage => _lage;
    public string? Fehler { get; private set; }

    private const int TafelAbStage = 3;

    public bool Setze(EngineErgebnis e, bool fest)
    {
        var vorher = _rechnung?.Comp ?? e.Anfrage.Anfang;
        (_rechnung, _lage, _hp) = (e.Rat, e.Anfrage.Lage, e.Anfrage.Hp);
        if (_wechsel is { } w && w.Runde != e.Anfrage.Lage.Runde) _wechsel = null;
        if (vorher is null || vorher == e.Rat.Comp) return false;
        if (fest || e.Anfrage.Lage.Runde.Stage < TafelAbStage)
        {
            _wechsel = null;
            return false;
        }
        _wechsel = (vorher, e.Anfrage.Lage.Runde);
        return true;
    }

    public void Details(LiveRat ki, Runde runde, string comp)
    {
        _ki = (ki, runde, comp);
        Fehler = null;
    }

    public void Gescheitert(string fehler) => Fehler = fehler;

    public void NeueRunde() => Fehler = null;

    public void Quittiere() => _wechsel = null;

    public LiveRat? Rat(EngineKontext k)
    {
        if (_rechnung is not { } r || _lage is not { } lage) return null;
        var rat = EngineRat.Baue(r, lage, _hp, _wechsel?.Comp, k);
        return _ki is { } ki && ki.Runde == lage.Runde && ki.Comp == r.Comp ? EngineRat.MitKi(rat, ki.Rat) : rat;
    }

    public void Vergiss()
    {
        (_rechnung, _lage, _hp, _wechsel, _ki, Fehler) = (null, null, null, null, null, null);
    }
}
