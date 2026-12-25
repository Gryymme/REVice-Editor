using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace REViceEditor;

public partial class MainWindow
{
    private static readonly string SavedHistoryPath = Path.Combine(AppContext.BaseDirectory, "save-history.json");
    private static readonly string SavedHistoryUnreadPath = Path.Combine(AppContext.BaseDirectory, "save-history-unread.txt");
    private bool _savedHistoryReadable;

    private static readonly DependencyPropertyKey HasUnreadHistoryPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(HasUnreadHistory), typeof(bool), typeof(MainWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty HasUnreadHistoryProperty = HasUnreadHistoryPropertyKey.DependencyProperty;

    /// <summary>Shared unread state driving both History notification dots (persisted across launches).</summary>
    public bool HasUnreadHistory => (bool)GetValue(HasUnreadHistoryProperty);

    private void LoadHistoryUnreadState()
    {
        try
        {
            bool unread = File.Exists(SavedHistoryUnreadPath) &&
                bool.TryParse(File.ReadAllText(SavedHistoryUnreadPath).Trim(), out bool parsed) && parsed;
            SetValue(HasUnreadHistoryPropertyKey, unread);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not read history unread state: {0}", error.Message);
        }
    }

    public void SetHistoryUnread(bool unread)
    {
        if (HasUnreadHistory == unread) return;
        SetValue(HasUnreadHistoryPropertyKey, unread);
        try
        {
            File.WriteAllText(SavedHistoryUnreadPath, unread ? "true" : "false");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not write history unread state: {0}", error.Message);
        }
    }

    private static string FileType(string path) => Path.GetExtension(path).TrimStart('.').ToUpperInvariant();

    private static bool IsVideoSave(string type) => type is "MP4" or "MOV" or "MKV";

    private void LoadSavedHistory()
    {
        try
        {
            var records = File.Exists(SavedHistoryPath)
                ? JsonSerializer.Deserialize<HistoryEntryItem[]>(File.ReadAllText(SavedHistoryPath)) ?? []
                : [];
            foreach (var entry in records.OfType<HistoryEntryItem>().OrderByDescending(entry => entry.SavedAt).DistinctBy(entry => entry.Id))
            {
                if (string.IsNullOrWhiteSpace(entry.FullPath) || !Path.IsPathFullyQualified(entry.FullPath)) continue;
                string type = FileType(entry.FullPath);
                if (type is not ("MP4" or "MOV" or "MKV" or "JPG" or "JPEG" or "PNG")) continue;
                HistoryEntries.Add(entry with
                {
                    FileName = Path.GetFileName(entry.FullPath), FileType = type, IsVideo = IsVideoSave(type)
                });
            }
            _savedHistoryReadable = true;
            LoadHistoryUnreadState();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Trace.TraceWarning("Could not read save history: {0}", error.Message);
        }
    }

    private bool PersistSavedHistory(IEnumerable<HistoryEntryItem> entries)
    {
        if (!_savedHistoryReadable) return false;
        string staging = SavedHistoryPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(staging, JsonSerializer.Serialize(entries));
            File.Move(staging, SavedHistoryPath, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not write save history: {0}", error.Message);
            try { File.Delete(staging); }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    private void RecordSuccessfulSave(string path)
    {
        path = Path.GetFullPath(path);
        string type = FileType(path);
        var entry = new HistoryEntryItem(Guid.NewGuid().ToString("N"), Path.GetFileName(path), path,
            IsVideoSave(type), type, DateTimeOffset.UtcNow);
        HistoryEntries.Insert(0, entry);
        SetHistoryUnread(true);
        if (_isHistorySubmenuOpen) RebuildHistoryListUI();
        if (!PersistSavedHistory(HistoryEntries))
            MessageBox.Show(this, "The file was saved, but its History entry could not be stored.", "History",
                MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private bool RemoveSavedHistoryEntry(HistoryEntryItem entry)
    {
        if (!HistoryEntries.Contains(entry)) return false;
        if (!PersistSavedHistory(HistoryEntries.Where(item => item.Id != entry.Id)))
        {
            MessageBox.Show(this, "Couldn’t update History. The entry and file were kept.", "History",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        HistoryEntries.Remove(entry);
        return true;
    }

    private bool ClearSavedHistory()
    {
        if (!PersistSavedHistory([]))
        {
            MessageBox.Show(this, "Couldn’t update History. The entries and files were kept.", "History",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        HistoryEntries.Clear();
        return true;
    }

    private void OpenHistoryEntry(HistoryEntryItem entry, bool inExplorer = false)
    {
        if (!File.Exists(entry.FullPath))
        {
            MessageBox.Show(this, $"This file may have been moved or deleted.\n\n{entry.FullPath}", "File unavailable",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var start = inExplorer
                ? new ProcessStartInfo("explorer.exe", $"/select,\"{entry.FullPath}\"")
                : new ProcessStartInfo(entry.FullPath);
            start.UseShellExecute = true;
            using var launched = Process.Start(start);
            if (inExplorer) HistoryEntryShowInExplorerRequested?.Invoke(entry);
            else HistoryEntryOpenRequested?.Invoke(entry);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            MessageBox.Show(this, $"Windows couldn’t open this location.\n\n{entry.FullPath}", "History",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
