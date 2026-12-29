using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly string _platz = Directory.CreateTempSubdirectory("tft-update-").FullName;
    public void Dispose() => Directory.Delete(_platz, true);

    private sealed class Netz(string json, byte[] zip) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = r.RequestUri!.Host == "api.github.com" ? new StringContent(json) : new ByteArrayContent(zip)
        });
    }

    private static string Json(string tag, string hash, long groesse, string? url = null, string mehr = "") => $$"""
        {"tag_name":"{{tag}}"{{mehr}},"assets":[{"name":"{{Updater.Paket}}","size":{{groesse}},"digest":"sha256:{{hash}}","browser_download_url":"{{url ?? $"https://github.com/Maximilian-Katlein/tft-planer/releases/download/{tag}/{Updater.Paket}"}}"}]}
        """;

    private string Ordner(string name, string inhalt)
    {
        var o = Path.Combine(_platz, name);
        Directory.CreateDirectory(Path.Combine(o, "Resources", "img"));
        File.WriteAllText(Path.Combine(o, Updater.Programm), inhalt);
        File.WriteAllText(Path.Combine(o, "Resources", "img", "a.webp"), inhalt);
        return o;
    }

    private byte[] Zip(string inhalt)
    {
        var quelle = Ordner("paket/TFT-Planer", inhalt);
        var datei = Path.Combine(_platz, "p.zip");
        ZipFile.CreateFromDirectory(quelle, datei, CompressionLevel.Fastest, true);
        return File.ReadAllBytes(datei);
    }

    private static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    [Fact]
    public void OnlyNewerCompleteReleasesCount()
    {
        var h = new string('a', 64);
        var eigene = new Version(0, 6, 0, 0);
        Assert.Equal("0.6.1", Updater.Lies(Json("v0.6.1", h, 5), eigene)!.Text);
        Assert.Equal("0.10.0", Updater.Lies(Json("v0.10.0", h, 5), eigene)!.Text);
        foreach (var tag in new[] { "v0.6.0", "v0.5.9", "0.7.0", "v0.7", "v0.7.0-beta" }) Assert.Null(Updater.Lies(Json(tag, h, 5), eigene));
        Assert.Null(Updater.Lies(Json("v0.7.0", h, 5, mehr: ",\"draft\":true"), eigene));
        Assert.Null(Updater.Lies(Json("v0.7.0", h, 5, mehr: ",\"prerelease\":true"), eigene));
        Assert.Null(Updater.Lies(Json("v0.7.0", "kurz", 5), eigene));
        Assert.Null(Updater.Lies(Json("v0.7.0", h, 5, "https://example.com/x.zip"), eigene));
    }

    [Fact]
    public async Task DownloadIsCheckedAndUnpacked()
    {
        var zip = Zip("neu");
        var ziel = Ordner("App", "alt");
        var u = new Updater(new Version(0, 6, 0), ziel, Path.Combine(_platz, "ablage"), new Netz(Json("v0.6.1", Hash(zip), zip.Length), zip));
        await u.SucheAsync();
        Assert.Equal((UpdatePhase.Bereit, true, "0.6.1", 100), (u.Phase, u.Bereit, u.PatchText, u.Prozent));
        Assert.Equal("neu", File.ReadAllText(Path.Combine(_platz, "ablage", "0.6.1", "TFT-Planer", Updater.Programm)));
        Assert.Equal("alt", File.ReadAllText(Path.Combine(ziel, Updater.Programm)));
    }

    [Fact]
    public async Task DownloadedPatchIsInstalledAtTheNextStart()
    {
        var zip = Zip("neu");
        var ablage = Path.Combine(_platz, "ablage");
        Assert.Null(Updater.Geladen(ablage, new Version(0, 6, 0)));
        await new Updater(new Version(0, 6, 0), Ordner("App", "alt"), ablage, new Netz(Json("v0.6.1", Hash(zip), zip.Length), zip)).SucheAsync();
        Assert.Equal(Path.Combine(ablage, "0.6.1", "TFT-Planer"), Updater.Geladen(ablage, new Version(0, 6, 0)));
        Assert.Null(Updater.Geladen(ablage, new Version(0, 6, 1, 0)));
        new UpdateNotiz("0.6.1", "x", "x").Schreibe(Updater.NotizDatei(ablage));
        Assert.Null(Updater.Geladen(ablage, new Version(0, 6, 0)));
        File.Delete(Updater.NotizDatei(ablage));
        File.Delete(Path.Combine(ablage, "0.6.1", "TFT-Planer", Updater.Programm));
        Assert.Null(Updater.Geladen(ablage, new Version(0, 6, 0)));
    }

    [Fact]
    public async Task WrongChecksumOrSizeIsRefused()
    {
        var zip = Zip("neu");
        var ziel = Ordner("App", "alt");
        foreach (var json in new[] { Json("v0.6.1", new string('0', 64), zip.Length), Json("v0.6.1", Hash(zip), zip.Length - 1), Json("v0.6.1", Hash(zip), zip.Length + 1) })
        {
            var u = new Updater(new Version(0, 6, 0), ziel, Path.Combine(_platz, "ablage"), new Netz(json, zip));
            await u.SucheAsync();
            Assert.Equal((UpdatePhase.Fehler, false), (u.Phase, u.Bereit));
        }
    }

    [Fact]
    public async Task CurrentVersionStaysAndDevBuildIsLeftAlone()
    {
        var ziel = Ordner("App", "alt");
        var netz = new Netz(Json("v0.6.0", new string('a', 64), 5), []);
        var u = new Updater(new Version(0, 6, 0), ziel, Path.Combine(_platz, "ablage"), netz);
        await u.SucheAsync();
        Assert.Equal(UpdatePhase.Aktuell, u.Phase);
        File.WriteAllText(Path.Combine(ziel, "TFT-Planer.dll"), "");
        Assert.False(u.Moeglich);
    }

    [Fact]
    public void SwapReplacesTheAppAndKeepsOtherFiles()
    {
        string neu = Ordner("neu", "neu"), ziel = Ordner("App", "alt");
        File.WriteAllText(Path.Combine(ziel, "notiz.txt"), "meins");
        File.WriteAllText(Path.Combine(ziel, "Resources", "weg.webp"), "alt");
        Assert.Null(Updater.Tausche(neu + Path.DirectorySeparatorChar, ziel));
        Assert.Equal("neu", File.ReadAllText(Path.Combine(ziel, Updater.Programm)));
        Assert.Equal("neu", File.ReadAllText(Path.Combine(ziel, "Resources", "img", "a.webp")));
        Assert.False(File.Exists(Path.Combine(ziel, "Resources", "weg.webp")));
        Assert.Equal("meins", File.ReadAllText(Path.Combine(ziel, "notiz.txt")));
        Assert.Equal(3, Directory.GetFileSystemEntries(ziel).Length);
        Directory.Delete(Path.Combine(neu, "Resources"), true);
        Assert.NotNull(Updater.Tausche(neu, ziel));
    }

    [Fact]
    public async Task FailedInstallIsShownAtTheNextStart()
    {
        string ziel = Ordner("App", "alt"), ablage = Path.Combine(_platz, "ablage"), notiz = Updater.NotizDatei(ablage);
        Directory.CreateDirectory(Path.Combine(_platz, "leer"));
        Assert.Equal(1, Updater.Helfer(Path.Combine(_platz, "leer"), ziel, int.MaxValue, false, "0.6.1", notiz));
        Assert.Equal("alt", File.ReadAllText(Path.Combine(ziel, Updater.Programm)));

        var zip = Zip("neu");
        var netz = new Netz(Json("v0.6.1", Hash(zip), zip.Length), zip);
        var u = new Updater(new Version(0, 6, 0, 0), ziel, ablage, netz);
        Assert.Equal(UpdatePhase.Fehler, u.Phase);
        Assert.StartsWith("Patch 0.6.1 could not be installed: ", u.Fehler!.Text(AppLanguage.En));
        await u.SucheAsync(vonHand: false);
        Assert.Equal((UpdatePhase.Fehler, false), (u.Phase, u.Bereit));
        await u.SucheAsync();
        Assert.Equal((UpdatePhase.Bereit, true), (u.Phase, u.Bereit));
        Assert.True(File.Exists(notiz));

        Assert.Equal(0, Updater.Helfer(Ordner("neu", "neu"), ziel, int.MaxValue, false, "0.6.1", notiz));
        Assert.False(File.Exists(notiz));
        new UpdateNotiz("0.6.1", "x.", "x.").Schreibe(notiz);
        Assert.Equal(UpdatePhase.Ruhe, new Updater(new Version(0, 6, 1, 0), ziel, ablage, netz).Phase);
        Assert.False(File.Exists(notiz));
    }

    [Fact]
    public void SwapRollsBackWhenAFileIsLocked()
    {
        if (!OperatingSystem.IsWindows()) return;
        string neu = Ordner("neu", "neu"), ziel = Ordner("App", "alt");
        using (File.Open(Path.Combine(ziel, "Resources", "img", "a.webp"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(1, Updater.Helfer(neu, ziel, int.MaxValue, false, "0.6.1", Path.Combine(_platz, "n.json")));
        Assert.Equal("0.6.1", UpdateNotiz.Lies(Path.Combine(_platz, "n.json"))!.Patch);
        Assert.Equal("alt", File.ReadAllText(Path.Combine(ziel, Updater.Programm)));
        Assert.Equal("alt", File.ReadAllText(Path.Combine(ziel, "Resources", "img", "a.webp")));
    }
}
