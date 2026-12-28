using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace TFTPlaner;

public static class Kachel
{
    public static readonly Brush Tinte = Fest(23, 32, 43);
    public static readonly Brush Leise = Fest(90, 102, 118);
    public static readonly Brush Blau = Fest(28, 94, 209);
    public static readonly Brush Gewaehlt = Fest(222, 235, 255);
    public static readonly Brush Schwebe = Fest(232, 236, 242);
    public static readonly Brush Flaeche = Fest(241, 243, 246);

    public static Brush Fest(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public static Brush Bild(AppState state, string bild) =>
        state.ScreenService.LoadWebpImage(state.Store.ImagePath(bild)) is { } src ? new ImageBrush(src) { Stretch = Stretch.UniformToFill } : Brushes.LightGray;

    public static Border Portraet(AppState state, UnitInfo u, double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size < 28 ? 4 : 7),
        BorderBrush = new SolidColorBrush(DataStore.CostColor(u.Kosten)), BorderThickness = new Thickness(size < 28 ? 1.8 : 2.4),
        Background = Bild(state, u.Bild), ToolTip = u.Name
    };

    public static Border Item(AppState state, ItemInfo it, double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size < 28 ? 4 : 7), Margin = new Thickness(0, 0, size < 28 ? 3 : 5, 0),
        Background = Bild(state, it.Bild), ToolTip = it.Name
    };

    public static StackPanel Kit(AppState state, UnitInfo u, IEnumerable<ItemInfo> items, double size, double abstand, ItemStatus[]? status = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, abstand, 3) };
        var p = Portraet(state, u, size);
        p.Margin = new Thickness(0, 0, size < 28 ? 4 : 7, 0);
        row.Children.Add(p);
        int n = 0;
        foreach (var it in items)
        {
            var bild = Item(state, it, size < 28 ? size - 2 : size);
            row.Children.Add(status is null || n >= status.Length ? bild : MitStatus(bild, status[n]));
            n++;
        }
        return row;
    }

    public static readonly Brush Bauen = Fest(242, 107, 0);
    public static readonly Brush Haken = Fest(20, 140, 69);

    private static UIElement MitStatus(Border bild, ItemStatus s)
    {
        if (!s.Erledigt && !s.Jetzt) bild.Opacity = 0.38;
        if (s.Jetzt) { bild.BorderBrush = Bauen; bild.BorderThickness = new Thickness(2.2); }
        if (!s.Erledigt) return bild;
        double g = bild.Width * 0.5;
        var kreis = new Grid { Width = g, Height = g, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, bild.Margin.Right - 2, -2) };
        kreis.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Haken });
        kreis.Children.Add(new System.Windows.Shapes.Path { Data = HakenForm, Stroke = Brushes.White, StrokeThickness = 1.6, Stretch = Stretch.Uniform, Margin = new Thickness(g * 0.24) });
        var feld = new Grid();
        feld.Children.Add(bild);
        feld.Children.Add(kreis);
        return feld;
    }

    private static readonly Geometry HakenForm = Geometry.Parse("M0,4 L3,7 L8,1");

    public static IEnumerable<UIElement> Bauzeile(AppState state, ItemRat rat, AppLanguage lang, double f, OverlayStil stil)
    {
        var buch = state.Store.Items;
        Border Bildchen(string bild, double g) => new()
        {
            Width = g * f, Height = g * f, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 4 * f, 0), Background = Bild(state, bild), ToolTip = buch.Name(bild)
        };
        TextBlock Wort(string text, Brush farbe)
        {
            var t = Text(text, 11.5 * f, FontWeights.Bold, farbe);
            t.Margin = new Thickness(0, 0, 4 * f, 0);
            return t;
        }
        StackPanel Reihe(params UIElement[] teile)
        {
            var r = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 4) };
            foreach (var t in teile) r.Children.Add(t);
            return r;
        }
        UIElement[] Ziel(ItemSchritt s) => [Bildchen(s.Item.Bild, 22), Wort("→", stil.Zweit), Portraet(state, s.Unit, 22 * f)];

        if (rat.Schritte.Count > 0)
            return rat.Schritte.Take(3).Select(s => s.Status is { Zustand: ItemZustand.Bauen, Teile: { Count: 2 } t }
                ? Reihe([Wort(Lang.T("Bauen", "Build", lang), stil.Schrift(stil.Orange)), Bildchen(t[0], 18), Wort("+", stil.Text), Bildchen(t[1], 18), Wort("=", stil.Text), .. Ziel(s)])
                : Reihe([Wort(Lang.T("Anlegen", "Equip", lang), stil.Schrift(stil.Orange)), .. Ziel(s)]));
        if (rat.Naechstes is not { } n) return [Reihe(Wort(Lang.T("Alle Items dieser Phase sitzen.", "All items for this phase are done.", lang), stil.Schrift(stil.Gruen)))];
        var fehlt = Wort(Lang.T("fehlt", "needs", lang), stil.Text);
        fehlt.Margin = new Thickness(10 * f, 0, 4 * f, 0);
        return [Reihe([Wort(Lang.T("Als Nächstes", "Next", lang), stil.Text), .. Ziel(n), fehlt, .. (n.Status.Teile ?? []).Select(t => Bildchen(t, 18))])];
    }

    public static TextBlock Text(string text, double size, FontWeight? weight = null, Brush? farbe = null) => new()
    {
        Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, Foreground = farbe ?? Tinte, VerticalAlignment = VerticalAlignment.Center
    };

    public static Button Knopf(object inhalt, Brush? grund, double radius, Action klick)
    {
        var rahmen = new FrameworkElementFactory(typeof(Border));
        rahmen.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        rahmen.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Button.Background)) { RelativeSource = RelativeSource.TemplatedParent });
        rahmen.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding(nameof(Button.Padding)) { RelativeSource = RelativeSource.TemplatedParent });
        var platz = new FrameworkElementFactory(typeof(ContentPresenter));
        platz.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new System.Windows.Data.Binding(nameof(Button.HorizontalContentAlignment)) { RelativeSource = RelativeSource.TemplatedParent });
        platz.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        rahmen.AppendChild(platz);
        rahmen.Name = "Flaeche";
        var vorlage = new ControlTemplate(typeof(Button)) { VisualTree = rahmen };
        if (grund is null)
        {
            var schwebe = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            schwebe.Setters.Add(new Setter(Border.BackgroundProperty, Schwebe, "Flaeche"));
            vorlage.Triggers.Add(schwebe);
        }
        var b = new Button
        {
            Content = inhalt, Background = grund ?? Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Center, Template = vorlage, MinHeight = 0, Padding = new Thickness(0)
        };
        b.Click += (_, _) => klick();
        return b;
    }
}
