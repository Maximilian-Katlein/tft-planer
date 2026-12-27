using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace TFTPlaner;

public partial class RegionWindow : Window
{
    private readonly AppState _state;

    public RegionWindow(AppState state)
    {
        _state = state;
        InitializeComponent();
        MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeWin32.ExcludeFromScreenCapture(hwnd);
        };
        LoadFromSettings();
    }

    public void LoadFromSettings()
    {
        RegionLabel.Text = Lang.T("Rundenanzeige", "Round display", _state.Language);
        var dpi = VisualTreeHelper.GetDpi(this);
        Left = _state.Settings.RegionX / dpi.DpiScaleX;
        Top = _state.Settings.RegionY / dpi.DpiScaleY;
        Width = Math.Max(60, _state.Settings.RegionW / dpi.DpiScaleX);
        Height = Math.Max(24, _state.Settings.RegionH / dpi.DpiScaleY);
    }

    public void SaveToSettings()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        _state.Settings.RegionX = (int)Math.Round(Left * dpi.DpiScaleX);
        _state.Settings.RegionY = (int)Math.Round(Top * dpi.DpiScaleY);
        _state.Settings.RegionW = Math.Max(60, (int)Math.Round(Width * dpi.DpiScaleX));
        _state.Settings.RegionH = Math.Max(24, (int)Math.Round(Height * dpi.DpiScaleY));
        _state.Settings.Save();
    }
}
