using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace TFTPlaner;

public sealed class CoachSession : IDisposable
{
    private sealed class Turn(string payload, Action<string>? report)
    {
        public readonly string Payload = payload;
        public readonly Action<string>? Report = report;
        public readonly StringBuilder Text = new();
        public readonly TaskCompletionSource<string> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Sent;
    }

    public const int MaxTurns = 40;
    private readonly Process _proc;
    private readonly object _lock = new();
    private readonly LinkedList<Turn> _turns = new();
    private readonly string _workDir;
    private Task _writer = Task.CompletedTask;
    private int _count;
    private bool _closed;

    public string Key { get; }

    private readonly int _hoechstens;

    public CoachSession(ProcessStartInfo psi, string key, string workDir, int hoechstens = MaxTurns)
    {
        Key = key;
        _hoechstens = hoechstens;
        _workDir = workDir;
        _proc = Process.Start(psi) ?? throw CoachException.Process("claude");
        _ = Task.Run(async () =>
        {
            try { while (await _proc.StandardOutput.ReadLineAsync() is { } line) Handle(line); }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
            Dispose();
        });
        _ = Task.Run(async () =>
        {
            try { while (await _proc.StandardError.ReadLineAsync() is not null) { } }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        });
    }

    public bool Usable { get { lock (_lock) return !_closed && _count < _hoechstens; } }

    public async Task<string> AskAsync(string text, string? jpegB64, int timeoutSeconds, CancellationToken ct, Action<string>? report = null)
    {
        ct.ThrowIfCancellationRequested();
        var content = new List<object>();
        if (jpegB64 is not null)
            content.Add(new { type = "image", source = new { type = "base64", media_type = "image/jpeg", data = jpegB64 } });
        content.Add(new { type = "text", text });
        var turn = new Turn(JsonSerializer.Serialize(new { type = "user", message = new { role = "user", content } }), report);
        lock (_lock)
        {
            if (_closed) throw CoachException.Process("claude");
            _turns.AddLast(turn);
            _count++;
            SendNext();
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        using var reg = limit.Token.Register(() => Drop(turn));
        try { return await turn.Done.Task; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw CoachException.Timeout(timeoutSeconds); }
    }

    public void Dispose()
    {
        List<Turn> open;
        lock (_lock)
        {
            if (_closed) return;
            _closed = true;
            open = _turns.ToList();
            _turns.Clear();
        }
        try { if (!_proc.HasExited) _proc.Kill(entireProcessTree: true); } catch { }
        foreach (var t in open) t.Done.TrySetException(CoachException.Process("claude"));
        try { Directory.Delete(_workDir, recursive: true); } catch { }
    }

    private void SendNext()
    {
        if (_turns.First?.Value is not { Sent: false } next) return;
        next.Sent = true;
        Write(next.Payload);
    }

    private void Write(string line)
    {
        _writer = _writer.ContinueWith(_ =>
        {
            try
            {
                _proc.StandardInput.Write(line + "\n");
                _proc.StandardInput.Flush();
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        }, TaskScheduler.Default);
    }

    private void Drop(Turn turn)
    {
        lock (_lock)
        {
            if (!turn.Done.TrySetCanceled()) return;
            if (turn.Sent) Write("""{"type":"control_request","request_id":"stopp","request":{"subtype":"interrupt"}}""");
            else _turns.Remove(turn);
        }
    }

    private void Handle(string line)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(line); }
        catch (JsonException) { return; }
        using (doc)
        {
            var root = doc.RootElement;
            if (Str(root, "type") is not { } type) return;
            Turn turn;
            string? progress = null;
            lock (_lock)
            {
                if (_turns.First?.Value is not { Sent: true } first) return;
                turn = first;
                if (type == "stream_event")
                {
                    if (!root.TryGetProperty("event", out var ev) || ev.ValueKind != JsonValueKind.Object
                        || !ev.TryGetProperty("delta", out var delta) || Str(delta, "type") != "text_delta") return;
                    turn.Text.Append(Str(delta, "text"));
                    if (!turn.Done.Task.IsCompleted) progress = turn.Text.ToString();
                }
                else if (type == "result")
                {
                    _turns.RemoveFirst();
                    SendNext();
                }
                else return;
            }
            if (type == "stream_event")
            {
                if (progress is not null) turn.Report?.Invoke(progress);
                return;
            }
            var answer = Str(root, "result") is { Length: > 0 } r ? r : turn.Text.ToString();
            if (root.TryGetProperty("is_error", out var err) && err.ValueKind == JsonValueKind.True)
                turn.Done.TrySetException(CoachException.Process(answer[..Math.Min(120, answer.Length)]));
            else turn.Done.TrySetResult(answer);
        }
    }

    private static string? Str(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
