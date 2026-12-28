using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Vortice.Direct3D11;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.Playback;
using Dispatcher = System.Windows.Threading.Dispatcher;
using MediaPlayer = Windows.Media.Playback.MediaPlayer;

namespace TFTPlaner;

public sealed class FilmSpieler : IDisposable
{
    private const int Breite = 1180, Hoehe = 664;
    private readonly List<FilmTeil> _filme;
    private readonly string _ordner;
    private readonly Dispatcher _faden = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _takt = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private MediaPlayer? _spieler;
    private ID3D11Device? _geraet;
    private ID3D11Texture2D? _textur, _ablage;
    private IDirect3DSurface? _flaeche;
    private byte[] _pixel = [];
    private TimeSpan? _wartet;
    private bool _offen, _weiter, _kopiert;

    public WriteableBitmap? Bild { get; private set; }
    public FilmTeil? Teil { get; private set; }
    public int Bilder { get; private set; }
    public string? Fehler { get; private set; }
    public event Action? BildNeu;
    public event Action? StandNeu;
    public event Action<DateTime>? StelleNeu;

    public FilmSpieler(IEnumerable<FilmTeil> filme, string ordner)
    {
        _ordner = ordner;
        _filme = filme.Where(f => File.Exists(Path.Combine(ordner, Path.GetFileName(f.Datei)))).ToList();
        _takt.Tick += (_, _) =>
        {
            if (Laeuft && Teil is { } t) StelleNeu?.Invoke(t.Beginn + Stelle);
            StandNeu?.Invoke();
        };
        if (_filme.Count == 0) return;
        try
        {
            _geraet = Grafik.Geraet();
            _spieler = new MediaPlayer { AutoPlay = false, IsVideoFrameServerEnabled = true };
            _spieler.CommandManager.IsEnabled = false;
            _spieler.MediaOpened += (s, _) => Spaeter(Geoeffnet);
            _spieler.MediaEnded += (s, _) => Spaeter(Weiter);
            _spieler.MediaFailed += (_, e) => Spaeter(() => { Fehler = e.ErrorMessage; StandNeu?.Invoke(); });
            _spieler.VideoFrameAvailable += (_, _) =>
            {
                if (_kopiert) return;
                _kopiert = true;
                Spaeter(Kopiere);
            };
            _takt.Start();
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or SharpGen.Runtime.SharpGenException) { Fehler = e.Message; }
    }

    public bool HatFilm => _spieler is not null;
    public string? Datei => Teil is { } t ? Path.Combine(_ordner, Path.GetFileName(t.Datei)) : null;
    public bool Laeuft => _spieler?.PlaybackSession.PlaybackState is MediaPlaybackState.Playing or MediaPlaybackState.Buffering;
    public TimeSpan Stelle => _wartet ?? _spieler?.PlaybackSession.Position ?? TimeSpan.Zero;
    public TimeSpan Dauer => _spieler?.PlaybackSession.NaturalDuration ?? TimeSpan.Zero;

    private void Spaeter(Action tu) => _faden.BeginInvoke(() => { if (_spieler is not null) tu(); });

    private void Lade(FilmTeil t)
    {
        if (t == Teil || _spieler is null) return;
        Teil = t;
        _offen = false;
        _spieler.Source = MediaSource.CreateFromUri(new Uri(Path.Combine(_ordner, Path.GetFileName(t.Datei))));
    }

    private void Geoeffnet()
    {
        _offen = true;
        if (_wartet is { } w) _spieler!.PlaybackSession.Position = w;
        _wartet = null;
        if (_weiter) _spieler!.Play();
        _weiter = false;
        StandNeu?.Invoke();
    }

    private void Weiter()
    {
        int i = Teil is null ? -1 : _filme.IndexOf(Teil);
        if (i >= 0 && i + 1 < _filme.Count)
        {
            _weiter = true;
            Lade(_filme[i + 1]);
        }
        StandNeu?.Invoke();
    }

    public void Springe(DateTime d)
    {
        if (FilmBilder.Stelle(d, _filme) is not { } s) return;
        Lade(s.Teil);
        Setze(TimeSpan.FromSeconds(s.Sekunde));
    }

    public void Setze(TimeSpan stelle)
    {
        if (_spieler is null) return;
        if (_offen) _spieler.PlaybackSession.Position = stelle;
        else _wartet = stelle;
    }

    public void Umschalten()
    {
        if (_spieler is null) return;
        if (Teil is null) Lade(_filme[0]);
        if (!_offen) _weiter = !_weiter;
        else if (Laeuft) _spieler.Pause();
        else _spieler.Play();
    }

    private void Kopiere()
    {
        _kopiert = false;
        try
        {
            var sitzung = _spieler!.PlaybackSession;
            if (sitzung.NaturalVideoWidth == 0 || sitzung.NaturalVideoHeight == 0) return;
            double f = Math.Min(Breite / (double)sitzung.NaturalVideoWidth, Hoehe / (double)sitzung.NaturalVideoHeight);
            int w = Math.Max(2, (int)(sitzung.NaturalVideoWidth * f)), h = Math.Max(2, (int)(sitzung.NaturalVideoHeight * f));
            if (Bild is null || Bild.PixelWidth != w || Bild.PixelHeight != h)
            {
                _textur?.Dispose();
                _ablage?.Dispose();
                _textur = Grafik.Neu(_geraet!, w, h);
                _ablage = Grafik.Ablage(_geraet!, w, h);
                _flaeche = Grafik.Flaeche(_textur);
                _pixel = new byte[w * h * 4];
                Bild = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
            }
            _spieler.CopyFrameToVideoSurface(_flaeche);
            Grafik.Lies(_geraet!.ImmediateContext, _textur!, _ablage!, _pixel, w, h);
            Bild.WritePixels(new Int32Rect(0, 0, w, h), _pixel, w * 4, 0);
            Bilder++;
            BildNeu?.Invoke();
        }
        catch (Exception e) when (e is COMException or ArgumentException or SharpGen.Runtime.SharpGenException) { Fehler = e.Message; }
    }

    public void Dispose()
    {
        _takt.Stop();
        var alt = _spieler;
        _spieler = null;
        if (alt is not null)
        {
            alt.Source = null;
            alt.Dispose();
        }
        _textur?.Dispose();
        _ablage?.Dispose();
        _geraet?.Dispose();
    }
}
