using System.Security.Cryptography;
using System.Text;

namespace TFTPlaner.Tests;

public static class PromptSumme
{
    public static string Von(DataStore store, CoachStil stil)
    {
        var sb = new StringBuilder();
        var plan = store.Plan;
        var items = ItemSperre.Block(plan.Comps, store);
        var wissen = store.WissenFuer(stil);
        foreach (var lang in new[] { AppLanguage.De, AppLanguage.En })
            foreach (var rang in new[] { Rang.Ohne, Rang.Diamant })
            {
                sb.Append(ClaudeCoach.BuildSystemPrompt(plan, lang, wissen, rang, items)).Append('\u0001');
                sb.Append(ClaudeCoach.BuildSessionPrompt(plan, lang, wissen, rang, items)).Append('\u0001');
            }
        sb.Append(items);
        var hud = new HudStand(6, 42, ["Vayne", "Taric"]) { ShopAlle = ["taric", "vayne", "vayne"] };
        var lage = new ItemLage([new Traeger("vayne", true, ["da_handofjustice"], 0, .5, .5)], ["da_tearofthegoddess", "da_bfsword"]);
        var gekauft = new List<string> { "vayne", "taric" };
        for (int i = 0; i < plan.Comps.Count; i++)
        {
            var comp = plan.Comps[i];
            foreach (var runde in new[] { new Runde(2, 3), new Runde(3, 5), new Runde(4, 6) })
            {
                int phase = comp.IndexForRound(runde);
                var start = runde.Stage == 2 ? StartPlaner.Lage(plan.Comps, store, store.Wissen.ForPlan(plan.Patch).Starter ?? [], gekauft, hud.ShopAlle, lage, null, []) : null;
                var brett = BrettPlaner.Lage(new BrettFrage(comp, phase, runde, 6, 42, BrettPlaner.Bestand(lage, new Dictionary<string, int> { ["taric"] = 2 }), [1, 2, 1, 1],
                    hud.ShopAlle, gekauft, lage, new Serie(Flamme.Sieg, 3)), store);
                var gesperrt = Freischalt.Offen(comp, phase, 6, runde, gekauft, gekauft, store);
                var bindung = StartPlaner.Passung(plan.Comps, gekauft, [], StartPlaner.Komponenten(lage, store.Items), [], store.Strategie);
                var req = new CoachRequest("", i, phase, runde, hud, ["2-1 (Lv 4) -> Halten"], AboAnbieter.Claude, CoachModell.Sonnet, "", runde.Stage == 3 ? AppLanguage.En : AppLanguage.De, 71,
                    null, Rang.Gold, null, i == 1 ? new Wechsel(0, 0, 1, "3-2", DateTime.UtcNow) : null, lage, null, comp.Fehlend(["Vayne"], 6, phase, store, new HashSet<string>()),
                    start, null, [], [], bindung, stil, gesperrt, new Serie(Flamme.Niederlage, 4), brett);
                sb.Append(ClaudeCoach.BuildUserPrompt(req, store)).Append('\u0001');
                var bogenSchutz = ClaudeCoach.Schutz(comp, phase, null, plan.Comps);
                sb.Append(string.Join(",", bogenSchutz.Order(StringComparer.Ordinal))).Append('\u0001');
            }
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString().ReplaceLineEndings("\n"))));
    }
}
