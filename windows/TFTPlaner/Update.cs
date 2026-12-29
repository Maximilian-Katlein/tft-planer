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

public sealed record UpdateNotiz(string Patch, string De, string En)
{
    public UpdateFehler Fehler => new($"Patch {Patch} ließ sich nicht installieren: {De} Die bisherige Version läuft weiter.", $"Patch {Patch} could not be installed: {En} The previous version still works.");

    public static UpdateNotiz? Lies(string datei)
    {
        try { return JsonSerializer.Deserialize<UpdateNotiz>(File.ReadAllText(datei)) is { Patch: not null, De: not null, En: not null } n ? n : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public void Schreibe(string datei)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(datei)!);
            File.WriteAllText(datei, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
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
    private readonly string _notiz;
    private string? _gescheitert;

    public Updater(Version eigene, string ziel, string ablage, HttpMessageHandler? netz = null)
    {
        Eigene = eigene;
        Ziel = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ziel));
        _ablage = ablage;
        _netz = new HttpClient(netz ?? new HttpClientHandler()) { Timeout = TimeSpan.FromMinutes(20) };
        _netz.DefaultRequestHeaders.UserAgent.ParseAdd("TFT-Planer");
        _notiz = NotizDatei(ablage);
        if (UpdateNotiz.Lies(_notiz) is not { } n) return;
        if (!Version.TryParse(n.Patch, out var patch) || patch <= Glatt(eigene)) { Loesche(_notiz); return; }
        _gescheitert = n.Patch;
        Fehler = n.Fehler;
        Phase = UpdatePhase.Fehler;
    }

    private static string StandardAblage => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TFT-Planer", "update");
    private static Version DieseVersion => typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0);
    private static Version Glatt(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    public static string NotizDatei(string ablage) => Path.TrimEndingDirectorySeparator(ablage) + "-fehler.json";
    public static Updater FuerDieseApp() => new(DieseVersion, AppContext.BaseDirectory, StandardAblage);

    public Version Eigene { get; }
    public string Ziel { get; }
    public UpdatePhase Phase { get; private set; }
    public string PatchText { get; private set; } = "";
    public int Prozent { get; private set; }
    public UpdateFehler? Fehler { get; private set; }
    public bool Bereit => _neu is not null;
    public bool Beschaeftigt => Phase is UpdatePhase.Sucht or UpdatePhase.Laedt;
    public bool Eigenbau => File.Exists(Path.Combine(Ziel, "TFT-Planer.dll"));
    public bool Moeglich => File.Exists(Path.Combine(Ziel, Programm)) && !Eigenbau;
    public event Action? Geaendert;

    public static Patch? Lies(string json, Version eigene)
    {
        using var doc = JsonDocument.Parse(json);
        var w = doc.RootElement;
        bool An(string name) => w.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.True;
        if (An("draft") || An("prerelease")) return null;
        var m = Regex.Match(w.GetProperty("tag_name").GetString() ?? "", @"^v([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})$");
        if (!m.Success || Version.Parse(m.Groups[1].Value) is not { } version || version <= Glatt(eigene)) return null;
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

    public async Task SucheAsync(bool vonHand = true)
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
            if (patch.Text == _gescheitert && !vonHand)
            {
                Melde(UpdatePhase.Fehler);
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
        if (!Vollstaendig(neu)) throw Unvollstaendig;
        File.WriteAllText(Marke(_ablage), p.Text);
        return neu;
    }

    private void Raeume()
    {
        try { if (Directory.Exists(_ablage)) Directory.Delete(_ablage, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string Marke(string ablage) => Path.Combine(ablage, "geladen.txt");

    public static string? Geladen(string ablage, Version eigene)
    {
        try
        {
            var text = File.ReadAllText(Marke(ablage)).Trim();
            if (!Version.TryParse(text, out var patch) || patch <= Glatt(eigene) || UpdateNotiz.Lies(NotizDatei(ablage))?.Patch == text) return null;
            var neu = Path.Combine(ablage, text, "TFT-Planer");
            return Vollstaendig(neu) ? neu : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static bool StarteGeladenen()
    {
        var u = FuerDieseApp();
        if (!u.Moeglich || Geladen(u._ablage, u.Eigene) is not { } neu) return false;
        u.PatchText = File.ReadAllText(Marke(u._ablage)).Trim();
        u._neu = neu;
        return u.Einspielen(true);
    }

    private static bool Vollstaendig(string ordner) => File.Exists(Path.Combine(ordner, Programm)) && Directory.Exists(Path.Combine(ordner, "Resources"));

    public bool Einspielen(bool neustart)
    {
        if (_neu is not { } neu) return false;
        var start = new ProcessStartInfo(Path.Combine(neu, Programm)) { UseShellExecute = false, WorkingDirectory = _ablage };
        foreach (var a in new[] { "--tausche", Ziel, Environment.ProcessId.ToString(), neustart ? "start" : "ende" }) start.ArgumentList.Add(a);
        _neu = null;
        Loesche(Marke(_ablage));
        try
        {
            Process.Start(start)?.Dispose();
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            new UpdateNotiz(PatchText, Satz(e), Satz(e)).Schreibe(_notiz);
            return false;
        }
    }

    private static string Satz(Exception e) => e.Message.TrimEnd('.', ' ') + ".";

    public static int Helfer(string ziel, int prozess, bool neustart) =>
        Helfer(AppContext.BaseDirectory, ziel, prozess, neustart, Glatt(DieseVersion).ToString(3), NotizDatei(StandardAblage));

    public static int Helfer(string neu, string ziel, int prozess, bool neustart, string patch, string notiz)
    {
        try
        {
            using var alt = Process.GetProcessById(prozess);
            alt.WaitForExit(60_000);
        }
        catch (ArgumentException) { }
        var fehler = Tausche(neu, ziel);
        if (fehler is null) Loesche(notiz);
        else (fehler is UpdateFehler u ? new UpdateNotiz(patch, u.Text(AppLanguage.De), u.Text(AppLanguage.En)) : new UpdateNotiz(patch, Satz(fehler), Satz(fehler))).Schreibe(notiz);
        if (neustart) Process.Start(new ProcessStartInfo(Path.Combine(ziel, Programm)) { UseShellExecute = false, WorkingDirectory = ziel })?.Dispose();
        return fehler is null ? 0 : 1;
    }

    public static Exception? Tausche(string neu, string ziel)
    {
        neu = Path.TrimEndingDirectorySeparator(neu);
        if (!Vollstaendig(neu) || !File.Exists(Path.Combine(ziel, Programm))) return Unvollstaendig;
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
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return x; }
            }
            Loesche(kommt);
            Loesche(geht);
            return e;
        }
        Loesche(kommt);
        Loesche(geht);
        return null;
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
