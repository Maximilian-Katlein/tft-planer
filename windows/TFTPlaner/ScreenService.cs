using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingRectangle = System.Drawing.Rectangle;
using ImageSharpImage = SixLabors.ImageSharp.Image;

namespace TFTPlaner;

public sealed class ScreenService
{
    private readonly ConcurrentDictionary<string, BitmapImage?> _imageCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly OcrEngine? _ocrEngine;
    private static readonly SixLabors.ImageSharp.Formats.DecoderOptions WebpOnly = new()
    {
        Configuration = new Configuration(new WebpConfigurationModule()),
        SkipMetadata = true
    };

    public bool OcrReady => _ocrEngine is not null;

    public ScreenService()
    {
        _ocrEngine = OcrEngine.TryCreateFromLanguage(new Language("en-US"))
                     ?? OcrEngine.TryCreateFromUserProfileLanguages();
    }

    public void ClearImageCache() => _imageCache.Clear();

    public BitmapImage? LoadWebpImage(string path)
    {
        return _imageCache.GetOrAdd(path, p =>
        {
            try
            {
                if (!File.Exists(p)) return null;
                using var img = ImageSharpImage.Load(WebpOnly, p);
                using var ms = new MemoryStream();
                img.Save(ms, new PngEncoder());
                ms.Position = 0;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        });
    }

    public static Screen ActiveScreen(DrawingRectangle region)
    {
        var center = new System.Drawing.Point(region.Left + region.Width / 2, region.Top + region.Height / 2);
        return Screen.AllScreens.FirstOrDefault(s => s.Bounds.Contains(center))
               ?? Screen.PrimaryScreen
               ?? Screen.AllScreens[0];
    }

    public static DrawingBitmap CaptureRegion(DrawingRectangle rect)
    {
        int w = Math.Max(1, rect.Width);
        int h = Math.Max(1, rect.Height);
        var bmp = new DrawingBitmap(w, h, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
        return bmp;
    }

    public static DrawingBitmap CaptureShopStrip(DrawingRectangle b)
    {
        int h = (int)(b.Height * 0.26);
        int w = (int)(b.Width * 0.84);
        int x = b.Left + (int)(b.Width * 0.08);
        int y = b.Bottom - h;
        return CaptureRegion(new DrawingRectangle(x, y, w, h));
    }

    public static DrawingBitmap Feldbild(DrawingBitmap bmp, DrawingRectangle feld, double skala, int kopien, int art = 1, string davor = "")
    {
        feld.Intersect(new DrawingRectangle(0, 0, bmp.Width, bmp.Height));
        if (feld.Width < 2 || feld.Height < 2) return new DrawingBitmap(1, 1);
        int w = (int)(feld.Width * skala), h = (int)(feld.Height * skala), rand = h / 2;
        using var gross = new DrawingBitmap(w, h, PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(gross))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(bmp, new DrawingRectangle(0, 0, w, h), feld, GraphicsUnit.Pixel);
        }
        var data = gross.LockBits(new DrawingRectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
        var px = new byte[data.Stride * h];
        Marshal.Copy(data.Scan0, px, 0, px.Length);
        for (int i = 0; i + 3 < px.Length; i += 4)
        {
            if (art == 0) continue;
            byte grau = (byte)(255 - Math.Clamp((Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])) - 70) * 255 / 90, 0, 255));
            if (art == 2) grau = (byte)(255 - grau);
            px[i] = px[i + 1] = px[i + 2] = grau;
        }
        Marshal.Copy(px, 0, data.Scan0, px.Length);
        gross.UnlockBits(data);
        int text = davor.Length == 0 ? 0 : h * davor.Length / 2;
        var grund = art == 1 ? System.Drawing.Color.White : art == 2 ? System.Drawing.Color.Black : gross.GetPixel(1, 1);
        var ziel = new DrawingBitmap(rand * 2 + text + kopien * (w + rand), h + rand * 2, PixelFormat.Format32bppArgb);
        using var z = Graphics.FromImage(ziel);
        z.Clear(grund);
        if (text > 0)
        {
            using var schrift = new Font("Segoe UI", (float)(22 * skala), System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            z.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            z.DrawString(davor, schrift, art == 1 ? System.Drawing.Brushes.Black : System.Drawing.Brushes.White, rand, rand);
        }
        for (int k = 0; k < kopien; k++) z.DrawImage(gross, rand + text + k * (w + rand), rand, w, h);
        return ziel;
    }

    public async Task<string> FeldtextAsync(DrawingBitmap bmp, DrawingRectangle feld, double skala, int kopien, int art = 1, string davor = "")
    {
        using var bild = Feldbild(bmp, feld, skala, kopien, art, davor);
        return string.Join(" ", (await RecognizeLinesAsync(bild, upscale: 1)).Where(l => !l.NurPosition).Select(l => l.Text));
    }

    public async Task<Runde?> RecognizeRoundAsync(DrawingBitmap bmp)
    {
        var lines = await RecognizeLinesAsync(bmp, upscale: 3);
        foreach (var line in lines)
        {
            var r = Runde.Parse(line.Text);
            if (r is not null) return r;
        }
        return null;
    }

    public async Task<HudStand> RecognizeShopAndHudAsync(DrawingBitmap bmp, DataStore store)
    {
        var lines = await RecognizeLinesAsync(bmp, upscale: 1);
        var hud = ShopAbgleich.RecognizeHud(lines, store);
        using var names = bmp.Clone(new DrawingRectangle((int)(bmp.Width * 0.19), (int)(bmp.Height * 0.82), (int)(bmp.Width * 0.66), (int)(bmp.Height * 0.18)), PixelFormat.Format32bppArgb);
        return hud.WithShop((await RecognizeLinesAsync(names, upscale: 2)).Where(l => !l.NurPosition).Select(l => l.Text), store);
    }

    public async Task<int?> RecognizePlacementAsync(DrawingBitmap bmp) => PlatzLeser.Platz(await RecognizeLinesAsync(bmp, upscale: 1));

    public static Image<Rgba32> ToImage(DrawingBitmap bmp)
    {
        var data = bmp.LockBits(new DrawingRectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var bytes = new byte[data.Stride * bmp.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            for (int i = 3; i < bytes.Length; i += 4) bytes[i] = 255;
            using var bgra = ImageSharpImage.LoadPixelData<Bgra32>(bytes, bmp.Width, bmp.Height);
            return bgra.CloneAs<Rgba32>();
        }
        finally { bmp.UnlockBits(data); }
    }

    public static bool IsBlack(DrawingBitmap bmp)
    {
        for (int y = 0; y < bmp.Height; y += Math.Max(1, bmp.Height / 12))
            for (int x = 0; x < bmp.Width; x += Math.Max(1, bmp.Width / 40))
                if (bmp.GetPixel(x, y) is var c && c.R + c.G + c.B > 0) return false;
        return true;
    }

    public static byte[] EncodeJpeg(Image<Rgba32> img, int maxWidth = 1440, int quality = 78)
    {
        using var ms = new MemoryStream();
        if (img.Width <= maxWidth) img.Save(ms, new JpegEncoder { Quality = quality });
        else
        {
            using var small = img.Clone(x => x.Resize(maxWidth, Math.Max(1, (int)Math.Round(img.Height * (maxWidth / (double)img.Width))), KnownResamplers.Lanczos3));
            small.Save(ms, new JpegEncoder { Quality = quality });
        }
        return ms.ToArray();
    }

    private async Task<List<HudZeile>> RecognizeLinesAsync(DrawingBitmap bmp, int upscale)
    {
        var result = new List<HudZeile>();
        if (_ocrEngine is null) return result;

        try
        {
            using var pngStream = new MemoryStream();
            if (upscale > 1)
            {
                using var scaled = new DrawingBitmap(bmp.Width * upscale, bmp.Height * upscale, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, 0, 0, scaled.Width, scaled.Height);
                }
                scaled.Save(pngStream, ImageFormat.Png);
            }
            else
            {
                bmp.Save(pngStream, ImageFormat.Png);
            }

            pngStream.Position = 0;
            using var ras = new InMemoryRandomAccessStream();
            await pngStream.CopyToAsync(ras.AsStreamForWrite());
            ras.Seek(0);

            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras);
            using var softwareBitmap = await decoder.GetSoftwareBitmapAsync();
            var ocrResult = await _ocrEngine.RecognizeAsync(softwareBitmap);
            double w = Math.Max(1, bmp.Width * upscale), h = Math.Max(1, bmp.Height * upscale);
            foreach (var line in ocrResult.Lines)
            {
                if (string.IsNullOrWhiteSpace(line.Text)) continue;
                result.Add(new HudZeile(line.Text, Hoehe: line.Words.Max(x => x.BoundingRect.Height) / h));
                foreach (var word in line.Words)
                {
                    var r = word.BoundingRect;
                    result.Add(new HudZeile(word.Text, (r.X + r.Width / 2) / w, (r.Y + r.Height / 2) / h, NurPosition: true));
                }
            }
        }
        catch { }

        return result;
    }
}
