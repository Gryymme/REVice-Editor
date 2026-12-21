using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace REViceEditor.Controls;

/// <summary>Owns the WPF playback element and decoder events for one source.</summary>
internal sealed class PreviewPlayback : IDisposable
{
    private readonly MediaElement _media = new()
    {
        LoadedBehavior = MediaState.Manual,
        UnloadedBehavior = MediaState.Close,
        Stretch = Stretch.Uniform,
        ScrubbingEnabled = true,
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    };

    private readonly DispatcherTimer _openTimeout = new() { Interval = TimeSpan.FromSeconds(20) };

    public PreviewPlayback()
    {
        _media.MediaOpened += OnMediaOpened;
        _media.MediaFailed += OnMediaFailed;
        _media.MediaEnded += OnMediaEnded;
        _openTimeout.Tick += OnOpenTimeout;
    }

    public event Action<PreviewPlayback>? Opened;
    public event Action<PreviewPlayback>? Failed;
    public event Action<PreviewPlayback>? Ended;

    public FrameworkElement View => _media;
    public TimeSpan Duration { get; private set; }
    public TimeSpan Position
    {
        get => _media.Position;
        set => _media.Position = value;
    }

    public void Open(Uri source)
    {
        _openTimeout.Start();
        _media.Source = source;
        _media.Pause();
    }

    public void Play() => _media.Play();
    public void Pause() => _media.Pause();

    private void OnMediaOpened(object sender, RoutedEventArgs e)
    {
        _openTimeout.Stop();
        var duration = _media.NaturalDuration;
        if (!_media.HasVideo || !duration.HasTimeSpan || duration.TimeSpan <= TimeSpan.Zero)
        {
            Failed?.Invoke(this);
            return;
        }

        Duration = duration.TimeSpan;
        Opened?.Invoke(this);
    }

    private void OnMediaFailed(object? sender, ExceptionRoutedEventArgs e) => Failed?.Invoke(this);
    private void OnMediaEnded(object sender, RoutedEventArgs e) => Ended?.Invoke(this);
    private void OnOpenTimeout(object? sender, EventArgs e) => Failed?.Invoke(this);

    public void Dispose()
    {
        _openTimeout.Stop();
        _media.MediaOpened -= OnMediaOpened;
        _media.MediaFailed -= OnMediaFailed;
        _media.MediaEnded -= OnMediaEnded;
        _media.Close();
        _media.Source = null;
    }
}
