using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace TFTPlaner;

public sealed record CoachRequest(
    string JpegBase64,
    int ActiveCompIndex,
    int ActivePhaseIndex,
    Runde? DetectedRound,
    HudStand? HudHint,
    IReadOnlyList<string> History,
    CoachModell Model);

public sealed class ClaudeCoach
{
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

    public static string? FindClaudePath()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var candidates = new[]
        {
            Path.Combine(userProfile, ".local", "bin", "claude.exe"),
            Path.Combine(userProfile, ".local", "bin", "claude.cmd"),
            Path.Combine(appData, "npm", "claude.cmd"),
            Path.Combine(appData, "npm", "claude.exe"),
            Path.Combine(localAppData, "Programs", "claude", "claude.exe")
        };

        foreach (var c in candidates)
            if (File.Exists(c)) return c;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in new[] { "claude.exe", "claude.cmd", "claude.bat" })
            {
                var full = Path.Combine(dir.Trim(), name);
                if (File.Exists(full)) return full;
            }
        }
        return null;
    }

    public static string BuildSystemPrompt(Plan plan)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < plan.Comps.Count; i++)
        {
            var c = plan.Comps[i];
            var phasen = string.Join(" | ", c.Phasen.Select(p =>
                $"{p.Ab} [{p.Aktion}]: {p.Ziel} (Board: {string.Join(", ", p.Board.Select(u => u.Name))})"));
            var kits = string.Join("; ", c.Items.Select(k =>
                $"{k.Unit.Name}: {string.Join(", ", k.Items.Select(it => it.Name))}"));
            var pivotZiel = c.PivotZu >= 0 && c.PivotZu < plan.Comps.Count ? plan.Comps[c.PivotZu].Name : "-";

            sb.AppendLine($"[{i}] {c.Name} ({c.Stil}, Schnitt {c.Schnitt})");
            sb.AppendLine($"  Start: {c.Start}");
            sb.AppendLine($"  Endboard: {string.Join(", ", c.Board.Select(u => u.Name))}");
            sb.AppendLine($"  Items: {kits}");
            sb.AppendLine($"  Phasen: {phasen}");
            sb.AppendLine($"  Pivot-Regel: {c.Pivot} -> Standard-Pivot: {pivotZiel}");
        }

        return $$"""
        Du bist ein ultraschneller, präziser Live-Coach für Teamfight Tactics (Set 19, Patch {{plan.Patch}}).
        Du siehst einen Live-Screenshot vom Bildschirm des Spielers und kennst seine 5 Meta-Comps:

        {{sb}}

        DEINE AUFGABE:
        1. Lies direkt aus dem Screenshot: Runde/Stage, Level, Gold, HP, Shop-Karten (unten), eigenes Board, Bank, Items/Komponenten, aktive Traits, Augments (falls sichtbar) — oder Gegnerboard falls der Spieler gerade scoutet.
        2. Entscheide für DIESE Runde die beste sofortige Aktion:
           - KAUFEN: Konkrete Units im aktuellen Shop kaufen (nur nennen, was wirklich sichtbar im Shop ist!).
           - ROLLEN: Wann und bis zu welcher Goldgrenze rollen (z. B. über 50g slow-rollen, oder All-in bei niedrigem HP / Roll-Runde).
           - LEVELN: Sofort leveln, wenn Gold/XP und Phase passen.
           - HALTEN: Eco über 10/20/30/40/50g halten, nicht unnötig rollen.
           - PIVOT: Nur empfehlen, wenn klare Evidenz im Bild vorliegt (falsche Items für aktuelle Comp, viel bessere Units/2-Sterne-Träger für eine der anderen 4 Comps, schwaches Board/niedrige HP bei Fast-8-Comp, oder beim Scouten klar umkämpft).
        3. Wenn du keinen TFT-Spielbildschirm siehst (z. B. Desktop/Lobby/Ladebildschirm), setze aktion="HALTEN", kaufen=[], empfehlung="Kein aktives TFT-Board im Bild erkannt." und pivot.empfohlen=false.

        ANTWORTFORMAT:
        Antworte AUSSCHLIESSLICH mit einem einzigen validen JSON-Objekt (kein Markdown, kein Text davor/danach):
        {
          "aktion": "KAUFEN" | "ROLLEN" | "LEVELN" | "HALTEN" | "PIVOT",
          "runde": "3-2" oder null,
          "level": 6 oder null,
          "gold": 52 oder null,
          "hp": 74 oder null,
          "kaufen": ["Unit1", "Unit2"],
          "empfehlung": "Maximal 130 Zeichen, direkt & konkret auf Deutsch (was jetzt sofort tun).",
          "items": "Maximal 65 Zeichen: welches Item jetzt bauen/slammen oder welche Komponente im Karussell/Bank halten" oder null,
          "board": "Maximal 65 Zeichen: welche Unit aufs Board, Positionierung oder Eco-Grenze" oder null,
          "pivot": {
            "empfohlen": true | false,
            "comp": "Exakter Name aus den 5 Comps" oder null,
            "grund": "Maximal 55 Zeichen"
          }
        }
        """;
    }

    public async Task<LiveRat> AnalyzeAsync(CoachRequest request, Plan plan, CancellationToken ct)
    {
        CancelRunning();

        var claudePath = FindClaudePath()
            ?? throw new InvalidOperationException("Claude CLI nicht gefunden (claude.exe / claude.cmd im PATH oder ~/.local/bin).");

        var comp = plan.Comps[request.ActiveCompIndex];
        var phase = comp.Phasen[request.ActivePhaseIndex];
        var systemPrompt = BuildSystemPrompt(plan);

        var contextLines = new List<string>
        {
            $"Gewählte Comp: [{request.ActiveCompIndex}] {comp.Name} ({comp.Stil})",
            $"Aktuelle Plan-Phase: {phase.Ab} [{phase.Aktion}] — {phase.Ziel}"
        };
        if (request.DetectedRound is not null)
            contextLines.Add($"Erkannte Runde (OCR): {request.DetectedRound.Text}");
        if (request.HudHint is not null)
        {
            var parts = new List<string>();
            if (request.HudHint.Kurz is not null) parts.Add(request.HudHint.Kurz);
            if (request.HudHint.ShopNamen.Count > 0) parts.Add("Shop-OCR: " + string.Join(", ", request.HudHint.ShopNamen));
            if (parts.Count > 0) contextLines.Add("Lokaler Hinweis: " + string.Join(" | ", parts));
        }
        if (request.History.Count > 0)
            contextLines.Add("Vorherige Runden: " + string.Join(" -> ", request.History));
        contextLines.Add("Gib mir jetzt deine konkrete Live-Empfehlung als JSON.");

        var payloadObj = new
        {
            type = "user",
            message = new
            {
                role = "user",
                content = new object[]
                {
                    new
                    {
                        type = "image",
                        source = new
                        {
                            type = "base64",
                            media_type = "image/jpeg",
                            data = request.JpegBase64
                        }
                    },
                    new
                    {
                        type = "text",
                        text = string.Join("\n", contextLines)
                    }
                }
            }
        };

        var inputJson = JsonSerializer.Serialize(payloadObj) + "\n";
        var sw = Stopwatch.StartNew();

        var psi = new ProcessStartInfo
        {
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        bool isBatch = claudePath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
                       || claudePath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

        if (isBatch)
        {
            psi.FileName = "cmd.exe";
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(claudePath);
        }
        else
        {
            psi.FileName = claudePath;
        }

        string[] args =
        [
            "-p",
            "--model", request.Model.CliName(),
            "--setting-sources", "",
            "--strict-mcp-config",
            "--system-prompt", systemPrompt,
            "--input-format", "stream-json",
            "--output-format", "stream-json",
            "--verbose",
            "--tools", "",
            "--no-session-persistence",
            "--effort", "low"
        ];
        foreach (var a in args) psi.ArgumentList.Add(a);

        // Sicherstellen, dass kein ANTHROPIC_API_KEY aus der Umgebung das Abo übersteuert
        psi.Environment.Remove("ANTHROPIC_API_KEY");

        using var proc = new Process { StartInfo = psi };
        if (!proc.Start())
            throw new InvalidOperationException("Claude-Prozess konnte nicht gestartet werden.");

        lock (_procLock) _running = proc;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(25));

        using var reg = timeoutCts.Token.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
        });

        try
        {
            var writeTask = Task.Run(async () =>
            {
                await proc.StandardInput.WriteAsync(inputJson);
                await proc.StandardInput.FlushAsync();
                proc.StandardInput.Close();
            }, timeoutCts.Token);

            var outTask = proc.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var errTask = proc.StandardError.ReadToEndAsync(timeoutCts.Token);

            await Task.WhenAll(writeTask, outTask, errTask);
            await proc.WaitForExitAsync(timeoutCts.Token);

            var stdout = outTask.Result;
            var stderr = errTask.Result;

            if (proc.ExitCode != 0)
            {
                var msg = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                msg = msg.Trim();
                if (msg.Length > 120) msg = msg[..120];
                throw new InvalidOperationException($"Claude-Fehler: {msg}");
            }

            var answer = ExtractStreamAnswer(stdout);
            var rat = LiveRat.Parse(answer, plan.Comps, (int)sw.ElapsedMilliseconds)
                ?? throw new InvalidOperationException($"Antwort unlesbar: {answer[..Math.Min(80, answer.Length)]}");
            return rat;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("Claude hat zu lange gebraucht (>25s).");
        }
        finally
        {
            lock (_procLock)
            {
                if (ReferenceEquals(_running, proc)) _running = null;
            }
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
                else if (type == "assistant"
                         && root.TryGetProperty("message", out var msgEl)
                         && msgEl.TryGetProperty("content", out var contentEl)
                         && contentEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var block in contentEl.EnumerateArray())
                    {
                        if (block.TryGetProperty("type", out var bt) && bt.GetString() == "text"
                            && block.TryGetProperty("text", out var txt) && txt.ValueKind == JsonValueKind.String)
                        {
                            var s = txt.GetString();
                            if (!string.IsNullOrEmpty(s)) assistantParts.Add(s);
                        }
                    }
                }
            }
            catch { }
        }

        return resultText ?? string.Join("\n", assistantParts);
    }
}
