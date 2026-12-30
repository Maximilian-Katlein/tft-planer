using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public enum CoachStil { Normal, Sologesang, Engine }

public static class CoachStilExtensions
{
    public static string Key(this CoachStil s) => s.ToString().ToLowerInvariant();
    public static CoachStil Parse(string? text) => Enum.TryParse<CoachStil>(text, true, out var s) && Enum.IsDefined(s) ? s : CoachStil.Normal;
    public static string Title(this CoachStil s) => s switch { CoachStil.Sologesang => "Sologesang", CoachStil.Engine => "Engine", _ => "Normal" };

    public static string Hinweis(this CoachStil s, AppLanguage lang) => s == CoachStil.Engine
        ? Lang.T("Rechnet jede Lage selbst durch: Tempo, Käufe und Richtung über alle 50 Comps, gelernt aus gemessenen Partien sehr starker Spieler. Die KI ergänzt nur Details.",
            "Calculates every spot itself: tempo, buys and direction across all 50 comps, learned from measured games of very strong players. The AI only adds details.", lang)
        : s == CoachStil.Sologesang
        ? Lang.T("Denkt und entscheidet nach dem Spielstil von Sologesang, ausgewertet aus seinen öffentlichen Videos, dazu Tipps aus einer Coaching-Partie. Kein offizielles Angebot von Sologesang.",
            "Thinks and decides in Sologesang's play style, based on his public videos, plus tips from a coached game. Not an official Sologesang product.", lang)
        : Lang.T("Der bisherige Coach mit dem Standardplan.", "The regular coach with the standard plan.", lang);
}

public sealed record StilWissen(
    [property: JsonPropertyName("denkweise")] List<GrundlagenText> Denkweise,
    [property: JsonPropertyName("regeln")] List<Regel> Regeln,
    [property: JsonPropertyName("ohne")] List<string> Ohne)
{
    public static StilWissen? Load(string resourcesDir, CoachStil stil)
    {
        if (stil != CoachStil.Sologesang) return null;
        try
        {
            var s = JsonSerializer.Deserialize<StilWissen>(File.ReadAllText(Path.Combine(resourcesDir, $"coach_{stil.Key()}.json")));
            return s is { Denkweise: not null, Regeln: not null, Ohne: not null } ? s : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public WissensBasis Auf(WissensBasis basis) => basis with
    {
        Denkweise = Denkweise,
        Grundlagen = basis.Grundlagen.Where(g => g.Id is null || !Ohne.Contains(g.Id)).ToList(),
        Regeln = [.. Regeln, .. basis.Regeln.Where(r => !Ohne.Contains(r.Id))]
    };
}
