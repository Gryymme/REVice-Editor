using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace REViceEditor;

public enum AppearancePreference
{
    System,
    Dark,
    Light
}

/// <summary>
/// Application startup and Windows system theme tracking.
/// Starts empty and supports --sample-preview and --theme=light / --theme=dark for visual review.
/// </summary>
public partial class App : Application
{
    private static readonly string AppearancePath = Path.Combine(AppContext.BaseDirectory, "appearance.txt");
    public bool IsLightThemeActive { get; private set; }
    public AppearancePreference CurrentAppearance { get; private set; } = AppearancePreference.System;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? videoPath = e.Args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal));
        bool showSample = e.Args.Contains("--sample-preview", StringComparer.OrdinalIgnoreCase);
        bool startEmpty = videoPath != null || !showSample || e.Args.Any(arg =>
            string.Equals(arg, "--empty", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "--preview=empty", StringComparison.OrdinalIgnoreCase));

        CurrentAppearance = e.Args.Contains("--theme=light", StringComparer.OrdinalIgnoreCase) ? AppearancePreference.Light
            : e.Args.Contains("--theme=dark", StringComparer.OrdinalIgnoreCase) ? AppearancePreference.Dark
            : ReadAppearance();
        ApplySystemTheme(CurrentAppearance == AppearancePreference.System ? IsSystemLightTheme()
            : CurrentAppearance == AppearancePreference.Light);
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        var window = new MainWindow();
        window.ApplyStaticPreviewState(isEmpty: startEmpty);
        window.RestoreSavedWindowState(startVisible: videoPath != null);
        MainWindow = window;
        window.Show();
        if (videoPath != null)
            window.Dispatcher.InvokeAsync(() => window.OpenStartupVideo(videoPath), DispatcherPriority.Loaded);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        base.OnExit(e);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
        {
            Dispatcher.BeginInvoke(RefreshSystemAppearance);
        }
    }

    public void SetAppearancePreference(AppearancePreference preference)
    {
        CurrentAppearance = preference;
        bool useLight = preference switch
        {
            AppearancePreference.Light => true,
            AppearancePreference.Dark => false,
            _ => IsSystemLightTheme()
        };
        ApplySystemTheme(useLight);
        try { File.WriteAllText(AppearancePath, preference.ToString()); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Could not save appearance: {0}", error.Message);
        }
    }

    private static AppearancePreference ReadAppearance()
    {
        try
        {
            if (File.Exists(AppearancePath) && Enum.TryParse(File.ReadAllText(AppearancePath).Trim(), out AppearancePreference mode)
                && Enum.IsDefined(mode)) return mode;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Could not load appearance: {0}", error.Message);
        }
        return AppearancePreference.System;
    }

    internal void RefreshSystemAppearance()
    {
        if (CurrentAppearance != AppearancePreference.System) return;
        bool light = IsSystemLightTheme();
        if (light != IsLightThemeActive) ApplySystemTheme(light);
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
