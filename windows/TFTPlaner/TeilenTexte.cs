namespace TFTPlaner;

public static class TeilenTexte
{
    public const string Seite = "https://github.com/Maximilian-Katlein/tft-planer/blob/main/docs/match-data.md";

    public static string Titel(AppLanguage l) => Lang.T("Spieldaten", "Match data", l);
    public static string Frage(AppLanguage l) => Lang.T("Hilfst du mit, den Coach besser zu machen?", "Will you help make the coach better?", l);
    public static string Schalter(AppLanguage l) => Lang.T("Spieldaten mit dem Entwickler teilen", "Share match data with the developer", l);
    public static string Erklaerung(AppLanguage l) => Lang.T(
        "Nach jeder Partie gehen Boards, Gold, Ratschläge und Ergebnis an den Entwickler. Namen, Bilder und Videos bleiben auf deinem Rechner.",
        "After each match, boards, gold, advice and the result go to the developer. Names, pictures and videos stay on your computer.", l);
    public static string Mehr(AppLanguage l) => Lang.T("Was genau gesendet wird", "What exactly is sent", l);
    public static string Ja(AppLanguage l) => Lang.T("Ja, teilen", "Yes, share", l);
    public static string Nein(AppLanguage l) => Lang.T("Nein", "No", l);
    public static string Zeigen(AppLanguage l) => Lang.T("Meine Daten ansehen", "Show my data", l);
    public static string Loeschen(AppLanguage l) => Lang.T("Meine Daten löschen", "Delete my data", l);
}
