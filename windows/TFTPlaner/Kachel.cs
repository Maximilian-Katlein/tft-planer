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

    public static StackPanel Kit(AppState state, UnitInfo u, IEnumerable<ItemInfo> items, double size, double abstand)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, abstand, 3) };
        var p = Portraet(state, u, size);
        p.Margin = new Thickness(0, 0, size < 28 ? 4 : 7, 0);
        row.Children.Add(p);
        foreach (var it in items) row.Children.Add(Item(state, it, size < 28 ? size - 2 : size));
        return row;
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
