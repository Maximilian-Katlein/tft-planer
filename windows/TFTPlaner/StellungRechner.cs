using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace TFTPlaner;

public enum RechnerAus { Laufzeit, Daten, Absturz }

public sealed class LaufzeitFehlt(Exception grund) : Exception(grund.Message, grund);

public interface IRechnerSeite : IDisposable
{
    event Action<string>? Nachricht;
    event Action? Abgestuerzt;
    Task StarteAsync(string spieldaten, int kerne);
    Task RechneAsync(string anfrage);
    Task StoppAsync();
}

public sealed class StellungRechner(Func<IRechnerSeite> neu, Func<string> spieldaten, Action<StellungAntwort> antwort, Action<RechnerAus> aus, int kerne) : IDisposable
{
    public const int Neustarts = 2;

    private IRechnerSeite? _seite;
    private bool _bereit;
    private StellungAnfrage? _anfrage;
    private bool _wartet;
    private int _abstuerze;

    public RechnerAus? Grund { get; private set; }
    public bool Offen => _seite is not null;
    public Task Lauf { get; private set; } = Task.CompletedTask;

    public void Rechne(StellungAnfrage anfrage)
    {
        if (Grund is not null) return;
        _anfrage = anfrage;
        _wartet = true;
        if (_seite is null) Lauf = StarteAsync();
        else if (_bereit) Lauf = SendeAsync(_seite);
    }

    public void Stopp()
    {
        _anfrage = null;
        _wartet = false;
        if (_seite is { } seite && _bereit) Lauf = StoppAsync(seite);
    }

    public void Freigeben()
    {
        _anfrage = null;
        _wartet = false;
        Schliesse();
    }

    public void Dispose() => Freigeben();

    private void Schliesse()
    {
        var seite = _seite;
        _seite = null;
        _bereit = false;
        if (seite is null) return;
        try { seite.Dispose(); }
        catch (Exception) { }
    }

    private async Task StarteAsync()
    {
        IRechnerSeite? seite = null;
        try
        {
            var daten = spieldaten();
            seite = neu();
            _seite = seite;
            var eigene = seite;
            seite.Nachricht += text => Empfange(eigene, text);
            seite.Abgestuerzt += () => Absturz(eigene);
            await seite.StarteAsync(daten, kerne);
            if (_seite != seite) return;
            _bereit = true;
            if (_wartet) await SendeAsync(seite);
        }
        catch (LaufzeitFehlt) { SchalteAus(RechnerAus.Laufzeit); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { SchalteAus(RechnerAus.Daten); }
        catch (Exception)
        {
            if (seite is null) SchalteAus(RechnerAus.Absturz);
            else Absturz(seite);
        }
    }

    private async Task SendeAsync(IRechnerSeite seite)
    {
        if (_anfrage is not { } anfrage) return;
        _wartet = false;
        try { await seite.RechneAsync(anfrage.Json()); }
        catch (Exception) { Absturz(seite); }
    }

    private async Task StoppAsync(IRechnerSeite seite)
    {
        try { await seite.StoppAsync(); }
        catch (Exception) { Absturz(seite); }
    }

    private void Empfange(IRechnerSeite seite, string text)
    {
        if (seite != _seite || _anfrage is not { } anfrage) return;
        if (StellungAntwort.Lies(text) is not { } a || a.Nr != anfrage.Nr) return;
        try { antwort(a); }
        catch (Exception) { }
    }

    private void Absturz(IRechnerSeite seite)
    {
        if (seite != _seite) return;
        Schliesse();
        if (++_abstuerze > Neustarts)
        {
            SchalteAus(RechnerAus.Absturz);
            return;
        }
        if (_anfrage is null) return;
        _wartet = true;
        Lauf = StarteAsync();
    }

    private void SchalteAus(RechnerAus grund)
    {
        Schliesse();
        _anfrage = null;
        _wartet = false;
        if (Grund is not null) return;
        Grund = grund;
        try { aus(grund); }
        catch (Exception) { }
    }
}

public sealed class WebViewSeite(string ordner, string datenOrdner) : IRechnerSeite
{
    private const string Ursprung = "https://stellung.invalid/", Start = Ursprung + "index.html", Skript = Ursprung + "rechner.js";
    private const string Seite = """
        <!doctype html><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src https://stellung.invalid blob: 'unsafe-eval' 'wasm-unsafe-eval'; worker-src blob:; connect-src 'none'"><script src="rechner.js"></script>
        """;
    private const string Argumente = "--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows --disable-background-networking";
    private static readonly IntPtr NurNachrichten = new(-3);
    private static readonly TimeSpan Ladezeit = TimeSpan.FromSeconds(20);

    private CoreWebView2Controller? _steuerung;
    private bool _zu;

    public event Action<string>? Nachricht;
    public event Action? Abgestuerzt;

    public async Task StarteAsync(string spieldaten, int kerne)
    {
        var skript = await File.ReadAllBytesAsync(Path.Combine(ordner, "rechner.js"));
        CoreWebView2Environment umgebung;
        try
        {
            CoreWebView2Environment.GetAvailableBrowserVersionString();
            umgebung = await CoreWebView2Environment.CreateAsync(null, datenOrdner, new CoreWebView2EnvironmentOptions(Argumente));
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or DllNotFoundException) { throw new LaufzeitFehlt(e); }
        ObjectDisposedException.ThrowIf(_zu, this);
        var steuerung = await umgebung.CreateCoreWebView2ControllerAsync(NurNachrichten);
        if (_zu)
        {
            steuerung.Close();
            throw new ObjectDisposedException(nameof(WebViewSeite));
        }
        _steuerung = steuerung;
        var kern = steuerung.CoreWebView2;
        var s = kern.Settings;
        s.AreDevToolsEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.AreDefaultScriptDialogsEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsWebMessageEnabled = true;
        s.IsReputationCheckingRequired = false;
        kern.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        kern.WebResourceRequested += (_, e) =>
        {
            if (e.Request.Uri.StartsWith("blob:", StringComparison.Ordinal)) return;
            var (inhalt, art) = e.Request.Uri == Start ? (Encoding.UTF8.GetBytes(Seite), "text/html") : e.Request.Uri == Skript ? (skript, "text/javascript") : (null, "text/plain");
            e.Response = umgebung.CreateWebResourceResponse(inhalt is null ? null : new MemoryStream(inhalt), inhalt is null ? 403 : 200, inhalt is null ? "Forbidden" : "OK", $"Content-Type: {art}; charset=utf-8");
        };
        kern.NavigationStarting += (_, e) => e.Cancel = e.Uri != Start;
        kern.FrameNavigationStarting += (_, e) => e.Cancel = true;
        kern.NewWindowRequested += (_, e) => e.Handled = true;
        kern.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        kern.DownloadStarting += (_, e) => e.Cancel = true;
        kern.WebMessageReceived += (_, e) =>
        {
            var json = e.WebMessageAsJson;
            try { Nachricht?.Invoke(json.StartsWith('"') ? JsonSerializer.Deserialize<string>(json)! : json); }
            catch (JsonException) { }
        };
        kern.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                Abgestuerzt?.Invoke();
        };

        var geladen = new TaskCompletionSource<bool>();
        kern.NavigationCompleted += (_, e) => geladen.TrySetResult(e.IsSuccess);
        kern.Navigate(Start);
        if (!await geladen.Task.WaitAsync(Ladezeit)) throw new InvalidOperationException("Die Rechnerseite lädt nicht.");
        await FuehreAusAsync($"stellung.start({JsonSerializer.Serialize(spieldaten)},{{kerne:{kerne}}})");
    }

    public Task RechneAsync(string anfrage) => FuehreAusAsync($"stellung.rechne({anfrage})");

    public Task StoppAsync() => FuehreAusAsync("stellung.stopp()");

    private async Task FuehreAusAsync(string aufruf)
    {
        if (_steuerung is not { } steuerung) throw new InvalidOperationException("Die Rechnerseite ist zu.");
        var ergebnis = await steuerung.CoreWebView2.ExecuteScriptAsync($"(()=>{{try{{{aufruf};return 'ok'}}catch(e){{return String(e)}}}})()").WaitAsync(Ladezeit);
        if (ergebnis != "\"ok\"") throw new InvalidOperationException(ergebnis);
    }

    public void Dispose()
    {
        _zu = true;
        var steuerung = _steuerung;
        _steuerung = null;
        try { steuerung?.Close(); }
        catch (Exception) { }
    }
}
