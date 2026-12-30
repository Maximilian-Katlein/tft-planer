using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingRectangle = System.Drawing.Rectangle;

namespace TFTPlaner;

public sealed class ScreenService
{
    private readonly ConcurrentDictionary<string, BitmapImage?> _imageCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly OcrEngine? _ocrEngine;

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
                using var img = Pixelbild.LadeWebp(p);
                if (img is null) return null;
                using var ms = new MemoryStream(img.Png());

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

    private static DrawingBitmap Feldbild(DrawingBitmap bmp, DrawingRectangle feld, double skala)
    {
        const string davor = "Round";
        const int kopien = 2;
        int w = Math.Max(2, (int)(feld.Width * skala)), h = Math.Max(2, (int)(feld.Height * skala)), rand = h / 2, text = h * davor.Length / 2;
        using var gross = new DrawingBitmap(w, h, PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(gross))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(bmp, new DrawingRectangle(0, 0, w, h), feld, GraphicsUnit.Pixel);
        }
        var ziel = new DrawingBitmap(rand * 2 + text + kopien * (w + rand), h + rand * 2, PixelFormat.Format32bppRgb);
        using var z = Graphics.FromImage(ziel);
        z.Clear(gross.GetPixel(1, 1));
        z.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var schrift = new Font("Segoe UI", 44, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        z.DrawString(davor, schrift, System.Drawing.Brushes.White, rand, rand);
        for (int k = 0; k < kopien; k++) z.DrawImage(gross, rand + text + k * (w + rand), rand, w, h);
        return ziel;
    }

    private async Task<string> FeldtextAsync(DrawingBitmap bmp, double refBreite, double refHoehe, double x, double y, double w, double h)
    {
        double fx = bmp.Width / refBreite, fy = bmp.Height / refHoehe;
        var feld = DrawingRectangle.Intersect(new((int)(x * fx), (int)(y * fy), (int)(w * fx), (int)(h * fy)), new(0, 0, bmp.Width, bmp.Height));
        if (feld.Width < 8 || feld.Height < 8) return "";
        using var bild = Feldbild(bmp, feld, 2 / fy);
        return string.Join(" ", (await RecognizeLinesAsync(bild, upscale: 1)).Where(l => !l.NurPosition).Select(l => l.Text));
    }

    public async Task<Lesung<Runde?>> RecognizeRoundAsync(DrawingBitmap bmp)
    {
        if (Math.Abs(bmp.Width / (double)bmp.Height - 6) < 0.6
            && Runde.Parse(await FeldtextAsync(bmp, 360, 60, 82, 12, 56, 32)) is { } genau) return new(genau, [new(82 / 360.0, 12 / 60.0, 56 / 360.0, 32 / 60.0)], true);
        foreach (var line in await RecognizeLinesAsync(bmp, upscale: 3))
            if (Runde.Parse(line.Text) is { } r) return new(r, [NormRect.Full], true);
        return Lesung<Runde?>.Unsicher(null);
    }

    private static readonly NormRect[] ShopStellen =
        [new(116 / 1612.8, 85 / 280.8, 80 / 1612.8, 36 / 280.8), new(791 / 1612.8, 91 / 280.8, 50 / 1612.8, 34 / 280.8), new(0.19, 0.82, 0.66, 0.18)];

    public static GrauBild Grau(DrawingBitmap bmp)
    {
        var data = bmp.LockBits(new DrawingRectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var bytes = new byte[data.Stride * bmp.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            var grau = new byte[bmp.Width * bmp.Height];
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0, q = y * data.Stride; x < bmp.Width; x++, q += 4)
                    grau[y * bmp.Width + x] = (byte)((bytes[q] * 29 + bytes[q + 1] * 150 + bytes[q + 2] * 77) >> 8);
            return new GrauBild(grau, bmp.Width, bmp.Height);
        }
        finally { bmp.UnlockBits(data); }
    }

    public async Task<Lesung<HudStand>> RecognizeShopAndHudAsync(DrawingBitmap bmp, DataStore store, bool mitXp = false)
    {
        var zeilen = await RecognizeLinesAsync(bmp, upscale: 1);
        var hud = ShopAbgleich.RecognizeHud(zeilen, store);
        var level = HudFeld.Level(await FeldtextAsync(bmp, 1612.8, 280.8, 116, 85, 80, 36));
        var gold = HudFeld.Gold(await FeldtextAsync(bmp, 1612.8, 280.8, 791, 91, 50, 34));
        hud = hud with { Level = level ?? hud.Level, Gold = gold ?? hud.Gold };
        hud = hud with { Xp = hud.Level is int stufe ? ShopAbgleich.XpStand(zeilen, stufe) : null };
        if (hud.Gold is null || mitXp && hud.Xp is null && hud.Level is null or < 10) hud = await LiesLeisteAsync(bmp, zeilen, hud);
        hud = hud with { Gold = await LiesMuenzeAsync(bmp, zeilen, hud.Gold) };
        using var names = bmp.Clone(new DrawingRectangle((int)(bmp.Width * 0.19), (int)(bmp.Height * 0.82), (int)(bmp.Width * 0.66), (int)(bmp.Height * 0.18)), PixelFormat.Format32bppArgb);
        var namen = await RecognizeLinesAsync(names, upscale: 2);
        hud = hud.WithShop(namen.Where(l => !l.NurPosition).Select(l => l.Text), store) with { Plaetze = ShopAbgleich.Plaetze(namen.Where(l => l.NurPosition), bmp.Width, bmp.Height, store.ChampionKey) };
        return level is not null && gold is not null ? new(hud, ShopStellen, true) : Lesung<HudStand>.Unsicher(hud);
    }

    private async Task<HudStand> LiesLeisteAsync(DrawingBitmap bmp, IReadOnlyList<HudZeile> zeilen, HudStand hud)
    {
        var feld = ShopAbgleich.LeistenFeld(zeilen);
        var ausschnitt = Ausschnitt(bmp, feld);
        if (ausschnitt.Width < 8 || ausschnitt.Height < 8) return hud;
        using var leiste = bmp.Clone(ausschnitt, PixelFormat.Format32bppArgb);
        var gelesen = ShopAbgleich.ImStreifen(await RecognizeLinesAsync(leiste, upscale: 3), feld);
        var werte = ShopAbgleich.Leiste(gelesen, hud.Level);
        var gold = hud.Gold ?? werte.Gold;
        if (gold is null && ShopAbgleich.GoldFeld(gelesen) is { } neben) gold = await LiesGoldAsync(bmp, neben);
        return hud with { Level = hud.Level ?? werte.Level, Gold = gold, Xp = hud.Xp ?? werte.Xp };
    }

    public string Muenzstand(DrawingBitmap bmp)
    {
        using var teil = bmp.Clone(Ausschnitt(bmp, Muenze.ImStreifen), PixelFormat.Format32bppRgb);
        using var punkte = ToImage(teil);
        return $"{teil.Width}x{teil.Height} {Muenze.Finde(punkte)}";
    }

    private async Task<int?> LiesMuenzeAsync(DrawingBitmap bmp, IReadOnlyList<HudZeile> zeilen, int? gelesen)
    {
        var fest = Muenze.ImStreifen;
        NormRect? neben = ShopAbgleich.XpOrt(zeilen) is { } xp ? new NormRect(xp.X + .305, Math.Max(0, xp.Y - fest.H / 2), fest.W, fest.H) : null;
        foreach (var ort in new[] { fest, neben }.OfType<NormRect>())
        {
            var feld = Ausschnitt(bmp, ort);
            if (feld.Width < 8 || feld.Height < 8) continue;
            using var teil = bmp.Clone(feld, PixelFormat.Format32bppRgb);
            using var punkte = ToImage(teil);
            if (Muenze.Finde(punkte) is not { } fund) continue;
            if (fund.Null) return 0;
            if (Muenze.Passt(gelesen, fund)) return gelesen;
            using var gross = Feldbild(teil, DrawingRectangle.Intersect(new(fund.X - 3, fund.Y - 3, fund.Breite + 6, fund.Hoehe + 6), new(0, 0, teil.Width, teil.Height)), 48.0 / fund.Hoehe);
            var worte = (await RecognizeLinesAsync(gross, upscale: 1)).Where(l => !l.NurPosition).SelectMany(l => l.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return Muenze.Stimme(worte, fund) ?? (fund.Ziffern == 1 && gelesen is int g ? g % 10 : null);
        }
        return gelesen;
    }

    private async Task<int?> LiesGoldAsync(DrawingBitmap bmp, NormRect feld)
    {
        var ausschnitt = Ausschnitt(bmp, feld);
        if (ausschnitt.Width < 4 || ausschnitt.Height < 4) return null;
        using var gross = new DrawingBitmap(ausschnitt.Width * 3 + 80, ausschnitt.Height * 3 + 40, PixelFormat.Format32bppArgb);
        using (var z = System.Drawing.Graphics.FromImage(gross))
        {
            z.Clear(System.Drawing.Color.FromArgb(13, 20, 23));
            z.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            z.DrawImage(bmp, new DrawingRectangle(40, 20, ausschnitt.Width * 3, ausschnitt.Height * 3), ausschnitt, GraphicsUnit.Pixel);
        }
        var zeilen = await RecognizeLinesAsync(gross, upscale: 1);
        return zeilen.Where(l => !l.NurPosition).Select(l => HudFeld.GoldZiffern(l.Text.Trim().Replace(" ", ""))).OfType<string>().Select(t => (int?)int.Parse(t)).FirstOrDefault();
    }

    private static DrawingRectangle Ausschnitt(DrawingBitmap bmp, NormRect feld) =>
        DrawingRectangle.Intersect(new((int)(feld.X * bmp.Width), (int)(feld.Y * bmp.Height), (int)Math.Ceiling(feld.W * bmp.Width), (int)Math.Ceiling(feld.H * bmp.Height)), new(0, 0, bmp.Width, bmp.Height));

    public static DrawingRectangle HpFeld(DrawingRectangle spiel)
    {
        var feld = HpLeser.Ausschnitt(spiel.Width, spiel.Height);
        return new(spiel.Left + (int)(spiel.Width * feld.X), spiel.Top + (int)(spiel.Height * feld.Y), (int)(spiel.Width * feld.W), (int)(spiel.Height * feld.H));
    }

    public Task<List<HudZeile>> HpWoerterAsync(DrawingBitmap feld, int upscale) => RecognizeLinesAsync(feld, upscale, gerade: true);

    public async Task<int?> RecognizeHpAsync(DrawingBitmap feld)
    {
        if (_ocrEngine is null) return null;
        int hoechstens = Math.Max(1, (int)(OcrEngine.MaxImageDimension / (uint)Math.Max(1, feld.Height)));
        foreach (int upscale in new[] { 3, 2, 4 }.Select(n => Math.Min(n, hoechstens)).Distinct())
            if (HpLeser.Lies(await HpWoerterAsync(feld, upscale)) is int hp) return hp;
        return null;
    }

    public async Task<Serie?> RecognizeStreakAsync(DrawingBitmap bmp, Pixelbild bild, NormRect? teil = null)
    {
        if (SerieLeser.Finde(bild, teil) is not { } ort) return null;
        var feld = DrawingRectangle.Intersect(new((int)(ort.Zahl.X * bmp.Width), (int)(ort.Zahl.Y * bmp.Height), (int)Math.Ceiling(ort.Zahl.W * bmp.Width), (int)Math.Ceiling(ort.Zahl.H * bmp.Height)), new(0, 0, bmp.Width, bmp.Height));
        if (feld.Width < 8 || feld.Height < 8) return null;
        foreach (double ziel in new[] { 52.0, 80, 36 })
        {
            using var gross = Feldbild(bmp, feld, ziel / feld.Height);
            var text = string.Join(" ", (await RecognizeLinesAsync(gross, upscale: 1)).Where(l => !l.NurPosition).Select(l => l.Text));
            if (SerieLeser.Serie(ort.Flamme, SerieLeser.Zahl(text)) is { } serie) return serie;
        }
        return null;
    }

    public async Task<List<AugmentKarte>> RecognizeAugmentsAsync(DrawingRectangle spiel, StrategieBasis basis)
    {
        using var bild = CaptureRegion(AugmentFeld(spiel));
        return await RecognizeAugmentsAsync(bild, basis);
    }

    public async Task<List<AugmentKarte>> RecognizeAugmentsAsync(DrawingBitmap feld, StrategieBasis basis) =>
        AugmentLeser.Lies(await RecognizeLinesAsync(feld, upscale: feld.Width < 1300 ? 2 : 1, bloecke: true), basis);

    public static DrawingRectangle AugmentFeld(DrawingRectangle b) => new(
        b.Left + (int)(b.Width * AugmentLeser.Links), b.Top + (int)(b.Height * AugmentLeser.Oben), (int)(b.Width * AugmentLeser.Breite), (int)(b.Height * AugmentLeser.Hoehe));

    public async Task<int?> RecognizePlacementAsync(DrawingBitmap bmp) => PlatzLeser.Platz(await RecognizeLinesAsync(bmp, upscale: 1));

    public static Pixelbild ToImage(DrawingBitmap bmp)
    {
        var data = bmp.LockBits(new DrawingRectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var bytes = new byte[data.Stride * bmp.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return Pixelbild.AusBgrx(bytes, bmp.Width, bmp.Height);
        }
        finally { bmp.UnlockBits(data); }
    }

    public static bool IsBlack(DrawingBitmap bmp)
    {
        int hell = 0, alle = 0;
        for (int y = 0; y < bmp.Height; y += Math.Max(1, bmp.Height / 24))
            for (int x = 0; x < bmp.Width; x += Math.Max(1, bmp.Width / 40))
            {
                alle++;
                if (bmp.GetPixel(x, y) is var c && c.R + c.G + c.B > 36) hell++;
            }
        return hell * 50 < alle;
    }

    public static byte[] EncodeJpeg(Pixelbild img, int maxWidth = 1440, int quality = 78)
    {
        if (img.Width <= maxWidth) return img.Jpeg(quality);
        using var small = img.Skaliert(maxWidth, Math.Max(1, (int)Math.Round(img.Height * (maxWidth / (double)img.Width))), Abtastung.Lanczos);
        return small.Jpeg(quality);
    }

    public static DrawingBitmap? Tafel(DrawingBitmap bmp, NormRect inhalt)
    {
        var feld = TafelFeld(bmp.Width, bmp.Height, inhalt);
        return feld.Width > 20 && feld.Height > 60 ? bmp.Clone(feld, PixelFormat.Format32bppRgb) : null;
    }

    private static DrawingRectangle TafelFeld(int breite, int hoehe, NormRect inhalt)
    {
        var z = TraitLeser.Zone.Within(inhalt);
        return DrawingRectangle.Intersect(new((int)(z.X * breite), (int)(z.Y * hoehe), (int)Math.Ceiling(z.W * breite), (int)Math.Ceiling(z.H * hoehe)), new(0, 0, breite, hoehe));
    }

    public async Task<List<Textzeile>> RecognizeTraitsAsync(DrawingBitmap tafel, int breite, int hoehe, NormRect inhalt)
    {
        var aus = new List<Textzeile>();
        var feld = TafelFeld(breite, hoehe, inhalt);
        double k = inhalt.W * breite / 1920;
        if (_ocrEngine is null || k <= 0.3) return aus;
        int upscale = Math.Clamp((int)Math.Round(3 / k), 1, Math.Max(1, (int)(OcrEngine.MaxImageDimension / (uint)Math.Max(1, tafel.Height))));
        try
        {
            foreach (var line in (await OcrAsync(tafel, upscale)).Lines)
            {
                var woerter = line.Words.ToList();
                double Ref(double x) => (feld.X + x / upscale - inhalt.X * breite) / k;
                var rechts = woerter.Where(w => Ref(w.BoundingRect.X + w.BoundingRect.Width / 2) > 104).ToList();
                if (rechts.Count > 0) woerter = rechts;
                if (woerter.Count == 0) continue;
                double mitte = woerter.Average(w => w.BoundingRect.Y + w.BoundingRect.Height / 2);
                aus.Add(new Textzeile(string.Join(" ", woerter.Select(w => w.Text)), Ref(woerter.Min(w => w.BoundingRect.X)), (feld.Y + mitte / upscale - inhalt.Y * hoehe) / k));
            }
        }
        catch { }
        return aus;
    }

    private async Task<OcrResult> OcrAsync(DrawingBitmap bmp, int upscale)
    {
        using var scaled = new DrawingBitmap(bmp.Width * upscale, bmp.Height * upscale, PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(bmp, 0, 0, scaled.Width, scaled.Height);
        }
        var data = scaled.LockBits(new DrawingRectangle(0, 0, scaled.Width, scaled.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var pixels = new byte[data.Stride * scaled.Height];
        try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
        finally { scaled.UnlockBits(data); }
        using var softwareBitmap = Windows.Graphics.Imaging.SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, scaled.Width, scaled.Height, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore);
        return await _ocrEngine!.RecognizeAsync(softwareBitmap);
    }

    private async Task<List<HudZeile>> RecognizeLinesAsync(DrawingBitmap bmp, int upscale, bool bloecke = false, bool gerade = false)
    {
        var result = new List<HudZeile>();
        if (_ocrEngine is null) return result;

        try
        {
            var ocrResult = await OcrAsync(bmp, upscale);
            double w = Math.Max(1, bmp.Width * upscale), h = Math.Max(1, bmp.Height * upscale);
            var (sin, cos) = Math.SinCos((gerade ? ocrResult.TextAngle ?? 0 : 0) * Math.PI / 180);
            foreach (var line in ocrResult.Lines)
            {
                if (string.IsNullOrWhiteSpace(line.Text)) continue;
                if (bloecke)
                {
                    result.AddRange(AugmentLeser.Bloecke(line.Words.Select(x => new Wort(x.Text, x.BoundingRect.X, x.BoundingRect.Y, x.BoundingRect.Width, x.BoundingRect.Height)).ToList(), w, h));
                    continue;
                }
                result.Add(new HudZeile(line.Text, Hoehe: line.Words.Max(x => x.BoundingRect.Height) / h));
                foreach (var word in line.Words)
                {
                    var r = word.BoundingRect;
                    double x = r.X + r.Width / 2 - w / 2, y = r.Y + r.Height / 2 - h / 2;
                    result.Add(new HudZeile(word.Text, (x * cos - y * sin) / w + 0.5, (x * sin + y * cos) / h + 0.5, NurPosition: true, Hoehe: r.Height / h, Breite: r.Width / w));
                }
            }
        }
        catch { }

        return result;
    }
}
