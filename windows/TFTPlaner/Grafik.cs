using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using WinRT;
using Windows.Graphics.DirectX.Direct3D11;

namespace TFTPlaner;

[ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDirect3DDxgiInterfaceAccess
{
    IntPtr GetInterface([In] ref Guid iid);
}

internal static class Grafik
{
    [DllImport("d3d11.dll", PreserveSig = false)]
    private static extern void CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    [DllImport("d3d11.dll", PreserveSig = false)]
    private static extern void CreateDirect3D11SurfaceFromDXGISurface(IntPtr dxgiSurface, out IntPtr graphicsSurface);

    public static ID3D11Device Geraet()
    {
        var versuche = new (DriverType Art, DeviceCreationFlags Flags)[]
        {
            (DriverType.Hardware, DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport),
            (DriverType.Hardware, DeviceCreationFlags.BgraSupport),
            (DriverType.Warp, DeviceCreationFlags.BgraSupport)
        };
        foreach (var (art, flags) in versuche)
            if (D3D11.D3D11CreateDevice(null, art, flags, null, out ID3D11Device? geraet).Success && geraet is not null)
            {
                using var mehrfach = geraet.QueryInterface<ID3D11Multithread>();
                mehrfach.SetMultithreadProtected(true);
                return geraet;
            }
        throw new InvalidOperationException("Direct3D 11");
    }

    public static IDirect3DDevice WinRt(ID3D11Device geraet)
    {
        using var dxgi = geraet.QueryInterface<IDXGIDevice>();
        CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var zeiger);
        try { return MarshalInterface<IDirect3DDevice>.FromAbi(zeiger); }
        finally { Marshal.Release(zeiger); }
    }

    public static IDirect3DSurface Flaeche(ID3D11Texture2D textur)
    {
        using var dxgi = textur.QueryInterface<IDXGISurface>();
        CreateDirect3D11SurfaceFromDXGISurface(dxgi.NativePointer, out var zeiger);
        try { return MarshalInterface<IDirect3DSurface>.FromAbi(zeiger); }
        finally { Marshal.Release(zeiger); }
    }

    public static ID3D11Texture2D Textur(IDirect3DSurface flaeche)
    {
        var iid = typeof(ID3D11Texture2D).GUID;
        return new ID3D11Texture2D(flaeche.As<IDirect3DDxgiInterfaceAccess>().GetInterface(ref iid));
    }

    public static ID3D11Texture2D Neu(ID3D11Device geraet, int breite, int hoehe) => geraet.CreateTexture2D(new Texture2DDescription
    {
        Width = (uint)breite, Height = (uint)hoehe, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
        SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
    });

    public static ID3D11Texture2D Ablage(ID3D11Device geraet, int breite, int hoehe) => geraet.CreateTexture2D(new Texture2DDescription
    {
        Width = (uint)breite, Height = (uint)hoehe, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
        SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Staging, CPUAccessFlags = CpuAccessFlags.Read
    });

    public static void Lies(ID3D11DeviceContext kontext, ID3D11Texture2D textur, ID3D11Texture2D ablage, byte[] ziel, int breite, int hoehe)
    {
        kontext.CopyResource(ablage, textur);
        var karte = kontext.Map(ablage, 0, MapMode.Read);
        try
        {
            for (int y = 0; y < hoehe; y++) Marshal.Copy(karte.DataPointer + y * (int)karte.RowPitch, ziel, y * breite * 4, breite * 4);
        }
        finally { kontext.Unmap(ablage, 0); }
    }
}
