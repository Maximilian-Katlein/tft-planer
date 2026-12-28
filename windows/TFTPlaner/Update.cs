using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public sealed record Patch(Version Version, Uri Zip, long Groesse, string Sha256)
{
    public string Text => Version.ToString(3);
}

public enum UpdatePhase { Ruhe, Sucht, Aktuell, Laedt, Bereit, Fehler }

public sealed class UpdateFehler(string de, string en) : Exception(en)
{
    public string Text(AppLanguage lang) => Lang.T(de, Message, lang);
}

public sealed class Updater
{
    public const string Paket = "TFT-Planer-win-x64.zip";
    public const string Programm = "TFT-Planer.exe";
    private const string Downloads = "https://github.com/Maximilian-Katlein/tft-planer/releases/download/";
    private static readonly Uri Quelle = new("https://api.github.com/repos/Maximilian-Katlein/tft-planer/releases/latest");
    private static readonly UpdateFehler Unvollstaendig = new("Der geladene Patch ist nicht vollständig.", "The downloaded patch is not complete.");

    private readonly string _ablage;
    private readonly HttpClient _netz;
    private CancellationTokenSource? _arbeit;
    private string? _neu;

    public Updater(Version eigene, string ziel, string ablage, HttpMessageHandler? netz = null)
    {
        Eigene = eigene;
        Ziel = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ziel));
        _ablage = ablage;
        _netz = new HttpClient(netz ?? new HttpClientHandler()) { Timeout = TimeSpan.FromMinutes(20) };
        _netz.DefaultRequestHeaders.UserAgent.ParseAdd("TFT-Planer");
    }

    public static Updater FuerDieseApp() => new(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0), AppContext.BaseDirectory,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TFT-Planer", "update"));

    public Version Eigene { get; }
    public string Ziel { get; }
    public UpdatePhase Phase { get; private set; }
    public string PatchText { get; private set; } = "";
    public int Prozent { get; private set; }
    public UpdateFehler? Fehler { get; private set; }
    public bool Bereit => _neu is not null;
    public bool Beschaeftigt => Phase is UpdatePhase.Sucht or UpdatePhase.Laedt;
    public bool Moeglich => File.Exists(Path.Combine(Ziel, Programm)) && !File.Exists(Path.Combine(Ziel, "TFT-Planer.dll"));
    public event Action? Geaendert;

    public static Patch? Lies(string json, Version eigene)
    {
        using var doc = JsonDocument.Parse(json);
        var w = doc.RootElement;
        bool An(string name) => w.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.True;
        if (An("draft") || An("prerelease")) return null;
        var m = Regex.Match(w.GetProperty("tag_name").GetString() ?? "", @"^v([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})$");
        if (!m.Success || Version.Parse(m.Groups[1].Value) is not { } version || version <= new Version(eigene.Major, eigene.Minor, Math.Max(0, eigene.Build))) return null;
        foreach (var a in w.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != Paket) continue;
            var url = a.GetProperty("browser_download_url").GetString() ?? "";
            var hash = Regex.Match(a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "", "^sha256:([0-9a-fA-F]{64})$");
            if (url != $"{Downloads}v{version}/{Paket}" || !hash.Success) return null;
            return new Patch(version, new Uri(url), a.GetProperty("size").GetInt64(), hash.Groups[1].Value);
        }
        return null;
    }

    public async Task SucheAsync()
    {
        if (Beschaeftigt || Bereit || !Moeglich) return;
        using var arbeit = _arbeit = new CancellationTokenSource();
        try
        {
            Melde(UpdatePhase.Sucht);
            if (Lies(await _netz.GetStringAsync(Quelle, arbeit.Token), Eigene) is not { } patch)
            {
                Raeume();
                Melde(UpdatePhase.Aktuell);
                return;
            }
            PatchText = patch.Text;
            Prozent = 0;
            Melde(UpdatePhase.Laedt);
            _neu = await HoleAsync(patch, arbeit.Token);
            Melde(UpdatePhase.Bereit);
        }
        catch (OperationCanceledException) when (arbeit.IsCancellationRequested) { Melde(UpdatePhase.Ruhe); }
        catch (Exception e)
        {
            Fehler = e as UpdateFehler ?? (e is HttpRequestException or OperationCanceledException
                ? new UpdateFehler("GitHub ist nicht erreichbar.", "GitHub cannot be reached.")
                : new UpdateFehler("Der Patch ließ sich nicht laden: " + e.Message, "The patch could not be downloaded: " + e.Message));
            Melde(UpdatePhase.Fehler);
        }
        finally { _arbeit = null; }
    }

    public void Unterbrich() => _arbeit?.Cancel();

    private void Melde(UpdatePhase phase)
    {
        Phase = phase;
        Geaendert?.Invoke();
    }

    private async Task<string> HoleAsync(Patch p, CancellationToken ct)
    {
        Raeume();
        Directory.CreateDirectory(_ablage);
        var zip = Path.Combine(_ablage, "patch.zip");
        using (var antwort = await _netz.GetAsync(p.Zip, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            antwort.EnsureSuccessStatusCode();
            await using var ein = await antwort.Content.ReadAsStreamAsync(ct);
            await using var aus = File.Create(zip);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var puffer = new byte[128 * 1024];
            long gelesen = 0;
            for (int n; (n = await ein.ReadAsync(puffer, ct)) > 0;)
            {
                if ((gelesen += n) > p.Groesse) throw Unvollstaendig;
                hash.AppendData(puffer, 0, n);
                await aus.WriteAsync(puffer.AsMemory(0, n), ct);
                int prozent = (int)(gelesen * 100 / p.Groesse);
                if (prozent == Prozent) continue;
                Prozent = prozent;
                Geaendert?.Invoke();
            }
            if (gelesen != p.Groesse || !Convert.ToHexString(hash.GetHashAndReset()).Equals(p.Sha256, StringComparison.OrdinalIgnoreCase)) throw Unvollstaendig;
        }
        var ordner = Path.Combine(_ablage, p.Text);
        await Task.Run(() => ZipFile.ExtractToDirectory(zip, ordner), ct);
        File.Delete(zip);
        var neu = Path.Combine(ordner, "TFT-Planer");
        return Vollstaendig(neu) ? neu : throw Unvollstaendig;
    }

    private void Raeume()
    {
        try { if (Directory.Exists(_ablage)) Directory.Delete(_ablage, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static bool Vollstaendig(string ordner) => File.Exists(Path.Combine(ordner, Programm)) && Directory.Exists(Path.Combine(ordner, "Resources"));

    public void Einspielen(bool neustart)
    {
        if (_neu is not { } neu) return;
        var start = new ProcessStartInfo(Path.Combine(neu, Programm)) { UseShellExecute = false, WorkingDirectory = _ablage };
        foreach (var a in new[] { "--tausche", Ziel, Environment.ProcessId.ToString(), neustart ? "start" : "ende" }) start.ArgumentList.Add(a);
        Process.Start(start)?.Dispose();
        _neu = null;
    }

    public static int Helfer(string neu, string ziel, int prozess, bool neustart)
    {
        try
        {
            using var alt = Process.GetProcessById(prozess);
            alt.WaitForExit(60_000);
        }
        catch (ArgumentException) { }
        bool ok = Tausche(neu, ziel);
        if (neustart) Process.Start(new ProcessStartInfo(Path.Combine(ziel, Programm)) { UseShellExecute = false, WorkingDirectory = ziel })?.Dispose();
        return ok ? 0 : 1;
    }

    public static bool Tausche(string neu, string ziel)
    {
        neu = Path.TrimEndingDirectorySeparator(neu);
        if (!Vollstaendig(neu) || !File.Exists(Path.Combine(ziel, Programm))) return false;
        string kommt = Path.Combine(ziel, ".neu"), geht = Path.Combine(ziel, ".alt");
        var fertig = new List<string>();
        try
        {
            foreach (var d in new[] { kommt, geht }) if (Directory.Exists(d)) Directory.Delete(d, true);
            Kopiere(neu, kommt);
            Directory.CreateDirectory(geht);
            foreach (var name in Directory.EnumerateFileSystemEntries(kommt).Select(p => Path.GetFileName(p)!).ToList())
            {
                fertig.Add(name);
                Verschiebe(Path.Combine(ziel, name), Path.Combine(geht, name));
                Verschiebe(Path.Combine(kommt, name), Path.Combine(ziel, name));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (var name in fertig)
            {
                try
                {
                    var alt = Path.Combine(geht, name);
                    if (!File.Exists(alt) && !Directory.Exists(alt)) continue;
                    Loesche(Path.Combine(ziel, name));
                    Verschiebe(alt, Path.Combine(ziel, name));
                }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return false; }
            }
            Loesche(kommt);
            Loesche(geht);
            return false;
        }
        Loesche(kommt);
        Loesche(geht);
        return true;
    }

    private static void Kopiere(string von, string nach)
    {
        Directory.CreateDirectory(nach);
        foreach (var f in Directory.EnumerateFiles(von)) File.Copy(f, Path.Combine(nach, Path.GetFileName(f)));
        foreach (var d in Directory.EnumerateDirectories(von)) Kopiere(d, Path.Combine(nach, Path.GetFileName(d)));
    }

    private static void Verschiebe(string von, string nach)
    {
        for (int versuch = 0; ; versuch++)
        {
            try
            {
                if (Directory.Exists(von)) Directory.Move(von, nach);
                else if (File.Exists(von)) File.Move(von, nach);
                return;
            }
            catch (Exception e) when (versuch < 10 && (e is IOException or UnauthorizedAccessException)) { Thread.Sleep(200); }
        }
    }

    private static void Loesche(string pfad)
    {
        try
        {
            if (Directory.Exists(pfad)) Directory.Delete(pfad, true);
            else if (File.Exists(pfad)) File.Delete(pfad);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
