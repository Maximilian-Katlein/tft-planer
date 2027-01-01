using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingRectangle = System.Drawing.Rectangle;

namespace TFTPlaner;

public sealed record Spielbild(DrawingBitmap Bild, DrawingRectangle Rahmen) : IDisposable
{
    public void Dispose() => Bild.Dispose();
}

public static class GameWindow
{
    private sealed record Info(IntPtr Handle, int Pid, DrawingRectangle Bounds, long ExStyle);

    public static bool IsGame(string processName, string className)
    {
        var p = (processName ?? "").ToLowerInvariant();
        if (p.Contains("riotclient") || p.Contains("riot client") || p.Contains("leagueclient")) return false;
        return p.Contains("teamfight") || p.StartsWith("tftclient", StringComparison.Ordinal) || p.Contains("league of legends") || p.Contains("leagueoflegends") || className == "RiotWindowClass";
    }

    public static DrawingRectangle? FindBounds() => Find(VisibleWindows())?.Bounds;

    public static (IntPtr Handle, int Pid)? FindWindow() => Find(VisibleWindows()) is { } w ? (w.Handle, w.Pid) : null;

    public static bool VorneIstSpielOderApp(DrawingRectangle? spiel)
    {
        var vorne = NativeWin32.GetForegroundWindow();
        if (vorne == IntPtr.Zero) return false;
        NativeWin32.GetWindowThreadProcessId(vorne, out uint pid);
        return pid == Environment.ProcessId || IsGame(ProcessName((int)pid), NativeWin32.ClassName(vorne)) || spiel is { } g && NativeWin32.ClientBounds(vorne) == g;
    }

    public static async Task<Spielbild> CaptureForCoachAsync(DrawingRectangle region, ScreenService ocr)
    {
        var shot = await CaptureAsync(region, ocr) ?? throw CoachException.GameNotFound();
        if (!ScreenService.IsBlack(shot.Bild)) return shot;
        shot.Dispose();
        throw CoachException.BlackImage();
    }

    public static async Task<Spielbild?> CaptureAsync(DrawingRectangle region, ScreenService ocr)
    {
        var windows = VisibleWindows();
        if (Find(windows) is { } game) return new Spielbild(Capture(game, windows), game.Bounds);

        var center = new System.Drawing.Point(region.Left + region.Width / 2, region.Top + region.Height / 2);
        var front = windows.FirstOrDefault(w => w.Pid != Environment.ProcessId
            && (w.ExStyle & NativeWin32.WS_EX_TRANSPARENT) == 0 && w.Bounds.Contains(center));
        if (front is null || !BigEnough(front.Bounds)) return null;

        var bmp = Capture(front, windows);
        using (var head = bmp.Clone(new DrawingRectangle((int)(bmp.Width * 0.28), 0, (int)(bmp.Width * 0.44), Math.Max(1, (int)(bmp.Height * 0.2))), PixelFormat.Format32bppArgb))
            if (await ocr.RecognizeRoundAsync(head) is not null) return new Spielbild(bmp, front.Bounds);
        bmp.Dispose();
        return null;
    }

    private static bool BigEnough(DrawingRectangle r) => r.Width >= 500 && r.Height >= 300;

    private static Info? Find(List<Info> windows) => windows
        .Where(w => w.Pid != Environment.ProcessId && BigEnough(w.Bounds) && IsGame(ProcessName(w.Pid), NativeWin32.ClassName(w.Handle)))
        .OrderByDescending(w => (long)w.Bounds.Width * w.Bounds.Height)
        .FirstOrDefault();

    private static string ProcessName(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
        catch { return ""; }
    }

    private static List<Info> VisibleWindows()
    {
        var list = new List<Info>();
        NativeWin32.EnumWindows((h, _) =>
        {
            if (NativeWin32.IsWindowVisible(h) && !NativeWin32.IsIconic(h) && !NativeWin32.IsCloaked(h))
            {
                NativeWin32.GetWindowThreadProcessId(h, out uint pid);
                var bounds = NativeWin32.ClientBounds(h);
                if (bounds.Width > 0 && bounds.Height > 0) list.Add(new Info(h, (int)pid, bounds, NativeWin32.GetExStyle(h)));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static DrawingBitmap Capture(Info target, List<Info> windows)
    {
        var bmp = ScreenService.CaptureRegion(target.Bounds);
        bool inFront = NativeWin32.GetForegroundWindow() == target.Handle;
        using var g = Graphics.FromImage(bmp);
        foreach (var w in windows.TakeWhile(w => w.Handle != target.Handle))
        {
            if (!Covers(w, target, inFront)) continue;
            var outer = NativeWin32.OuterBounds(w.Handle);
            outer.Intersect(target.Bounds);
            if (outer.Width <= 0 || outer.Height <= 0) continue;
            outer.Offset(-target.Bounds.Left, -target.Bounds.Top);
            g.FillRectangle(System.Drawing.Brushes.Black, outer);
        }
        return bmp;
    }

    private static bool Covers(Info w, Info target, bool targetInFront)
    {
        if ((w.ExStyle & NativeWin32.WS_EX_TRANSPARENT) != 0) return false;
        if (NativeWin32.IsExcludedFromCapture(w.Handle)) return false;
        bool layeredFullCover = (w.ExStyle & NativeWin32.WS_EX_LAYERED) != 0 && w.Bounds.Contains(target.Bounds);
        return !(targetInFront && layeredFullCover);
    }
}
