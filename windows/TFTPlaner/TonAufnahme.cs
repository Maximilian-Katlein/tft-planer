using System.Runtime.InteropServices;

namespace TFTPlaner;

[ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateAudioInterfaceCompletionHandler
{
    void ActivateCompleted(IActivateAudioInterfaceAsyncOperation vorgang);
}

[ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateAudioInterfaceAsyncOperation
{
    void GetActivateResult(out int ergebnis, [MarshalAs(UnmanagedType.IUnknown)] out object schnittstelle);
}

[ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAgileObject;

[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient
{
    void Initialize(int modus, uint flags, long puffer, long periode, IntPtr format, IntPtr sitzung);
    void GetBufferSize(out uint rahmen);
    void GetStreamLatency(out long dauer);
    void GetCurrentPadding(out uint rahmen);
    void IsFormatSupported(int modus, IntPtr format, out IntPtr naechstes);
    void GetMixFormat(out IntPtr format);
    void GetDevicePeriod(out long standard, out long minimum);
    void Start();
    void Stop();
    void Reset();
    void SetEventHandle(IntPtr ereignis);
    void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object dienst);
}

[ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioCaptureClient
{
    [PreserveSig] int GetBuffer(out IntPtr daten, out uint rahmen, out uint flags, out ulong stelle, out ulong qpc);
    [PreserveSig] int ReleaseBuffer(uint rahmen);
    [PreserveSig] int GetNextPacketSize(out uint rahmen);
}

internal sealed class TonAufnahme : IDisposable
{
    public const int Rate = 48000, Kanaele = 2, BytesJeRahmen = 4;
    private const uint Loopback = 0x00020000, Ereignis = 0x00040000, Umwandeln = 0x80000000, Still = 0x2;
    private const ushort Blob = 65;

    [StructLayout(LayoutKind.Sequential)]
    private struct Parameter { public int Art; public int Prozess; public int Baum; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Variante { public ushort Typ, R1, R2, R3; public uint Groesse; public IntPtr Daten; }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WellenFormat { public ushort Art, Kanaele; public uint Rate, BytesJeSekunde; public ushort Block, Bits, Zusatz; }

    [DllImport("mmdevapi.dll", PreserveSig = false)]
    private static extern void ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string pfad, ref Guid iid, IntPtr parameter,
        IActivateAudioInterfaceCompletionHandler fertig, out IActivateAudioInterfaceAsyncOperation vorgang);

    private sealed class Warter : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Fertig = new();
        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation vorgang) => Fertig.Set();
    }

    private readonly IAudioClient _klient;
    private readonly IAudioCaptureClient _leser;
    private readonly AutoResetEvent _ereignis = new(false);

    private TonAufnahme(IAudioClient klient)
    {
        _klient = klient;
        var format = new WellenFormat { Art = 1, Kanaele = Kanaele, Rate = Rate, BytesJeSekunde = Rate * BytesJeRahmen, Block = BytesJeRahmen, Bits = 16 };
        var zeiger = Marshal.AllocHGlobal(Marshal.SizeOf<WellenFormat>());
        try
        {
            Marshal.StructureToPtr(format, zeiger, false);
            klient.Initialize(0, Loopback | Ereignis | Umwandeln, 2_000_000, 0, zeiger, IntPtr.Zero);
        }
        finally { Marshal.FreeHGlobal(zeiger); }
        klient.SetEventHandle(_ereignis.SafeWaitHandle.DangerousGetHandle());
        var iid = typeof(IAudioCaptureClient).GUID;
        klient.GetService(ref iid, out var dienst);
        _leser = (IAudioCaptureClient)dienst;
        klient.Start();
    }

    public static TonAufnahme? Starte(int prozess)
    {
        var parameter = Marshal.AllocHGlobal(Marshal.SizeOf<Parameter>());
        var variante = Marshal.AllocHGlobal(Marshal.SizeOf<Variante>());
        try
        {
            Marshal.StructureToPtr(new Parameter { Art = 1, Prozess = prozess }, parameter, false);
            Marshal.StructureToPtr(new Variante { Typ = Blob, Groesse = (uint)Marshal.SizeOf<Parameter>(), Daten = parameter }, variante, false);
            var warter = new Warter();
            var iid = typeof(IAudioClient).GUID;
            ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, variante, warter, out var vorgang);
            if (!warter.Fertig.Wait(3000)) return null;
            vorgang.GetActivateResult(out var ergebnis, out var klient);
            return ergebnis == 0 ? new TonAufnahme((IAudioClient)klient) : null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException or NotImplementedException or UnauthorizedAccessException or EntryPointNotFoundException or DllNotFoundException) { return null; }
        finally
        {
            Marshal.FreeHGlobal(variante);
            Marshal.FreeHGlobal(parameter);
        }
    }

    public void Lies(Action<byte[], long> nimm)
    {
        while (_leser.GetNextPacketSize(out var bereit) == 0 && bereit > 0)
        {
            if (_leser.GetBuffer(out var daten, out var rahmen, out var flags, out _, out var qpc) != 0) return;
            var block = new byte[rahmen * BytesJeRahmen];
            if ((flags & Still) == 0 && block.Length > 0) Marshal.Copy(daten, block, 0, block.Length);
            _leser.ReleaseBuffer(rahmen);
            nimm(block, (long)qpc);
        }
    }

    public void Dispose()
    {
        try { _klient.Stop(); }
        catch (COMException) { }
        Marshal.ReleaseComObject(_leser);
        Marshal.ReleaseComObject(_klient);
        _ereignis.Dispose();
    }
}
