using System.Diagnostics;
using System.IO;
using System.Windows;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    private const double FrameTimeTolerance = 0.0005;

    private (TimelineClip Clip, int Index, double EditedTime)? _lastSteppedFrame;
    private bool _seekingViaFrameStep;
    private bool _frameStepInFlight;

    private void ClearLastSteppedFrame() => _lastSteppedFrame = null;

    private static void CancelFrameTimesProbe(TimelineClip clip)
    {
        var job = clip.FrameTimesJob;
        clip.FrameTimesJob = null;
        clip.FrameTimesTask = null;
        job?.Cancel();
    }

    private Task<double[]?> EnsureFrameTimesLoaded(TimelineClip clip)
    {
        if (clip.FrameTimes is { Length: > 0 })
            return Task.FromResult<double[]?>(clip.FrameTimes);
        if (clip.FrameTimesFailed)
            return Task.FromResult<double[]?>(null);
        if (clip.FrameTimesTask != null)
            return clip.FrameTimesTask;
        if (!ExportTools.FfprobeAvailable || !File.Exists(clip.OriginalSource.LocalPath))
        {
            clip.FrameTimesFailed = true;
            return Task.FromResult<double[]?>(null);
        }

        var job = new CancellationTokenSource();
        clip.FrameTimesJob = job;
        string path = clip.OriginalSource.LocalPath;

        async Task<double[]?> LoadAsync()
        {
            try
            {
                double[] times = await ExportTools.ProbeVideoFrameTimesAsync(path, job.Token).ConfigureAwait(false);
                if (job.IsCancellationRequested) return null;
                await Dispatcher.InvokeAsync(() =>
                {
                    if (clip.FrameTimesJob != job) return;
                    clip.FrameTimesJob = null;
                    clip.FrameTimesTask = null;
                    if (times.Length > 0)
                        clip.FrameTimes = times;
                    else
                        clip.FrameTimesFailed = true;
                    UpdateFrameStepButtons();
                });
                return times.Length > 0 ? times : null;
            }
            catch (OperationCanceledException) when (job.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                                          System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
            {
                Trace.TraceWarning("Could not probe video frame timestamps for {0}: {1}", path, error.Message);
                await Dispatcher.InvokeAsync(() =>
                {
                    if (clip.FrameTimesJob != job) return;
                    clip.FrameTimesJob = null;
                    clip.FrameTimesTask = null;
                    clip.FrameTimesFailed = true;
                    UpdateFrameStepButtons();
                });
                return null;
            }
            finally { job.Dispose(); }
        }

        var task = LoadAsync();
        clip.FrameTimesTask = task;
        return task;
    }

    private static (int First, int Last) RetainedFrameRange(TimelineClip clip, double[] times)
    {
        bool trimAtEnd = clip.TrimEnd >= clip.Duration - 0.002;
        int first = -1;
        int last = -1;

        for (int i = 0; i < times.Length; i++)
        {
            double t = times[i];
            if (t < clip.TrimStart - FrameTimeTolerance) continue;
            if (!trimAtEnd && t >= clip.TrimEnd - FrameTimeTolerance) break;
            if (trimAtEnd && t > clip.Duration + 0.05) break;
            if (first < 0) first = i;
            last = i;
        }

        if (first < 0)
        {
            // Fallback to nearest frame inside the clip if trim range falls between two sparse frames.
            int nearest = 0;
            double bestDist = double.PositiveInfinity;
            for (int i = 0; i < times.Length; i++)
            {
                double d = Math.Abs(times[i] - clip.TrimStart);
                if (d < bestDist) { bestDist = d; nearest = i; }
            }
            return (nearest, nearest);
        }

        return (first, last);
    }

    private static int FindCurrentFrameIndex(double[] times, double sourceTime, int first, int last)
    {
        int lo = first;
        int hi = last;
        int result = first;
        while (lo <= hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (times[mid] <= sourceTime + FrameTimeTolerance)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return result;
    }

    private double FrameEditedTime(TimelineClip clip, double sourceTime)
    {
        double clamped = Math.Clamp(sourceTime, clip.TrimStart, clip.TrimEnd);
        return clip.Start + (clamped - clip.TrimStart) / clip.Speed;
    }

    private bool IsAtSequenceStart()
    {
        if (_clips.Count == 0) return true;
        if (_lastSteppedFrame is { } stepped && ReferenceEquals(stepped.Clip, _clips[0]) &&
            Math.Abs(_editedPlayhead - stepped.EditedTime) <= FrameTimeTolerance &&
            stepped.Clip.FrameTimes is { Length: > 0 } times)
        {
            var (first, _) = RetainedFrameRange(stepped.Clip, times);
            return stepped.Index <= first;
        }
        return _editedPlayhead <= FrameTimeTolerance;
    }

    private bool IsAtSequenceEnd()
    {
        if (_clips.Count == 0) return true;
        if (_lastSteppedFrame is { } stepped && ReferenceEquals(stepped.Clip, _clips[^1]) &&
            Math.Abs(_editedPlayhead - stepped.EditedTime) <= FrameTimeTolerance &&
            stepped.Clip.FrameTimes is { Length: > 0 } times)
        {
            var (_, last) = RetainedFrameRange(stepped.Clip, times);
            return stepped.Index >= last;
        }
        if (_clips[^1].FrameTimes is { Length: > 0 } endTimes)
        {
            var (_, endLast) = RetainedFrameRange(_clips[^1], endTimes);
            double lastEdited = FrameEditedTime(_clips[^1], endTimes[endLast]);
            if (_editedPlayhead >= lastEdited - FrameTimeTolerance)
                return true;
        }
        return _editedPlayhead >= TimelineDuration - FrameTimeTolerance;
    }

    public bool CanStepFrame(int direction)
    {
        if (_clips.Count == 0) return false;
        if (direction < 0) return !IsAtSequenceStart();
        if (direction > 0) return !IsAtSequenceEnd();
        return false;
    }

    private void UpdateFrameStepButtons()
    {
        if (PreviousFrameButton == null || NextFrameButton == null) return;
        PreviousFrameButton.IsEnabled = CanStepFrame(-1);
        NextFrameButton.IsEnabled = CanStepFrame(1);
    }

    private void OnPreviousFrameClick(object sender, RoutedEventArgs e) => StepFrame(-1);
    private void OnNextFrameClick(object sender, RoutedEventArgs e) => StepFrame(1);

    public async void StepFrame(int direction)
    {
        if (direction == 0 || _clips.Count == 0 || _frameStepInFlight) return;
        int dir = direction < 0 ? -1 : 1;

        if (_isPlaying)
            SetPreviewPlaying(false, capturePosition: true);

        if (!CanStepFrame(dir))
        {
            UpdateFrameStepButtons();
            return;
        }

        // Determine current clip (handle exact join boundary carefully).
        TimelineClip currentClip;
        int clipIdx;
        int? knownIndex = null;

        if (_lastSteppedFrame is { } stepped &&
            _clips.Contains(stepped.Clip) &&
            Math.Abs(_editedPlayhead - stepped.EditedTime) <= FrameTimeTolerance)
        {
            currentClip = stepped.Clip;
            clipIdx = _clips.IndexOf(currentClip);
            knownIndex = stepped.Index;
        }
        else
        {
            currentClip = ClipAt(_editedPlayhead);
            clipIdx = _clips.IndexOf(currentClip);
        }

        // Ensure actual frame timestamps are loaded before stepping (never approximate VFR with fixed FPS).
        if (currentClip.FrameTimes is not { Length: > 0 })
        {
            _frameStepInFlight = true;
            double[]? loaded;
            try
            {
                loaded = await EnsureFrameTimesLoaded(currentClip);
            }
            finally
            {
                _frameStepInFlight = false;
            }
            if (loaded is not { Length: > 0 } || !_clips.Contains(currentClip))
            {
                if (currentClip.FrameTimesFailed)
                    SetPreviewStatus(ExportTools.FfprobeAvailable
                        ? "Couldn’t read frame timestamps for this video."
                        : "FFprobe is required for frame-accurate stepping.");
                UpdateFrameStepButtons();
                return;
            }
            // Re-verify index after async probe.
            clipIdx = _clips.IndexOf(currentClip);
            knownIndex = null;
        }

        double[] times = currentClip.FrameTimes!;
        var (first, last) = RetainedFrameRange(currentClip, times);
        int idx = knownIndex is { } k && k >= first && k <= last
            ? k
            : FindCurrentFrameIndex(times, currentClip.SourceTime(_editedPlayhead), first, last);

        TimelineClip targetClip = currentClip;
        int targetIdx = idx + dir;

        if (targetIdx < first)
        {
            if (clipIdx <= 0)
            {
                UpdateFrameStepButtons();
                return;
            }
            targetClip = _clips[clipIdx - 1];
            if (targetClip.FrameTimes is not { Length: > 0 })
            {
                _frameStepInFlight = true;
                double[]? prevLoaded;
                try { prevLoaded = await EnsureFrameTimesLoaded(targetClip); }
                finally { _frameStepInFlight = false; }
                if (prevLoaded is not { Length: > 0 } || !_clips.Contains(targetClip))
                {
                    if (targetClip.FrameTimesFailed)
                        SetPreviewStatus(ExportTools.FfprobeAvailable
                            ? "Couldn’t read frame timestamps for this video."
                            : "FFprobe is required for frame-accurate stepping.");
                    UpdateFrameStepButtons();
                    return;
                }
            }
            var (_, prevLast) = RetainedFrameRange(targetClip, targetClip.FrameTimes!);
            targetIdx = prevLast;
        }
        else if (targetIdx > last)
        {
            if (clipIdx >= _clips.Count - 1)
            {
                UpdateFrameStepButtons();
                return;
            }
            targetClip = _clips[clipIdx + 1];
            if (targetClip.FrameTimes is not { Length: > 0 })
            {
                _frameStepInFlight = true;
                double[]? nextLoaded;
                try { nextLoaded = await EnsureFrameTimesLoaded(targetClip); }
                finally { _frameStepInFlight = false; }
                if (nextLoaded is not { Length: > 0 } || !_clips.Contains(targetClip))
                {
                    if (targetClip.FrameTimesFailed)
                        SetPreviewStatus(ExportTools.FfprobeAvailable
                            ? "Couldn’t read frame timestamps for this video."
                            : "FFprobe is required for frame-accurate stepping.");
                    UpdateFrameStepButtons();
                    return;
                }
            }
            var (nextFirst, _) = RetainedFrameRange(targetClip, targetClip.FrameTimes!);
            targetIdx = nextFirst;
        }

        double targetSourceTime = targetClip.FrameTimes![targetIdx];
        double targetEditedTime = FrameEditedTime(targetClip, targetSourceTime);

        _lastSteppedFrame = (targetClip, targetIdx, targetEditedTime);
        _seekingViaFrameStep = true;
        try
        {
            SeekPreview(targetEditedTime);
        }
        finally
        {
            _seekingViaFrameStep = false;
        }

        ShowTimestampBriefly();
        UpdateFrameStepButtons();
    }
}
