using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static REViceEditor.Controls.MediaFoundationInterop;

namespace REViceEditor.Controls;

/// <summary>Samples local video files with a dedicated Windows Media Foundation Source Reader.</summary>
internal static class VideoThumbnailReader
{
    internal const int SlotCount = 16;
    private const int MaximumEdge = 192;
    private const uint MediaFoundationVersion = 0x00020070;

    public static void Read(string path, TimeSpan duration, int[] slots, Action<int, BitmapSource> publish, CancellationToken cancellationToken)
    {
        MFStartup(MediaFoundationVersion, 0);
        Attributes? attributes = null;
        SourceReader? reader = null;
        var clock = Stopwatch.StartNew();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            MFCreateAttributes(out attributes, 1);
            attributes.SetUInt32(AdvancedVideoProcessing, 1);
            MFCreateSourceReaderFromURL(path, attributes, out reader);
            reader.SetStreamSelection(AllStreams, false);
            reader.SetStreamSelection(FirstVideoStream, true);
            if (duration == TimeSpan.Zero)
            {
                reader.GetPresentationAttribute(-1, PresentationDuration, out var value);
                try
                {
                    if (value.Type is not (20 or 21) || value.Ticks <= 0)
                        throw new InvalidDataException("The source has no thumbnail duration.");
                    duration = TimeSpan.FromTicks(value.Ticks);
                }
                finally { PropVariantClear(ref value); }
            }
            ConfigureOutput(reader);
            Trace.WriteLine($"Thumbnails {Path.GetFileName(path)} reader ready {clock.ElapsedMilliseconds} ms");
            long previous = -1;
            long sequentialWindow = TimeSpan.TicksPerSecond;
            foreach (int slot in slots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                long ticks = (long)(duration.Ticks / (double)SlotCount * (slot + 0.5));
                // Seek near the midpoint, but accept an earlier frame inside the same tile.
                long earliest = duration.Ticks / SlotCount * slot;
                bool seek = previous < 0 || earliest <= previous || ticks - previous > sequentialWindow;
                if (seek)
                    reader.SetCurrentPosition(Guid.Empty, new SeekPosition { Type = 20, Ticks = ticks });
                var frame = ReadFrame(reader, earliest, out previous, out long firstDecoded, cancellationToken);
                // On a long GOP, advancing from the previous tile avoids decoding the same prefix again.
                if (seek && firstDecoded >= 0)
                    sequentialWindow = (ticks - firstDecoded > 2 * TimeSpan.TicksPerSecond ? 8 : 1) * TimeSpan.TicksPerSecond;
                if (frame != null)
                    publish(slot, frame);
            }
        }
        finally
        {
            Release(reader);
            Release(attributes);
            MFShutdown();
            Trace.WriteLine($"Thumbnails {Path.GetFileName(path)} reader released {clock.ElapsedMilliseconds} ms");
        }
    }

    private static void ConfigureOutput(SourceReader reader)
    {
        reader.GetNativeMediaType(FirstVideoStream, 0, out var nativeType);
        try
        {
            var (width, height) = GetSize(nativeType);
            var (smallWidth, smallHeight) = FitThumbnail(width, height);
            MFCreateMediaType(out var output);
            try
            {
                var attributes = (Attributes)output;
                attributes.SetGuid(MajorType, Video);
                attributes.SetGuid(Subtype, Rgb32);
                attributes.SetUInt64(FrameSize, ((ulong)smallWidth << 32) | (uint)smallHeight);
                try
                {
                    reader.SetCurrentMediaType(FirstVideoStream, 0, output);
                }
                catch (COMException) when (smallWidth != width || smallHeight != height)
                {
                    // Some transforms only negotiate source-sized RGB. CopyPixels downsizes those frames.
                    attributes.DeleteItem(FrameSize);
                    reader.SetCurrentMediaType(FirstVideoStream, 0, output);
                }
            }
            finally { Release(output); }
        }
        finally { Release(nativeType); }
    }

    private static BitmapSource? ReadFrame(SourceReader reader, long ticks, out long position, out long firstDecoded,
        CancellationToken cancellationToken)
    {
        Sample? preceding = null;
        position = -1;
        firstDecoded = -1;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                reader.ReadSample(FirstVideoStream, 0, out _, out uint flags, out long timestamp, out var sample);
                if (sample != null)
                {
                    position = timestamp;
                    if (firstDecoded < 0) firstDecoded = timestamp;
                    Release(preceding);
                    preceding = sample;
                }
                if ((flags & ReaderError) != 0)
                    throw new InvalidDataException("The thumbnail reader reported a video stream error.");
                if ((flags & EndOfStream) != 0 || (sample != null && timestamp >= ticks))
                    return preceding == null ? null : CopyFrame(reader, preceding);
            }
        }
        finally { Release(preceding); }
    }

    private static BitmapSource CopyFrame(SourceReader reader, Sample sample)
    {
        reader.GetCurrentMediaType(FirstVideoStream, out var type);
        try
        {
            var (width, height) = GetSize(type);
            sample.ConvertToContiguousBuffer(out var buffer);
            try
            {
                if (buffer is MediaBuffer2D buffer2D)
                {
                    buffer2D.Lock2D(out nint scanline, out int stride);
                    try { return CopyPixels(scanline, stride, width, height); }
                    finally { buffer2D.Unlock2D(); }
                }

                int pitch = ((Attributes)type).GetUInt32(DefaultStride, out uint value) >= 0
                    ? unchecked((int)value) : checked(width * 4);
                buffer.Lock(out nint data, out _, out uint length);
                try
                {
                    long rowBytes = Math.Abs((long)pitch);
                    if (rowBytes * (height - 1) + width * 4L > length)
                        throw new InvalidDataException("The thumbnail video buffer is incomplete.");
                    nint topRow = pitch < 0 ? data + checked((int)(rowBytes * (height - 1))) : data;
                    return CopyPixels(topRow, pitch, width, height);
                }
                finally { buffer.Unlock(); }
            }
            finally { Release(buffer); }
        }
        finally { Release(type); }
    }

    private static BitmapSource CopyPixels(nint scanline, int stride, int sourceWidth, int sourceHeight)
    {
        if (scanline == 0 || Math.Abs((long)stride) < sourceWidth * 4L)
            throw new InvalidDataException("The thumbnail video buffer has an invalid stride.");

        var (width, height) = FitThumbnail(sourceWidth, sourceHeight);
        var pixels = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            nint row = scanline + checked((int)((long)y * sourceHeight / height * stride));
            if (width == sourceWidth)
                Marshal.Copy(row, pixels, y * width, width);
            else
                for (int x = 0; x < width; x++)
                    pixels[y * width + x] = Marshal.ReadInt32(row, checked((int)((long)x * sourceWidth / width * 4)));
        }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static (int Width, int Height) GetSize(MediaType type)
    {
        ((Attributes)type).GetUInt64(FrameSize, out ulong size);
        int width = unchecked((int)(size >> 32));
        int height = unchecked((int)size);
        if (width <= 0 || height <= 0)
            throw new InvalidDataException("The video decoder returned invalid thumbnail dimensions.");
        return (width, height);
    }

    private static (int Width, int Height) FitThumbnail(int width, int height)
    {
        double scale = Math.Min(1, MaximumEdge / (double)Math.Max(width, height));
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    private static void Release(object? value)
    {
        if (value != null)
            Marshal.ReleaseComObject(value);
    }
}
