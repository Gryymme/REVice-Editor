using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace REViceEditor;

/// <summary>
/// Application startup and Windows system theme tracking.
/// Starts empty and supports --sample-preview and --theme=light / --theme=dark for visual review.
/// </summary>
public partial class App : Application
{
    private bool _hasExplicitThemeOverride;
    public bool IsLightThemeActive { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool showSample = e.Args.Contains("--sample-preview", StringComparer.OrdinalIgnoreCase);
        bool startEmpty = !showSample || e.Args.Any(arg =>
            string.Equals(arg, "--empty", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "--preview=empty", StringComparison.OrdinalIgnoreCase));

        bool? themeOverride = null;
        if (e.Args.Any(arg => string.Equals(arg, "--theme=light", StringComparison.OrdinalIgnoreCase)))
        {
            themeOverride = true;
            _hasExplicitThemeOverride = true;
        }
        else if (e.Args.Any(arg => string.Equals(arg, "--theme=dark", StringComparison.OrdinalIgnoreCase)))
        {
            themeOverride = false;
            _hasExplicitThemeOverride = true;
        }

        ApplySystemTheme(themeOverride ?? IsSystemLightTheme());

        if (!_hasExplicitThemeOverride)
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }

        var window = new MainWindow();
        window.ApplyStaticPreviewState(isEmpty: startEmpty);
        window.RestoreSavedWindowState();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!_hasExplicitThemeOverride)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        }
        base.OnExit(e);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
        {
            Dispatcher.BeginInvoke(() => ApplySystemTheme(IsSystemLightTheme()));
        }
    }

    public void ApplySystemTheme(bool useLightTheme)
    {
        IsLightThemeActive = useLightTheme;
        var source = new Uri(
            useLightTheme
                ? "pack://application:,,,/REViceEditor;component/Themes/Theme.Light.xaml"
                : "pack://application:,,,/REViceEditor;component/Themes/Theme.Dark.xaml",
            UriKind.Absolute);

        var merged = Resources.MergedDictionaries;
        if (merged.Count > 0)
        {
            merged[0] = new ResourceDictionary { Source = source };
        }
        else
        {
            merged.Add(new ResourceDictionary { Source = source });
        }
    }

    public static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            return value is int intValue && intValue != 0;
        }
        catch
        {
            return false;
        }
    }
}
