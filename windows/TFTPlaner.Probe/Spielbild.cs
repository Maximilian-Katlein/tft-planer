using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace TFTPlaner.Probe;

public sealed record Szene(string Runde, Comp Comp, int Phase, Dictionary<int, string> Bank, string[] Shop, int Level, int Gold, int? Ende = null, string Schrift = "Cambria", Dictionary<string, string[]>? Items = null, string[]? Lager = null, bool Kampf = false, string[]? Augments = null, int Serie = 4, string? Xp = null, int Hp = 74, string[]? Ohne = null, (string Name, int Sterne, string[] Items)? Tafel = null)
{
    public string? XpText => Xp ?? (Level >= 2 && Level < Engine.XpBedarf.Length ? $"{Math.Min(8, Engine.XpBedarf[Level] - 2)}/{Engine.XpBedarf[Level]}" : null);
}

public static class Zeichner
{
    private static Bitmap? Portraet(DataStore store, string bild)
    {
        var pfad = store.ImagePath(bild);
        using var img = Pixelbild.LadeWebp(pfad);
        if (img is null) return null;
        using var ms = new MemoryStream(img.Png());
        using var bmp = new Bitmap(ms);
        return new Bitmap(bmp);
    }

    private static readonly string[] Mitspieler = ["Nordlicht", "Kupfer", "Wolke", "Ahorn", "Basalt", "Fjord", "Quarz"];
    private static readonly int[] FremdeHp = [92, 81, 66, 58, 42, 9, 0];

    private static void Spielerliste(Graphics g, int hp, string schriftart)
    {
        using var kasten = new SolidBrush(Color.FromArgb(18, 20, 30));
        using var schild = new SolidBrush(Color.FromArgb(215, 72, 62, 66));
        using var rand = new Pen(Color.FromArgb(140, 118, 70), 2);
        using var zahl = new SolidBrush(Color.FromArgb(236, 230, 214));
        using var bild = new SolidBrush(Color.FromArgb(150, 176, 204));
        using var mitte = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var rechts = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        using var gross = new Font(schriftart, 24, FontStyle.Bold, GraphicsUnit.Pixel);
        using var klein = new Font(schriftart, 14, FontStyle.Bold, GraphicsUnit.Pixel);
        using var name = new Font("Segoe UI", 16, FontStyle.Bold, GraphicsUnit.Pixel);

        void Kreis(float x, float y, float r, Brush fuellung)
        {
            g.FillEllipse(fuellung, x - r, y - r, r * 2, r * 2);
            g.DrawEllipse(rand, x - r, y - r, r * 2, r * 2);
        }

        int eigene = FremdeHp.Count(h => h > hp);
        for (int i = 0, fremd = 0; i <= FremdeHp.Length; i++)
        {
            float y = (184 + 75.6f * i) * 1.08f, x = 1880, r = 27;
            if (i == eigene)
            {
                (x, r) = (1868, 34);
                g.FillRectangle(kasten, 1778, y - 19, 66, 38);
                g.DrawRectangle(rand, 1778, y - 19, 66, 38);
                g.DrawString($"{hp}", gross, zahl, 1801, y, mitte);
            }
            else
            {
                g.FillRectangle(schild, 1700, y - 15, 126, 30);
                g.DrawString(Mitspieler[fremd], name, Brushes.White, 1812, y, rechts);
                g.FillRectangle(kasten, 1824, y - 11, 34, 22);
                g.DrawRectangle(rand, 1824, y - 11, 34, 22);
                g.DrawString($"{FremdeHp[fremd++]}", klein, zahl, 1839, y, mitte);
            }
            Kreis(x, y, r, bild);
            Kreis(x + r - 5, y + r - 4, 11, kasten);
            g.DrawString($"{9 - i % 3}", klein, zahl, x + r - 5, y + r - 4, mitte);
        }
    }

    private static Bitmap Tafel(DataStore store, string name, int sterne, string[] items)
    {
        var bilder = items.Select(i => SkiaSharp.SKBitmap.Decode(store.ImagePath(i)).Resize(new SkiaSharp.SKImageInfo(132, 132), new SkiaSharp.SKSamplingOptions(SkiaSharp.SKCubicResampler.Mitchell))).ToList();
        using var ganz = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(1920, 1080));
        using (var c = new SkiaSharp.SKCanvas(ganz)) TFTPlaner.Tests.Tafelbild.Male(c, name, sterne, bilder, SkiaSharp.SKTypeface.FromFamilyName("Trebuchet MS"), ohneMana: name.Length % 2 == 1);
        foreach (var b in bilder) b.Dispose();
        using var daten = ganz.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        using var strom = new MemoryStream(daten.ToArray());
        using var voll = new Bitmap(strom);
        return voll.Clone(new Rectangle(1680, 0, 240, 1080), voll.PixelFormat);
    }

    public static Bitmap Zeichne(DataStore store, Szene s, int breite, int hoehe)
    {
        var bmp = new Bitmap(breite, hoehe);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(breite / 1920f, hoehe / 1080f);
        using (var grund = new LinearGradientBrush(new Rectangle(0, 0, 1920, 1080), Color.FromArgb(52, 66, 104), Color.FromArgb(30, 33, 62), 90f)) g.FillRectangle(grund, 0, 0, 1920, 1080);

        void Text(string t, float x, float y, float px, Color farbe, bool mitte = false, string schriftart = "Segoe UI", FontStyle stil = FontStyle.Bold)
        {
            using var schrift = new Font(schriftart, px, stil, GraphicsUnit.Pixel);
            using var pinsel = new SolidBrush(farbe);
            using var format = new StringFormat { Alignment = mitte ? StringAlignment.Center : StringAlignment.Near, LineAlignment = StringAlignment.Center };
            g.DrawString(t, schrift, pinsel, x, y, format);
        }

        if (s.Ende is int platz)
        {
            Text($"{PartienView.PlatzText(platz, AppLanguage.En).ToUpperInvariant()} PLACE", 960, 420, 96, Color.White, true);
            Text(s.Comp.For(AppLanguage.En).Name, 960, 540, 40, Color.Gainsboro, true);
            return bmp;
        }

        var trapez = BoardTrapez.Standard();
        var feld = new System.Windows.Size(1920, 1080);
        using (var insel = new SolidBrush(Color.FromArgb(74, 92, 132)))
        using (var hex = new SolidBrush(Color.FromArgb(92, 112, 154)))
        using (var linie = new Pen(Color.FromArgb(120, 142, 186), 2))
        {
            var ecken = new[] { (-0.12, -0.12), (1.12, -0.12), (1.14, 1.5), (-0.14, 1.5) }.Select(p => trapez.Project(p.Item1, p.Item2, feld)).Select(p => new PointF((float)p.X, (float)p.Y)).ToArray();
            g.FillPolygon(insel, ecken);
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 7; c++)
                {
                    var p = trapez.HexPolygon(r, c, feld, 0.94).Select(q => new PointF((float)q.X, (float)q.Y)).ToArray();
                    g.FillPolygon(hex, p);
                    g.DrawPolygon(linie, p);
                }
        }

        void Figur(string bild, float x, float y, float r)
        {
            using var schatten = new SolidBrush(Color.FromArgb(70, 0, 0, 0));
            g.FillEllipse(schatten, x - r, y + r * 0.55f, r * 2, r * 0.7f);
            using var pfad = new GraphicsPath();
            pfad.AddEllipse(x - r, y - r, r * 2, r * 2);
            var alt = g.Save();
            g.SetClip(pfad);
            using (var p = Portraet(store, bild)) if (p is not null) g.DrawImage(p, x - r, y - r, r * 2, r * 2);
            g.Restore(alt);
            using var rand = new Pen(Color.FromArgb(230, 232, 240), 3);
            g.DrawEllipse(rand, x - r, y - r, r * 2, r * 2);
        }

        void Leiste(string bild, float x, float y, float r)
        {
            using var balken = new SolidBrush(Color.FromArgb(46, 204, 64));
            g.FillRectangle(balken, x - 38, y - r - 20, 76, 9);
            var items = s.Items?.GetValueOrDefault(bild) ?? [];
            for (int i = 0; i < items.Length; i++)
                using (var p = Portraet(store, items[i])) if (p is not null) g.DrawImage(p, MathF.Round(x - 47) + i * 25.8f, MathF.Round(y - r - 9), 25, 25);
        }

        var figuren = new List<(string Bild, float X, float Y, float R)>();
        foreach (var h in s.Comp.CurrentLayout(s.Phase).Where(h => s.Ohne?.Contains(h.Bild) != true))
        {
            var p = trapez.HexCenter(h.Row, h.Col, feld);
            figuren.Add((h.Bild, (float)p.X, (float)p.Y - 14, 34));
        }
        foreach (var (slot, bild) in s.Bank)
        {
            var p = TFTPlaner.Bank.Punkt(slot);
            figuren.Add((bild, (float)p.X * 1920, (float)p.Y * 1080, 38));
        }
        foreach (var f in figuren) Figur(f.Bild, f.X, f.Y, f.R);
        foreach (var f in figuren) Leiste(f.Bild, f.X, f.Y, f.R);

        if (s.Kampf)
        {
            using var rot = new SolidBrush(Color.FromArgb(214, 48, 40));
            string[] gegner = ["qiyana", "gragas", "evelynn"];
            for (int i = 0; i < gegner.Length; i++)
            {
                float x = 780 + i * 190, y = 300;
                Figur(gegner[i], x, y, 34);
                g.FillRectangle(rot, x - 32, y - 56, 64, 7);
            }
        }

        Spielerliste(g, s.Hp, s.Schrift);

        if (s.Augments is { } augments)
        {
            using var decke = new SolidBrush(Color.FromArgb(150, 10, 12, 24));
            using var karte = new SolidBrush(Color.FromArgb(41, 48, 82));
            using var gold = new SolidBrush(Color.FromArgb(196, 160, 88));
            using var mitte = new StringFormat { Alignment = StringAlignment.Center };
            using var klein = new Font("Segoe UI", 19, FontStyle.Regular, GraphicsUnit.Pixel);
            g.FillRectangle(decke, 0, 0, 1920, 1080);
            for (int i = 0; i < augments.Length; i++)
            {
                float x = 520 + i * 440;
                g.FillRectangle(karte, x - 190, 250, 380, 540);
                g.FillEllipse(gold, x - 65, 290, 130, 130);
                Text(augments[i], x, 470, 27, Color.White, true);
                g.DrawString("Gain gold now. Your team gains 15 Attack Damage and Ability Power for the rest of the game.", klein, Brushes.Silver, new RectangleF(x - 165, 520, 330, 160), mitte);
            }
        }

        if (s.Lager is { } lager)
        {
            using var grund = new SolidBrush(Color.FromArgb(20, 22, 30));
            g.FillRectangle(grund, 5, 250, 56, 560);
            for (int i = 0; i < lager.Length; i++)
                using (var p = Portraet(store, lager[i])) if (p is not null) g.DrawImage(p, 12, 263 + i * 54, 41, 41);
        }

        using (var leiste = new SolidBrush(Color.FromArgb(18, 32, 34)))
        {
            g.FillPolygon(leiste, new PointF[] { new(706, 0), new(1214, 0), new(1190, 47), new(728, 47) });
            g.FillRectangle(leiste, 270, 868, 1380, 212);
        }
        var creme = Color.FromArgb(226, 216, 184);
        using (var symbol = new SolidBrush(creme))
        {
            g.FillEllipse(symbol, 747, 16, 8, 8);
            g.FillRectangle(symbol, 746, 25, 10, 9);
            g.FillRectangle(symbol, 741, 34, 19, 4);
        }
        using (var muenze = new SolidBrush(Color.FromArgb(204, 174, 116)))
        using (var kerbe = new SolidBrush(Color.FromArgb(18, 32, 34)))
        {
            g.FillEllipse(muenze, 927, 900, 16, 16);
            g.FillEllipse(kerbe, 930, 908, 8, 4);
        }
        string[] farben = ["#7E1022", "#F2B21E", "#2A3A3C", "#8FA9AE", "#2A3A3C", "#2A3A3C", "#8FA9AE"];
        for (int i = 0; i < farben.Length; i++)
            using (var stift = new Pen(ColorTranslator.FromHtml(farben[i]), 5))
            {
                g.DrawLine(stift, 839 + i * 37, 20, 855 + i * 37, 36);
                g.DrawLine(stift, 855 + i * 37, 20, 839 + i * 37, 36);
            }
        Text(s.Runde, 766, 28, 22, creme, schriftart: s.Schrift);
        Text("27", 1134, 28, 22, creme, schriftart: s.Schrift);
        Text($"Lvl. {s.Level}", 274, 903, 24, creme, schriftart: s.Schrift);
        if (s.XpText is { } xp) Text(xp, 420, 903, 20, Color.FromArgb(214, 224, 224), true, s.Schrift, FontStyle.Regular);
        Text($"{s.Gold}", 947, 908, 25, creme, schriftart: s.Schrift);
        using (var schild = new SolidBrush(Color.FromArgb(30, 26, 30)))
            g.FillPolygon(schild, new PointF[] { new(1100, 874), new(1164, 874), new(1181, 891), new(1164, 908), new(1100, 908) });
        using (var kreis = new SolidBrush(Color.FromArgb(10, 16, 20))) g.FillEllipse(kreis, 1098, 874, 34, 34);
        using (var glut = new SolidBrush(s.Serie == 0 ? Color.FromArgb(205, 205, 205) : s.Serie > 0 ? Color.FromArgb(236, 104, 72) : Color.FromArgb(84, 150, 205)))
            g.FillPolygon(glut, new PointF[] { new(1116, 880), new(1123, 890), new(1122, 898), new(1115, 902), new(1108, 898), new(1107, 890), new(1111, 886), new(1113, 889) });
        Text($"{Math.Abs(s.Serie)}", 1149, 891, 22, creme, true, s.Schrift);
        for (int i = 0; i < s.Shop.Length; i++)
        {
            float x = 480 + i * 205;
            using (var karte = new SolidBrush(Color.FromArgb(44, 56, 88))) g.FillRectangle(karte, x, 925, 192, 143);
            if (store.FindUnit(s.Shop[i]) is { } u)
                using (var p = Portraet(store, u.Bild)) if (p is not null) g.DrawImage(p, x + 51, 932, 90, 90);
            using (var fuss = new SolidBrush(Color.FromArgb(18, 24, 42))) g.FillRectangle(fuss, x, 1031, 192, 37);
            Text(s.Shop[i], x + 8, 1050, 23, Color.White);
        }
        if (s.Tafel is { } tafel)
        {
            using var oben = Tafel(store, tafel.Name, tafel.Sterne, tafel.Items);
            g.DrawImage(oben, 1680, 0, 240, 1080);
        }
        return bmp;
    }
}
