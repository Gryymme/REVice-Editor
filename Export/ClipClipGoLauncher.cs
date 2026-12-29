using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace REViceEditor.Export;

/// <summary>
/// Discovers and launches an installed ClipClipGO executable without hardcoded install paths
/// or full-drive searches. Checks Windows App Paths registry keys and Start menu shortcuts.
/// </summary>
internal static class ClipClipGoLauncher
{
    internal const string ReleasesUrl = "https://github.com/Gryymme/Clip-Clip-Go/releases";

    // Optional test seam for automated verification harnesses (null in production).
    internal static Func<string?>? ExecutableResolverOverride { get; set; }
    internal static Action<string>? BrowserOpenerOverride { get; set; }
    internal static Action<ProcessStartInfo>? AppLauncherOverride { get; set; }

    internal static string? FindExecutable()
    {
        if (ExecutableResolverOverride != null)
            return ValidateExecutable(ExecutableResolverOverride());

        return FindInAppPaths(Registry.CurrentUser)
            ?? FindInAppPaths(Registry.LocalMachine)
            ?? FindInStartMenu(Environment.GetFolderPath(Environment.SpecialFolder.Programs))
            ?? FindInStartMenu(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms));
    }

    internal static void OpenReleasesPage()
    {
        if (BrowserOpenerOverride != null)
        {
            BrowserOpenerOverride(ReleasesUrl);
            return;
        }
        using var _ = Process.Start(new ProcessStartInfo(ReleasesUrl) { UseShellExecute = true });
    }

    internal static void Launch(string executablePath, string? videoPath = null)
    {
        string? workingDir = Path.GetDirectoryName(executablePath);
        var info = new ProcessStartInfo(executablePath)
        {
            UseShellExecute = false,
            WorkingDirectory = string.IsNullOrEmpty(workingDir) ? "" : workingDir
        };
        if (videoPath != null)
        {
            info.ArgumentList.Add("--convert");
            info.ArgumentList.Add(Path.GetFullPath(videoPath));
        }
        if (AppLauncherOverride != null)
        {
            AppLauncherOverride(info);
            return;
        }
        using var process = Process.Start(info) ?? throw new InvalidOperationException("ClipClipGO did not start.");
    }

    internal static void RevealFile(string filePath)
    {
        if (!File.Exists(filePath)) return;
        using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
        {
            UseShellExecute = true
        });
    }

    private static string NormalizeName(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string? ValidateExecutable(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return null;
        string cleaned = rawPath.Trim().Trim('"');
        if (!cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        return File.Exists(cleaned) ? cleaned : null;
    }

    private static string? FindInAppPaths(RegistryKey root)
    {
        const string subKeyPath = @"Software\Microsoft\Windows\CurrentVersion\App Paths";
        try
        {
            using var appPaths = root.OpenSubKey(subKeyPath);
            if (appPaths == null) return null;
            foreach (string name in appPaths.GetSubKeyNames())
            {
                string keyNoExt = Path.GetFileNameWithoutExtension(name);
                if (NormalizeName(keyNoExt) != "clipclipgo") continue;
                using var entry = appPaths.OpenSubKey(name);
                string? candidate = ValidateExecutable(entry?.GetValue(null) as string);
                if (candidate != null) return candidate;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Trace.TraceWarning("Could not inspect App Paths for ClipClipGO: {0}", error.Message);
        }
        return null;
    }

    private static string? FindInStartMenu(string programsFolder)
    {
        if (string.IsNullOrWhiteSpace(programsFolder) || !Directory.Exists(programsFolder))
            return null;

        try
        {
            foreach (string shortcutPath in Directory.EnumerateFiles(programsFolder, "*.lnk", SearchOption.AllDirectories))
            {
                string baseName = Path.GetFileNameWithoutExtension(shortcutPath);
                if (NormalizeName(baseName) != "clipclipgo") continue;
                string? target = ResolveShortcutTarget(shortcutPath);
                string? validated = ValidateExecutable(target);
                if (validated != null) return validated;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not scan Start menu for ClipClipGO shortcut: {0}", error.Message);
        }
        return null;
    }

    private static string? ResolveShortcutTarget(string shortcutPath)
    {
        object? shell = null;
        object? shortcut = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            shell = Activator.CreateInstance(shellType);
            if (shell == null) return null;
            shortcut = ((dynamic)shell).CreateShortcut(shortcutPath);
            return ((dynamic)shortcut).TargetPath as string;
        }
        catch (Exception error) when (error is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Trace.TraceWarning("Could not resolve shortcut {0}: {1}", shortcutPath, error.Message);
            return null;
        }
        finally
        {
            if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
            if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }
}
