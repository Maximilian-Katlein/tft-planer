namespace TFTPlaner;

public sealed record VerlaufKarte(int Platz, string Unit, double Wert, string Grund, bool Spaeter);

public sealed record VerlaufRat(string Zug, string Comp, bool Wechsel, string? Von, int Boden, int Teil, int Noch, int Ziellevel,
    IReadOnlyList<VerlaufKarte> Karten, bool Erledigt, IReadOnlyList<EngineMarker> Marker, EngineFaelle Faelle,
    IReadOnlyList<EngineAnteil> Kompass, EngineZiel Ziel, bool Offen, double Anteil);

public sealed class EngineVerlauf(Engine engine)
{
    private const double Tipp = .2;

    private sealed record Start(int Gold, int Level, int Xp, int Habe);

    private string? _comp;
    private Runde? _runde, _gewechselt;
    private (string Comp, Runde Runde)? _wunsch;
    private Start? _start;
    private EngineUrteil? _u;
    private bool _fertig;

    public string? Comp => _comp;

    private static int XpGesamt(EngineLage st) => Engine.XpBedarf.Skip(2).Take(Math.Max(0, st.Level - 2)).Sum() + (st.Xp ?? 0);

    public void Vergiss()
    {
        (_comp, _runde, _gewechselt, _wunsch, _start, _u, _fertig) = (null, null, null, null, null, null, false);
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
        var ko = engine.Kompass(st, bonus);
        var p = ko.ToDictionary(x => x.Comp, x => x.Wert);
        var top = ko[0].Comp;
        var alt = _comp;
        if (!string.IsNullOrEmpty(fest)) (_comp, _wunsch) = (fest, null);
        else if (_comp is null || !p.ContainsKey(_comp)) _comp = top;
        else if (top != _comp && _gewechselt != r)
        {
            double vor = p[top] - p[_comp];
            bool gesperrt = (bonus?.GetValueOrDefault(_comp) ?? 0) <= -1;
            if (vor >= .3 || gesperrt || vor >= engine.Wechselschwelle && _wunsch is { } w && w.Comp == top && w.Runde != r) (_comp, _wunsch) = (top, null);
            else if (vor >= engine.Wechselschwelle)
            {
                if (_wunsch is not { } offen || offen.Comp != top) _wunsch = (top, r);
            }
            else _wunsch = null;
        }
        else if (top == _comp) _wunsch = null;
        bool dreht = alt is not null && _comp != alt;
        if (dreht) _gewechselt = r;
        var jetzt = engine.Urteil(st, _comp, bonus, true);
        if (neu || dreht || _u is null || _start is null || st.Gold > _start.Gold + 8 && (_fertig || _u.Zug == "SPAREN"))
        {
            _runde = r;
            _start = new Start(st.Gold, st.Level, XpGesamt(st), jetzt.Ziel.Habe);
            _u = jetzt;
            _fertig = false;
        }
        var u = _u;
        var z = u.Zug;
        bool hoch = st.Level > _start.Level;
        bool genug = jetzt.Ziel.Unit == u.Ziel.Unit && u.Ziel.Habe < u.Ziel.Will && u.Ziel.Will <= jetzt.Ziel.Habe;
        bool unten = st.Gold <= u.Boden + 1 || genug;
        if (z == "LEVEL" && hoch || z == "XP_TEIL" && (hoch || XpGesamt(st) >= _start.Xp + 4 * u.Teil) || z == "ROLLEN" && unten || z == "LEVEL_ROLLEN" && hoch && unten)
            _fertig = true;
        var zug = _fertig ? "SPAREN" : z == "LEVEL_ROLLEN" && hoch ? "ROLLEN" : z;
        int noch = zug is "LEVEL" or "LEVEL_ROLLEN" ? (Math.Min(Engine.XpRest(st.Level, st.Xp ?? 0), 80) + 3) / 4 * 4 : 0;
        int teil = zug == "XP_TEIL" ? Math.Max(0, (int)Math.Ceiling((_start.Xp + 4 * u.Teil - XpGesamt(st)) / 4.0)) : 0;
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
            karten, _fertig, (_fertig ? jetzt : u).Marker, u.Faelle,
            ko.Take(3).Select(c => new EngineAnteil(c.Comp, Engine.Runden(c.Wert, 3))).ToList(), jetzt.Ziel, r.Stage == 2 || p[_comp!] < .25, p[_comp!]);
    }
}
