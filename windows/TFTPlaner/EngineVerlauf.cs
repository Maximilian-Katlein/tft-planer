namespace TFTPlaner;

public sealed record VerlaufKarte(int Platz, string Unit, double Wert, string Grund, bool Spaeter);

public sealed record VerlaufRat(string Zug, string Comp, bool Wechsel, string? Von, int Boden, int Teil, int Noch, int Ziellevel,
    IReadOnlyList<VerlaufKarte> Karten, bool Erledigt, IReadOnlyList<EngineMarker> Marker, EngineFaelle Faelle,
    IReadOnlyList<EngineAnteil> Kompass, EngineZiel Ziel, bool Offen, double Anteil, (int Level, Runde Bei)? Fahrplan = null);

public sealed class EngineVerlauf(Engine engine, string? anfang = null, bool nurStark = false)
{
    private const double Tipp = .2;

    private const int HpSprung = 5;
    private const int RollSpielraum = 9;

    private sealed record Start(int Gold, int Level, int Xp, int XpStand);

    private string? _comp = anfang;
    private Runde? _runde, _gewechselt;
    private (string Comp, Runde Runde)? _wunsch;
    private Start? _start;
    private List<EngineAnteil>? _letzte;
    private HashSet<string> _verlassen = [];
    private EngineUrteil? _u;
    private bool _fertig, _leer, _brett, _erbe = anfang is not null;
    private int _hp;

    public string? Comp => _comp;

    private static int XpGesamt(EngineLage st) => Engine.XpBedarf.Skip(2).Take(Math.Max(0, st.Level - 2)).Sum() + (st.Xp ?? 0);

    public void Vergiss() => Beginne(null);

    public void Beginne(string? comp)
    {
        (_comp, _runde, _gewechselt, _wunsch, _start, _u, _fertig, _leer, _brett, _hp) = (comp, null, null, null, null, null, false, false, false, 0);
        (_letzte, _verlassen, _erbe) = (null, [], comp is not null);
    }

    public VerlaufRat Neu(EngineLage st, IReadOnlyDictionary<string, double>? bonus = null, string? fest = null)
    {
        var r = st.Runde;
        bool neu = r != _runde;
        if (_runde is { } alte && Engine.Zeit(r) < Engine.Zeit(alte) - 6)
        {
            Vergiss();
            neu = true;
        }
        bool Gesperrt(string c) => (bonus?.GetValueOrDefault(c) ?? 0) <= -1;
        var nur = nurStark ? engine.Auswahl(_comp, fest) : null;
        var ko = _letzte is { } davor && r.Stage >= 3 && st.Brett.Count == 0 && (string.IsNullOrEmpty(fest) || davor.Any(x => x.Comp == fest)) ? davor : engine.Kompass(st, bonus, nur);
        _letzte = ko;
        var p = ko.ToDictionary(x => x.Comp, x => x.Wert);
        var top = ko[0].Comp;
        var alt = _comp;
        bool erst = _erbe && st.Brett.Count > 0;
        if (!string.IsNullOrEmpty(fest)) (_comp, _wunsch) = (fest, null);
        else if (_comp is null || !p.ContainsKey(_comp)) (_comp, _erbe) = (top, st.Brett.Count == 0);
        else if (top != _comp && _gewechselt != r)
        {
            bool frueh = r.Stage == 2;
            double schwelle = frueh ? engine.OffeneSchwelle : engine.Wechselschwelle;
            double vor = p[top] - p[_comp] - (_verlassen.Contains(top) ? engine.Rueckkehr : 0);
            bool gesperrt = frueh && Gesperrt(_comp) && !Gesperrt(top);
            if (vor >= .3 || gesperrt || vor >= schwelle && (erst || frueh || _wunsch is { } w && w.Comp == top && w.Runde != r)) (_comp, _wunsch) = (top, null);
            else if (vor >= schwelle)
            {
                if (_wunsch is not { } offen || offen.Comp != top) _wunsch = (top, r);
            }
            else _wunsch = null;
        }
        else if (top == _comp) _wunsch = null;
        bool dreht = alt is not null && _comp != alt;
        if (dreht)
        {
            _gewechselt = r;
            if (r.Stage >= 3 && !erst) _verlassen.Add(alt!);
        }
        if (erst) _erbe = false;
        var jetzt = engine.Urteil(st, _comp, bonus, true, nur);
        if (neu || dreht || _u is null || _start is null || st.Gold >= _start.Gold)
        {
            _runde = r;
            _start = new Start(st.Gold, st.Level, XpGesamt(st), st.Xp ?? 0);
            _u = jetzt;
            (_fertig, _leer, _hp, _brett) = (false, false, st.Hp, st.Brett.Count > 0);
        }
        else if (!_fertig && (Math.Abs(st.Hp - _hp) >= HpSprung || st.Brett.Count > 0 && !_brett))
        {
            _u = engine.Urteil(st with { Gold = _start.Gold, Level = _start.Level, Xp = _start.XpStand }, _comp, bonus, true, nur);
            (_hp, _brett) = (st.Hp, st.Brett.Count > 0);
        }
        var u = _u;
        var z = u.Zug;
        bool hoch = st.Level > _start.Level;
        bool genug = !Engine.Notfall(r.Stage, st.Hp) && jetzt.Ziel.Unit == u.Ziel.Unit && u.Ziel.Habe < u.Ziel.Will && u.Ziel.Will <= jetzt.Ziel.Habe;
        if (z == "LEVEL" && hoch || z == "XP_TEIL" && (hoch || XpGesamt(st) >= _start.Xp + 4 * u.Teil) || genug && (z == "ROLLEN" || z == "LEVEL_ROLLEN" && hoch))
            _fertig = true;
        if (z == "ROLLEN" || z == "LEVEL_ROLLEN" && hoch)
            _leer = st.Gold <= u.Boden + (_leer ? RollSpielraum : 1);
        bool erledigt = _fertig || _leer;
        var zug = erledigt ? "SPAREN" : z == "LEVEL_ROLLEN" && hoch ? "ROLLEN" : z;
        int noch = zug is "LEVEL" or "LEVEL_ROLLEN" ? (Math.Min(Engine.XpRest(st.Level, st.Xp ?? 0), 80) + 3) / 4 * 4 : 0;
        int teil = zug == "XP_TEIL" ? Math.Min(u.Teil, Math.Max(0, (int)Math.Ceiling((_start.Xp + 4 * u.Teil - XpGesamt(st)) / 4.0))) : 0;
        var karten = new List<VerlaufKarte>();
        int frei = st.Gold - noch - 4 * teil;
        foreach (var k in jetzt.Karten)
        {
            int n = Engine.Stueck(st, k.Unit);
            bool stern = n % 3 == 2 && n < 9 && (engine.ImPlan(_comp!, k.Unit) || st.Brett.GetValueOrDefault(k.Unit) > .6);
            double wert = stern ? Math.Max(k.Wert, .8) : k.Wert;
            if (wert < Tipp) continue;
            int kosten = engine.Kosten(k.Unit);
            var grund = stern ? "upgrade" : k.Grund == "upgrade" ? "stark" : k.Grund;
            karten.Add(new VerlaufKarte(k.Platz, k.Unit, wert, grund, kosten > frei && !(stern && kosten <= st.Gold) || kosten > st.Gold));
            if (kosten <= frei) frei -= kosten;
        }
        karten = karten.OrderByDescending(a => a.Wert).ThenBy(a => a.Platz).ToList();
        return new VerlaufRat(zug, _comp!, dreht, dreht ? alt : null, u.Boden, teil, noch, zug is "LEVEL" or "LEVEL_ROLLEN" ? _start.Level + 1 : st.Level,
            karten, erledigt, (erledigt ? jetzt : u).Marker, u.Faelle,
            ko.Take(3).Select(c => new EngineAnteil(c.Comp, Engine.Runden(c.Wert, 3))).ToList(), jetzt.Ziel, r.Stage == 2 || p[_comp!] < .25, p[_comp!],
            engine.Fahrplan(_comp!, st.Level + 1) is { } f && f.Ueblich > Engine.Zeit(r) ? (st.Level + 1, new Runde((f.Ueblich - 1) / 7, (f.Ueblich - 1) % 7 + 1)) : null);
    }
}
