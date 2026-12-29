namespace TFTPlaner;

public enum OverlayTeil { Coach, Plan }

public readonly record struct Lage(double X, double Y, double B, double H)
{
    public double Rechts => X + B;
    public double Unten => Y + H;
    public bool Enthaelt(Lage l) => l.X >= X && l.Y >= Y && l.Rechts <= Rechts && l.Unten <= Unten;
    public bool Schneidet(Lage l) => l.X < Rechts && X < l.Rechts && l.Y < Unten && Y < l.Unten;
}

public static class Fensterlage
{
    public const double BreiteMin = 280, BreiteMax = 1200, HoeheMin = 24, HoeheMax = 4000, Abstand = 5;

    public static double Breite(double b) => Math.Clamp(Math.Round(b), BreiteMin, BreiteMax);
    public static double Hoehe(double h) => Math.Clamp(Math.Round(h), HoeheMin, HoeheMax);
    public static double Oberkante(double anker, double hoehe, double schirmOben, double schirmUnten) => Math.Min(anker, Math.Max(schirmOben, schirmUnten - hoehe));

    public static Lage Ausweichen(Lage plan, Lage coach, Lage schirm)
    {
        if (!plan.Schneidet(coach)) return plan;
        double x = Math.Clamp(plan.X, schirm.X, Math.Max(schirm.X, schirm.Rechts - plan.B)), y = Math.Clamp(plan.Y, schirm.Y, Math.Max(schirm.Y, schirm.Unten - plan.H));
        Lage[] orte =
        [
            plan with { X = x, Y = coach.Unten + Abstand },
            plan with { X = x, Y = coach.Y - Abstand - plan.H },
            plan with { X = coach.Rechts + Abstand, Y = y },
            plan with { X = coach.X - Abstand - plan.B, Y = y }
        ];
        return orte.Where(schirm.Enthaelt).OrderBy(l => Math.Abs(l.X - plan.X) + Math.Abs(l.Y - plan.Y)).Cast<Lage?>().FirstOrDefault() ?? plan;
    }

    public static Lage Plan(Lage coach, Lage schirm, double skala)
    {
        double b = Breite(coach.B), h = Hoehe((coach.B < 470 * Math.Max(1, skala) ? 215 : 165) * Math.Max(1, skala));
        Lage[] orte =
        [
            new(coach.X, coach.Unten + Abstand, b, h),
            new(coach.X, coach.Y - Abstand - h, b, h),
            new(coach.Rechts + Abstand, coach.Y, b, h),
            new(coach.X - Abstand - b, coach.Y, b, h)
        ];
        foreach (var l in orte) if (schirm.Enthaelt(l)) return l;
        return new(Math.Min(Math.Max(coach.X, schirm.X), schirm.Rechts - b), schirm.Unten - h, b, h);
    }
}
