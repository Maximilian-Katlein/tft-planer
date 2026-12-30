namespace TFTPlaner;

public static class Planwahl
{
    private static int Finde(Plan plan, string? quelle) => quelle is null ? -1 : plan.Comps.FindIndex(c => c.Quelle == quelle);

    private static int Begrenzt(int i, Plan plan) => Math.Clamp(i, 0, Math.Max(0, plan.Comps.Count - 1));

    public static (int Index, Wechsel? Wechsel) Lade(AppSettings s, Plan plan, bool engine)
    {
        int count = plan.Comps.Count;
        if (!engine)
            return s.Wechsel is { } w && w.Gilt(count) ? (w.Zu, w) : (Begrenzt(s.CompIndex, plan), null);
        int i = Math.Max(0, Finde(plan, s.EngineComp));
        return (i, s.EngineWechsel is { } e && e.Gilt(count) && e.Zu == i ? e : null);
    }

    public static void Merke(AppSettings s, Plan plan, bool engine, int index)
    {
        if (engine) s.EngineComp = plan.Comps[Begrenzt(index, plan)].Quelle;
        else s.CompIndex = index;
    }

    public static Wechsel? Gespeichert(AppSettings s, bool engine) => engine ? s.EngineWechsel : s.Wechsel;

    public static void MerkeWechsel(AppSettings s, bool engine, Wechsel? wechsel)
    {
        if (engine) s.EngineWechsel = wechsel;
        else s.Wechsel = wechsel;
    }

    public static int Umschalten(AppSettings s, Comp bisher, Plan neu, bool engine)
    {
        if (s.Wechsel is { Zu: >= 0 } w) s.CompIndex = w.Zu;
        s.Wechsel = null;
        s.EngineWechsel = null;
        int i = Finde(neu, bisher.Quelle);
        return i >= 0 ? i : Lade(s, neu, engine).Index;
    }

    public static string? Anfang(AppSettings s, Plan plan, string? uebernommen) =>
        Finde(plan, uebernommen) >= 0 ? uebernommen : Finde(plan, s.EngineComp) >= 0 ? s.EngineComp : null;

    public static bool BleibtFest(bool fest, Comp bisher, Comp jetzt) => fest && bisher.Quelle is { } q && jetzt.Quelle == q;

    public static void NachUpdate(AppSettings s, Plan vorher, Plan neu)
    {
        var name = vorher.Comps.Count > 0 ? vorher.Comps[Begrenzt(s.CompIndex, vorher)].Name : null;
        int gleich = neu.Comps.FindIndex(c => c.Name == name);
        s.CompIndex = gleich >= 0 ? gleich : Begrenzt(s.CompIndex, neu);
        s.Wechsel = null;
    }
}
