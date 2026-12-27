using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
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
    private static readonly SixLabors.ImageSharp.Formats.DecoderOptions WebpOnly = new()
    {
        Configuration = new Configuration(new WebpConfigurationModule()),
        SkipMetadata = true
    };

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

    public static DrawingBitmap CaptureFullScreen(Screen screen) => CaptureRegion(screen.Bounds);

    public static DrawingBitmap CaptureShopStrip(Screen screen)
    {
        var b = screen.Bounds;
        if (GameWindow.FindBounds() is { } game)
        {
            game.Intersect(screen.Bounds);
            if (game.Width >= 500 && game.Height >= 300) b = game;
        }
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
            var r = Runde.Parse(line.Text);
            if (r is not null) return r;
        }
        return null;
    }

    public async Task<HudStand> RecognizeShopAndHudAsync(DrawingBitmap bmp, DataStore store)
    {
        var lines = await RecognizeLinesAsync(bmp, upscale: 1);
        return ShopAbgleich.RecognizeHud(lines, store);
    }

    /// <summary>
    /// Detects the 4x7 TFT board perspective trapezoid using Windows.Media.Ocr HUD anchors (stage bar + shop bar)
    /// and screen aspect ratio.
    /// </summary>
    public async Task<(BoardTrapez Trapez, bool Found, string De, string En)> DetectBoardAsync(DrawingBitmap bmp, DataStore store)
    {
        double? stageBottomY = null;
        double? shopTopY = null;

        if (_ocrEngine is not null)
        {
            try
            {
                using var pngStream = new MemoryStream();
                bmp.Save(pngStream, ImageFormat.Png);
                pngStream.Position = 0;
                using var ras = new InMemoryRandomAccessStream();
                await pngStream.CopyToAsync(ras.AsStreamForWrite());
                ras.Seek(0);
                var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras);
                using var softBmp = await decoder.GetSoftwareBitmapAsync();
                var ocrRes = await _ocrEngine.RecognizeAsync(softBmp);

                double w = Math.Max(1, bmp.Width);
                double h = Math.Max(1, bmp.Height);
                foreach (var line in ocrRes.Lines)
                {
                    if (line.Words.Count == 0) continue;
                    double minY = line.Words.Min(wd => wd.BoundingRect.Top) / h;
                    double maxY = line.Words.Max(wd => wd.BoundingRect.Bottom) / h;
                    double midX = line.Words.Average(wd => (wd.BoundingRect.Left + wd.BoundingRect.Right) * 0.5) / w;
                    var text = line.Text ?? "";

                    if (minY < 0.14 && midX > 0.28 && midX < 0.72 && Runde.Parse(text) is not null)
                        stageBottomY = Math.Max(stageBottomY ?? 0, maxY);

                    if (minY > 0.74 && (Regex.IsMatch(text, @"(?i)lvl|level|stufe|buy xp|refresh|reroll") || store.FindUnit(text) is not null))
                        shopTopY = Math.Min(shopTopY ?? 1.0, minY);
                }
            }
            catch { }
        }

        double aspect = bmp.Width / Math.Max(1.0, (double)bmp.Height);
        double refAspect = 16.0 / 9.0;
        double xScale = aspect > refAspect ? (refAspect / aspect) : 1.0;
        double XNorm(double refX) => 0.5 + (refX - 0.5) * xScale;

        double topAnchor = stageBottomY ?? 0.055;
        double bottomAnchor = shopTopY ?? 0.805;
        double span = Math.Max(0.45, bottomAnchor - topAnchor);
        double yTop = Math.Clamp(topAnchor + span * 0.555, 0.35, 0.62);
        double yBot = Math.Clamp(topAnchor + span * 0.922, 0.58, 0.84);

        var trapez = new BoardTrapez
        {
            TopLeft = new NormPunkt(XNorm(0.258), yTop),
            TopRight = new NormPunkt(XNorm(0.722), yTop),
            BottomLeft = new NormPunkt(XNorm(0.205), yBot),
            BottomRight = new NormPunkt(XNorm(0.775), yBot)
        };

        if (stageBottomY is not null && shopTopY is not null)
            return (trapez, true, "Windows Vision (Runde + Shop erkannt)", "Windows Vision (round + shop detected)");
        if (stageBottomY is not null || shopTopY is not null)
            return (trapez, true, "Windows Vision (HUD-Anker erkannt)", "Windows Vision (HUD anchor detected)");
        return (trapez, false, "kein TFT-HUD gefunden", "no TFT HUD found");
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
                result.Add(new HudZeile(line.Text));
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
