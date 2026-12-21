using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using REViceEditor.Controls;

namespace REViceEditor;

public partial class MainWindow
{
    private readonly SemaphoreSlim _thumbnailReaderGate = new(1);
    private CancellationTokenSource? _thumbnailJob;

    private void StartClipThumbnails(PreviewPlayback clip)
    {
        ClearClipThumbnails();

        var slots = new Image[VideoThumbnailReader.SlotCount];
        ClipThumbnails.Columns = slots.Length;
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = new Image { Stretch = Stretch.UniformToFill };
            ClipThumbnails.Children.Add(slots[i]);
        }

        var job = new CancellationTokenSource();
        _thumbnailJob = job;
        _ = LoadClipThumbnailsAsync(clip, slots, job);
    }

    private void ClearClipThumbnails()
    {
        _thumbnailJob?.Cancel();
        _thumbnailJob = null;
        ClipThumbnails.Children.Clear();
    }

    private async Task LoadClipThumbnailsAsync(PreviewPlayback clip, Image[] slots, CancellationTokenSource job)
    {
        CancellationToken token = job.Token;
        TimeSpan duration = clip.Duration;
        try
        {
            // Let the visible preview finish layout before starting a second decoder.
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle, token);
            await _thumbnailReaderGate.WaitAsync(token);
            try
            {
                job.CancelAfter(TimeSpan.FromSeconds(30));
                await Task.Run(() => VideoThumbnailReader.Read(clip.OriginalSource.LocalPath, duration, (slot, image) =>
                {
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        if (_activeClip == clip)
                            slots[slot].Source = image;
                    }, DispatcherPriority.Background, token);
                }, token), token);
            }
            finally { _thumbnailReaderGate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception error) when (error is COMException or InvalidDataException or DllNotFoundException
            or EntryPointNotFoundException or InvalidCastException or OverflowException)
        {
            Trace.TraceWarning("Timeline thumbnail generation stopped: {0}", error.Message);
        }
        finally
        {
            if (_thumbnailJob == job) _thumbnailJob = null;
            job.Dispose();
        }
    }
}
