using SkiaSharp;

namespace TFTPlaner.Tests;

public static class Tafelbild
{
    public static readonly TafelLage Lage = new(1696, 520, 208);

    public static void Male(SKCanvas c, string name, int sterne, IReadOnlyList<SKBitmap> items, SKTypeface? schrift = null, string[]? traits = null, bool ohneMana = false)
    {
        using var voll = new SKPaint { Color = new SKColor(19, 29, 28) };
        c.DrawRect(1680, 185, 240, 560, voll);
        voll.Color = new SKColor(60, 40, 90);
        c.DrawRect(1680, 206, 240, 142, voll);
        using var font = new SKFont(schrift ?? SKTypeface.Default, 19) { Edging = SKFontEdging.Antialias };
        using var text = new SKPaint { Color = SKColors.White, IsAntialias = true };
        foreach (var (t, i) in (traits ?? ["Encore", "Hitmaker"]).Select((t, i) => (t, i))) c.DrawText(t, 1725, 290 + i * 38, SKTextAlign.Left, font, text);
        int tiefer = ohneMana ? 24 : 0;
        voll.Color = new SKColor(25, 30, 70);
        c.DrawRect(1680, 348 + tiefer, 240, 28, voll);
        c.DrawText(name, 1687, 369 + tiefer, SKTextAlign.Left, font, text);
        c.DrawText("3", 1900, 369 + tiefer, SKTextAlign.Left, font, text);
        voll.Color = new SKColor(60, 60, 60);
        c.DrawRect(1696, 519, 208, 2, voll);
        voll.Color = new SKColor(12, 18, 18);
        for (int i = 0; i < 3; i++) c.DrawRect(1697 + 72 * i, 540, 62, 62, voll);
        for (int i = 0; i < items.Count; i++) c.DrawBitmap(items[i], new SKRect(6, 6, 126, 126), new SKRect(1697 + 72 * i, 539.5f, 1759 + 72 * i, 601.5f), new SKSamplingOptions(SKCubicResampler.Mitchell));
        voll.Color = sterne switch { 1 => new SKColor(152, 82, 30), 2 => new SKColor(185, 204, 215), _ => new SKColor(240, 190, 50) };
        for (int i = 0; i < sterne; i++) c.DrawRect(1800 - sterne * 7 + i * 14 + 1, 189, 11, 11, voll);
    }
}
