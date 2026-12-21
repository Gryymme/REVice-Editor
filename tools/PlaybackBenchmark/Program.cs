using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using REViceEditor;

internal static class Program
{
    private const int SampleIntervalMs = 15;
    private const double MiB = 1024 * 1024;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1 || !File.Exists(args[0]))
        {
            Console.Error.WriteLine("Pass an absolute or relative path to a changing video of at least 14 seconds.");
            return 2;
        }

        string fixture = Path.GetFullPath(args[0]);
        int exitCode = 1;
        var startup = Stopwatch.StartNew();
        var app = new App();
        app.InitializeComponent();
        app.Startup += (_, _) => app.Dispatcher.InvokeAsync(async () =>
        {
            var window = (MainWindow)app.MainWindow;
            try
            {
                await MeasureAsync(window, fixture, startup);
                exitCode = 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.GetBaseException().Message);
            }
            finally
            {
                window.Close();
            }
        });
        app.Run();
        return exitCode;
    }

    private static async Task MeasureAsync(MainWindow window, string fixture, Stopwatch startup)
    {
        nint hwnd = new WindowInteropHelper(window).Handle;
        SetForegroundWindow(hwnd);
        if (GetForegroundWindow() != hwnd)
            throw new InvalidOperationException("Run on an unobstructed interactive Windows desktop.");

        var sample = (FrameworkElement)window.FindName("SamplePreviewImage");
        var openButton = (FrameworkElement)window.FindName("OpenVideoButton");
        await WaitForAsync(() => Pixels(openButton).Distinct().Count() > 8, "visible Open video button");
        double startupMs = startup.Elapsed.TotalMilliseconds;
        using var process = Process.GetCurrentProcess();
        await Task.Delay(1200);
        process.Refresh();
        double idleMiB = process.WorkingSet64 / MiB;

        var host = (Grid)window.FindName("PreviewMediaHost");
        var stage = (FrameworkElement)window.FindName("PreviewStage");
        var status = (TextBlock)window.FindName("PreviewStatusText");
        var slider = (Slider)window.FindName("PlayheadSlider");
        var play = (ToggleButton)window.FindName("PlayPauseButton");
        FrameworkElement? view = null;
        uint[] sampleBeforeOpen = Pixels(stage);

        var open = typeof(MainWindow).GetMethod("OpenPreviewClip", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var openClock = Stopwatch.StartNew();
        open.Invoke(window, [fixture]);
        await WaitForAsync(() =>
        {
            if (status.Text.Length > 0 && status.Text != "Opening video…")
                throw new InvalidOperationException(status.Text);
            view = host.Children.OfType<FrameworkElement>().FirstOrDefault(child => child != sample && child.IsVisible);
            return view != null && Pixels(view).Distinct().Count() > 8 &&
                Pixels(stage).Zip(sampleBeforeOpen).Count(pair => pair.First != pair.Second) >= 8;
        }, "first visible video frame", 24000);
        double firstFrameMs = openClock.Elapsed.TotalMilliseconds;
        if (slider.Maximum < 14)
            throw new InvalidOperationException("The fixture must run for at least 14 seconds.");

        var playClick = typeof(ToggleButton).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var beforeCpu = process.TotalProcessorTime;
        var playback = Stopwatch.StartNew();
        double peakPlaybackMiB = 0;
        playClick.Invoke(play, null);
        while (playback.Elapsed < TimeSpan.FromSeconds(8))
        {
            await Task.Delay(125);
            process.Refresh();
            peakPlaybackMiB = Math.Max(peakPlaybackMiB, process.WorkingSet64 / MiB);
        }
        double played = slider.Value;
        double cpuPercent = (process.TotalProcessorTime - beforeCpu).TotalMilliseconds /
            playback.Elapsed.TotalMilliseconds * 100 / Environment.ProcessorCount;
        playClick.Invoke(play, null);
        if (played < 6)
            throw new InvalidOperationException($"Playback advanced only {played:F2} seconds during the eight-second sample.");

        double[] seekMs = new double[4];
        double[] targets = [2, 11, 4, 9];
        for (int i = 0; i < targets.Length; i++)
        {
            await Task.Delay(250);
            var previous = Pixels(view!);
            var seek = Stopwatch.StartNew();
            slider.Value = targets[i];
            await WaitForAsync(() =>
            {
                uint[] current = Pixels(view!);
                return current.Length == previous.Length && current.Distinct().Count() > 8 &&
                    previous.Zip(current).Count(pair => pair.First != pair.Second) >= 8;
            }, $"visible seek to {targets[i]}s");
            seekMs[i] = seek.Elapsed.TotalMilliseconds;
        }

        process.Refresh();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            Fixture = Path.GetFileName(fixture),
            EditorBuild = typeof(MainWindow).Assembly.ManifestModule.ModuleVersionId,
            StartupMs = Math.Round(startupMs, 1),
            FirstFrameMs = Math.Round(firstFrameMs, 1),
            IdleMiB = Math.Round(idleMiB, 1),
            PeakMiB = Math.Round(process.PeakWorkingSet64 / MiB, 1),
            PeakPlaybackMiB = Math.Round(peakPlaybackMiB, 1),
            PlaybackCpuPercent = Math.Round(cpuPercent, 2),
            PlayedSeconds = Math.Round(played, 2),
            SeekMs = seekMs.Select(value => Math.Round(value, 1)),
            LogicalCpus = Environment.ProcessorCount
        }));
    }

    private static async Task WaitForAsync(Func<bool> condition, string label, int timeoutMs = 6000)
    {
        var wait = Stopwatch.StartNew();
        while (!condition())
        {
            if (wait.ElapsedMilliseconds >= timeoutMs)
                throw new TimeoutException($"Timed out waiting for {label}.");
            await Task.Delay(SampleIntervalMs);
        }
    }

    private static uint[] Pixels(FrameworkElement element)
    {
        if (!element.IsVisible || element.ActualWidth < 1 || element.ActualHeight < 1)
            return [];

        nint dc = GetDC(nint.Zero);
        try
        {
            var pixels = new uint[36];
            for (int y = 1; y <= 6; y++)
            {
                for (int x = 1; x <= 6; x++)
                {
                    Point point = element.PointToScreen(new Point(element.ActualWidth * x / 7, element.ActualHeight * y / 7));
                    pixels[(y - 1) * 6 + x - 1] = GetPixel(dc, (int)point.X, (int)point.Y);
                }
            }
            return pixels;
        }
        finally
        {
            ReleaseDC(nint.Zero, dc);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(nint dc, int x, int y);
}
