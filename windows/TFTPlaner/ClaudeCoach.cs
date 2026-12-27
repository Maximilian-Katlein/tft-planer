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
    AppLanguage Language);

public static class CliHelper
{
    public static string? FindCli(string name)
    {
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
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var ext in new[] { ".exe", ".cmd", ".bat" })
            {
                var full = Path.Combine(dir.Trim(), name + ext);
                if (File.Exists(full)) return full;
            }
        }
        return null;
    }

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
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly object _procLock = new();
    private Process? _running;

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

    public static string? FindClaudePath() => CliHelper.FindCli("claude");

    public static string BuildSystemPrompt(Plan plan, AppLanguage lang = AppLanguage.De)
    {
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

            sb.AppendLine($"[{i}] {c.Name} ({c.Stil}, Schnitt {c.Schnitt})");
            sb.AppendLine($"  Start: {c.Start}");
            sb.AppendLine($"  Endboard: {string.Join(", ", c.Board.Select(u => u.Name))}");
            sb.AppendLine($"  Standard-Hex (row 0=Front..3=Back, col 0..6): {hexKurz}");
            sb.AppendLine($"  Items: {kits}");
            sb.AppendLine($"  Phasen: {phasen}");
            sb.AppendLine($"  Pivot-Regel: {c.Pivot} -> Standard-Pivot: {pivotZiel}");
        }

        return $$"""
        Du bist ein ultraschneller Challenger-Live-Coach für Teamfight Tactics (Set 19, Patch {{plan.Patch}}).
        Du siehst einen Live-Screenshot vom Bildschirm des Spielers und kennst seine aktuellen Meta-Comps:

        {{sb}}

        CHALLENGER-POSITIONIERUNGSREGELN (4x7 Hex-Board: row 0=Frontline, 1=2.Reihe, 2=3.Reihe, 3=Backline; col 0=Links..6=Rechts):
        1. 3 Goldene Regeln: Main-Tank stirbt zuerst (zieht Aggro), Main-Carry greift ununterbrochen an und stirbt zuletzt.
        2. Frontline bündeln statt aufzufächern; Main-Tank mittig (c2-c4) oder Strong-Side vor dem Carry.
        3. Melee-Carries (Qiyana, Jax, Graves) in Reihe 1 (2. Reihe) oder an den äußeren Rand zum Umwickeln.
        4. Ranged-Carries (Vayne, Draven, Kayle, Seraphine) in die Ecke (r3c0 oder r3c6) — gegen AoE/Hook/Assassin 1 Hex eingerückt (r3c1/r3c5) mit Bait-Unit in der Ecke.
        5. Niemals 2 wichtige Carries direkt nebeneinander stellen.
        6. Shred/Sunder/Anti-Heal vor das Ziel des Main-Carrys setzen.
        7. Counter-Positioning beim Scouten: eine gezielte Änderung mit warnung=true markieren.

        DEINE AUFGABE:
        1. Lies direkt aus dem Screenshot: Runde/Stage, Level, Gold, HP, Shop-Karten, eigenes Board, Bank, Items/Komponenten, aktive Traits, Augments (oder Gegnerboard beim Scouten).
        2. Gib die beste sofortige Aktion: KAUFEN / ROLLEN / LEVELN / HALTEN / PIVOT.
        3. Gib optional "aufstellung" zurück, wenn eine konkrete Hex-Positionierung hilft (max. 9 Units, row 0..3, col 0..6).
        4. Wenn kein TFT-Spielbildschirm sichtbar ist, setze aktion="HALTEN", kaufen=[], empfehlung="{{noBoardText}}", aufstellung=[], pivot.empfohlen=false.
        5. WICHTIG: Schreibe alle Textfelder ("empfehlung", "items", "board", "pivot.grund") auf **{{answerLang}}**!

        ANTWORTFORMAT (AUSSCHLIESSLICH ein valides JSON-Objekt ohne Markdown):
        {
          "aktion": "KAUFEN" | "ROLLEN" | "LEVELN" | "HALTEN" | "PIVOT",
          "runde": "3-2" oder null,
          "level": 6 oder null,
          "gold": 52 oder null,
          "hp": 74 oder null,
          "kaufen": ["Unit1", "Unit2"],
          "empfehlung": "Maximal 210 Zeichen auf {{answerLang}} (kaufen, rollen/leveln, Goldgrenze).",
          "items": "Maximal 110 Zeichen auf {{answerLang}}" oder null,
          "board": "Maximal 110 Zeichen auf {{answerLang}}" oder null,
          "aufstellung": [{"unit": "Vayne", "row": 3, "col": 0, "rolle": "carry", "warnung": false}],
          "pivot": {
            "empfohlen": true | false,
            "comp": "Exakter Name aus den Comps" oder null,
            "grund": "Maximal 55 Zeichen auf {{answerLang}}"
          }
        }
        """;
    }

    public async Task<LiveRat> AnalyzeAsync(CoachRequest request, DataStore store, CancellationToken ct)
    {
        CancelRunning();
        var plan = store.Plan;
        var comp = plan.Comps[Math.Clamp(request.ActiveCompIndex, 0, plan.Comps.Count - 1)];
        var phase = comp.Phasen[Math.Clamp(request.ActivePhaseIndex, 0, comp.Phasen.Count - 1)];
        var systemPrompt = BuildSystemPrompt(plan, request.Language);

        var contextLines = new List<string>
        {
            $"Gewählte Comp: [{request.ActiveCompIndex}] {comp.Name} ({comp.Stil})",
            $"Aktuelle Plan-Phase: {phase.Ab} [{phase.Aktion}] — {phase.Ziel}"
        };
        if (request.DetectedRound is not null) contextLines.Add($"Erkannte Runde (OCR): {request.DetectedRound.Text}");
        if (request.HudHint is not null)
        {
            var parts = new List<string>();
            if (request.HudHint.Kurz is not null) parts.Add(request.HudHint.Kurz);
            if (request.HudHint.ShopNamen.Count > 0) parts.Add("Shop-OCR: " + string.Join(", ", request.HudHint.ShopNamen));
            if (parts.Count > 0) contextLines.Add("Lokaler Hinweis: " + string.Join(" | ", parts));
        }
        if (request.History.Count > 0) contextLines.Add("Vorherige Runden: " + string.Join(" -> ", request.History));
        contextLines.Add("Gib mir jetzt deine konkrete Live-Empfehlung inkl. optimaler Hex-Aufstellung als JSON.");
        var userPrompt = string.Join("\n", contextLines);

        var sw = Stopwatch.StartNew();
        string answer = request.Provider switch
        {
            AboAnbieter.Claude => await RunClaudeCliAsync(systemPrompt, userPrompt, request.JpegBase64, request.Model, ct),
            AboAnbieter.Codex => await RunCodexCliAsync(systemPrompt, userPrompt, request.JpegBase64, ct),
            AboAnbieter.Gemini => await RunGeminiCliAsync(systemPrompt, userPrompt, request.JpegBase64, ct),
            _ => await RunDirectApiAsync(request.ApiKey, systemPrompt, userPrompt, request.JpegBase64, ct)
        };

        return LiveRat.Parse(answer, plan.Comps, (int)sw.ElapsedMilliseconds, store)
               ?? throw new InvalidOperationException($"Antwort unlesbar: {answer[..Math.Min(80, answer.Length)]}");
    }

    public async Task<string> RunTextPromptAsync(AboAnbieter provider, CoachModell model, string apiKey, string systemPrompt, string userPrompt, CancellationToken ct)
    {
        return provider switch
        {
            AboAnbieter.Claude => await RunClaudeTextAsync(systemPrompt, userPrompt, model, ct),
            AboAnbieter.Codex => await RunProcessAsync(
                CliHelper.FindCli("codex") ?? throw new InvalidOperationException("Codex CLI nicht gefunden."),
                ["exec", $"{systemPrompt}\n\n{userPrompt}"], null, ["OPENAI_API_KEY"], 60, ct),
            AboAnbieter.Gemini => await RunProcessAsync(
                CliHelper.FindCli("gemini") ?? throw new InvalidOperationException("Gemini CLI nicht gefunden."),
                ["-p", $"{systemPrompt}\n\n{userPrompt}"], null, ["GEMINI_API_KEY"], 60, ct),
            _ => await RunDirectApiAsync(apiKey, systemPrompt, userPrompt, null, ct)
        };
    }

    private async Task<string> RunClaudeTextAsync(string systemPrompt, string userPrompt, CoachModell model, CancellationToken ct)
    {
        var path = CliHelper.FindCli("claude") ?? throw new InvalidOperationException("Claude CLI nicht gefunden.");
        var payload = JsonSerializer.Serialize(new
        {
            type = "user",
            message = new { role = "user", content = new object[] { new { type = "text", text = userPrompt } } }
        }) + "\n";
        string[] args = ["-p", "--model", model.CliName(), "--setting-sources", "", "--strict-mcp-config",
            "--system-prompt", systemPrompt, "--input-format", "stream-json", "--output-format", "stream-json",
            "--verbose", "--tools", "", "--no-session-persistence", "--effort", "low"];
        var stdout = await RunProcessAsync(path, args, payload, ["ANTHROPIC_API_KEY"], 60, ct);
        return ExtractStreamAnswer(stdout);
    }

    private async Task<string> RunClaudeCliAsync(string systemPrompt, string userPrompt, string jpegB64, CoachModell model, CancellationToken ct)
    {
        var path = CliHelper.FindCli("claude") ?? throw new InvalidOperationException("Claude CLI nicht gefunden.");
        var payload = JsonSerializer.Serialize(new
        {
            type = "user",
            message = new
            {
                role = "user",
                content = new object[]
                {
                    new { type = "image", source = new { type = "base64", media_type = "image/jpeg", data = jpegB64 } },
                    new { type = "text", text = userPrompt }
                }
            }
        }) + "\n";
        string[] args = ["-p", "--model", model.CliName(), "--setting-sources", "", "--strict-mcp-config",
            "--system-prompt", systemPrompt, "--input-format", "stream-json", "--output-format", "stream-json",
            "--verbose", "--tools", "", "--no-session-persistence", "--effort", "low"];
        var stdout = await RunProcessAsync(path, args, payload, ["ANTHROPIC_API_KEY"], 25, ct);
        return ExtractStreamAnswer(stdout);
    }

    private async Task<string> RunCodexCliAsync(string systemPrompt, string userPrompt, string jpegB64, CancellationToken ct)
    {
        var path = CliHelper.FindCli("codex") ?? throw new InvalidOperationException("Codex CLI nicht gefunden.");
        var tmp = Path.Combine(Path.GetTempPath(), $"tft-coach-{Guid.NewGuid():N}.jpg");
        await File.WriteAllBytesAsync(tmp, Convert.FromBase64String(jpegB64), ct);
        try
        {
            return await RunProcessAsync(path, ["exec", "-i", tmp, $"{systemPrompt}\n\n{userPrompt}"], null, ["OPENAI_API_KEY"], 30, ct);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    private async Task<string> RunGeminiCliAsync(string systemPrompt, string userPrompt, string jpegB64, CancellationToken ct)
    {
        var path = CliHelper.FindCli("gemini") ?? throw new InvalidOperationException("Gemini CLI nicht gefunden.");
        var tmp = Path.Combine(Path.GetTempPath(), $"tft-coach-{Guid.NewGuid():N}.jpg");
        await File.WriteAllBytesAsync(tmp, Convert.FromBase64String(jpegB64), ct);
        try
        {
            return await RunProcessAsync(path, ["-p", $"{systemPrompt}\n\nAnalysiere das Bild {tmp}.\n{userPrompt}"], null, ["GEMINI_API_KEY"], 30, ct);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    private async Task<string> RunDirectApiAsync(string apiKey, string systemPrompt, string userPrompt, string? jpegB64, CancellationToken ct)
    {
        var key = (apiKey ?? "").Trim();
        if (string.IsNullOrEmpty(key)) throw new InvalidOperationException("Bitte API-Key im Konto-Dialog eintragen.");

        if (key.StartsWith("sk-ant-", StringComparison.Ordinal))
        {
            var content = new List<object>();
            if (jpegB64 is not null)
                content.Add(new { type = "image", source = new { type = "base64", media_type = "image/jpeg", data = jpegB64 } });
            content.Add(new { type = "text", text = userPrompt });
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages");
            req.Headers.Add("x-api-key", key);
            req.Headers.Add("anthropic-version", "2023-06-01");
            req.Content = new StringContent(JsonSerializer.Serialize(new
            {
                model = "claude-sonnet-4-5",
                max_tokens = 900,
                system = systemPrompt,
                messages = new[] { new { role = "user", content } }
            }), Encoding.UTF8, "application/json");
            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
        }
        else if (key.StartsWith("AIza", StringComparison.Ordinal))
        {
            var parts = new List<object>();
            if (jpegB64 is not null)
                parts.Add(new { inline_data = new { mime_type = "image/jpeg", data = jpegB64 } });
            parts.Add(new { text = $"{systemPrompt}\n\n{userPrompt}" });
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key={Uri.EscapeDataString(key)}";
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { contents = new[] { new { parts } } }), Encoding.UTF8, "application/json")
            };
            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString() ?? "";
        }
        else
        {
            var content = new List<object>();
            if (jpegB64 is not null)
                content.Add(new { type = "image_url", image_url = new { url = $"data:image/jpeg;base64,{jpegB64}" } });
            content.Add(new { type = "text", text = userPrompt });
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions");
            req.Headers.Add("Authorization", $"Bearer {key}");
            req.Content = new StringContent(JsonSerializer.Serialize(new
            {
                model = "gpt-4o-mini",
                messages = new object[] { new { role = "system", content = systemPrompt }, new { role = "user", content } }
            }), Encoding.UTF8, "application/json");
            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
        }
    }

    private async Task<string> RunProcessAsync(string cliPath, string[] args, string? stdinPayload, string[] removeKeys, int timeoutSeconds, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = stdinPayload is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        if (stdinPayload is not null) psi.StandardInputEncoding = new UTF8Encoding(false);

        bool isBatch = cliPath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || cliPath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);
        if (isBatch) { psi.FileName = "cmd.exe"; psi.ArgumentList.Add("/c"); psi.ArgumentList.Add(cliPath); }
        else { psi.FileName = cliPath; }
        foreach (var a in args) psi.ArgumentList.Add(a);
        foreach (var k in removeKeys) psi.Environment.Remove(k);

        using var proc = new Process { StartInfo = psi };
        if (!proc.Start()) throw new InvalidOperationException("KI-Prozess konnte nicht gestartet werden.");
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
                    await proc.StandardInput.WriteAsync(stdinPayload);
                    await proc.StandardInput.FlushAsync();
                    proc.StandardInput.Close();
                }, timeoutCts.Token));
            }
            var outTask = proc.StandardOutput.ReadToEndAsync(timeoutCts.Token);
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
                throw new InvalidOperationException($"KI-Fehler: {msg[..Math.Min(120, msg.Length)]}");
            }
            return stdout;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"KI hat zu lange gebraucht (>{timeoutSeconds}s).");
        }
        finally
        {
            lock (_procLock) { if (ReferenceEquals(_running, proc)) _running = null; }
        }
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

    private sealed record RohComp(string Slug, string Title, string Avg, string Patch, List<string> Board, List<HexPlatz> Hex, List<Kit> Kits, Dictionary<string, string> ImgUrls, Dictionary<string, int> Costs);

    public async Task<Plan> UpdateMetaAsync(DataStore store, AboAnbieter provider, CoachModell model, string apiKey, AppLanguage lang, Action<string> reportProgress, CancellationToken ct)
    {
        reportProgress(Lang.T("Lade aktuelle Meta-Übersicht von tft.build…", "Fetching current meta from tft.build…", lang));
        var indexHtml = await Http.GetStringAsync("https://tft.build/comps/", ct);
        var slugs = Regex.Matches(indexHtml, @"/comps/([a-z0-9-]+)/")
            .Select(m => m.Groups[1].Value).Where(s => s.Length >= 4).Distinct().Take(6).ToList();
        if (slugs.Count == 0) throw new InvalidOperationException("Keine Comps auf tft.build gefunden.");

        reportProgress(Lang.T($"Analysiere {slugs.Count} Top-Comps & 4×7-Aufstellungen…", $"Analyzing {slugs.Count} top comps & 4×7 hex layouts…", lang));
        var rawComps = new List<RohComp>();
        var allImgs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var allCosts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var slug in slugs)
        {
            try
            {
                var html = await Http.GetStringAsync($"https://tft.build/comps/{slug}/", ct);
                var rc = ParseCompPage(slug, html);
                if (rc is not null)
                {
                    rawComps.Add(rc);
                    foreach (var kv in rc.ImgUrls) allImgs[kv.Key] = kv.Value;
                    foreach (var kv in rc.Costs) allCosts[kv.Key] = kv.Value;
                }
            }
            catch { }
        }
        if (rawComps.Count < 3) throw new InvalidOperationException("Zu wenige Comp-Seiten geladen.");

        var patch = rawComps.FirstOrDefault(r => !string.IsNullOrEmpty(r.Patch))?.Patch ?? store.Plan.Patch;
        reportProgress(Lang.T($"KI-Agent ({provider.Short()}) erstellt Spielpläne für Patch {patch}…", $"AI Agent ({provider.Short()}) building plans for Patch {patch}…", lang));

        var overview = string.Join("\n", rawComps.Select((r, idx) =>
            $"[{idx}] slug={r.Slug} | {r.Title} | avg={r.Avg} | Board: {string.Join(", ", r.Board)} | Hex: {string.Join(", ", r.Hex.Select(h => $"{h.Name}(r{h.Row}c{h.Col},{h.Rolle})"))} | Items: {string.Join(" | ", r.Kits.Select(k => $"{k.Unit.Name}:{string.Join("+", k.Items.Select(i => i.Name))}"))}"));

        var targetLang = lang == AppLanguage.En ? "English" : "Deutsch";
        var sysPrompt = $$"""
        Du bist ein TFT-Meta-Research-Agent. Wähle aus den Live-Daten von tft.build (Patch {{patch}}) die 5 besten Comps und erzeuge je Comp einen präzisen Spielplan auf {{targetLang}}.
        Antworte AUSSCHLIESSLICH mit validem JSON ohne Markdown:
        {
          "comps": [
            {
              "slug": "exakter-slug",
              "name": "Comp-Name",
              "stil": "Reroll Level 6 | Reroll Level 7 | Fast 8",
              "start": "Kurzer Start-Hinweis",
              "pivot": "Konkrete Pivot-Regel",
              "pivotKurz": "Kurzform max 38 Zeichen",
              "pivotZu": 1,
              "phasen": [
                {"ab": "2-1", "aktion": "Sammeln", "kurz": "Paare sammeln", "ziel": "Phasenziel", "board": ["Unit1","Unit2","Unit3"]},
                {"ab": "2-5", "aktion": "Leveln", "kurz": "Level 5", "ziel": "...", "board": [...]},
                {"ab": "3-2", "aktion": "Leveln", "kurz": "Level 6", "ziel": "...", "board": [...]},
                {"ab": "4-2", "aktion": "Rollen", "kurz": "Level 8, rollen", "ziel": "...", "board": [...]}
              ]
            }
          ]
        }
        """;

        var answer = await _coach.RunTextPromptAsync(provider, model, apiKey, sysPrompt, $"Top-Comps Patch {patch}:\n{overview}", ct);
        var json = LiveRat.ExtractJsonObject(answer) ?? throw new InvalidOperationException("Meta-Agent-Antwort unlesbar.");

        reportProgress(Lang.T("Lade fehlende Champion-/Item-Icons & baue Team-Codes…", "Downloading missing icons & building team codes…", lang));
        Directory.CreateDirectory(store.UserImgDir);
        foreach (var (fileName, relUrl) in allImgs)
        {
            var target = Path.Combine(store.UserImgDir, fileName);
            var bundled = Path.Combine(store.ResourcesDir, "img", fileName);
            if (!File.Exists(target) && !File.Exists(bundled))
            {
                try
                {
                    var bytes = await Http.GetByteArrayAsync("https://tft.build" + relUrl, ct);
                    await File.WriteAllBytesAsync(target, bytes, ct);
                }
                catch { }
            }
        }

        using var doc = JsonDocument.Parse(json);
        var compsEl = doc.RootElement.GetProperty("comps");
        var ids = store.LoadChampionIds();
        var bySlug = rawComps.ToDictionary(r => r.Slug, StringComparer.OrdinalIgnoreCase);
        var newComps = new List<Comp>();

        foreach (var item in compsEl.EnumerateArray().Take(5))
        {
            var slug = item.TryGetProperty("slug", out var sl) ? sl.GetString() ?? "" : "";
            var roh = bySlug.TryGetValue(slug, out var found) ? found : rawComps[0];
            string Str(string p, string fb) => item.TryGetProperty(p, out var e) && e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()) ? e.GetString()! : fb;
            int pivotZu = item.TryGetProperty("pivotZu", out var pz) && pz.ValueKind == JsonValueKind.Number ? pz.GetInt32() : 0;

            var hexByKey = roh.Hex.ToDictionary(h => h.Bild, StringComparer.OrdinalIgnoreCase);
            var boardUnits = roh.Board.Select(n => new UnitInfo(n, Key(n), allCosts.GetValueOrDefault(Key(n), 1))).ToList();
            var phasen = new List<Phase>();
            if (item.TryGetProperty("phasen", out var phArr) && phArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in phArr.EnumerateArray())
                {
                    string PStr(string prop, string fb) => p.TryGetProperty(prop, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? fb : fb;
                    var bNames = p.TryGetProperty("board", out var bArr) && bArr.ValueKind == JsonValueKind.Array
                        ? bArr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                        : roh.Board.Take(5).ToList();
                    var bUnits = bNames.Select(n => new UnitInfo(n, Key(n), allCosts.GetValueOrDefault(Key(n), 1))).ToList();
                    var pHex = bUnits.Select((u, idx) => hexByKey.TryGetValue(u.Bild, out var h)
                        ? h : new HexPlatz(u.Name, u.Bild, u.Kosten, idx < 4 ? 0 : 3, idx % 7, idx == 0 ? "carry" : "tank")).ToList();
                    phasen.Add(new Phase(PStr("ab", "2-1"), PStr("aktion", "Leveln"), PStr("kurz", "Level"), PStr("ziel", ""), bUnits, pHex));
                }
            }
            if (phasen.Count == 0)
                phasen.Add(new Phase("2-1", "Sammeln", "Build", Str("start", ""), boardUnits.Take(4).ToList(), roh.Hex.Take(4).ToList()));

            var codeHex = string.Concat(roh.Board.Take(10).Where(n => ids.ContainsKey(Key(n))).Select(n => ids[Key(n)].ToString("x3")));
            var teamCode = "02" + codeHex.PadRight(30, '0') + "TFTSet19";

            newComps.Add(new Comp(Str("name", roh.Title), Str("stil", "Fast 8"), Str("start", ""), Str("pivot", ""), Str("pivotKurz", ""),
                string.IsNullOrEmpty(roh.Avg) ? "4.3" : roh.Avg, teamCode, pivotZu, boardUnits, roh.Kits, phasen, roh.Hex));
        }

        var fixedComps = newComps.Select((c, idx) =>
        {
            int target = (c.PivotZu >= 0 && c.PivotZu < newComps.Count && c.PivotZu != idx) ? c.PivotZu : ((idx + 1) % Math.Max(1, newComps.Count));
            return c with { PivotZu = target };
        }).ToList();

        var newPlan = new Plan(patch, DateTime.Now.ToString("dd.MM.yyyy"), fixedComps);
        store.SaveUserPlan(newPlan);
        return newPlan;
    }

    private static string Key(string name) => Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]", "");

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
                if (kits.Count >= 2) break;
            }
        }
        if (kits.Count == 0)
            kits.Add(new Kit(new UnitInfo(board[0], Key(board[0]), costs.GetValueOrDefault(Key(board[0]), 1)), new List<ItemInfo>()));

        return new RohComp(slug, title, avg, patch, board, hex, kits, imgs, costs);
    }
}
