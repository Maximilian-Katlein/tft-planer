using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Vortice.MediaFoundation;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace TFTPlaner;

[ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IGraphicsCaptureItemInterop
{
    IntPtr CreateForWindow(IntPtr fenster, [In] ref Guid iid);
    IntPtr CreateForMonitor(IntPtr monitor, [In] ref Guid iid);
}

public sealed class FilmAufnahme
{
    private const int BitRate = 5_000_000, BilderJeSekunde = 30;
    private const long Takt = 10_000_000 / BilderJeSekunde;
    private static readonly Guid GraphicsCaptureItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid Session3Iid = new("F2CDD966-22AE-5EA1-9596-3A289344C3BE");
    private static readonly Guid GopGroesse = new("95F31B26-95A4-41AA-9303-246A7FC6EEF1");
    private static readonly Guid TempoVorGuete = new("98332DF8-03CD-476B-89FA-3F9E442DEC9F");
    private static readonly Guid Profil = new("AD76A80B-2D5C-4E0B-B375-64E520137036");
    private const uint HardwareSuche = 0x04 | 0x40;

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr fenster);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetzeSchalter(IntPtr selbst, byte wert);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int LiesStand(IntPtr selbst, int spur, ref SinkWriterStatistics stand);

    private readonly ManualResetEvent _stopp = new(false);
    private readonly AutoResetEvent _neu = new(false);
    private readonly TaskCompletionSource<DateTime> _begonnen = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _fertig = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _faden;
    private readonly IntPtr _fenster;
    private readonly int _prozess;
    private readonly bool _ohneGpu;
    private readonly Action<Exception?>? _abgebrochen;

    public string Pfad { get; }
    public int Bilder { get; private set; }
    public bool MitTon { get; private set; }
    public bool Hardware { get; private set; }
    public bool VomBildschirm { get; private set; }
    public static bool NurBildschirm { get; set; }

    public static (int Breite, int Hoehe) Masse(double breite, double hoehe, double faktor = 1, int hoechstens = 1920)
    {
        double b = Math.Min(hoechstens, breite * faktor), h = b * hoehe / breite;
        return ((int)(b / 2) * 2, (int)(h / 2) * 2);
    }

    private FilmAufnahme(IntPtr fenster, int prozess, string pfad, bool ohneGpu, Action<Exception?>? abgebrochen)
    {
        (_fenster, _prozess, Pfad, _ohneGpu, _abgebrochen) = (fenster, prozess, pfad, ohneGpu, abgebrochen);
        _faden = new Thread(Laufe) { IsBackground = true, Name = "Film", Priority = ThreadPriority.BelowNormal };
        _faden.SetApartmentState(ApartmentState.MTA);
    }

    public static async Task<(FilmAufnahme Aufnahme, DateTime Beginn)> StarteAsync(IntPtr fenster, int prozess, string pfad, bool ohneGpu = false, Action<Exception?>? abgebrochen = null)
    {
        var a = new FilmAufnahme(fenster, prozess, pfad, ohneGpu, abgebrochen);
        a._faden.Start();
        try
        {
            var beginn = await a._begonnen.Task.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            return (a, beginn);
        }
        catch
        {
            await a.BeendeAsync().ConfigureAwait(false);
            try { File.Delete(pfad); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public async Task BeendeAsync()
    {
        _stopp.Set();
        await Task.WhenAny(_fertig.Task, Task.Delay(10000)).ConfigureAwait(false);
    }

    public void BeendeSofort()
    {
        _stopp.Set();
        _faden.Join(3000);
    }

    private static long Jetzt() => (long)(Stopwatch.GetTimestamp() * (10_000_000.0 / Stopwatch.Frequency));

    private void Laufe()
    {
        bool abgerissen = false;
        Exception? grund = null;
        try { abgerissen = Aufnehmen(); }
        catch (Exception e)
        {
            abgerissen = _begonnen.Task.IsCompletedSuccessfully;
            grund = e;
            _begonnen.TrySetException(e);
        }
        finally
        {
            _begonnen.TrySetException(new OperationCanceledException());
            _fertig.TrySetResult();
            if (abgerissen && !_stopp.WaitOne(0)) _abgebrochen?.Invoke(grund);
        }
    }

    private bool Aufnehmen()
    {
        MedienDienst.Starte();
        using var geraet = Grafik.Geraet();
        var kontext = geraet.ImmediateContext;
        var winrt = Grafik.WinRt(geraet);
        var item = Element(_fenster);
        var groesse = item.Size;
        if (groesse.Width < 16 || groesse.Height < 16) throw new InvalidOperationException($"{groesse.Width}x{groesse.Height}");
        bool geschlossen = false;
        item.Closed += (_, _) => geschlossen = true;

        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(winrt, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, groesse);
        pool.FrameArrived += (_, _) =>
        {
            try { _neu.Set(); }
            catch (ObjectDisposedException) { }
        };
        using var sitzung = pool.CreateCaptureSession(item);
        OhneRahmen(sitzung);
        sitzung.StartCapture();

        bool hardware = HardwareKodierer();
        var (breite, hoehe) = Masse(groesse.Width, groesse.Height, hoechstens: hardware ? 1920 : 1280);
        using var leinwand = Grafik.Neu(geraet, breite, hoehe);
        using var fabrik = D2D1.D2D1CreateFactory<ID2D1Factory1>();
        using var dxgi = geraet.QueryInterface<IDXGIDevice>();
        using var zeichenGeraet = fabrik.CreateDevice(dxgi);
        using var zeichner = zeichenGeraet.CreateDeviceContext(DeviceContextOptions.None);
        using var ziel = Bitmap(zeichner, leinwand, BitmapOptions.Target | BitmapOptions.CannotDraw);

        Direct3D11CaptureFrame? wartend = null;
        void Sammle()
        {
            while (pool.TryGetNextFrame() is { } naechstes)
            {
                wartend?.Dispose();
                wartend = naechstes;
            }
        }

        void Male(ID2D1Bitmap1 quelle, float w, float h)
        {
            float f = Math.Min(breite / w, hoehe / h), zb = w * f, zh = h * f;
            zeichner.Target = ziel;
            zeichner.BeginDraw();
            zeichner.Clear(new Color4(0, 0, 0, 1));
            zeichner.DrawBitmap(quelle, new Vortice.RawRectF((breite - zb) / 2, (hoehe - zh) / 2, (breite + zb) / 2, (hoehe + zh) / 2), 1, Vortice.Direct2D1.InterpolationMode.Linear, new Vortice.RawRectF(0, 0, w, h), null);
            zeichner.EndDraw().CheckError();
            zeichner.Target = null;
        }

        bool MaleBildschirm(bool nurHell)
        {
            if (NativeWin32.GetForegroundWindow() != _fenster && !NurBildschirm) return false;
            var rahmen = NativeWin32.ClientBounds(_fenster);
            if (rahmen.Width < 16 || rahmen.Height < 16) return false;
            using var foto = ScreenService.CaptureRegion(rahmen);
            if (nurHell && ScreenService.IsBlack(foto)) return false;
            using var textur = Grafik.Neu(geraet, foto.Width, foto.Height);
            var daten = foto.LockBits(new System.Drawing.Rectangle(0, 0, foto.Width, foto.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try { kontext.UpdateSubresource(textur, 0, null, daten.Scan0, (uint)daten.Stride, 0); }
            finally { foto.UnlockBits(daten); }
            using var quelle = Bitmap(zeichner, textur, BitmapOptions.None);
            Male(quelle, foto.Width, foto.Height);
            return true;
        }

        bool LeinwandSchwarz()
        {
            using var ablage = Grafik.Ablage(geraet, breite, hoehe);
            var pixel = new byte[breite * hoehe * 4];
            Grafik.Lies(kontext, leinwand, ablage, pixel, breite, hoehe);
            int hell = 0, alle = 0;
            for (int y = 0; y < hoehe; y += Math.Max(1, hoehe / 24))
                for (int x = 0; x < breite; x += Math.Max(1, breite / 40))
                {
                    int o = (y * breite + x) * 4;
                    alle++;
                    if (pixel[o] + pixel[o + 1] + pixel[o + 2] > 36) hell++;
                }
            return hell * 50 < alle;
        }

        bool Zeichne()
        {
            var bild = wartend;
            wartend = null;
            if (bild is null) return false;
            var inhalt = bild.ContentSize;
            using (bild)
            {
                using var textur = Grafik.Textur(bild.Surface);
                using var quelle = Bitmap(zeichner, textur, BitmapOptions.None);
                var mass = textur.Description;
                float w = Math.Min(inhalt.Width, (int)mass.Width), h = Math.Min(inhalt.Height, (int)mass.Height);
                if (w < 1 || h < 1) return false;
                Male(quelle, w, h);
            }
            if (inhalt.Width != groesse.Width || inhalt.Height != groesse.Height)
                if (inhalt.Width >= 16 && inhalt.Height >= 16)
                {
                    groesse = inhalt;
                    pool.Recreate(winrt, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, groesse);
                }
            return true;
        }

        var uhr = Stopwatch.StartNew();
        while (true)
        {
            Sammle();
            if (Zeichne()) break;
            if (WaitHandle.WaitAny([_stopp, _neu], 100) == 0) return false;
            if (uhr.Elapsed.TotalSeconds > 5) throw new TimeoutException("Windows.Graphics.Capture");
        }

        using var ton = TonAufnahme.Starte(_prozess);
        using var schreiber = Schreiber.Oeffne(Pfad, geraet, leinwand, breite, hoehe, hardware, ton is not null, _ohneGpu);
        MitTon = ton is not null;
        Hardware = schreiber.Hardware;
        long null_ = Jetzt(), zuletzt = 0, geschrieben = 0, faellig = Takt, rahmen = 0;
        Bilder = 1;
        _begonnen.TrySetResult(DateTime.Now);

        void Stille(long bis)
        {
            while (rahmen < bis)
            {
                int n = (int)Math.Min(bis - rahmen, TonAufnahme.Rate / 10);
                schreiber.Ton(new byte[n * TonAufnahme.BytesJeRahmen], rahmen, n);
                rahmen += n;
            }
        }

        void Klang()
        {
            if (ton is null) return;
            ton.Lies((block, qpc) =>
            {
                int n = block.Length / TonAufnahme.BytesJeRahmen;
                long soll = qpc > 0 ? (qpc - null_) * TonAufnahme.Rate / 10_000_000 : rahmen;
                if (soll + n <= 0 && soll > -TonAufnahme.Rate * 10L) return;
                if (soll - rahmen > TonAufnahme.Rate / 10 && soll - rahmen < TonAufnahme.Rate * 10L) Stille(soll);
                schreiber.Ton(block, rahmen, n);
                rahmen += n;
            });
            long bisher = (Jetzt() - null_) * TonAufnahme.Rate / 10_000_000;
            if (bisher - rahmen > TonAufnahme.Rate / 2) Stille(bisher - TonAufnahme.Rate / 5);
        }

        bool weg = false;
        long geprueft = 0, bildschirm = 0;
        int dunkel = 0;
        try
        {
            while (!weg)
            {
                if (WaitHandle.WaitAny([_stopp, _neu], 10) == 0) break;
                Sammle();
                long t = Jetzt() - null_;
                if (!VomBildschirm && t - geprueft >= 40_000_000)
                {
                    geprueft = t;
                    dunkel = LeinwandSchwarz() ? dunkel + 1 : 0;
                    if (NurBildschirm || dunkel >= 3 && MaleBildschirm(true)) VomBildschirm = true;
                }
                if (VomBildschirm)
                {
                    wartend?.Dispose();
                    wartend = null;
                    if (t - bildschirm >= 1_000_000)
                    {
                        bildschirm = t;
                        MaleBildschirm(false);
                    }
                }
                bool neu = wartend is not null && t >= faellig;
                if (neu || t - zuletzt >= 1_000_000)
                {
                    if (neu) Zeichne();
                    if (schreiber.Stau < 45 || t - geschrieben >= 10_000_000)
                    {
                        schreiber.Bild(t);
                        geschrieben = t;
                        Bilder++;
                    }
                    zuletzt = t;
                    faellig = Math.Max(faellig + Takt, t + Takt / 2);
                }
                Klang();
                weg = geschlossen || !IsWindow(_fenster);
            }
            long ende = Jetzt() - null_;
            if (ende - geschrieben >= Takt) schreiber.Bild(ende);
            wartend?.Dispose();
            Klang();
            if (ton is not null) Stille(ende * TonAufnahme.Rate / 10_000_000);
        }
        finally { schreiber.Schliesse(); }
        return weg;
    }

    private static ID2D1Bitmap1 Bitmap(ID2D1DeviceContext zeichner, ID3D11Texture2D textur, BitmapOptions art)
    {
        using var flaeche = textur.QueryInterface<IDXGISurface>();
        return zeichner.CreateBitmapFromDxgiSurface(flaeche, new BitmapProperties1(new Vortice.DCommon.PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Ignore), 96, 96, art));
    }

    private static GraphicsCaptureItem Element(IntPtr fenster)
    {
        var iid = GraphicsCaptureItemIid;
        var zeiger = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>().CreateForWindow(fenster, ref iid);
        try { return GraphicsCaptureItem.FromAbi(zeiger); }
        finally { Marshal.Release(zeiger); }
    }

    private static bool HardwareKodierer()
    {
        try
        {
            using var gefunden = MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder, HardwareSuche, null,
                new RegisterTypeInfo { GuidMajorType = MediaTypeGuids.Video, GuidSubtype = VideoFormatGuids.H264 });
            return gefunden.Any();
        }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
    }

    private static void OhneRahmen(GraphicsCaptureSession sitzung)
    {
        var iid = Session3Iid;
        if (Marshal.QueryInterface(((IWinRTObject)sitzung).NativeObject.ThisPtr, ref iid, out var dritte) != 0) return;
        var setze = Marshal.GetDelegateForFunctionPointer<SetzeSchalter>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(dritte), 7 * IntPtr.Size));
        setze(dritte, 0);
        Marshal.Release(dritte);
    }

    public static bool Kodierprobe(string ordner, bool hardware, bool gpu)
    {
        MedienDienst.Starte();
        using var geraet = Grafik.Geraet();
        return Schreiber.Zeigt(Path.Combine(ordner, "kodierprobe.mp4"), geraet, 1280, 720, hardware, gpu);
    }

    private sealed class Schreiber : IDisposable
    {
        private readonly ID3D11Device _geraet;
        private readonly ID3D11Texture2D _leinwand;
        private readonly ID3D11Texture2D? _ablage;
        private readonly byte[] _pixel;
        private readonly int _breite, _hoehe;
        private IMFSinkWriter? _ziel;
        private IMFDXGIDeviceManager? _verwalter;
        private int _bildSpur, _tonSpur = -1;
        public bool Hardware { get; private set; }
        public long Stau
        {
            get
            {
                var stand = new SinkWriterStatistics { Cb = Marshal.SizeOf<SinkWriterStatistics>() };
                var zeiger = _ziel!.NativePointer;
                var lies = Marshal.GetDelegateForFunctionPointer<LiesStand>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(zeiger), 13 * IntPtr.Size));
                return lies(zeiger, _bildSpur, ref stand) < 0 ? 0 : (long)stand.NumSamplesReceived - (long)stand.NumSamplesEncoded;
            }
        }

        private Schreiber(ID3D11Device geraet, ID3D11Texture2D leinwand, int breite, int hoehe, bool gpu)
        {
            (_geraet, _leinwand, _breite, _hoehe) = (geraet, leinwand, breite, hoehe);
            _pixel = gpu ? [] : new byte[breite * hoehe * 4];
            if (!gpu) _ablage = Grafik.Ablage(geraet, breite, hoehe);
        }

        public static Schreiber Oeffne(string pfad, ID3D11Device geraet, ID3D11Texture2D leinwand, int breite, int hoehe, bool hardware, bool mitTon, bool ohneGpu)
        {
            bool video = (geraet.CreationFlags & DeviceCreationFlags.VideoSupport) != 0;
            var wege = new List<(bool Hardware, bool Gpu)>();
            if (hardware && video && !ohneGpu && Zeigt(pfad, geraet, breite, hoehe, true, true)) wege.Add((true, true));
            if (hardware && Zeigt(pfad, geraet, breite, hoehe, true, false)) wege.Add((true, false));
            wege.Add((false, false));
            Exception? letzter = null;
            foreach (var weg in wege)
            {
                var s = new Schreiber(geraet, leinwand, breite, hoehe, weg.Gpu) { Hardware = weg.Hardware };
                try
                {
                    s.Beginne(pfad, weg.Hardware, weg.Gpu, mitTon);
                    s.Bild(0);
                    return s;
                }
                catch (Exception e)
                {
                    letzter = e;
                    s.Dispose();
                    try { File.Delete(pfad); }
                    catch (Exception d) when (d is IOException or UnauthorizedAccessException) { }
                }
            }
            throw letzter ?? new InvalidOperationException("Media Foundation");
        }

        private static readonly Dictionary<(int, int, bool, bool), bool> Geprueft = [];

        public static bool Zeigt(string pfad, ID3D11Device geraet, int breite, int hoehe, bool hardware, bool gpu)
        {
            lock (Geprueft)
                if (Geprueft.TryGetValue((breite, hoehe, hardware, gpu), out var schon)) return schon;
            var probe = Path.ChangeExtension(pfad, ".probe.mp4");
            bool gut = false;
            try
            {
                using var muster = Grafik.Neu(geraet, breite, hoehe);
                using (var flaeche = geraet.CreateRenderTargetView(muster)) geraet.ImmediateContext.ClearRenderTargetView(flaeche, new Color4(.2f, .6f, .8f, 1));
                using (var s = new Schreiber(geraet, muster, breite, hoehe, gpu))
                {
                    s.Beginne(probe, hardware, gpu, false);
                    for (int i = 0; i < 20; i++) s.Bild(i * Takt);
                    s.Schliesse();
                }
                using var leser = new FilmLeser(probe);
                using var bild = leser.Bild(0.3);
                gut = bild?.GetPixel(bild.Width / 2, bild.Height / 2) is { } c && Math.Abs(c.Red - 51) < 30 && Math.Abs(c.Green - 153) < 30 && Math.Abs(c.Blue - 204) < 30;
            }
            catch (Exception) { }
            try { File.Delete(probe); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            lock (Geprueft) Geprueft[(breite, hoehe, hardware, gpu)] = gut;
            return gut;
        }

        private void Beginne(string pfad, bool hardware, bool gpu, bool mitTon)
        {
            using var merkmale = MediaFactory.MFCreateAttributes(4);
            merkmale.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, hardware ? 1u : 0u);
            merkmale.Set(SinkWriterAttributeKeys.DisableThrottling, 1u);
            merkmale.Set(TranscodeAttributeKeys.TranscodeContainertype, TranscodeContainerTypeGuids.Fmpeg4);
            if (gpu)
            {
                _verwalter = MediaFactory.MFCreateDXGIDeviceManager();
                _verwalter.ResetDevice(_geraet).CheckError();
                merkmale.Set(SinkWriterAttributeKeys.D3DManager, _verwalter);
            }
            _ziel = MediaFactory.MFCreateSinkWriterFromURL(pfad, null!, merkmale);

            using var aus = Bildart(VideoFormatGuids.H264);
            aus.Set(MediaTypeAttributeKeys.AvgBitrate, (uint)BitRate);
            aus.Set(MediaTypeAttributeKeys.MaxKeyframeSpacing, (uint)(2 * BilderJeSekunde));
            aus.Set(Profil, 100u);
            _bildSpur = _ziel.AddStream(aus);
            if (mitTon)
            {
                using var aac = Tonart(AudioFormatGuids.Aac, 16000);
                _tonSpur = _ziel.AddStream(aac);
            }
            using var ein = Bildart(gpu ? VideoFormatGuids.Argb32 : VideoFormatGuids.Rgb32);
            ein.Set(MediaTypeAttributeKeys.DefaultStride, (uint)(_breite * 4));
            using var regler = MediaFactory.MFCreateAttributes(2);
            regler.Set(GopGroesse, (uint)(2 * BilderJeSekunde));
            if (!hardware) regler.Set(TempoVorGuete, 33u);
            _ziel.SetInputMediaType(_bildSpur, ein, regler);
            if (mitTon)
            {
                using var pcm = Tonart(AudioFormatGuids.Pcm, TonAufnahme.Rate * TonAufnahme.BytesJeRahmen);
                pcm.Set(MediaTypeAttributeKeys.AudioBlockAlignment, (uint)TonAufnahme.BytesJeRahmen);
                _ziel.SetInputMediaType(_tonSpur, pcm, null!);
            }
            _ziel.BeginWriting();
        }

        private IMFMediaType Bildart(Guid format)
        {
            var t = MediaFactory.MFCreateMediaType();
            t.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
            t.Set(MediaTypeAttributeKeys.Subtype, format);
            t.Set(MediaTypeAttributeKeys.InterlaceMode, 2u);
            MediaFactory.MFSetAttributeSize(t, MediaTypeAttributeKeys.FrameSize, (uint)_breite, (uint)_hoehe);
            MediaFactory.MFSetAttributeRatio(t, MediaTypeAttributeKeys.FrameRate, BilderJeSekunde, 1);
            MediaFactory.MFSetAttributeRatio(t, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1);
            return t;
        }

        private static IMFMediaType Tonart(Guid format, int bytesJeSekunde)
        {
            var t = MediaFactory.MFCreateMediaType();
            t.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
            t.Set(MediaTypeAttributeKeys.Subtype, format);
            t.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
            t.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)TonAufnahme.Rate);
            t.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)TonAufnahme.Kanaele);
            t.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, (uint)bytesJeSekunde);
            return t;
        }

        public void Bild(long zeit)
        {
            using var puffer = _ablage is null ? Grafikpuffer() : Speicherpuffer();
            Schreibe(_bildSpur, puffer, zeit, Takt);
        }

        private IMFMediaBuffer Grafikpuffer()
        {
            using var kopie = Grafik.Neu(_geraet, _breite, _hoehe);
            _geraet.ImmediateContext.CopyResource(kopie, _leinwand);
            var puffer = MediaFactory.MFCreateDXGISurfaceBuffer(typeof(ID3D11Texture2D).GUID, kopie, 0, false);
            using var flach = puffer.QueryInterface<IMF2DBuffer>();
            puffer.CurrentLength = flach.ContiguousLength;
            return puffer;
        }

        private IMFMediaBuffer Speicherpuffer()
        {
            Grafik.Lies(_geraet.ImmediateContext, _leinwand, _ablage!, _pixel, _breite, _hoehe);
            return Puffer(_pixel, _pixel.Length);
        }

        private static IMFMediaBuffer Puffer(byte[] daten, int laenge)
        {
            var puffer = MediaFactory.MFCreateMemoryBuffer(laenge);
            puffer.Lock(out var zeiger, out _, out _);
            Marshal.Copy(daten, 0, zeiger, laenge);
            puffer.Unlock();
            puffer.CurrentLength = laenge;
            return puffer;
        }

        public void Ton(byte[] daten, long ab, int rahmen)
        {
            if (_tonSpur < 0 || rahmen <= 0) return;
            using var puffer = Puffer(daten, rahmen * TonAufnahme.BytesJeRahmen);
            long zeit = ab * 10_000_000 / TonAufnahme.Rate;
            Schreibe(_tonSpur, puffer, zeit, (ab + rahmen) * 10_000_000 / TonAufnahme.Rate - zeit);
        }

        private void Schreibe(int spur, IMFMediaBuffer puffer, long zeit, long dauer)
        {
            using var probe = MediaFactory.MFCreateSample();
            probe.AddBuffer(puffer);
            probe.SampleTime = zeit;
            probe.SampleDuration = dauer;
            _ziel!.WriteSample(spur, probe);
        }

        public void Schliesse() => _ziel?.Finalize();

        public void Dispose()
        {
            _ziel?.Dispose();
            _verwalter?.Dispose();
            _ablage?.Dispose();
        }
    }
}
