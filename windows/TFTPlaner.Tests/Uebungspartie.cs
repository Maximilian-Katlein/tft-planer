using System.Text.Json;

namespace TFTPlaner.Tests;

public static class Uebungspartie
{
    public sealed record Schritt(string Runde, int[] Level, int[] Gold, int Hp, string Aktion, string Text, string Rat)
    {
        public string[] Kaufen { get; init; } = [];
        public string[] Lager { get; init; } = [];
        public string[] Fehlt { get; init; } = [];
    }

    private static readonly string[] Vier = ["da_component_recurvebow", "da_component_tearofthegoddess", "da_component_giantsbelt", "da_component_negatroncloak"];

    public static readonly Schritt[] Verlauf =
    [
        new("2-1", [3, 4], [12, 8], 100, "LEVELN", "Buy level 4", "Then field your strongest four units."),
        new("2-3", [4], [18], 94, "HALTEN", "Hold 10 gold", "Keep interest and look for pairs."),
        new("2-5", [4], [28], 86, "LEVELN", "Buy level 5", "Level 5 now, then build interest.") { Lager = Vier[..2] },
        new("3-1", [5], [36], 80, "HALTEN", "Hold 30 gold", "Save for level 6 at 3-2."),
        new("3-2", [5], [44], 74, "LEVELN", "Buy level 6", "Level 6 and add one frontliner.") { Lager = Vier[..3], Fehlt = ["Zac"] },
        new("3-5", [5, 6], [52, 48], 61, "LEVELN", "Buy level 7", "Go to 7 now and save for 8.") { Lager = Vier, Fehlt = ["Zac"] },
        new("4-1", [6], [62], 49, "LEVELN", "Buy level 7", "You are behind on levels, buy 7 now.") { Lager = Vier, Fehlt = ["Zac", "Olaf"] },
        new("4-2", [6, 7], [70, 58], 41, "ROLLEN", "Roll down to 20 gold", "Your board is too weak, find Vayne two stars.") { Kaufen = ["Vayne"], Lager = Vier, Fehlt = ["Zac", "Olaf"] },
        new("4-5", [7], [76], 29, "ROLLEN", "Roll down to 10 gold", "Two losses from death, spend it all.") { Kaufen = ["Zac"], Lager = Vier, Fehlt = ["Zac"] },
        new("5-1", [7, 8], [84, 40], 18, "ROLLEN", "Roll to zero", "Now or never, roll everything.") { Kaufen = ["Zac"], Lager = ["da_component_giantsbelt"], Fehlt = ["Zac"] },
        new("5-3", [8], [44, 6], 6, "ROLLEN", "Roll to zero", "Find Zac two stars.") { Kaufen = ["Zac"] }
    ];

    public static Partie Spiele(DataStore store, PartienSpeicher partien, Rekorder rekorder, Comp comp, DateTime beginn, bool mitBild, int platz, FilmTeil? film = null)
    {
        for (int i = 0; i < Verlauf.Length; i++)
        {
            var s = Verlauf[i];
            var r = Runde.Parse(s.Runde)!;
            var t = beginn.AddSeconds(i * 170);
            rekorder.NeueRunde(r, comp, t);
            partien.NeueRunde(r, comp, store.Plan.Patch, s.Level[^1], s.Hp, t);
            rekorder.Verbinde(partien.Aktive);
            for (int k = 0; k < Math.Max(s.Level.Length, s.Gold.Length); k++)
                for (int n = 0; n < 2; n++)
                    rekorder.Hud(new HudStand(s.Level[Math.Min(k, s.Level.Length - 1)], s.Gold[Math.Min(k, s.Gold.Length - 1)], []) { ShopAlle = [$"a{i}{k}", $"b{i}{k}", $"c{i}{k}", "zac", "olaf"] }, t.AddSeconds(k * 6 + n * 2));
            rekorder.Items(new ItemLage([new Traeger("vayne", true, ["da_guinsoosrageblade"], 0, 0, 0)], s.Lager));
            var rat = JsonSerializer.Serialize(new { aktion = s.Aktion, runde = s.Runde, level = s.Level[0], gold = s.Gold[0], hp = s.Hp, kaufen = s.Kaufen, schritt = s.Text, empfehlung = s.Rat, fehlt = s.Fehlt });
            if (LiveRat.Parse(rat, store.Plan.Comps, null, store) is { } l) rekorder.Rat(l, r, comp);
            if (mitBild) rekorder.Bild(Pixelbild.AusBgrx(Grau(640, 360), 640, 360), r);
        }
        if (film is not null) rekorder.Film(film);
        var p = partien.Aktive!;
        var ende = beginn.AddSeconds(Verlauf.Length * 170);
        for (int i = 0; i < 2; i++) partien.Gelesen(platz, () => null, ende);
        rekorder.Schliesse();
        return partien.Partien.First(x => x.Id == p.Id);
    }

    private static byte[] Grau(int breite, int hoehe)
    {
        var b = new byte[breite * hoehe * 4];
        Array.Fill(b, (byte)120);
        return b;
    }

    public const string Antwort = """
        ```json
        {"fazit":{"de":"Du hattest ab 4-1 über 60 Gold auf der Bank, während deine HP von 49 auf 18 fielen.","en":"From 4-1 you sat on more than 60 gold while your health fell from 49 to 18."},
         "fokus":{"de":"Unter 50 HP rollst du auf 4-2 bis 20 Gold.","en":"Below 50 HP, roll down to 20 gold on 4-2."},
         "staerken":[{"runde":"2-1","text":{"de":"Level 4 pünktlich auf 2-1.","en":"Level 4 on time at 2-1."}}],
         "fehler":[
          {"runde":"4-5","art":"rollen","schwere":3,"urheber":"spieler","was":{"de":"76 Gold bei 29 HP behalten, obwohl der Coach Rollen riet.","en":"You kept 76 gold at 29 HP although the coach told you to roll."},"besser":{"de":"Auf 4-2 bis 20 Gold rollen, bis Vayne zwei Sterne hat.","en":"Roll down to 20 gold on 4-2 until Vayne has two stars."},"regel":"gibtesnicht"},
          {"runde":"3-2","art":"level","schwere":2,"urheber":"spieler","was":{"de":"Mit 44 Gold auf Level 5 geblieben, Level 6 kam erst auf 3-5.","en":"You stayed level 5 with 44 gold, level 6 only came on 3-5."},"besser":{"de":"Level 6 auf 3-2 kaufen, die Zinsen bleiben fast gleich.","en":"Buy level 6 on 3-2, your interest barely changes."},"regel":"lv6"},
          {"runde":"4-1","art":"items","schwere":2,"urheber":"coach","was":{"de":"Vier Komponenten lagen seit 3-5 ungenutzt, der Coach hat das nicht erwähnt.","en":"Four components sat unused since 3-5 and the coach never mentioned it."},"besser":{"de":"Spätestens auf 4-1 zwei Items für den Tank bauen.","en":"Build two tank items by 4-1 at the latest."},"regel":null},
          {"runde":"9-9","art":"level","schwere":2,"was":{"de":"x","en":"x"},"besser":{"de":"x","en":"x"}},
          {"runde":"3-1","art":"quatsch","was":{"de":"x","en":"x"},"besser":{"de":"x","en":"x"}}]}
        ```
        """;

    public const string Training = """
        {"anweisungen":[
         {"id":"rollen-unter-50","art":"rollen","urheber":"spieler","ab":"4-1","bis":"5-1","level":null,"gold":{"von":50,"bis":null},"hp":{"von":null,"bis":50},"text":{"de":"Sag klar, dass er jetzt bis 20 Gold rollt. Nenne die HP und die Unit, die er sucht.","en":"Tell them to roll down to 20 gold now. Name their HP and the unit they need."},"grund":{"de":"Du hältst dein Gold fest, wenn deine HP fallen.","en":"You hold on to your gold while your health drops."},"belege":["P1","P2","P3"]},
         {"id":"level-6","art":"level","urheber":"spieler","ab":"3-2","bis":"3-3","level":{"von":null,"bis":5},"gold":null,"hp":null,"text":{"de":"Level 6 ist der erste Klick dieser Runde, vor jedem Kauf.","en":"Level 6 is the first click of this round, before any purchase."},"grund":{"de":"Du levelst in Stage 3 eine bis zwei Runden zu spät.","en":"You level one or two rounds late in stage 3."},"belege":["P1","P2"]},
         {"id":"komponenten","art":"items","urheber":"coach","ab":"3-5","bis":"4-5","level":null,"gold":null,"hp":null,"text":{"de":"Liegen drei oder mehr Komponenten auf der Item-Bank, nenne im Feld items ein Item, das er sofort baut.","en":"With three or more components on the item bench, name one item to build right now."},"grund":{"de":"Der Coach hat ungenutzte Komponenten mehrfach übersehen.","en":"The coach overlooked unused components several times."},"belege":["P2","P3"]},
         {"id":"nur-einmal","art":"items","text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1"]},
         {"id":"verdreht","art":"level","ab":"5-1","bis":"3-1","text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1","P2"]},
         {"id":"unsinn","art":"level","level":{"von":40,"bis":50},"text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1","P2"]}]}
        """;
}
