using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;
using Vortice.MediaFoundation;

namespace TFTPlaner;

public sealed record FilmTeil(string Datei, DateTime Beginn);

public sealed record AnalyseBilder(IReadOnlyList<byte[]> Jpegs, string Text, int AusVideo = 0, int Schwarz = 0)
{
    public bool VideoSchwarz => Schwarz >= 4 && Schwarz > AusVideo;
}

public sealed record FilmSzene(string Runde, DateTime Vorher, DateTime Kampf);

internal static class MedienDienst
{
    private static readonly Lazy<bool> Gestartet = new(() =>
    {
        MediaFactory.MFStartup().CheckError();
        return true;
    });

    public static void Starte() => _ = Gestartet.Value;
}

public sealed class FilmLeser : IDisposable
{
    private readonly string _pfad;
    private IMFSourceReader _leser;
    private int _breite, _hoehe;
    private bool _vonUnten;
    private string _grund = "";
    private const int NachlaufSekunden = 3;
    private double _ende = double.MaxValue;
    private bool _amEnde;
    private readonly List<string> _ausfaelle = [];

    public FilmLeser(string pfad)
    {
        _pfad = pfad;
        MedienDienst.Starte();
        _leser = Oeffne(pfad);
        try { LiesArt(); }
        catch
        {
            _leser.Dispose();
            throw;
        }
    }

    public int Breite => _breite;
    public int Hoehe => _hoehe;
    public IReadOnlyList<string> Ausfaelle => _ausfaelle;

    private static IMFSourceReader Oeffne(string pfad)
    {
        using var merkmale = MediaFactory.MFCreateAttributes(1);
        merkmale.Set(SourceReaderAttributeKeys.EnableVideoProcessing, 1u);
        var leser = MediaFactory.MFCreateSourceReaderFromURL(pfad, merkmale);
        try
        {
            leser.SetStreamSelection(SourceReaderIndex.AllStreams, false);
            leser.SetStreamSelection(SourceReaderIndex.FirstVideoStream, true);
            using var art = MediaFactory.MFCreateMediaType();
            art.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            art.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Rgb32);
            leser.SetCurrentMediaType(SourceReaderIndex.FirstVideoStream, art);
            return leser;
        }
        catch
        {
            leser.Dispose();
            throw;
        }
    }

    private void OeffneNeu()
    {
        var neu = Oeffne(_pfad);
        _leser.Dispose();
        _leser = neu;
        LiesArt();
    }

    private void LiesArt()
    {
        using var art = _leser.GetCurrentMediaType(SourceReaderIndex.FirstVideoStream);
        ulong mass = art.GetUInt64(MediaTypeAttributeKeys.FrameSize);
        (_breite, _hoehe) = ((int)(mass >> 32), (int)(mass & 0xFFFFFFFF));
        _vonUnten = art.GetUInt32(MediaTypeAttributeKeys.DefaultStride, out var schritt).Success && (int)schritt < 0;
    }

    private IMFSample? Naechstes(out long zeit)
    {
        var probe = _leser.ReadSample(SourceReaderIndex.FirstVideoStream, SourceReaderControlFlag.None, out _, out var flags, out zeit);
        if ((flags & SourceReaderFlag.CurrentMediaTypeChanged) != 0) LiesArt();
        _amEnde = (flags & SourceReaderFlag.EndOfStream) != 0 && (flags & SourceReaderFlag.Error) == 0;
        if ((flags & (SourceReaderFlag.EndOfStream | SourceReaderFlag.Error)) == 0) return probe;
        _grund += $" {flags} bei {zeit / 1e7:0.00} s";
        probe?.Dispose();
        zeit = -1;
        return null;
    }

    public double Dauer()
    {
        double ende = 0;
        while (true)
        {
            using var probe = Naechstes(out var zeit);
            if (zeit < 0) return ende;
            if (probe is not null) ende = (zeit + probe.SampleDuration) / 1e7;
        }
    }

    public SKBitmap? Bild(double sekunde)
    {
        if (NachDemEnde(sekunde)) return null;
        if (Hole(sekunde) is { } bild) return bild;
        if (NachDemEnde(sekunde)) return null;
        _ausfaelle.Add($"{sekunde:0.00} s:{_grund}");
        OeffneNeu();
        if (Hole(sekunde) is { } nochmal) return nochmal;
        return NachDemEnde(sekunde) ? null : Hole(sekunde - 1);
    }

    private bool NachDemEnde(double sekunde) => sekunde > _ende + NachlaufSekunden;

    private SKBitmap? Hole(double sekunde)
    {
        _grund = "";
        long ziel = (long)(Math.Max(0, sekunde) * 1e7), stand = -1;
        try { _leser.SetCurrentPosition(ziel); }
        catch (Exception e) when (e is SharpGen.Runtime.SharpGenException or COMException) { _grund = $" Sprung {e.HResult:X8}"; }
        IMFSample? letzte = null;
        while (true)
        {
            var probe = Naechstes(out var zeit);
            if (zeit < 0) break;
            if (probe is null) continue;
            letzte?.Dispose();
            letzte = probe;
            stand = zeit;
            if (zeit >= ziel - 100_000) break;
        }
        using (letzte)
        {
            if (letzte is null) return null;
            if (stand >= ziel - NachlaufSekunden * 10_000_000L) return Wandle(letzte);
            _grund += $" letztes Bild {stand / 1e7:0.00} s";
            if (_amEnde) _ende = stand / 1e7;
            return null;
        }
    }

    private SKBitmap? Wandle(IMFSample probe)
    {
        using var puffer = probe.ConvertToContiguousBuffer();
        puffer.Lock(out var zeiger, out _, out var laenge);
        try
        {
            if (_breite <= 0 || _hoehe <= 0 || laenge < _breite * _hoehe * 4)
            {
                _grund += $" {laenge} Bytes bei {_breite}x{_hoehe}";
                return null;
            }
            int schritt = laenge / _hoehe;
            var bild = new SKBitmap(new SKImageInfo(_breite, _hoehe, SKColorType.Bgra8888, SKAlphaType.Opaque));
            var ziel = bild.GetPixels();
            var zeile = new byte[_breite * 4];
            for (int y = 0; y < _hoehe; y++)
            {
                Marshal.Copy(zeiger + (_vonUnten ? _hoehe - 1 - y : y) * schritt, zeile, 0, zeile.Length);
                Marshal.Copy(zeile, 0, ziel + y * bild.RowBytes, zeile.Length);
            }
            return bild;
        }
        finally { puffer.Unlock(); }
    }

    public void Dispose() => _leser.Dispose();
}

public static class Bildraster
{
    public const string Lueckentext = "KEIN BILD";
    public static readonly SKColor Leer = new(128, 128, 128);

    public static bool Schwarz(SKBitmap bild)
    {
        int hell = 0, alle = 0;
        for (int y = 0; y < bild.Height; y += Math.Max(1, bild.Height / 24))
            for (int x = 0; x < bild.Width; x += Math.Max(1, bild.Width / 40))
            {
                alle++;
                var c = bild.GetPixel(x, y);
                if (c.Red + c.Green + c.Blue > 36) hell++;
            }
        return hell * 50 < alle;
    }

    public static byte[]? Jpeg(IReadOnlyList<SKBitmap?> bilder, int spalten, int breite, int hoehe)
    {
        int zeilen = (bilder.Count + spalten - 1) / spalten;
        if (zeilen <= 0) return null;
        using var flaeche = SKSurface.Create(new SKImageInfo(breite * spalten, hoehe * zeilen, SKColorType.Rgba8888, SKAlphaType.Opaque));
        flaeche.Canvas.Clear(Leer);
        for (int i = 0; i < bilder.Count; i++)
        {
            if (bilder[i] is not { } quelle)
            {
                using var schrift = new SKFont(SKTypeface.Default, hoehe / 12f);
                using var farbe = new SKPaint { Color = SKColors.White, IsAntialias = true };
                flaeche.Canvas.DrawText(Lueckentext, i % spalten * breite + breite / 2f, i / spalten * hoehe + hoehe / 2f, SKTextAlign.Center, schrift, farbe);
                continue;
            }
            using var bild = SKImage.FromBitmap(quelle);
            float f = Math.Min(breite / (float)bild.Width, hoehe / (float)bild.Height), w = bild.Width * f, h = bild.Height * f;
            float x = i % spalten * breite + (breite - w) / 2, y = i / spalten * hoehe + (hoehe - h) / 2;
            flaeche.Canvas.DrawImage(bild, new SKRect(x, y, x + w, y + h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        using var fertig = flaeche.Snapshot();
        using var daten = fertig.Encode(SKEncodedImageFormat.Jpeg, 72);
        return daten.ToArray();
    }
}

public static class FilmBilder
{
    public const int JeBogen = 3;
    public const int MaxRunden = 36;

    public static List<FilmSzene> Szenen(Mitschnitt m)
    {
        var alle = new List<FilmSzene>();
        for (int i = 0; i < m.Runden.Count; i++)
        {
            var r = m.Runden[i];
            if (r.Stage < 2 || r.Round == 4) continue;
            DateTime? ende = i + 1 < m.Runden.Count ? m.Runden[i + 1].Zeit : r.KampfBis;
            if (r.KampfAb is { } ab)
            {
                var bis = r.KampfBis ?? ab;
                if (ende is { } e && e < bis) bis = e;
                if (bis < ab) bis = ab;
                var vorher = ab.AddSeconds(-5);
                alle.Add(new FilmSzene(r.Id(), vorher > r.Zeit ? vorher : r.Zeit, ab + (bis - ab) * 0.7));
            }
            else if (ende is { } e && (e - r.Zeit).TotalSeconds > 20)
                alle.Add(new FilmSzene(r.Id(), r.Zeit.AddSeconds(Math.Min(25, (e - r.Zeit).TotalSeconds * 0.5)), e.AddSeconds(-6)));
        }
        return alle.TakeLast(MaxRunden).ToList();
    }

    public static (FilmTeil Teil, double Sekunde)? Stelle(DateTime d, IEnumerable<FilmTeil> filme) =>
        filme.Where(f => f.Beginn <= d).MaxBy(f => f.Beginn) is { } t ? (t, (d - t.Beginn).TotalSeconds) : null;

    public static AnalyseBilder? Boegen(Mitschnitt m, string ordner, Func<string, string>? bildpfad = null)
    {
        if (m.Filme.Count == 0) return null;
        int ausVideo = 0, schwarz = 0;
        var quellen = new Dictionary<FilmTeil, FilmLeser?>();
        var zeilen = new List<(string Runde, SKBitmap? Vorher, SKBitmap? Kampf)>();

        SKBitmap? Bild(DateTime d, string? ersatz)
        {
            if (AusFilm(d) is { } bild)
            {
                if (!Bildraster.Schwarz(bild))
                {
                    ausVideo++;
                    return bild;
                }
                schwarz++;
                bild.Dispose();
            }
            if (ersatz is null || bildpfad?.Invoke(ersatz) is not { } pfad || !File.Exists(pfad)) return null;
            if (SKBitmap.Decode(pfad) is not { } foto) return null;
            if (!Bildraster.Schwarz(foto)) return foto;
            foto.Dispose();
            return null;
        }

        SKBitmap? AusFilm(DateTime d)
        {
            if (Stelle(d, m.Filme) is not { } s) return null;
            try
            {
                if (!quellen.TryGetValue(s.Teil, out var leser))
                {
                    var pfad = Path.Combine(ordner, Path.GetFileName(s.Teil.Datei));
                    quellen[s.Teil] = null;
                    quellen[s.Teil] = leser = File.Exists(pfad) ? new FilmLeser(pfad) : null;
                }
                return leser?.Bild(s.Sekunde);
            }
            catch (Exception) { return null; }
        }

        try
        {
            foreach (var s in Szenen(m))
            {
                var notiz = m.Runden.LastOrDefault(r => r.Id() == s.Runde);
                SKBitmap? a = Bild(s.Vorher, notiz?.Bild), b = Bild(s.Kampf, notiz?.KampfBild);
                if (a is not null || b is not null) zeilen.Add((s.Runde, a, b));
            }
            var bogen = new List<(byte[] Jpeg, string Runden)>();
            foreach (var teil in zeilen.Chunk(JeBogen))
                if (Bildraster.Jpeg(teil.SelectMany(z => new[] { z.Vorher, z.Kampf }).ToList(), 2, 1080, 608) is { } jpg)
                    bogen.Add((jpg, string.Join(", ", teil.Select(z => z.Runde))));
            if (bogen.Count == 0) return null;
            var liste = string.Join("; ", bogen.Select((b, i) => $"Bild {i + 1} = {b.Runden}"));
            var luecken = zeilen.Any(z => z.Vorher is null || z.Kampf is null) ? " Graue Felder mit der Aufschrift KEIN BILD sind Lücken der Aufnahme. Werte sie nicht und erwähne sie nicht." : "";
            return new AnalyseBilder(bogen.Select(b => b.Jpeg).ToList(), $"{(ausVideo > 0 ? "Die Bilder stammen aus dem Video der Partie." : "Die Bilder wurden während der Partie gespeichert.")} Jede Zeile ist eine Runde: links das eigene Board kurz vor dem Kampf, rechts der laufende Kampf mit Gegner. Runden von oben nach unten: {liste}.{luecken}", ausVideo, schwarz);
        }
        finally
        {
            foreach (var z in zeilen)
            {
                z.Vorher?.Dispose();
                z.Kampf?.Dispose();
            }
            foreach (var l in quellen.Values) l?.Dispose();
        }
    }
}

public sealed class FilmRekorder(string datenOrdner)
{
    public const long MindestFrei = 10_000_000_000;
    private FilmAufnahme? _aufnahme;
    private bool _startet;
    private int _auftrag;
    private IntPtr _fenster;
    private DateTime _gesperrtBis;

    public bool OhneGpu { get; set; }

    public event Action? Geaendert;
    public string Ordner { get; } = Rekorder.VideoOrdner(datenOrdner);
    public bool Laeuft { get; private set; }
    public string? Fehler { get; private set; }
    public Task Fertigstellung { get; private set; } = Task.CompletedTask;
    public FilmAufnahme? Aufnahme => _aufnahme;

    public string Pfad(FilmTeil t) => Path.Combine(Ordner, Path.GetFileName(t.Datei));
    public bool Gibt(FilmTeil t) => File.Exists(Pfad(t));

    private long Frei()
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Ordner))!).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return long.MaxValue; }
    }

    public async Task<FilmTeil?> PflegeAsync(IntPtr fenster, int prozess, AppLanguage sprache)
    {
        if (_aufnahme is not null && _fenster != fenster) Beende();
        if (_aufnahme is not null || _startet || DateTime.Now <= _gesperrtBis) return null;
        if (Frei() <= MindestFrei)
        {
            Fehler = Lang.T("Kein Video: weniger als 10 GB frei.", "No video: less than 10 GB free.", sprache);
            _gesperrtBis = DateTime.Now.AddSeconds(60);
            Geaendert?.Invoke();
            return null;
        }
        _startet = true;
        int meiner = ++_auftrag;
        var name = Guid.NewGuid().ToString("N") + ".mp4";
        var ziel = Path.Combine(Ordner, name);
        var zurueck = SynchronizationContext.Current;
        try
        {
            Directory.CreateDirectory(Ordner);
            var (neu, beginn) = await FilmAufnahme.StarteAsync(fenster, prozess, ziel, OhneGpu, grund =>
            {
                if (zurueck is null) Abgerissen(meiner, grund, sprache);
                else zurueck.Post(_ => Abgerissen(meiner, grund, sprache), null);
            });
            if (meiner != _auftrag)
            {
                await neu.BeendeAsync();
                File.Delete(ziel);
                return null;
            }
            (_aufnahme, _fenster, Laeuft, Fehler) = (neu, fenster, true, null);
            Geaendert?.Invoke();
            return new FilmTeil(name, beginn);
        }
        catch (Exception e)
        {
            var grund = e is TimeoutException
                ? Lang.T("kein Bild vom Spielfenster, im Spiel den randlosen Modus wählen", "no picture from the game window, choose borderless mode in the game", sprache)
                : e.Message;
            Fehler = Lang.T($"Video konnte nicht starten: {grund}", $"Video could not start: {grund}", sprache);
            _gesperrtBis = DateTime.Now.AddSeconds(30);
            Geaendert?.Invoke();
            return null;
        }
        finally { _startet = false; }
    }

    private void Abgerissen(int auftrag, Exception? grund, AppLanguage sprache)
    {
        if (auftrag != _auftrag) return;
        (_aufnahme, Laeuft) = (null, false);
        if (grund is not null)
        {
            Fehler = Lang.T($"Video abgebrochen: {grund.Message}", $"Video stopped: {grund.Message}", sprache);
            _gesperrtBis = DateTime.Now.AddSeconds(30);
        }
        Geaendert?.Invoke();
    }

    public void Beende()
    {
        _auftrag++;
        if (_aufnahme is not { } a) return;
        (_aufnahme, Laeuft) = (null, false);
        Fertigstellung = Task.WhenAll(Fertigstellung, a.BeendeAsync());
        Geaendert?.Invoke();
    }

    public void BeendeSofort()
    {
        _auftrag++;
        _aufnahme?.BeendeSofort();
        (_aufnahme, Laeuft) = (null, false);
        Fertigstellung.Wait(3000);
    }

    public long Belegt()
    {
        try { return Directory.Exists(Ordner) ? new DirectoryInfo(Ordner).GetFiles().Sum(f => f.Length) : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }
}
