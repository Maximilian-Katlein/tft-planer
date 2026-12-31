using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public sealed record CoachRequest(
    string JpegBase64,
    int ActiveCompIndex,
    int ActivePhaseIndex,
    Runde? DetectedRound,
    HudStand? HudHint,
    IReadOnlyList<string> History,
    AboAnbieter Provider,
    CoachModell Model,
    string ApiKey,
    AppLanguage Language,
    int? Hp = null,
    LiveRat? LastRat = null,
    Rang Rang = Rang.Ohne,
    BankAnfrage? Bank = null,
    Wechsel? Wechsel = null,
    ItemLage? ItemLage = null,
    IReadOnlyList<Traeger>? Gefragt = null,
    IReadOnlyList<UnitInfo>? Fehlt = null,
    StartLage? Start = null,
    RivalenWarnung? Rivalen = null,
    IReadOnlyList<GewaehltesAugment>? Augments = null,
    IReadOnlyList<AugmentUrteil>? AugmentWahl = null,
    IReadOnlyList<StartPassung>? Bindung = null,
    CoachStil Stil = CoachStil.Normal,
    IReadOnlyList<FreischaltTipp>? Gesperrt = null,
    Serie? Serie = null,
    BrettLage? Brett = null);

public sealed record BankAnfrage(Pixelbild Streifen, Pixelbild Bild, BankStand Stand, IReadOnlyCollection<string> Gekauft);

public sealed class CoachException(string de, string en) : Exception(de)
{
    public string Text(AppLanguage lang) => Lang.T(Message, en, lang);

    public static string Describe(Exception ex, AppLanguage lang) => ex is CoachException c ? c.Text(lang) : ex.Message;

    public static CoachException CliMissing(string name) =>
        new($"{name} CLI nicht gefunden. Bitte im Konto-Dialog verbinden oder installieren.", $"{name} CLI not found. Please connect or install it in the account dialog.");

    public static CoachException Timeout(int seconds) =>
        new($"KI hat zu lange gebraucht (>{seconds}s).", $"The AI took too long (>{seconds}s).");

    public static CoachException Unreadable(string answer)
    {
        var kurz = answer[..Math.Min(80, answer.Length)];
        return new($"Antwort unlesbar: {kurz}", $"Unreadable answer: {kurz}");
    }

    public static CoachException Process(string message) => new($"KI-Fehler: {message}", $"AI error: {message}");
    public static CoachException CutOff() => new("Antwort war zu lang und wurde abgeschnitten.", "The answer was too long and got cut off.");
    public static CoachException Refused() => new("Die KI hat die Anfrage abgelehnt.", "The AI declined the request.");
    public static CoachException GameNotFound() =>
        new("TFT-Fenster nicht gefunden, nichts gesendet. Spiel sichtbar machen und Ctrl+Alt+F drücken.", "TFT window not found, nothing sent. Bring the game to the front and press Ctrl+Alt+F.");
    public static CoachException BlackImage() =>
        new("Das Spielbild ist schwarz. Stell TFT unter Einstellungen, Video auf „Randlos“ und drück Ctrl+Alt+F.", "The game image is black. In TFT, set Settings, Video to Borderless and press Ctrl+Alt+F.");
}

public sealed class StreamCollector(Action<string> report)
{
    private readonly StringBuilder _text = new();

    public void Take(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var t) || t.GetString() != "stream_event"
                || !root.TryGetProperty("event", out var ev) || !ev.TryGetProperty("delta", out var delta)
                || !delta.TryGetProperty("type", out var dt) || dt.GetString() != "text_delta"
                || !delta.TryGetProperty("text", out var tx)) return;
            _text.Append(tx.GetString());
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return; }
        report(_text.ToString());
    }
}

public static class CliHelper
{
    public static string? NurOrdner { get; set; }

    public static string? FindCli(string name) => FindCli(name, NurOrdner);

    public static string? FindCli(string name, string? nurOrdner)
    {
        if (nurOrdner is not null) return ErsterTreffer([nurOrdner], name);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var candidates = new[]
        {
            Path.Combine(userProfile, ".local", "bin", $"{name}.exe"),
            Path.Combine(userProfile, ".local", "bin", $"{name}.cmd"),
            Path.Combine(appData, "npm", $"{name}.cmd"),
            Path.Combine(appData, "npm", $"{name}.exe"),
            Path.Combine(localAppData, "Programs", name, $"{name}.exe")
        };

        foreach (var c in candidates)
            if (File.Exists(c)) return c;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        return ErsterTreffer(pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries), name);
    }

    private static string? ErsterTreffer(IEnumerable<string> ordner, string name) =>
        ordner.SelectMany(o => new[] { ".exe", ".cmd", ".bat" }.Select(e => Path.Combine(o.Trim(), name + e))).FirstOrDefault(File.Exists);

    public static bool IsBatch(string path) =>
        path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

    public static string BatchArguments(string path, IEnumerable<string> args)
    {
        static string Quote(string a)
        {
            if (a.AsSpan().IndexOfAny("\"\r\n") >= 0) throw new ArgumentException("Argument not allowed for a batch file.", nameof(a));
            return $"\"{a}\"";
        }
        return $"/d /s /c \"{string.Join(" ", args.Prepend(path).Select(Quote))}\"";
    }

    public static string[] ClaudeArgs(CoachModell model, string systemPromptFile, bool partial, bool gruendlich = false, string? aufwand = null)
    {
        string[] args = ["-p", "--model", model.CliName(), "--setting-sources", "", "--strict-mcp-config",
            "--system-prompt-file", systemPromptFile, "--input-format", "stream-json", "--output-format", "stream-json",
            "--verbose", "--tools", "", "--no-session-persistence", "--effort", aufwand ?? (gruendlich ? "high" : model.Effort())];
        return partial ? [.. args, "--include-partial-messages"] : args;
    }

    public static string[] CodexArgs(IEnumerable<string> bilder, bool gruendlich = false) =>
        ["exec", "--skip-git-repo-check", .. gruendlich ? new[] { "-c", "model_reasoning_effort=high" } : [], .. bilder.SelectMany(b => new[] { "-i", b }), "--", "-"];

    public static void OpenLoginInTerminal(AboAnbieter provider)
    {
        var cmd = provider.LoginCommand();
        if (string.IsNullOrEmpty(cmd)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/k {cmd}",
                UseShellExecute = true
            });
        }
        catch { }
    }
}

public sealed class ClaudeCoach
{
    private static readonly HttpClient Http = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    private readonly object _procLock = new();
    private Process? _running;
    private CoachSession? _session;
    public string? ClaudePath { get; init; }

    public void CancelRunning()
    {
        lock (_procLock)
        {
            try
            {
                if (_running is not null && !_running.HasExited)
                    _running.Kill(entireProcessTree: true);
            }
            catch { }
            _running = null;
        }
    }

    public static string BuildSessionPrompt(Plan plan, AppLanguage lang, WissensBasis? wissen, Rang rang = Rang.Ohne, string? items = null) =>
        BuildSystemPrompt(plan, lang, wissen, rang, items) + """


        ABLAUF IN SCHRITTEN (geht dem Antwortformat oben vor):
        - Beginnt die Nachricht mit START, antworte nur mit {}.
        - Beginnt sie mit LAGE, antworte sofort und nur mit den Feldern aktion, schritt, kaufen, ablauf, empfehlung, runde, level, gold, hp als JSON in genau dieser Reihenfolge, in der FRÜHPHASE danach noch start. Bei aktion PIVOT nennt die empfehlung die Ziel-Comp. Jede LAGE wird neu bewertet, frühere Lagen sind nur Verlauf.
        - Beginnt sie mit DETAILS, antworte nur mit den Feldern bank, verkaufen, traeger, fehlt, items, board, aufstellung, pivot als JSON zur letzten LAGE, passend zu deiner empfehlung dort. pivot.empfohlen ist genau dann true, wenn deine aktion PIVOT war.
        - Ab Stage 6 gibt es keinen PIVOT mehr: Dann zählt nur das stärkste Board aus dem, was da ist, mit Upgrades für Units, die schon auf dem Board stehen.
        """;

    public void WarmUp(CoachModell model, Plan plan, AppLanguage lang, WissensBasis? wissen, Rang rang, string? items = null) => EnsureSession(model, plan, lang, wissen, rang, items);

    public void CoolDown()
    {
        CoachSession? old;
        lock (_procLock) { old = _session; _session = null; }
        old?.Dispose();
    }

    private CoachSession? _mitspieler;

    public void MitspielerEnde()
    {
        CoachSession? alt;
        lock (_procLock) { alt = _mitspieler; _mitspieler = null; }
        alt?.Dispose();
    }

    public void MitspielerWarm(CoachModell model, string system) => Mitspielersitzung(model, system);

    private CoachSession? Mitspielersitzung(CoachModell model, string system)
    {
        var key = $"{model}\n{system}";
        lock (_procLock)
        {
            if (_mitspieler is { Usable: true } s && s.Key == key) return s;
            _mitspieler?.Dispose();
            return _mitspieler = Starte(model, system, key, "medium", Mitspieler.Fragen);
        }
    }

    public async Task<string> FrageMitspielerAsync(AboAnbieter provider, CoachModell model, string apiKey, string system, string lage, CancellationToken ct)
    {
        if (provider != AboAnbieter.Claude || Mitspielersitzung(model, system) is not { } session)
            return await AskAsync(provider, model, apiKey, system, lage, [], Mitspieler.Zeitlimit, ct, null);
        try { return await session.AskAsync(lage, null, Mitspieler.Zeitlimit, ct); }
        catch (CoachException)
        {
            lock (_procLock) { if (ReferenceEquals(_mitspieler, session)) _mitspieler = null; }
            session.Dispose();
            throw;
        }
    }

    private CoachSession? EnsureSession(CoachModell model, Plan plan, AppLanguage lang, WissensBasis? wissen, Rang rang, string? items) =>
        EnsureSession(model, BuildSessionPrompt(plan, lang, wissen, rang, items));

    private CoachSession? EnsureSession(CoachModell model, string prompt)
    {
        var key = $"{model}\n{prompt}";
        lock (_procLock)
        {
            if (_session is { Usable: true } s && s.Key == key) return s;
            _session?.Dispose();
            _session = null;
            return _session = Starte(model, prompt, key);
        }
    }

    private CoachSession? Starte(CoachModell model, string prompt, string key, string? aufwand = null, int fragen = CoachSession.MaxTurns)
    {
        if ((ClaudePath ?? FindClaudePath()) is not { } path) return null;
        var dir = Path.Combine(Path.GetTempPath(), $"tft-coach-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(dir);
            var promptFile = Path.Combine(dir, "system.txt");
            File.WriteAllText(promptFile, prompt, new UTF8Encoding(false));
            var fresh = new CoachSession(StartInfo(path, CliHelper.ClaudeArgs(model, promptFile, partial: true, aufwand: aufwand), true, ["ANTHROPIC_API_KEY"], dir), key, dir, fragen);
            _ = Task.Run(async () => { try { await fresh.AskAsync("START", null, 15, CancellationToken.None); } catch { } });
            return fresh;
        }
        catch { return null; }
    }

    public static string Merge(string quick, string details)
    {
        var all = new Dictionary<string, JsonElement>();
        foreach (var part in new[] { details, quick })
        {
            if (LiveRat.ExtractJsonObject(part) is not { } json) continue;
            try
            {
                using var doc = JsonDocument.Parse(json);
                foreach (var p in doc.RootElement.EnumerateObject()) all[p.Name] = p.Value.Clone();
            }
            catch (JsonException) { }
        }
        return JsonSerializer.Serialize(all);
    }

    public static HashSet<string> Schutz(Comp comp, int phase, LiveRat? rat, IReadOnlyList<Comp> comps)
    {
        var s = comp.KeepFrom(phase);
        if (rat is not null && (rat.Aktion == LiveAktion.Pivot || rat.Pivot.Empfohlen)
            && (rat.PivotCompIndex ?? LiveRat.GenannteComp(rat.Empfehlung, comps)) is int i && i >= 0 && i < comps.Count)
            s.UnionWith(comps[i].KeepFrom(0));
        return s;
    }

    public static (Pixelbild Bogen, string Hinweis) BankBogen(BankAnfrage bank, Comp comp, int phase, LiveRat? rat, DataStore store, IReadOnlyList<Traeger>? gefragt = null, StartLage? start = null, IReadOnlyList<FreischaltTipp>? gesperrt = null, BrettLage? brett = null)
    {
        var schutz = Schutz(comp, phase, rat, store.Plan.Comps);
        if (start is not null) schutz.UnionWith(StartPlaner.Schutz(start, store.Plan.Comps));
        schutz.UnionWith(Freischalt.Schutz(gesperrt));
        schutz.UnionWith(brett?.Schutz ?? []);
        return Bogen(bank, schutz, store, gefragt);
    }

    private static (Pixelbild Bogen, string Hinweis) Bogen(BankAnfrage bank, IReadOnlyCollection<string> schutz, DataStore store, IReadOnlyList<Traeger>? gefragt)
    {
        var behalten = schutz.Order(StringComparer.Ordinal).ToList();
        var namen = behalten.Select(store.UnitName).ToList();
        var bogen = TFTPlaner.Bank.Bogen(bank.Streifen, behalten.Select(store.ImagePath).ToList());
        var hinweis = TFTPlaner.Bank.Hinweis(bank.Stand, namen, bank.Gekauft);
        if (gefragt is not { Count: > 0 }) return (bogen, hinweis);
        using var units = ItemLeser.Bogen(bank.Bild, SpielFeld.Inhalt(bank.Bild.Width, bank.Bild.Height), gefragt)!;
        using (bogen)
            return (TFTPlaner.Bank.Untereinander(bogen, units), hinweis + "\nGanz unten stehen Ausschnitte von Units, die Items tragen: "
                + string.Join("; ", gefragt.Select((t, i) => $"{ItemLeser.Buchstabe(i)} trägt {store.Items.Namen(t.Items)}")) + ". Nenne in \"traeger\" für jeden Buchstaben die Unit.");
    }

    public static string Ansporn(bool geprueft, bool details = false) =>
        "\nAntworte sofort mit dem JSON, ohne vorher nachzudenken." + (details ? " Items, Kopien und Regeln sind schon geprüft. Fülle jedes Feld vollständig, auch bank, traeger, fehlt und aufstellung." : geprueft ? " Runde, Level, Gold, Shop, Items und Regeln sind schon geprüft." : "");

    private static async Task<LiveRat?> AskSessionAsync(CoachSession session, string prompt, bool geprueft, string jpegB64, Func<LiveRat, (string Jpeg, string Hinweis)?> bankTeil, Plan plan, DataStore store, Stopwatch sw, CancellationToken ct, Action<string>? onText)
    {
        var quick = await session.AskAsync("LAGE\n" + prompt + Ansporn(geprueft), jpegB64, 10, ct, onText);
        int ms = (int)sw.ElapsedMilliseconds;
        if (LiveRat.Parse(quick, plan.Comps, ms, store) is not { } first) return null;
        try
        {
            var bank = bankTeil(first);
            var details = await session.AskAsync("DETAILS\n" + (bank?.Hinweis ?? "Kein Bankbild: bank [] und verkaufen [].") + Ansporn(geprueft, true), bank?.Jpeg, 22, ct);
            return LiveRat.Parse(Merge(quick, details), plan.Comps, ms, store) ?? first;
        }
        catch (CoachException) { return first; }
    }

    public static string? FindClaudePath() => CliHelper.FindCli("claude");

    public static string BuildEnginePrompt(string patch, AppLanguage lang, string? items)
    {
        var answerLang = lang == AppLanguage.En ? "English" : "Deutsch";
        var itemBlock = string.IsNullOrEmpty(items) ? "" : $"ITEMS JE CHAMPION (nur diese, beste zuerst; alles andere ist falsch):\n{items}\n";
        return $$"""
        Du bist ein ultraschneller Challenger-Live-Coach für Teamfight Tactics (Set 19, Patch {{patch}}).
        Du siehst einen Live-Screenshot vom Bildschirm des Spielers. Aktion, Käufe und Comp hat die App schon entschieden, sie stehen als VORGABE in der Nachricht. Du änderst daran nichts und ergänzt nur die Details, die man im Bild sehen muss.

        {{itemBlock}}
        {{PositionsRegeln}}

        DEINE AUFGABE:
        1. Lies aus dem Screenshot: eigenes Board, Bank, Items und Komponenten.
        2. WICHTIG: Schreibe alle Textfelder ("items", "board", "grund") auf **{{answerLang}}**!
        3. {{ItemRegel(lang)}}
        4. {{BankRegel(answerLang)}}
        {{TraegerRegel}}
        5. {{NurGenannteRegel}}
        6. {{WerkzeugRegel}}
        7. {{FreischaltRegel}}

        ANTWORTFORMAT (AUSSCHLIESSLICH ein valides JSON-Objekt ohne Markdown):
        {
          "bank": ["Olaf 85", "FREMD 90", null, null, null, null, null, null, null],
          "verkaufen": [{"platz": 2, "unit": "Nasus", "grund": "Maximal 40 Zeichen auf {{answerLang}}"}],
          "traeger": ["Vayne 90", "Zac 85"],
          "fehlt": ["Unit3"],
          "items": "Maximal 90 Zeichen: Item auf Unit oder Komponente aufheben" oder null,
          "board": "Maximal 60 Zeichen auf {{answerLang}}: nur was die aufstellung nicht zeigt" oder null,
          "aufstellung": [{"unit": "Vayne", "row": 3, "col": 0, "rolle": "carry", "warnung": false}]
        }
        """;
    }

    public static string BuildEngineSessionPrompt(string patch, AppLanguage lang, string? items) =>
        BuildEnginePrompt(patch, lang, items) + "\n\nBeginnt die Nachricht mit START, antworte nur mit {}.";

    public static string BuildEngineUserPrompt(CoachRequest request, LiveRat? vorgabe, DataStore store)
    {
        var plan = store.Plan;
        var comp = plan.Comps[Math.Clamp(request.ActiveCompIndex, 0, plan.Comps.Count - 1)];
        var phase = comp.Phasen[Math.Clamp(request.ActivePhaseIndex, 0, comp.Phasen.Count - 1)];
        var zeilen = EngineKi.Vorgabe(vorgabe).ToList();
        zeilen.Add($"Comp: {comp.Name} ({comp.Stil})");
        zeilen.Add($"Aktuelle Plan-Phase: {phase.Ab} [{phase.Aktion}] — {phase.Ziel}");
        if (request.DetectedRound is not null) zeilen.Add($"Erkannte Runde (OCR): {request.DetectedRound.Text}");
        if (request.HudHint is { } hud)
        {
            var teile = new List<string>();
            if (hud.Kurz is not null) teile.Add(hud.Kurz);
            if (hud.ShopAlle.Count > 0) teile.Add("Shop-OCR: " + string.Join(", ", hud.ShopAlle.Select(store.UnitName)));
            if (teile.Count > 0) zeilen.Add("Lokaler Hinweis: " + string.Join(" | ", teile));
        }
        if (request.Serie is { } serie) zeilen.Add(serie.Zeile);
        int? level = request.HudHint?.Level ?? request.LastRat?.Level;
        if (request.Brett is { } brett) zeilen.AddRange(BrettPlaner.Zeilen(brett, comp, level ?? 0, false, store));
        zeilen.AddRange(comp.ZielZeilen(level, request.ActivePhaseIndex, request.Fehlt ?? []));
        zeilen.AddRange(Freischalt.Zeilen(request.Gesperrt, store));
        zeilen.AddRange(comp.ItemLines(request.ActivePhaseIndex));
        if (request.ItemLage is { } lage) zeilen.AddRange(ItemPlaner.Zeilen(lage, ItemPlaner.Rat(comp, request.ActivePhaseIndex, lage, store), store, comp));
        zeilen.Add("Gib mir jetzt nur die Details als JSON.");
        return string.Join("\n", zeilen);
    }

    public async Task<LiveRat> AnalyzeEngineAsync(CoachRequest request, LiveRat? vorgabe, IReadOnlyCollection<string> schutz, DataStore store, CancellationToken ct)
    {
        CancelRunning();
        var plan = store.Plan;
        var items = ItemSperre.Block(plan.Comps, store);
        var userPrompt = BuildEngineUserPrompt(request, vorgabe, store);
        var jpeg = request.JpegBase64;
        if (request.Bank is { } bank)
        {
            var teil = Bogen(bank, schutz, store, request.Gefragt);
            using var bogen = teil.Bogen;
            using var ganz = TFTPlaner.Bank.Angehaengt(bogen, bank.Bild);
            jpeg = TFTPlaner.Bank.Jpeg(ganz);
            userPrompt += "\nUnten am Bild angehängt: " + teil.Hinweis;
        }
        else userPrompt += "\nKein Bankbild: bank [] und verkaufen [].";

        var sw = Stopwatch.StartNew();
        string answer;
        if (request.Provider == AboAnbieter.Claude && EnsureSession(request.Model, BuildEngineSessionPrompt(plan.Patch, request.Language, items)) is { } session)
        {
            try { answer = await session.AskAsync(userPrompt + Ansporn(true, true), jpeg, 25, ct); }
            catch (CoachException)
            {
                lock (_procLock) { if (ReferenceEquals(_session, session)) _session = null; }
                session.Dispose();
                throw;
            }
        }
        else
        {
            int timeout = request.Provider is AboAnbieter.Claude or AboAnbieter.Api ? 25 : 30;
            answer = await AskAsync(request.Provider, request.Model, request.ApiKey, BuildEnginePrompt(plan.Patch, request.Language, items), userPrompt, [jpeg], timeout, ct, null);
        }
        return EngineKi.Lies(answer, plan.Comps, store, (int)sw.ElapsedMilliseconds) ?? throw CoachException.Unreadable(answer);
    }

    private const string PositionsRegeln = """
        CHALLENGER-POSITIONIERUNGSREGELN (4x7 Hex-Board: row 0=Frontline, 1=2.Reihe, 2=3.Reihe, 3=Backline; col 0=Links..6=Rechts):
        1. 3 Goldene Regeln: Main-Tank stirbt zuerst (zieht Aggro), Main-Carry greift ununterbrochen an und stirbt zuletzt.
        2. Frontline bündeln statt aufzufächern; Main-Tank mittig (c2-c4) oder Strong-Side vor dem Carry.
        3. Melee-Carries (Qiyana, Jax, Graves) in Reihe 1 (2. Reihe) oder an den äußeren Rand zum Umwickeln.
        4. Ranged-Carries (Vayne, Draven, Kayle, Seraphine) in die Ecke (r3c0 oder r3c6) — gegen AoE/Hook/Assassin 1 Hex eingerückt (r3c1/r3c5) mit Bait-Unit in der Ecke.
        5. Niemals 2 wichtige Carries direkt nebeneinander stellen.
        6. Shred/Sunder/Anti-Heal vor das Ziel des Main-Carrys setzen.
        7. Counter-Positioning beim Scouten: eine gezielte Änderung mit warnung=true markieren.
        8. Gargoyle Stoneplate gibt dem Träger je 10 Rüstung und Magieresistenz für jeden Gegner, der ihn anvisiert. Gegner nehmen das nächste Ziel, darum steht er in der ersten Reihe in der Mitte (r0c2 bis r0c4) und zieht dort die meisten Angreifer. Zweiter Tank und Nahkämpfer stehen seitlich mit Abstand oder eine Reihe dahinter, nie näher am Gegner als er. Steht der gegnerische Hauptschaden klar auf einer Seite, rückt er vor diese Seite. Ganz allein vorne nur, wenn er lange hält. Tragen zwei Units Gargoyle, kommen sie auf verschiedene Seiten.
        """;

    private static string ItemRegel(AppLanguage lang) => $$"""
        Items: Steht in der Lage "Von der App gelesen", sind getragene Items und Item-Bank exakt und gehen vor deinem Bildeindruck. Fordere nie ein Item, das der Träger schon trägt, und kein drittes Teil für volle Units. Red Buff, Morellonomicon und Sunfire Cape geben dieselbe Verbrennung und dasselbe Antiheal (Wound), das stapelt sich nicht: genau eines davon ins Team. Ist eines da, rate nie zu einem zweiten. Fehlt es, passt Red Buff auf Carrys mit Angriffstempo, Morellonomicon auf Magier mit Flächenschaden, Sunfire Cape auf einen Tank. Annie verbrennt und verwundet beim Zaubern selbst: Solange sie auf dem Board steht, hat das Item dafür Zeit. In jeder Partie braucht das Team außerdem eine Resistenz-Senkung passend zum Hauptschaden: Rüstung mit Last Whisper oder Evenshroud, Magieresistenz mit Void Staff oder Ionic Spark. Last Whisper und Void Staff gehören auf Schaden, Evenshroud und Ionic Spark auf einen Tank, sie wirken 2 Felder weit. Eine Quelle je Schadensart reicht. Sagt die Lage, dass sie fehlt, halte die Komponenten dafür zurück und nenne das Item. Die Bauschritte zeigt die App selbst; Schreibe "items" als kurze Befehle mit vollem englischem Itemnamen, getrennt durch Strichpunkt, z. B. "{{(lang == AppLanguage.En ? "Spear of Shojin on Jax; keep Tear of the Goddess" : "Spear of Shojin auf Jax; Tear of the Goddess aufheben")}}". Bei Werkzeugen ein kurzer Satz. "items" nennt dann nur, was darüber hinausgeht: aus übrigen Komponenten ein starkes Item für jetzt (mit beiden Komponenten und Träger) oder was du für welches Item aufhebst, sonst null. Schlage für einen Champion nur Items aus ITEMS JE CHAMPION vor; steht er dort nicht oder passt keines, ist "items" null. Fehlt die gelesene Lage, halte dich an die mitgeschickte Item-Reihenfolge und den Träger dieser Phase und nimm bei fehlender Komponente eine genannte Alternative.
        """;

    private static string BankRegel(string answerLang) => $$"""
        Bank: Das Bankbild zeigt oben deine Bank und darunter die Portraits der Units, die noch gebraucht werden. Entscheide in "bank" für jeden der 9 Plätze: leer ist null, passt die Figur zu einem Portrait, dessen Name, sonst "FREMD", jeweils mit ehrlicher Sicherheit von 0 bis 100 dahinter. Die Figur trägt dasselbe Kostüm wie das Portrait: vergleiche Haare, Haut, Kleidung, Größe und Waffe. Im Zweifel nimm den ähnlichsten Namen, nicht FREMD. "verkaufen" nennt bis zu 3 FREMD-Plätze, unit ist dabei dein bester Name. Zuerst kommt, was eine Zinsstufe bringt oder eine volle Bank frei macht. Lass einen FREMD-Platz nur weg, wenn dieselbe Figur schon auf dem Board steht und das Paar es jetzt stärker macht. Ohne FREMD-Platz gib [] zurück.
        """;

    private const string TraegerRegel = """
        Träger: Gibt es Ausschnitte mit Buchstaben, nenne in "traeger" der Reihe nach je Buchstabe die Unit mit Sicherheit von 0 bis 100, verglichen mit den Portraits und dem Board. Ohne Ausschnitte gib [] zurück.
        """;

    private const string NurGenannteRegel = """
        Nenne nur Units, die im Bild, in den Comps oder in der Lage vorkommen. Was du nicht lesen kannst, ist null.
        """;

    private const string WerkzeugRegel = """
        Werkzeuge liegen auf der Item-Bank, sind aber keine Komponenten. Item Remover: Zieh ihn auf eine Unit, alle ihre Items kommen zurück auf die Item-Bank, danach ist er weg. Golden Item Remover: dasselbe, beliebig oft. Reforger: Er nimmt einer Unit alle Items ab und macht daraus zufällig andere gleicher Art und Güte, danach ist er weg. Champion Duplicator: legt eine Kopie der Unit mit einem Stern auf die Bank, der Lesser nur bis 3 Gold Kosten. Im Kampf geht keines davon. Remover: wenn der fertige Carry da ist und seine Items noch auf einem frühen Träger liegen, der bleiben soll. Braucht das Board den Träger nicht mehr, verkaufe ihn, auch das gibt die Items zurück. Reforger: nur auf eine Unit, deren Items alle nicht zum Plan passen, nie auf den Carry mit passenden Items. Duplicator: für die Kopie, die ein Upgrade fertig macht. Liegt eines davon auf der Item-Bank, nennt "items" die Unit und den Zweck oder worauf du wartest. Erfinde keines, das nicht da ist.
        """;

    private const string FreischaltRegel = """
        Freischaltung: Steht "GESPERRT" in der Lage, kommt diese Unit trotz Rollen nicht. Zähle die passenden Units und Sterne auf Board und Bank und sag, was konkret noch fehlt. Behalte und stelle sie rechtzeitig auf. Verlangt die Bedingung Level 7, muss ein ganzer Kampf auf Level 7 damit laufen, bevor du auf 4-2 rollst. Smeech braucht einen Kampf auf Level 9 mit neun aktiven Traits, die mehrere Champions haben. Dafür zählt die Unit, die den fehlenden Trait schließt, nicht die stärkste. Eine Comp mit gesperrtem Carry empfiehlst du nur, wenn die Bedingung noch erreichbar ist.
        """;

    public static string BuildSystemPrompt(Plan plan, AppLanguage lang = AppLanguage.De, WissensBasis? basis = null, Rang rang = Rang.Ohne, string? items = null)
    {
        var wissen = basis?.ForPlan(plan.Patch).ForRank(rang);
        string wissensBlock = wissen is { Grundlagen.Count: > 0 }
            ? $"GRUNDWISSEN (Stand {wissen.Stand}, Patch {wissen.Patch}):\n{string.Join("\n", wissen.Grundlagen.Select(g => $"- {g.De}"))}\n"
            : "";
        if (!string.IsNullOrEmpty(items)) wissensBlock += $"\nITEMS JE CHAMPION (nur diese, beste zuerst; alles andere ist falsch):\n{items}\n";
        string denkBlock = wissen is { Denkweise.Count: > 0 }
            ? $"\nSPIELWEISE (so denkst und entscheidest du; bei Widerspruch geht sie dem Grundwissen vor, aber nie der Item-Liste, der BINDUNG und dem Augment-Urteil der App):\n{string.Join("\n", wissen.Denkweise.Select(g => $"- {g.De}"))}\n"
            : "";
        string answerLang = lang == AppLanguage.En ? "English" : "Deutsch";
        string noBoardText = lang == AppLanguage.En ? "No active TFT board detected on screen." : "Kein aktives TFT-Board im Bild erkannt.";

        var sb = new StringBuilder();
        for (int i = 0; i < plan.Comps.Count; i++)
        {
            var c = plan.Comps[i];
            var phasen = string.Join(" | ", c.Phasen.Select(p =>
                $"{p.Ab} [{p.Aktion}]: {p.Ziel} (Board: {string.Join(", ", p.Board.Select(u => u.Name))})"));
            var kits = string.Join("; ", c.Items.Select(k =>
                $"{k.Unit.Name}: {string.Join(", ", k.Items.Select(it => it.Name))}"));
            var hexKurz = string.Join(", ", (c.Aufstellung ?? []).Select(h => $"{h.Name}:r{h.Row}c{h.Col}({h.Rolle})"));
            var pivotZiel = c.PivotZu >= 0 && c.PivotZu < plan.Comps.Count ? plan.Comps[c.PivotZu].Name : "-";

            sb.AppendLine($"[{i}] {c.Name} ({c.Stil}, Schnitt auf diesem Rang {c.AverageFor(rang)})");
            sb.AppendLine($"  Start: {c.Start}");
            sb.AppendLine($"  Endboard: {string.Join(", ", c.Board.Select(u => u.Name))}");
            sb.AppendLine($"  Standard-Hex (row 0=Front..3=Back, col 0..6): {hexKurz}");
            sb.AppendLine($"  Items: {kits}");
            sb.AppendLine($"  Phasen: {phasen}");
            sb.AppendLine($"  Pivot-Regel: {c.Pivot} -> Standard-Pivot: {pivotZiel}");
        }

        return $$"""
        Du bist ein ultraschneller Challenger-Live-Coach für Teamfight Tactics (Set 19, Patch {{plan.Patch}}).
        Du siehst einen Live-Screenshot vom Bildschirm des Spielers und kennst seine aktuellen Meta-Comps.
        Rang des Spielers: {{rang.Title(AppLanguage.De)}}.

        {{sb}}

        {{wissensBlock}}{{denkBlock}}
        {{PositionsRegeln}}

        DEINE AUFGABE:
        1. Lies direkt aus dem Screenshot: Runde/Stage, Level, Gold, HP, Shop-Karten, eigenes Board, Bank, Items/Komponenten, aktive Traits, Augments (oder Gegnerboard beim Scouten).
        2. Gib die beste sofortige Aktion: KAUFEN / ROLLEN / LEVELN / HALTEN / PIVOT.
        3. Gib optional "aufstellung" zurück, wenn eine konkrete Hex-Positionierung hilft (max. 9 Units, row 0..3, col 0..6).
        4. Wenn kein TFT-Spielbildschirm sichtbar ist, setze aktion="HALTEN", kaufen=[], empfehlung="{{noBoardText}}", aufstellung=[], pivot.empfohlen=false.
        5. WICHTIG: Schreibe alle Textfelder ("empfehlung", "items", "board", "pivot.grund") auf **{{answerLang}}**!
        6. Die mitgeschickten "Regeln für diese Lage" sind für Runde, Level, Gold und HP vorausgewählt. Wende die passende direkt an, statt lange abzuwägen. Widerspricht das Bild einer Regel oder dem lokalen Hinweis, gilt das Bild.
        7. "schritt" ist der nächste Klick und nennt eine Goldgrenze, ein Level oder die Unit. "ablauf" sagt als Bildfolge, was nach schritt und kaufen kommt: 1 bis 4 Einträge in der richtigen Reihenfolge, ohne schritt und kaufen zu wiederholen. Ein Eintrag ist genau eines von: "ROLLEN 20" (bis 20 Gold), "LEVEL 8", "SPAREN 50" (bis 50 Gold), "SUCHEN Mel" oder "SUCHEN Mel 2" (bis zwei Sterne), "KAUFEN Mel", "STELLEN Mel" (aufs Board), "VERKAUFEN Olaf", "SCOUTEN". Mit "@4-1" am Ende gilt er erst ab dieser Runde, z. B. "LEVEL 7 @4-1". "empfehlung" nennt nur, was die Bildfolge nicht zeigt: den Grund oder die Bedingung. Keine Rückfragen, keine Hinweise auf Messfehler.
        8. {{ItemRegel(lang)}}
        9. {{BankRegel(answerLang)}}
        {{TraegerRegel}}
        10. {{NurGenannteRegel}}
        11. PIVOT stellt den ganzen Plan in der App bis zum Ende der Partie um und kostet Gold, HP und Items. Im Zweifel bleib. Rate ab 2-5 nur dazu, wenn beides stimmt: Die gewählte Comp hat keinen Weg mehr (Carry umkämpft, oder nach dem Rollen fehlen noch zu viele Kopien), und eine andere passt klar besser zu den Units und Items, die du schon hast. Kein Grund sind eine verlorene Runde, ein einzelnes Item, ein paar Units im Shop oder ein besserer Rang der anderen Comp. Nein auch bei: Siegesserie, unter etwa 30 Gold, Carry schon fertig oder eine Kopie davor. Steht BINDUNG in der Lage, bleib, außer RIVALEN rät zum Wechsel.
        12. Kein halber Wechsel: Rate zu Units und Items der gewählten Comp. Wer zu einer anderen Comp will, nimmt aktion PIVOT, sonst nicht. Ausnahme ist der ÜBERGANG (Punkt 20): Units von dort sind kein Wechsel. Steht PLANWECHSEL in der Lage, ist der Wechsel schon gemacht: aktion ist dann nicht noch einmal PIVOT.
        13. Zielboard: Vergleiche ab Stage 3 dein Board und deine Bank mit dem Zielboard aus der Lage. Fehlt eine Unit, zeigt der ablauf die wichtigste mit SUCHEN und wie sie kommt: bis zu welcher Goldgrenze rollen oder welches Level zuerst. Liegt sie im Shop, steht sie in "kaufen". Nenne sie in jeder Lage wieder, bis sie da ist. "fehlt" listet die fehlenden Units des Zielboards, höchstens 3, die wichtigste zuerst; was auf Board oder Bank steht, gehört nicht hinein.
        14. Frühphase: Steht FRÜHPHASE in der Lage, gelten 11, 12 und 13 noch nicht und die aktion ist nie PIVOT. Suche in Board, Bank, Shop, Komponenten und Augments die Comp, zu der dein Start am besten passt. "start.comp" nennt sie erst, wenn mindestens zwei Zeichen zusammenkommen: ein Paar oder zwei Sterne einer ihrer Kernunits, ihr Carry mit passenden Komponenten, ein passendes Augment. Sonst null. Steht BINDUNG in der Lage, passt die gewählte Comp schon: start.comp ist dann diese.
        "start.tempo" ist STARK, wenn du Upgrades hast (eine Unit mit zwei Sternen oder zwei Paare), dazu eine Frontline und ein Item, das jetzt jemand tragen kann: stärkstes Board aufstellen, Upgrades kaufen, Siegesserie halten. SPAREN, wenn ab 2-1 weder Upgrades noch Richtung da sind: nur Paare und Kernunits halten, nicht rollen, nicht vor dem Plan leveln, bis zur nächsten Zehnerstufe sparen, trotzdem jede Runde alles aufstellen, was Leben rettet; spätestens auf 3-5 muss das Board wieder stark sein. Sonst OFFEN. Wirf nie ein Board weg, das gewinnt.
        Steht ERÖFFNUNG in der Lage, ist das ein ganzes Startboard, das zusammen funktioniert: Kaufe zuerst, was dort fehlt, und halte seine Units. Zwei Sterne gehen vor Traits. Lege Items auf den genannten Träger. Weiche nur ab, wenn das Bild ein stärkeres Board zeigt.
        "kaufen" nennt in der Frühphase, was aus dem Shop jetzt Paare macht, das Board sofort stärkt oder zur passenden Comp gehört, bei SPAREN nur Paare und Kernunits. Ist start.comp null und passen zwei Comps etwa gleich gut, nenne Kernunits beider aus dem Shop, die wichtigste zuerst, soweit Gold und Bank reichen. Passt nichts, ist kaufen [] und der schritt sagt klar, dass du wartest und auf welches Gold.
        15. Steht RIVALEN in der Lage, spielt jemand deine Reroll-Comp. Mit mehr Kopien bleibst du und rollst vor ihm, mit weniger wechselst du, solange Gold da ist.
        16. Augments: Ein genommenes Augment bestimmt den Plan. Steht "Verlangt" oder "Schadet" in der Lage, richten sich Comp, Leveln und Rollen danach. Bei "Widerspruch zur gewählten Comp" prüfe zuerst den Wechsel zu einer genannten Comp, in der Frühphase über start.comp, danach über PIVOT. Steht dazu BINDUNG in der Lage, bleibst du und spielst das Augment so gut es geht in deiner Comp. Verlangt ein Augment Reroll, level nicht schnell auf 8. Steht AUGMENT-WAHL offen, hat die App schon entschieden: Der schritt ist genau der dort genannte, die empfehlung begründet ihn und sagt, wie du danach spielst. Empfiehl kein anderes der Augments. Nimm nie ein Augment, das deinem Plan schadet. Nennt die Lage "Kein PIVOT zu", ist dieser Wechsel verboten, auch wenn das Board dort besser aussieht: Such eine andere passende Comp oder bleib.
        17. {{WerkzeugRegel}}
        18. {{FreischaltRegel}}
        19. Serie: Die Flamme rechts neben dem Gold zeigt sie. Rot ist eine Siegesserie, Blau eine Niederlagenserie, Grau mit 0 keine. Die Zahl daneben ist die Länge, ab 2 ist es eine Serie. Steht "SERIE" in der Lage, ist der Wert gemessen und geht vor deinem Bildeindruck. Nenne eine blaue Flamme nie Siegesserie und eine rote nie Niederlagenserie.
        20. Stärkstes Board: Bis die Comp steht, gewinnt nicht der Plan, sondern das stärkste Board von jetzt. Steht BRETT: SCHWACH in der Lage oder siehst du es (kaum Zwei-Sterne-Units, keine Tanks vorn, keine fertigen Items, Niederlagen), sagt die empfehlung das offen und der schritt behebt es: zuerst Paare zu zwei Sternen machen, dann Tanks, dann ein Item auf den besten Träger, erst danach leveln oder rollen. Ausnahme: Du verlierst in Stage 2 geplant und sparst. Steht ÜBERGANG in der Lage, spiel das STÄRKSTE BOARD, auch mit Units, die nicht zur Comp gehören. Fehlt eine Unit des Plans, warte nicht auf sie: Nimm eine aus ERSATZ, zuerst was du hast, dann was im Shop liegt, nenne sie in "kaufen" oder im ablauf mit STELLEN und lege ihr die Items an, die später der Carry bekommt. Ein Upgrade geht vor einer Plan-Unit mit einem Stern, aber halte Kernunits auf der Bank. Zielcomp und Items bleiben dabei gleich, und Ersatz geht vom Board, sobald die echte Unit mindestens gleich stark ist. Bei BRETT: STARK rolle nicht, sondern spare oder level nach Plan. Die App zählt Units, Sterne und Items selbst aus dem Bild.

        ANTWORTFORMAT (AUSSCHLIESSLICH ein valides JSON-Objekt ohne Markdown):
        {
          "runde": "3-2" oder null,
          "level": 6 oder null,
          "gold": 52 oder null,
          "hp": 74 oder null,
          "aktion": "KAUFEN" | "ROLLEN" | "LEVELN" | "HALTEN" | "PIVOT",
          "kaufen": ["Unit1", "Unit2"],
          "schritt": "Der nächste Klick als Befehl auf {{answerLang}}, höchstens 32 Zeichen, mit Stopp, z. B. {{(lang == AppLanguage.En ? "Roll down to 20 gold" : "Rolle bis 20 Gold")}}",
          "ablauf": ["LEVEL 8", "SUCHEN Mel 2", "SPAREN 50"],
          "empfehlung": "Maximal 90 Zeichen auf {{answerLang}}: Grund oder Bedingung, ohne schritt und ablauf zu wiederholen.",
          "items": "Maximal 90 Zeichen: Item auf Unit oder Komponente aufheben" oder null,
          "board": "Maximal 60 Zeichen auf {{answerLang}}: nur was aufstellung und ablauf nicht zeigen" oder null,
          "aufstellung": [{"unit": "Vayne", "row": 3, "col": 0, "rolle": "carry", "warnung": false}],
          "bank": ["Olaf 85", "FREMD 90", null, null, null, null, null, null, null],
          "verkaufen": [{"platz": 2, "unit": "Nasus", "grund": "Maximal 40 Zeichen auf {{answerLang}}"}],
          "traeger": ["Vayne 90", "Zac 85"],
          "fehlt": ["Unit3"],
          "start": {"tempo": "STARK" | "SPAREN" | "OFFEN", "comp": "Exakter Name aus den Comps" oder null} nur in der FRÜHPHASE, sonst null,
          "pivot": {
            "empfohlen": true | false,
            "comp": "Exakter Name aus den Comps" oder null,
            "grund": "Maximal 55 Zeichen auf {{answerLang}}"
          }
        }
        """;
    }

    public async Task<LiveRat> AnalyzeAsync(CoachRequest request, DataStore store, CancellationToken ct, Action<LiveRat>? partial = null)
    {
        CancelRunning();
        var plan = store.Plan;
        var comp = plan.Comps[Math.Clamp(request.ActiveCompIndex, 0, plan.Comps.Count - 1)];
        var systemPrompt = BuildSystemPrompt(plan, request.Language, store.WissenFuer(request.Stil), request.Rang, ItemSperre.Block(plan.Comps, store));
        var userPrompt = BuildUserPrompt(request, store);
        (Pixelbild Bogen, string Hinweis)? BankTeil(LiveRat? rat) =>
            request.Bank is null ? null : BankBogen(request.Bank, comp, request.ActivePhaseIndex, rat, store, request.Gefragt, request.Start, request.Gesperrt, request.Brett);
        (string Jpeg, string Hinweis)? BankJpeg(LiveRat rat)
        {
            if (BankTeil(rat) is not { } t) return null;
            using var bogen = t.Bogen;
            return (TFTPlaner.Bank.Jpeg(bogen), t.Hinweis);
        }

        var sw = Stopwatch.StartNew();
        Action<string>? onText = partial is null ? null : text =>
        {
            if (LiveRat.ParsePartial(text, request.LastRat) is { } teil) partial(teil);
        };
        if (request.Provider == AboAnbieter.Claude && EnsureSession(request.Model, plan, request.Language, store.WissenFuer(request.Stil), request.Rang, ItemSperre.Block(plan.Comps, store)) is { } session)
        {
            try
            {
                if (await AskSessionAsync(session, userPrompt, request.DetectedRound is not null && request.HudHint?.Vollstaendig == true, request.JpegBase64, BankJpeg, plan, store, sw, ct, onText) is { } quick) return quick;
            }
            catch (CoachException)
            {
                lock (_procLock) { if (ReferenceEquals(_session, session)) _session = null; }
                session.Dispose();
            }
        }
        int timeout = request.Provider is AboAnbieter.Claude or AboAnbieter.Api ? 25 : 30;
        string jpeg = request.JpegBase64;
        if (request.Bank is { } bank && BankTeil(null) is { } teilBank)
        {
            using var bogen = teilBank.Bogen;
            using var ganz = TFTPlaner.Bank.Angehaengt(bogen, bank.Bild);
            jpeg = TFTPlaner.Bank.Jpeg(ganz);
            userPrompt += "\nUnten am Bild angehängt: " + teilBank.Hinweis;
        }
        string answer = await AskAsync(request.Provider, request.Model, request.ApiKey, systemPrompt, userPrompt, [jpeg], timeout, ct, onText);

        var rat = LiveRat.Parse(answer, plan.Comps, (int)sw.ElapsedMilliseconds, store)
                  ?? throw CoachException.Unreadable(answer);
        return rat.Aktion == LiveAktion.Pivot || rat.Pivot.Empfohlen ? rat with { Verkaufen = [] } : rat;
    }

    public static string BuildUserPrompt(CoachRequest request, DataStore store)
    {
        var plan = store.Plan;
        var comp = plan.Comps[Math.Clamp(request.ActiveCompIndex, 0, plan.Comps.Count - 1)];
        var phase = comp.Phasen[Math.Clamp(request.ActivePhaseIndex, 0, comp.Phasen.Count - 1)];

        var offen = request.Start is { Festgelegt: false };
        var contextLines = new List<string>
        {
            $"Gewählte Comp{(offen ? " (Platzhalter)" : "")}: [{request.ActiveCompIndex}] {comp.Name} ({comp.Stil})",
            $"Aktuelle Plan-Phase: {phase.Ab} [{phase.Aktion}] — {phase.Ziel}"
        };
        if (request.Wechsel is { } w && w.Zu == request.ActiveCompIndex && w.Gilt(plan.Comps.Count)) contextLines.Add(w.Zeile(plan.Comps));
        if (request.DetectedRound is not null) contextLines.Add($"Erkannte Runde (OCR): {request.DetectedRound.Text}");
        if (request.HudHint is not null)
        {
            var parts = new List<string>();
            if (request.HudHint.Kurz is not null) parts.Add(request.HudHint.Kurz);
            var shop = request.HudHint.ShopAlle.Select(store.UnitName).ToList();
            shop.AddRange(request.HudHint.ShopNamen.Where(n => !shop.Contains(n)).ToList());
            if (shop.Count > 0) parts.Add("Shop-OCR: " + string.Join(", ", shop));
            if (parts.Count > 0) contextLines.Add("Lokaler Hinweis: " + string.Join(" | ", parts));
        }
        if (request.Serie is { } serie) contextLines.Add(serie.Zeile);
        if (request.History.Count > 0) contextLines.Add("Vorherige Runden: " + string.Join(" -> ", request.History));
        var spielLage = SpielLage.For(request.DetectedRound, request.HudHint?.Level, request.HudHint?.Gold, request.Hp, comp, request.Serie);
        var regeln = Wissen.Select(spielLage, store.WissenFuer(request.Stil).ForPlan(plan.Patch).ForRank(request.Rang));
        if (request.Start is { } start) contextLines.AddRange(StartPlaner.Zeilen(start, plan.Comps, store));
        contextLines.AddRange(AugmentPlaner.Zeilen(request.Augments ?? [], request.AugmentWahl ?? [], comp, plan.Comps, store.Strategie));
        if (request.Start is not { Festgelegt: true } && request.Rivalen?.Rat != RivalenRat.Wechseln && Planbindung.Zeile(request.ActiveCompIndex, request.Bindung ?? [], plan.Comps, store) is { } bindung) contextLines.Add(bindung);
        if (request.Rivalen is { } rivalen) contextLines.Add(rivalen.Zeile(comp, plan.Comps, store));
        if (request.Brett is { } brett) contextLines.AddRange(BrettPlaner.Zeilen(brett, comp, request.HudHint?.Level ?? request.LastRat?.Level ?? 0, offen, store));
        if (!offen)
        {
            contextLines.AddRange(comp.ZielZeilen(request.HudHint?.Level ?? request.LastRat?.Level, request.ActivePhaseIndex, request.Fehlt ?? []));
            contextLines.AddRange(Freischalt.Zeilen(request.Gesperrt, store));
            contextLines.AddRange(comp.ItemLines(request.ActivePhaseIndex));
            if (request.ItemLage is { } lage) contextLines.AddRange(ItemPlaner.Zeilen(lage, ItemPlaner.Rat(comp, request.ActivePhaseIndex, lage, store), store, comp));
        }
        if (regeln.Count > 0)
            contextLines.Add("Regeln für diese Lage (wichtigste zuerst):\n" + string.Join("\n", regeln.Select(r => $"- [{r.Thema}] {r.De}")));
        contextLines.Add("Gib mir jetzt deine konkrete Live-Empfehlung inkl. optimaler Hex-Aufstellung als JSON.");
        return string.Join("\n", contextLines);
    }

    public Task<string> RunTextPromptAsync(AboAnbieter provider, CoachModell model, string apiKey, string systemPrompt, string userPrompt, int timeoutSeconds, CancellationToken ct) =>
        AskAsync(provider, model, apiKey, systemPrompt, userPrompt, [], timeoutSeconds, ct, null);

    public Task<string> SiehAsync(AboAnbieter provider, CoachModell model, string apiKey, string auftrag, string text, string jpegB64, CancellationToken ct = default) =>
        AskAsync(provider, model, apiKey, auftrag, text, [jpegB64], 40, ct, null);

    public Task<string> DenkeNachAsync(AboAnbieter provider, string apiKey, string systemPrompt, string userPrompt, IReadOnlyList<string> jpegs, int timeoutSeconds = 900, CancellationToken ct = default) =>
        AskAsync(provider, CoachModell.Opus, apiKey, systemPrompt, userPrompt, jpegs, timeoutSeconds, ct, null, gruendlich: true);

    private async Task<string> AskAsync(AboAnbieter provider, CoachModell model, string apiKey, string systemPrompt, string userPrompt, IReadOnlyList<string> jpegs, int timeoutSeconds, CancellationToken ct, Action<string>? onText, bool gruendlich = false)
    {
        if (provider == AboAnbieter.Api)
            return await RunDirectApiAsync(apiKey, systemPrompt, userPrompt, jpegs, model, timeoutSeconds, ct, gruendlich);

        var (cli, label) = provider switch
        {
            AboAnbieter.Codex => ("codex", "Codex"),
            AboAnbieter.Gemini => ("gemini", "Gemini"),
            _ => ("claude", "Claude")
        };
        var path = CliHelper.FindCli(cli) ?? throw CoachException.CliMissing(label);
        var dir = Path.Combine(Path.GetTempPath(), $"tft-coach-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var bilder = new List<string>();
            if (provider != AboAnbieter.Claude)
                foreach (var jpeg in jpegs)
                {
                    bilder.Add(Path.Combine(dir, $"board{bilder.Count + 1}.jpg"));
                    await File.WriteAllBytesAsync(bilder[^1], Convert.FromBase64String(jpeg), ct);
                }

            if (provider == AboAnbieter.Codex)
                return await RunProcessAsync(path, CliHelper.CodexArgs(bilder, gruendlich), $"{systemPrompt}\n\n{userPrompt}", ["OPENAI_API_KEY"], timeoutSeconds, dir, ct);

            if (provider == AboAnbieter.Gemini)
            {
                var hint = bilder.Count == 0 ? "" : $"Analysiere {string.Join(" ", bilder.Select(b => "@" + Path.GetFileName(b)))}\n";
                return await RunProcessAsync(path, ["-p", "Antworte jetzt mit dem geforderten JSON."], $"{systemPrompt}\n\n{hint}{userPrompt}", ["GEMINI_API_KEY"], timeoutSeconds, dir, ct);
            }

            var promptFile = Path.Combine(dir, "system.txt");
            await File.WriteAllTextAsync(promptFile, systemPrompt, new UTF8Encoding(false), ct);
            var content = new List<object>();
            foreach (var jpeg in jpegs)
                content.Add(new { type = "image", source = new { type = "base64", media_type = "image/jpeg", data = jpeg } });
            content.Add(new { type = "text", text = userPrompt });
            var payload = JsonSerializer.Serialize(new { type = "user", message = new { role = "user", content } }) + "\n";
            var collector = onText is null ? null : new StreamCollector(onText);
            var stdout = await RunProcessAsync(path, CliHelper.ClaudeArgs(model, promptFile, partial: onText is not null, gruendlich), payload, ["ANTHROPIC_API_KEY"], timeoutSeconds, dir, ct, collector is null ? null : collector.Take);
            return ExtractStreamAnswer(stdout);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    public static (HttpRequestMessage Request, Func<JsonElement, string> Read) BuildApiRequest(string key, string systemPrompt, string userPrompt, IReadOnlyList<string>? jpegs, CoachModell model, bool gruendlich = false)
    {
        jpegs ??= [];
        static HttpRequestMessage Post(string url, object body) => new(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };

        if (key.StartsWith("sk-ant-", StringComparison.Ordinal))
        {
            var content = new List<object>();
            foreach (var jpeg in jpegs)
                content.Add(new { type = "image", source = new { type = "base64", media_type = "image/jpeg", data = jpeg } });
            content.Add(new { type = "text", text = userPrompt });
            var req = Post("https://api.anthropic.com/v1/messages", new
            {
                model = model.ApiName(),
                max_tokens = gruendlich || jpegs.Count == 0 ? 32000 : 4000,
                output_config = new { effort = gruendlich ? "high" : model.Effort() },
                system = new[] { new { type = "text", text = systemPrompt, cache_control = new { type = "ephemeral" } } },
                messages = new[] { new { role = "user", content } }
            });
            req.Headers.Add("x-api-key", key);
            req.Headers.Add("anthropic-version", "2023-06-01");
            return (req, ReadAnthropic);
        }

        if (key.StartsWith("AIza", StringComparison.Ordinal))
        {
            var parts = new List<object>();
            foreach (var jpeg in jpegs)
                parts.Add(new { inline_data = new { mime_type = "image/jpeg", data = jpeg } });
            parts.Add(new { text = $"{systemPrompt}\n\n{userPrompt}" });
            var contents = new[] { new { parts } };
            var req = Post($"https://generativelanguage.googleapis.com/v1beta/models/{(gruendlich ? "gemini-3.1-pro-preview" : "gemini-3.5-flash-lite")}:generateContent",
                gruendlich ? new { contents, generationConfig = new { thinkingConfig = new { thinkingLevel = "high" } } } : new { contents });
            req.Headers.Add("x-goog-api-key", key);
            return (req, ReadGemini);
        }

        var parts2 = new List<object>();
        foreach (var jpeg in jpegs)
            parts2.Add(new { type = "image_url", image_url = new { url = $"data:image/jpeg;base64,{jpeg}" } });
        parts2.Add(new { type = "text", text = userPrompt });
        var openAi = Post("https://api.openai.com/v1/chat/completions", new
        {
            model = gruendlich ? "gpt-6-sol" : "gpt-6-luna",
            reasoning_effort = gruendlich ? "high" : "low",
            messages = new object[] { new { role = "system", content = systemPrompt }, new { role = "user", content = parts2 } }
        });
        openAi.Headers.Add("Authorization", $"Bearer {key}");
        return (openAi, ReadOpenAi);
    }

    private static string? Str(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static IEnumerable<JsonElement> Items(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];

    private static string NotEmpty(string text, JsonElement root) => text.Length > 0 ? text : throw CoachException.Unreadable(root.GetRawText());

    public static string ReadAnthropic(JsonElement root)
    {
        if (Str(root, "stop_reason") == "max_tokens") throw CoachException.CutOff();
        if (Str(root, "stop_reason") == "refusal") throw CoachException.Refused();
        return NotEmpty(string.Concat(Items(root, "content").Where(b => Str(b, "type") == "text").Select(b => Str(b, "text"))), root);
    }

    public static string ReadGemini(JsonElement root)
    {
        var first = Items(root, "candidates").FirstOrDefault();
        if (Str(first, "finishReason") == "MAX_TOKENS") throw CoachException.CutOff();
        if (first.ValueKind != JsonValueKind.Object || !first.TryGetProperty("content", out var content)) return NotEmpty("", root);
        return NotEmpty(string.Concat(Items(content, "parts")
            .Where(p => !(p.TryGetProperty("thought", out var th) && th.ValueKind == JsonValueKind.True))
            .Select(p => Str(p, "text"))), root);
    }

    public static string ReadOpenAi(JsonElement root)
    {
        var first = Items(root, "choices").FirstOrDefault();
        if (Str(first, "finish_reason") == "length") throw CoachException.CutOff();
        if (first.ValueKind != JsonValueKind.Object || !first.TryGetProperty("message", out var message)) return NotEmpty("", root);
        return NotEmpty(Str(message, "content") ?? "", root);
    }

    private static async Task<string> RunDirectApiAsync(string apiKey, string systemPrompt, string userPrompt, IReadOnlyList<string> jpegs, CoachModell model, int timeoutSeconds, CancellationToken ct, bool gruendlich)
    {
        var key = (apiKey ?? "").Trim();
        if (key.Length == 0)
            throw new CoachException("Bitte API-Key im Konto-Dialog eintragen.", "Please enter your API key in the account dialog.");

        var (request, read) = BuildApiRequest(key, systemPrompt, userPrompt, jpegs, model, gruendlich);
        using var req = request;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            using var resp = await Http.SendAsync(req, timeout.Token);
            var body = await resp.Content.ReadAsStringAsync(timeout.Token);
            if (!resp.IsSuccessStatusCode) throw CoachException.Process($"HTTP {(int)resp.StatusCode} {ErrorMessage(body)}".Trim());
            using var doc = JsonDocument.Parse(body);
            return read(doc.RootElement);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw CoachException.Timeout(timeoutSeconds);
        }
    }

    private static string ErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var msg = doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var err) ? Str(err, "message") ?? "" : "";
            return msg[..Math.Min(100, msg.Length)];
        }
        catch (JsonException) { return ""; }
    }

    private static ProcessStartInfo StartInfo(string cliPath, string[] args, bool withInput, string[] removeKeys, string workDir)
    {
        var psi = new ProcessStartInfo
        {
            WorkingDirectory = workDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = withInput,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        if (withInput) psi.StandardInputEncoding = new UTF8Encoding(false);

        if (CliHelper.IsBatch(cliPath))
        {
            psi.FileName = "cmd.exe";
            psi.Arguments = CliHelper.BatchArguments(cliPath, args);
        }
        else
        {
            psi.FileName = cliPath;
            foreach (var a in args) psi.ArgumentList.Add(a);
        }
        foreach (var k in removeKeys) psi.Environment.Remove(k);
        return psi;
    }

    private async Task<string> RunProcessAsync(string cliPath, string[] args, string? stdinPayload, string[] removeKeys, int timeoutSeconds, string workDir, CancellationToken ct, Action<string>? onLine = null)
    {
        var psi = StartInfo(cliPath, args, stdinPayload is not null, removeKeys, workDir);
        using var proc = new Process { StartInfo = psi };
        if (!proc.Start()) throw new CoachException("KI-Prozess konnte nicht gestartet werden.", "The AI process could not be started.");
        lock (_procLock) _running = proc;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        using var reg = timeoutCts.Token.Register(() => { try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { } });

        try
        {
            var tasks = new List<Task>();
            if (stdinPayload is not null)
            {
                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        await proc.StandardInput.WriteAsync(stdinPayload);
                        await proc.StandardInput.FlushAsync();
                        proc.StandardInput.Close();
                    }
                    catch (IOException) { }
                }, timeoutCts.Token));
            }
            var outTask = ReadLinesAsync(proc.StandardOutput, onLine, timeoutCts.Token);
            var errTask = proc.StandardError.ReadToEndAsync(timeoutCts.Token);
            tasks.Add(outTask);
            tasks.Add(errTask);
            await Task.WhenAll(tasks);
            await proc.WaitForExitAsync(timeoutCts.Token);

            var stdout = outTask.Result;
            var stderr = errTask.Result;
            if (proc.ExitCode != 0)
            {
                var msg = (string.IsNullOrWhiteSpace(stderr) ? stdout : stderr).Trim();
                throw CoachException.Process(msg[..Math.Min(120, msg.Length)]);
            }
            return stdout;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw CoachException.Timeout(timeoutSeconds);
        }
        finally
        {
            lock (_procLock) { if (ReferenceEquals(_running, proc)) _running = null; }
        }
    }

    private static async Task<string> ReadLinesAsync(StreamReader reader, Action<string>? onLine, CancellationToken ct)
    {
        if (onLine is null) return await reader.ReadToEndAsync(ct);
        var all = new StringBuilder();
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            all.Append(line).Append('\n');
            onLine(line);
        }
        return all.ToString();
    }

    public static string ExtractStreamAnswer(string streamJson)
    {
        string? resultText = null;
        var assistantParts = new List<string>();
        foreach (var rawLine in streamJson.Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line)) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (!root.TryGetProperty("type", out var tEl) || tEl.ValueKind != JsonValueKind.String) continue;
                var type = tEl.GetString();
                if (type == "result" && root.TryGetProperty("result", out var rEl) && rEl.ValueKind == JsonValueKind.String)
                {
                    var s = rEl.GetString();
                    if (!string.IsNullOrEmpty(s)) resultText = s;
                }
                else if (type == "assistant" && root.TryGetProperty("message", out var msgEl) &&
                         msgEl.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var block in contentEl.EnumerateArray())
                        if (block.TryGetProperty("type", out var bt) && bt.GetString() == "text" &&
                            block.TryGetProperty("text", out var txt) && txt.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrEmpty(txt.GetString()))
                            assistantParts.Add(txt.GetString()!);
                }
            }
            catch { }
        }
        return resultText ?? string.Join("\n", assistantParts);
    }
}

public sealed class MetaResearchAgent
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private readonly ClaudeCoach _coach = new();

    static MetaResearchAgent()
    {
        Http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
    }

    private sealed record RohComp(string Slug, string Title, string Avg, string Patch, List<string> Board, List<HexPlatz> Hex, List<Kit> Kits, Dictionary<string, string> ImgUrls, Dictionary<string, int> Costs, string? Quelle = null, string Zusatz = "");
    public const int Anzahl = 6;

    public async Task<Plan> UpdateMetaAsync(DataStore store, AboAnbieter provider, CoachModell model, string apiKey, AppLanguage lang, Rang rang, IReadOnlyCollection<string> fest, Action<string> reportProgress, CancellationToken ct)
    {
        reportProgress(Lang.T("Lade aktuelle Comps von TFTAcademy…", "Fetching current comps from TFTAcademy…", lang));
        var seiten = await Task.WhenAll(LadeAsync(Akademie.Seite, ct), LadeAsync("https://tft.build/comps/", ct), LadeAsync("https://tft.build/champions/", ct));
        ct.ThrowIfCancellationRequested();
        var slugs = Regex.Matches(seiten[1], @"/comps/([a-z0-9-]+)/")
            .Select(m => m.Groups[1].Value).Where(s => s.Length >= 4).Distinct().ToList();
        var ordner = Regex.Match(seiten[1], @"src=""([^""]*/champions)/da_[^""]+\.webp").Groups[1].Value;
        var champions = Akademie.LiesChampions(seiten[2], ordner);
        foreach (var u in store.Standard.Comps.SelectMany(c => c.Board.Concat(c.Phasen.SelectMany(p => p.Board))).Concat(store.AlteUnits))
            champions.TryAdd(u.Bild, new Champion(u.Name, u.Kosten, ""));
        var (stand, gelesen) = Akademie.Lies(seiten[0], champions.Keys.ToHashSet());
        var guides = Akademie.Waehle(gelesen, fest, Anzahl);
        bool akademie = guides.Count >= 3;
        var quelle = akademie ? "TFTAcademy" : "tft.build";
        if (!akademie && slugs.Count == 0) throw new CoachException("Weder TFTAcademy noch tft.build erreichbar. Der bisherige Plan bleibt.", "Neither TFTAcademy nor tft.build can be reached. Your current plan stays.");

        var gesucht = akademie
            ? guides.Select(g => (g.Slug, Traeger: g.Traeger.Select(u => u.Key).ToList(), Board: g.Final.Select(u => u.Key).ToHashSet())).ToList()
            : store.AlterPlan.Comps.Concat(store.Standard.Comps).Where(c => c.Quelle is not null && fest.Contains(c.Quelle)).DistinctBy(c => c.Quelle)
                .Select(c => (Slug: c.Quelle!, Traeger: c.Items.Select(k => k.Unit.Bild).ToList(), Board: c.Board.Select(u => u.Bild).ToHashSet())).ToList();
        var passend = slugs.Where(s => gesucht.Any(g => g.Traeger.Contains(s.Split('-')[^1])));
        slugs = (akademie ? passend : slugs.Take(Anzahl).Concat(passend)).Distinct().Take(16).ToList();

        reportProgress(akademie
            ? Lang.T($"Lese {guides.Count} Comps von TFTAcademy, Patch {stand}…", $"Reading {guides.Count} comps from TFTAcademy, patch {stand}…", lang)
            : Lang.T("TFTAcademy ist nicht lesbar, nehme tft.build…", "TFTAcademy cannot be read, using tft.build…", lang));
        var rawComps = new List<RohComp>();
        var allImgs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var allCosts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var (k, c) in champions)
        {
            allCosts[k] = c.Kosten;
            if (c.Bildpfad.Length > 0 && ordner.Length > 0) allImgs[k + ".webp"] = c.Bildpfad;
        }
        var html = await Task.WhenAll(slugs.Select(s => LadeAsync($"https://tft.build/comps/{s}/", ct)));
        var gebaut = slugs.Zip(html, ParseCompPage).OfType<RohComp>().ToList();
        foreach (var rc in gebaut)
        {
            foreach (var kv in rc.ImgUrls) allImgs[kv.Key] = kv.Value;
            foreach (var kv in rc.Costs) allCosts[kv.Key] = kv.Value;
        }
        RohComp? Partner(HashSet<string> board) => gebaut.Select(r => (Comp: r, Wert: Aehnlich(board, r.Board.Select(Key).ToHashSet()))).Where(x => x.Wert >= 0.6).OrderByDescending(x => x.Wert).FirstOrDefault().Comp;
        if (akademie)
        {
            rawComps = guides.Select(g => AusAkademie(g, champions, store.Items, Partner(g.Final.Select(u => u.Key).ToHashSet()))).ToList();
        }
        else
        {
            var feste = gesucht.Select(g => (g.Slug, Comp: Partner(g.Board))).Where(x => x.Comp is not null).DistinctBy(x => x.Comp!.Slug).ToDictionary(x => x.Comp!.Slug, x => x.Slug);
            rawComps = gebaut.Where((r, i) => i < Anzahl || feste.ContainsKey(r.Slug)).Select(r => r with { Quelle = feste.GetValueOrDefault(r.Slug) }).ToList();
        }
        var bilder = rawComps.SelectMany(r => r.Hex.Select(h => h.Bild)).Concat(guides.SelectMany(g => g.Frueh.Select(u => u.Key).Concat(g.Spaet))).Select(k => k + ".webp").Concat(rawComps.SelectMany(r => r.ImgUrls.Keys)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (rawComps.Count < 3) throw new CoachException("Zu wenige Comp-Seiten geladen.", "Too few comp pages loaded.");

        var patch = akademie && stand.Length > 0 ? stand : rawComps.FirstOrDefault(r => !string.IsNullOrEmpty(r.Patch))?.Patch ?? store.AlterPlan.Patch;
        reportProgress(Lang.T($"KI-Agent ({provider.Short()}) erstellt Spielpläne für Patch {patch}…", $"AI Agent ({provider.Short()}) building plans for Patch {patch}…", lang));

        var overview = string.Join("\n", rawComps.Select((r, idx) =>
            $"[{idx}] slug={r.Slug} | {r.Title} | avg={(r.Avg.Length > 0 ? r.Avg : "unbekannt")}{r.Zusatz} | Board: {string.Join(", ", r.Board)} | Hex: {string.Join(", ", r.Hex.Select(h => $"{h.Name}(r{h.Row}c{h.Col},{h.Rolle},{h.Kosten} Kosten,{h.Sterne ?? 2} Sterne)"))} | Items: {string.Join(" | ", r.Kits.Select(k => $"{k.Unit.Name}:{string.Join("+", k.Items.Select(i => i.Name))}"))}"));

        var items = KnownItems(rawComps.SelectMany(r => r.Kits), store.AlterPlan);
        var sysPrompt = BuildMetaPrompt(patch, store.Wissen, rang, items.Values.Select(i => i.Name).Order(StringComparer.Ordinal), quelle, rawComps.Where(r => r.Quelle is not null && fest.Contains(r.Quelle)).Select(r => r.Slug).ToList(), Freischalt.BlockFuer(patch, store));

        var answer = await _coach.RunTextPromptAsync(provider, model, apiKey, sysPrompt, $"Top-Comps Patch {patch}:\n{overview}", 600, ct);
        var json = LiveRat.ExtractJsonObject(answer) ?? throw CoachException.Unreadable(answer);

        reportProgress(Lang.T("Lade fehlende Champion-/Item-Icons & baue Team-Codes…", "Downloading missing icons & building team codes…", lang));
        Directory.CreateDirectory(store.UserImgDir);
        foreach (var (fileName, relUrl) in allImgs.Where(b => bilder.Contains(b.Key)))
        {
            var target = Path.Combine(store.UserImgDir, fileName);
            var bundled = Path.Combine(store.ResourcesDir, "img", fileName);
            if (!DataStore.IsWebp(target) && !File.Exists(bundled))
            {
                try
                {
                    var bytes = await Http.GetByteArrayAsync(ImageUrl(relUrl), ct);
                    if (!DataStore.IsWebp(bytes)) continue;
                    await File.WriteAllBytesAsync(target, bytes, ct);
                }
                catch { }
            }
        }

        List<Comp> comps;
        try
        {
            using var doc = JsonDocument.Parse(json);
            comps = BuildComps(doc.RootElement, rawComps, allCosts, store.LoadChampionIds(), items, fest);
        }
        catch (JsonException) { throw CoachException.Unreadable(answer); }
        if (comps.Count == 0)
            throw new CoachException("Antwort passt zu keiner geladenen Comp, alter Plan bleibt.", "The answer matches none of the loaded comps, keeping the old plan.");
        return new Plan(patch, DateTime.Now.ToString("dd.MM.yyyy"), Akademie.MitFesten(comps, fest, store.AlterPlan, store.Standard), Quelle: quelle);
    }

    private static async Task<string> LadeAsync(string url, CancellationToken ct)
    {
        try { return await Http.GetStringAsync(url, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { return ""; }
    }

    private static double Aehnlich(HashSet<string> a, HashSet<string> b) => a.Count + b.Count == 0 ? 0 : (double)a.Count(b.Contains) / a.Union(b).Count();

    private static RohComp AusAkademie(AkademieComp g, Dictionary<string, Champion> champions, ItemBuch buch, RohComp? partner)
    {
        string Name(string key) => champions.TryGetValue(key, out var c) ? c.Name : key;
        List<ItemInfo> Items(IEnumerable<string> bilder) => bilder.Where(b => buch.Name(b) != b).Select(b => new ItemInfo(buch.Name(b), b)).ToList();
        var traeger = g.Traeger.Select(u => u.Key).ToHashSet();
        var plaetze = partner?.Hex.DistinctBy(h => h.Bild).ToDictionary(h => h.Bild) ?? [];
        var hex = g.Final.Select(u =>
        {
            var p = plaetze.GetValueOrDefault(u.Key);
            var rolle = p?.Rolle ?? (u.Key == g.Haupt ? "carry" : u.Reihe <= 1 ? "tank" : traeger.Contains(u.Key) ? "carry" : "support");
            return new HexPlatz(Name(u.Key), u.Key, champions[u.Key].Kosten, p?.Row ?? u.Reihe!.Value, p?.Col ?? u.Spalte!.Value, rolle, Math.Max(u.Sterne, p?.Sterne ?? 1));
        }).ToList();
        var kits = g.Traeger.Select(u => new Kit(new UnitInfo(Name(u.Key), u.Key, champions[u.Key].Kosten), Items(u.Items))).Where(k => k.Items.Count > 0).ToList();
        string Unit(AkademieUnit u) => Name(u.Key) + (Items(u.Items) is { Count: > 0 } i ? $"({string.Join("+", i.Select(x => x.Name))})" : "");
        var zusatz = $" | Stufe {g.Stufe} | Stil {g.Stil} | Early: {string.Join(", ", g.Frueh.Select(Unit))} | Karussell: {string.Join(", ", Items(g.Karussell).Select(i => i.Name))} | Später: {string.Join(", ", g.Spaet.Select(Name))} | Hinweise: {g.Tipps}";
        return new RohComp(g.Slug, g.Titel, partner?.Avg ?? "", "", hex.Select(h => h.Name).ToList(), hex, kits, [], [], g.Slug, zusatz);
    }

    public static List<Comp> BaueAkademie(string json, string html, DataStore store, IReadOnlyCollection<string> fest)
    {
        var champions = store.AlteUnits.ToDictionary(u => u.Bild, u => new Champion(u.Name, u.Kosten, ""));
        var roh = Akademie.Waehle(Akademie.Lies(html, champions.Keys.ToHashSet()).Comps, fest, Anzahl).Select(g => AusAkademie(g, champions, store.Items, null)).ToList();
        using var doc = JsonDocument.Parse(json);
        return Akademie.MitFesten(BuildComps(doc.RootElement, roh, champions.ToDictionary(c => c.Key, c => c.Value.Kosten), store.LoadChampionIds(), KnownItems(roh.SelectMany(r => r.Kits), store.AlterPlan), fest), fest, store.AlterPlan, store.Standard);
    }

    private static Dictionary<string, ItemInfo> KnownItems(IEnumerable<Kit> kits, Plan? plan)
    {
        var all = kits.SelectMany(k => k.Items);
        if (plan is not null)
            all = all.Concat(plan.Comps.SelectMany(c => c.Items.SelectMany(k => k.Items)
                .Concat(c.ItemPlan is { } p ? p.Reihenfolge.Concat(p.Alternativen.SelectMany(a => a.Items)) : [])
                .Concat(c.Phasen.SelectMany(x => x.Halter ?? []).SelectMany(k => k.Items))));
        return all.DistinctBy(i => Key(i.Name)).ToDictionary(i => Key(i.Name));
    }

    public static string BuildMetaPrompt(string patch, WissensBasis wissen, Rang rang, IEnumerable<string> itemNames, string quelle = "TFTAcademy", IReadOnlyCollection<string>? pflicht = null, string freischaltung = "")
    {
        var timeless = wissen.OnlyTimeless().ForRank(rang);
        var regeln = string.Join("\n", timeless.Grundlagen.Select(g => $"- {g.De}").Concat(timeless.Regeln.Select(r =>
        {
            var wann = string.Join(" bis ", new[] { r.Ab, r.Bis }.Where(x => x is not null));
            return $"- [{r.Thema}{(wann.Length > 0 ? ", " + wann : "")}{(r.Stil is { Count: > 0 } ? ", " + string.Join(", ", r.Stil) : "")}] {r.De}";
        })));
        return $$"""
        Du bist ein TFT-Meta-Research-Agent. Erzeuge aus den Live-Daten von {{quelle}} (Patch {{patch}}) für die {{Anzahl}} besten Comps je einen präzisen Spielplan, in der Reihenfolge der Liste. Der Spieler ist: {{rang.Title(AppLanguage.De)}}.{{(pflicht is { Count: > 0 } ? $"\nDiese Comps sind Pflicht und müssen dabei sein: {string.Join(", ", pflicht)}." : "")}}

        GEPRÜFTES WISSEN, DAS UNABHÄNGIG VON SET UND PATCH GILT:
        {{regeln}}{{freischaltung}}

        Baue Level-Zeitpunkte, Rollen, Sparen, Item-Halter und Pivots nach diesen Regeln. Champions, Traits, Kosten, Werte und Items kommen nur aus den Live-Daten. Widersprechen sich beide, gelten die Live-Daten.
        Den Stil bestimmen Kosten und Sternziel der Carries, beide stehen je Unit in den Live-Daten: Carry mit 1 Kosten auf 3 Sterne = Reroll auf Level 5, mit 2 Kosten auf 3 Sterne = Reroll auf Level 6, mit 3 Kosten auf 3 Sterne = Reroll auf Level 7, Carry mit 4 oder 5 Kosten = Fast 8. Bei Reroll bleibst du auf diesem Level, rollst über 50 Gold, bis Carry und Tank 3 Sterne haben, und levelst erst danach.
        Steht "Early" in den Daten, ist das das Board für Stage 2 samt Item-Haltern. "Später" sind Units für Level 9 und 10. "Hinweise" sind nur Information: Formuliere eigene, kurze Texte und übernimm keine Sätze.
        Alle Texte schreibst du auf Deutsch und zusätzlich im Feld "en" auf natürlichem Englisch, nie gemischt. "aktion" bleibt immer Sammeln, Leveln oder Rollen.
        Antworte AUSSCHLIESSLICH mit validem JSON ohne Markdown:
        {
          "comps": [
            {
              "slug": "exakter-slug",
              "name": "Comp-Name",
              "stil": "Reroll auf Level 5 | Reroll auf Level 6 | Reroll auf Level 7 | Fast 8",
              "start": "Kurzer Start-Hinweis",
              "pivot": "Konkrete Pivot-Regel",
              "pivotKurz": "Kurzform max 38 Zeichen",
              "pivotZu": 1,
              "en": {"name": "...", "stil": "Reroll at level 6 | Reroll at level 7 | Fast 8", "start": "...", "pivot": "...", "pivotKurz": "max 38 characters"},
              "reihenfolge": ["die 5 wichtigsten Items der Comp in Baureihenfolge"],
              "phasen": [
                {"ab": "2-1", "aktion": "Sammeln", "kurz": "Paare sammeln", "ziel": "Phasenziel", "en": {"kurz": "Collect pairs", "ziel": "Short phase goal"}, "board": ["Unit1","Unit2","Unit3"], "halter": [{"unit": "wer in dieser Phase Items trägt", "items": ["Item1", "Item2"]}], "itemText": {"de": "Item-Hinweis für diese Phase, max 90 Zeichen", "en": "same in English"} },
                {"ab": "2-5", "aktion": "Leveln", "kurz": "Level 5", "ziel": "...", "en": {"kurz": "Level 5", "ziel": "..."}, "board": [...]},
                {"ab": "3-2", "aktion": "Leveln", "kurz": "Level 6", "ziel": "...", "en": {"kurz": "Level 6", "ziel": "..."}, "board": [...]},
                {"ab": "4-2", "aktion": "Rollen", "kurz": "Level 8, rollen", "ziel": "...", "en": {"kurz": "Level 8, roll", "ziel": "..."}, "board": [...]}
              ]
            }
          ]
        }
        Jede Phase bekommt "halter" und "itemText". Kommt der Carry erst später, trägt vorher eine frühe Unit mit gleichem Schadenstyp seine Items.
        Verwende bei "board" und "halter" nur echte Champion-Namen aus den Live-Daten.
        Ab Level 7 hat das "board" jeder Phase genau so viele Units wie das Level der Phase.
        Ist eine Unit anfangs gesperrt (Liste FREISCHALTUNG oder Live-Daten), steht sie erst auf einem "board", nachdem ein früheres "board" auf dem verlangten Level die Bedingung erfüllt, und das "ziel" jener Phase nennt sie.
        Jede Comp hat höchstens eines von Red Buff, Morellonomicon und Sunfire Cape und mindestens eine Resistenz-Senkung passend zum Schaden: Last Whisper oder Evenshroud gegen Rüstung, Void Staff oder Ionic Spark gegen Magieresistenz.
        Erlaubte Items, exakt so geschrieben: {{string.Join(", ", itemNames)}}.
        """;
    }

    public static Uri ImageUrl(string path) => new(new Uri("https://tft.build/"), path);

    private static List<Comp> BuildComps(JsonElement root, List<RohComp> rawComps, Dictionary<string, int> costs, Dictionary<string, int> ids, Dictionary<string, ItemInfo> itemList, IReadOnlyCollection<string> fest)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("comps", out var list) || list.ValueKind != JsonValueKind.Array) return [];
        var bySlug = rawComps.DistinctBy(r => r.Slug, StringComparer.OrdinalIgnoreCase).ToDictionary(r => r.Slug, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var built = new List<(int Source, Comp Comp)>();
        UnitInfo Unit(string n) => new(n, Key(n), costs.GetValueOrDefault(Key(n), 1));
        static string Text(JsonElement el, string prop, string fallback) =>
            el.TryGetProperty(prop, out var e) && e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()) ? e.GetString()!.Trim() : fallback;

        static string? English(JsonElement el, string prop) =>
            el.TryGetProperty("en", out var en) && en.ValueKind == JsonValueKind.Object && Text(en, prop, "") is { Length: > 0 } t ? t : null;

        static IEnumerable<JsonElement> List(JsonElement el, string prop) =>
            el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
        var champions = rawComps.SelectMany(r => r.Board.Concat(r.Kits.Select(k => k.Unit.Name))).Select(Key).Concat(costs.Keys).ToHashSet();
        int frei = Math.Max(0, Anzahl - rawComps.Count(r => r.Quelle is not null && fest.Contains(r.Quelle)));
        List<ItemInfo> ItemsOf(JsonElement el, string prop) => List(el, prop)
            .Where(x => x.ValueKind == JsonValueKind.String).Select(x => itemList.GetValueOrDefault(Key(x.GetString()!))).OfType<ItemInfo>().ToList();
        List<Kit>? Holders(JsonElement phase)
        {
            var kits = List(phase, "halter").Where(h => h.ValueKind == JsonValueKind.Object && champions.Contains(Key(Text(h, "unit", ""))))
                .Select(h => new Kit(Unit(Text(h, "unit", "")), ItemsOf(h, "items").Take(3).ToList())).Where(k => k.Items.Count > 0).Take(3).ToList();
            return kits.Count > 0 ? kits : null;
        }
        static GrundlagenText? Both(JsonElement el, string prop) =>
            el.TryGetProperty(prop, out var t) && t.ValueKind == JsonValueKind.Object && Text(t, "de", "") is { Length: > 0 } de && Text(t, "en", "") is { Length: > 0 } en
                ? new GrundlagenText(de, en) : null;

        int source = -1;
        foreach (var item in list.EnumerateArray())
        {
            source++;
            if (item.ValueKind != JsonValueKind.Object) continue;
            var slug = Text(item, "slug", "");
            if (!bySlug.TryGetValue(slug, out var roh) || !seen.Add(slug)) continue;
            if (!(roh.Quelle is not null && fest.Contains(roh.Quelle)) && frei-- <= 0) continue;

            var hexByKey = roh.Hex.DistinctBy(h => h.Bild, StringComparer.OrdinalIgnoreCase).ToDictionary(h => h.Bild, StringComparer.OrdinalIgnoreCase);
            var boardUnits = roh.Board.Select(Unit).ToList();
            var phasen = new List<(Runde Ab, Phase Phase)>();
            if (item.TryGetProperty("phasen", out var phArr) && phArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in phArr.EnumerateArray())
                {
                    if (p.ValueKind != JsonValueKind.Object || Runde.FromPhase(Text(p, "ab", "")) is not { } ab) continue;
                    var names = p.TryGetProperty("board", out var bArr) && bArr.ValueKind == JsonValueKind.Array
                        ? bArr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                        : [];
                    if (names.Count == 0) names = roh.Board.Take(5).ToList();
                    var units = names.Select(Unit).ToList();
                    var known = units.Where(u => hexByKey.ContainsKey(u.Bild)).Select(u => hexByKey[u.Bild]);
                    var rest = units.Select((u, idx) => (u, idx)).Where(x => !hexByKey.ContainsKey(x.u.Bild))
                        .Select(x => new HexPlatz(x.u.Name, x.u.Bild, x.u.Kosten, x.idx < 4 ? 0 : 3, x.idx % 7, x.idx == 0 ? "carry" : "tank"));
                    var kurz = Text(p, "kurz", ab.Text);
                    phasen.Add((ab, new Phase(ab.Text, Text(p, "aktion", "Leveln"), kurz, Text(p, "ziel", kurz), units, HexOrdnung.Entzerren(known.Concat(rest)), new PhaseText(English(p, "kurz"), English(p, "ziel")), Holders(p), Both(p, "itemText"))));
                }
            }
            var start = Text(item, "start", "");
            var plan = phasen.OrderBy(x => x.Ab).Select(x => x.Phase).ToList();
            if (plan.Count == 0)
                plan.Add(new Phase("2-1", "Sammeln", "Aufbau", start, boardUnits.Take(4).ToList(), HexOrdnung.Entzerren(roh.Hex.Take(4)), new PhaseText("Build up", English(item, "start"))));

            var order = ItemsOf(item, "reihenfolge").Take(5).ToList();
            var codeHex = string.Concat(roh.Board.Take(10).Where(n => ids.ContainsKey(Key(n))).Select(n => ids[Key(n)].ToString("x3")));
            built.Add((source, new Comp(Text(item, "name", roh.Title), Text(item, "stil", "Fast 8"), start, Text(item, "pivot", ""), Text(item, "pivotKurz", ""),
                string.IsNullOrEmpty(roh.Avg) ? "–" : roh.Avg, "02" + codeHex.PadRight(30, '0') + "TFTSet19",
                LiveRat.ReadInt(item, "pivotZu") ?? -1, boardUnits, roh.Kits, plan, HexOrdnung.Entzerren(roh.Hex),
                new CompText(English(item, "name"), English(item, "stil"), English(item, "start"), English(item, "pivot"), English(item, "pivotKurz")), ItemPlan: order.Count > 0 ? new ItemPlan(order, [], []) : null, Quelle: roh.Quelle)));
        }

        return built.Select((b, idx) =>
        {
            int target = built.FindIndex(x => x.Source == b.Comp.PivotZu);
            return b.Comp with { PivotZu = target >= 0 && target != idx ? target : (idx + 1) % built.Count };
        }).ToList();
    }

    public static List<Comp> BuildForTest(string json, params string[] slugs)
    {
        string[] units = ["Olaf", "Taric", "Vayne", "Gnar"];
        var raw = slugs.Select(s => new RohComp(s, s, "4.1", "19.2", units.ToList(),
            units.Select(u => new HexPlatz(u, Key(u), 1, 0, 2, "tank")).ToList(), [new Kit(new UnitInfo("Vayne", "vayne", 4), [new ItemInfo("Guinsoo's Rageblade", "guinsoo")])], new(), new())).ToList();
        using var doc = JsonDocument.Parse(json);
        return BuildComps(doc.RootElement, raw, new(), new(), KnownItems(raw.SelectMany(r => r.Kits), null), []);
    }

    private static string Key(string name) => TextUtil.Key(name);

    private static RohComp? ParseCompPage(string slug, string html)
    {
        var patch = Regex.Match(html, @"patch\s+(\d+\.\d+)", RegexOptions.IgnoreCase).Groups[1].Value;
        var avg = Regex.Match(html, @"([\d.]+)\s*avg place", RegexOptions.IgnoreCase).Groups[1].Value;
        var titleMatch = Regex.Match(html, @"<h1[^>]*>([^<]+)</h1>");
        var title = titleMatch.Success ? WebUtility.HtmlDecode(titleMatch.Groups[1].Value).Trim() : slug;

        var costs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var imgs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(html, @"class=""[^""]*cost-(\d)[^""]*""\s+src=""([^""]*champions/[^""]+\.webp)"""))
        {
            int c = int.TryParse(m.Groups[1].Value, out int v) ? v : 1;
            var src = m.Groups[2].Value;
            var b = Regex.Replace(Path.GetFileNameWithoutExtension(src).ToLowerInvariant(), @"^da_(19_)?|19(_indie)?$", "");
            costs[b] = c;
            imgs[b + ".webp"] = src;
        }

        var rowMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["front row"] = 0, ["second row"] = 1, ["third row"] = 2, ["back row"] = 3
        };
        var hex = new List<HexPlatz>();
        var board = new List<string>();
        foreach (Match m in Regex.Matches(html, @"aria-label=""([^"",]+),\s*(Front row|Second row|Third row|Back row),\s*hex\s*(\d)\.\s*([^""]*)""", RegexOptions.IgnoreCase))
        {
            var uname = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
            int row = rowMap.GetValueOrDefault(m.Groups[2].Value, 0);
            int col = Math.Clamp((int.TryParse(m.Groups[3].Value, out int c) ? c : 1) - 1, 0, 6);
            var rest = m.Groups[4].Value.ToLowerInvariant();
            var role = rest.Contains("carry") ? "carry" : (rest.Contains("tank") ? "tank" : "support");
            var k = Key(uname);
            board.Add(uname);
            hex.Add(new HexPlatz(uname, k, costs.GetValueOrDefault(k, 1), row, col, role, rest.Contains("3-star") ? 3 : 2));
        }
        if (board.Count == 0) return null;

        var kits = new List<Kit>();
        foreach (Match m in Regex.Matches(html, @"<span class=""who""><b>([^<]+)</b>\w+.*?<span class=""kit"">(.*?)</span>", RegexOptions.Singleline))
        {
            var uname = WebUtility.HtmlDecode(m.Groups[1].Value);
            var body = m.Groups[2].Value;
            var items = new List<ItemInfo>();
            foreach (Match im in Regex.Matches(body, @"src=""([^""]*items/[^""]+\.webp)""\s+alt=""([^""]*)""").Take(3))
            {
                var src = im.Groups[1].Value;
                var alt = WebUtility.HtmlDecode(im.Groups[2].Value);
                imgs[Path.GetFileName(src)] = src;
                items.Add(new ItemInfo(alt, Path.GetFileNameWithoutExtension(src)));
            }
            if (items.Count > 0)
            {
                var k = Key(uname);
                kits.Add(new Kit(new UnitInfo(uname, k, costs.GetValueOrDefault(k, 1)), items));
                if (kits.Count >= 3) break;
            }
        }
        if (kits.Count == 0)
            kits.Add(new Kit(new UnitInfo(board[0], Key(board[0]), costs.GetValueOrDefault(Key(board[0]), 1)), new List<ItemInfo>()));

        return new RohComp(slug, title, avg, patch, board, hex, kits, imgs, costs);
    }
}
