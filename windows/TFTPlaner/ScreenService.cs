using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingRectangle = System.Drawing.Rectangle;
using ImageSharpImage = SixLabors.ImageSharp.Image;
using ImageSharpSize = SixLabors.ImageSharp.Size;

namespace TFTPlaner;

public sealed class ScreenService
{
    private readonly ConcurrentDictionary<string, BitmapImage?> _imageCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly OcrEngine? _ocrEngine;

    public ScreenService()
    {
        _ocrEngine = OcrEngine.TryCreateFromLanguage(new Language("en-US"))
                     ?? OcrEngine.TryCreateFromUserProfileLanguages();
    }

    public BitmapImage? LoadWebpImage(string path)
    {
        return _imageCache.GetOrAdd(path, p =>
        {
            try
            {
                if (!File.Exists(p)) return null;
                using var img = ImageSharpImage.Load(p);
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

    public static DrawingBitmap CaptureFullScreen(Screen screen) => CaptureRegion(screen.Bounds);

    public static DrawingBitmap CaptureShopStrip(Screen screen)
    {
        var b = screen.Bounds;
        int h = (int)(b.Height * 0.26);
        int w = (int)(b.Width * 0.84);
        int x = b.Left + (int)(b.Width * 0.08);
        int y = b.Bottom - h;
        return CaptureRegion(new DrawingRectangle(x, y, w, h));
    }

    public async Task<Runde?> RecognizeRoundAsync(DrawingBitmap bmp)
    {
        var lines = await RecognizeLinesAsync(bmp, upscale: 3);
        foreach (var line in lines)
        {
            var r = Runde.Parse(line);
            if (r is not null) return r;
        }
        return null;
    }

    public async Task<HudStand> RecognizeShopAndHudAsync(DrawingBitmap bmp, DataStore store)
    {
        var lines = await RecognizeLinesAsync(bmp, upscale: 1);
        return ShopAbgleich.RecognizeHud(lines, store);
    }

    private async Task<List<string>> RecognizeLinesAsync(DrawingBitmap bmp, int upscale)
    {
        var result = new List<string>();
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
            foreach (var line in ocrResult.Lines)
            {
                if (!string.IsNullOrWhiteSpace(line.Text))
                    result.Add(line.Text);
            }
        }
        catch { }

        return result;
    }

    public static string EncodeJpegBase64(DrawingBitmap bmp, int maxWidth = 1440, int quality = 78)
    {
        using var pngMs = new MemoryStream();
        bmp.Save(pngMs, ImageFormat.Png);
        pngMs.Position = 0;

        using var img = ImageSharpImage.Load(pngMs);
        if (img.Width > maxWidth)
        {
            int targetH = Math.Max(1, (int)Math.Round(img.Height * (maxWidth / (double)img.Width)));
            img.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new ImageSharpSize(maxWidth, targetH),
                Mode = ResizeMode.Stretch,
                Sampler = KnownResamplers.Lanczos3
            }));
        }

        using var jpgMs = new MemoryStream();
        img.Save(jpgMs, new JpegEncoder { Quality = quality });
        return Convert.ToBase64String(jpgMs.ToArray());
    }
}
