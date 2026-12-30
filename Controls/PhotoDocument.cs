using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using REViceEditor.Export;

namespace REViceEditor.Controls;

internal sealed class PhotoDocument
{
    internal const string OpenPatterns =
        "*.jpg;*.jpeg;*.jpe;*.jfif;*.png;*.bmp;*.dib;*.gif;*.tif;*.tiff;*.wdp;*.jxr;*.heic;*.heif;*.avif;*.webp;*.dng;*.arw;*.cr2;*.cr3;*.nef;*.nrw;*.orf;*.raf;*.rw2;*.pef;*.raw;*.ico";
    private readonly long _length;
    private readonly DateTime _writeTime;
    private readonly string? _encoderFormat;
    private readonly Lazy<byte[]> _previewPng;

    private PhotoDocument(string path, FileInfo file, BitmapSource preview, int width, int height,
        int frameCount, string? encoderFormat, bool highPrecision)
    {
        Path = path;
        _length = file.Length;
        _writeTime = file.LastWriteTimeUtc;
        Preview = preview;
        Width = width;
        Height = height;
        FrameCount = frameCount;
        HighPrecision = highPrecision;
        _encoderFormat = encoderFormat;
        _previewPng = new Lazy<byte[]>(() => EncodePng(preview));
    }

    internal string Path { get; }
    internal BitmapSource Preview { get; }
    internal int Width { get; }
    internal int Height { get; }
    internal int FrameCount { get; }
    internal bool HighPrecision { get; }

    internal static PhotoDocument Open(string path, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        var file = new FileInfo(path);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnDemand);
        var frame = decoder.Frames[0];
        int width = frame.PixelWidth, height = frame.PixelHeight;
        bool highPrecision = frame.Format.BitsPerPixel > 32 || frame.Format == PixelFormats.Gray16 ||
            frame.Format == PixelFormats.Gray32Float || frame.Format == PixelFormats.Bgr101010;
        int orientation = ReadOrientation(frame);
        var format = decoder switch
        {
            JpegBitmapDecoder => "jpg",
            PngBitmapDecoder => "png",
            BmpBitmapDecoder when frame.Format == PixelFormats.Bgr24 || frame.Format == PixelFormats.Bgr32 => "bmp",
            TiffBitmapDecoder => "tiff",
            WmpBitmapDecoder => "jxr",
            _ => null
        };
        int count = decoder.Frames.Count;
        // WIC can expose only the default image of animated PNG files.
        if (count == 1 && decoder is PngBitmapDecoder) count = ReadPngFrameCount(stream);
        token.ThrowIfCancellationRequested();

        using var previewStream = File.OpenRead(path);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = previewStream;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        const int maxPreviewSize = 1280;
        if (width >= height && width > maxPreviewSize) bitmap.DecodePixelWidth = maxPreviewSize;
        else if (height > maxPreviewSize) bitmap.DecodePixelHeight = maxPreviewSize;
        bitmap.EndInit();
        double previewScale = Math.Min(1, (double)maxPreviewSize / Math.Max(width, height));
        if (Math.Abs(bitmap.PixelWidth - Math.Max(1, width * previewScale)) > 1 ||
            Math.Abs(bitmap.PixelHeight - Math.Max(1, height * previewScale)) > 1)
            throw new InvalidDataException("The Windows codec did not decode the image at the expected dimensions.");
        var oriented = Orient(bitmap, orientation);
        var bgra = new FormatConvertedBitmap(oriented, PixelFormats.Bgra32, null, 0);
        int stride = checked(bgra.PixelWidth * 4);
        var bytes = new byte[checked(stride * bgra.PixelHeight)];
        bgra.CopyPixels(bytes, stride, 0);
        // The preview layout and crop handles use pixel proportions, independent of metadata DPI.
        var preview = BitmapSource.Create(bgra.PixelWidth, bgra.PixelHeight, 96, 96, PixelFormats.Bgra32, null, bytes, stride);
        preview.Freeze();
        token.ThrowIfCancellationRequested();
        return new PhotoDocument(path, file, preview, orientation >= 5 ? height : width,
            orientation >= 5 ? width : height, count, format, highPrecision);
    }

    internal (string Extension, string? Notice) SaveFormat(bool edited)
    {
        string original = System.IO.Path.GetExtension(Path).TrimStart('.').ToLowerInvariant();
        if (!edited) return (original.Length > 0 ? original : _encoderFormat ?? "img", null);
        if (FrameCount > 1)
            return ("png", $"This file contains {FrameCount} frames or pages. Save will create a PNG of the edited first image only.");
        if (_encoderFormat == null)
            return ("png", "This format cannot be saved with edits while preserving image quality and transparency. Save will create a PNG copy.");

        bool originalMatches = _encoderFormat switch
        {
            "jpg" => original is "jpg" or "jpeg" or "jpe" or "jfif",
            "tiff" => original is "tif" or "tiff",
            "jxr" => original is "jxr" or "wdp",
            _ => original == _encoderFormat
        };
        return (originalMatches ? original : _encoderFormat, null);
    }

    internal async Task<BitmapSource> AdjustPreviewAsync(string grade, CancellationToken token)
    {
        byte[] rendered = await ExportTools.RenderPhotoPngAsync(_previewPng.Value, grade, CropState.Default,
            FilterLooks.Original, 100, token).ConfigureAwait(false);
        return DecodePng(rendered);
    }

    internal static bool NeedsEffects(string grade, CropState crop, string look, double intensity) =>
        grade.Length > 0 || FilterLooks.IsApplied(look, intensity) ||
        crop.Straighten != 0 || crop.Vertical != 0 || crop.Horizontal != 0;

    internal async Task SaveAsync(string destination, bool edited, string grade, CropState crop, string look,
        double intensity, CancellationToken token)
    {
        using var source = File.OpenRead(Path);
        if (source.Length != _length || File.GetLastWriteTimeUtc(Path) != _writeTime)
            throw new IOException("The original image changed on disk. Reopen it before saving a copy.");
        string staging = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(destination)!, $".revice-{Guid.NewGuid():N}.tmp");
        try
        {
            if (!edited)
            {
                using var output = File.Open(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await source.CopyToAsync(output, token).ConfigureAwait(false);
            }
            else
            {
                await SaveEditedAsync(source, staging, SaveFormat(true).Extension, grade, crop, look, intensity, token)
                    .ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            File.Move(staging, destination);
        }
        finally
        {
            try { File.Delete(staging); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not remove unfinished image: {0}", error.Message);
            }
        }
    }

    private static async Task SaveEditedAsync(Stream source, string staging, string extension, string grade,
        CropState crop, string look, double intensity, CancellationToken token)
    {
        var frame = BitmapDecoder.Create(source,
            BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
        frame.Freeze();
        BitmapMetadata? originalMetadata = null;
        if (extension is "jpg" or "jpeg" or "jpe" or "jfif" or "tiff" or "tif")
            TryMetadata(() =>
            {
                var copy = (frame.Metadata as BitmapMetadata)?.Clone();
                copy?.Freeze();
                originalMetadata = copy;
            });
        BitmapSource pixels = Orient(frame, ReadOrientation(frame));
        bool rgbSource = IsRgb(frame.Format);
        var profiles = rgbSource ? frame.ColorContexts : null;
        if (NeedsEffects(grade, crop, look, intensity))
        {
            // Convert unsupported source pixel models before handing RGB and alpha to the filter graph.
            if (!rgbSource && frame.ColorContexts?.FirstOrDefault() is { } context)
                pixels = new ColorConvertedBitmap(pixels, context, new ColorContext(PixelFormats.Bgra32), PixelFormats.Bgra32);
            else
                pixels = new FormatConvertedBitmap(pixels, PixelFormats.Bgra32, null, 0);
            byte[] result = await ExportTools.RenderPhotoPngAsync(EncodePng(pixels), grade, crop, look, intensity, token)
                .ConfigureAwait(false);
            pixels = DecodePng(result);
        }
        else
        {
            pixels = CropAndTurn(pixels, crop);
        }

        token.ThrowIfCancellationRequested();
        var encoder = extension switch
        {
            "jpg" or "jpeg" or "jpe" or "jfif" => (BitmapEncoder)new JpegBitmapEncoder { QualityLevel = 98 },
            "bmp" => new BmpBitmapEncoder(),
            "tiff" or "tif" => new TiffBitmapEncoder { Compression = TiffCompressOption.Zip },
            "jxr" or "wdp" => new WmpBitmapEncoder { Lossless = true },
            _ => new PngBitmapEncoder()
        };
        var metadata = BuildMetadata(originalMetadata, encoder, pixels.PixelWidth, pixels.PixelHeight);
        encoder.Frames.Add(BitmapFrame.Create(pixels, null, metadata, profiles));
        using var output = File.Open(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        encoder.Save(output);
    }

    private static bool IsRgb(PixelFormat format) => format == PixelFormats.Bgra32 || format == PixelFormats.Pbgra32 ||
        format == PixelFormats.Bgr24 || format == PixelFormats.Bgr32 || format == PixelFormats.Rgb24 ||
        format == PixelFormats.Rgb48 || format == PixelFormats.Rgba64 || format == PixelFormats.Prgba64;

    private static BitmapMetadata? BuildMetadata(BitmapMetadata? original, BitmapEncoder encoder, int width, int height)
    {
        string? format = encoder is JpegBitmapEncoder ? "jpg" : encoder is TiffBitmapEncoder ? "tiff" : null;
        if (format == null) return null;
        var metadata = new BitmapMetadata(format);
        string ifd = format == "jpg" ? "/app1/ifd" : "/ifd";
        TryMetadata(() => metadata.SetQuery($"{ifd}/{{ushort=274}}", (ushort)1));
        TryMetadata(() => metadata.SetQuery($"{ifd}/exif/{{ushort=40962}}", (uint)width));
        TryMetadata(() => metadata.SetQuery($"{ifd}/exif/{{ushort=40963}}", (uint)height));
        if (original != null)
        {
            TryMetadata(() => { if (original.DateTaken is { Length: > 0 } date) metadata.DateTaken = date; });
            TryMetadata(() => { if (original.Title is { Length: > 0 } title) metadata.Title = title; });
            TryMetadata(() => { if (original.Author is { Count: > 0 } author) metadata.Author = author; });
            TryMetadata(() => { if (original.Copyright is { Length: > 0 } rights) metadata.Copyright = rights; });
            TryMetadata(() => { if (original.CameraManufacturer is { Length: > 0 } make) metadata.CameraManufacturer = make; });
            TryMetadata(() => { if (original.CameraModel is { Length: > 0 } model) metadata.CameraModel = model; });
            string sourceIfd = original.Format == "jpg" ? "/app1/ifd" : "/ifd";
            CopyTag("{ushort=306}");
            CopyTag("exif/{ushort=36867}");
            CopyTag("exif/{ushort=36868}");
            CopyTag("exif/{ushort=33434}");
            CopyTag("exif/{ushort=33437}");
            CopyTag("exif/{ushort=34855}");
            CopyTag("exif/{ushort=37386}");

            void CopyTag(string name) => TryMetadata(() =>
            {
                string query = $"{sourceIfd}/{name}";
                if (original.ContainsQuery(query) && original.GetQuery(query) is { } value)
                    metadata.SetQuery($"{ifd}/{name}", value);
            });
        }
        return metadata;
    }

    private static void TryMetadata(Action write)
    {
        try { write(); }
        catch (Exception error) when (error is NotSupportedException or ArgumentException or InvalidOperationException or
                                      System.Runtime.InteropServices.COMException)
        {
            Trace.TraceInformation("Image metadata field unavailable: {0}", error.Message);
        }
    }

    private static int ReadOrientation(BitmapFrame frame)
    {
        int orientation = 1;
        TryMetadata(() =>
        {
            if (frame.Metadata is not BitmapMetadata metadata) return;
            foreach (string query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}", "/ifd/exif/{ushort=274}" })
            {
                if (!metadata.ContainsQuery(query) || metadata.GetQuery(query) is not ushort value || value is < 1 or > 8) continue;
                orientation = value;
                break;
            }
        });
        return orientation;
    }

    private static int ReadPngFrameCount(Stream source)
    {
        source.Position = 8; // PNG signature
        Span<byte> chunk = stackalloc byte[8];
        while (source.Length - source.Position >= chunk.Length)
        {
            source.ReadExactly(chunk);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(chunk);
            if (length + 4L > source.Length - source.Position || chunk[4..].SequenceEqual("IDAT"u8)) break;
            if (length == 8 && chunk[4..].SequenceEqual("acTL"u8))
            {
                source.ReadExactly(chunk);
                uint frames = BinaryPrimitives.ReadUInt32BigEndian(chunk);
                return (int)Math.Clamp(frames, 1, int.MaxValue);
            }
            source.Seek(length + 4L, SeekOrigin.Current);
        }
        return 1;
    }

    private static BitmapSource Orient(BitmapSource bitmap, int orientation) => orientation switch
    {
        2 => Transform(bitmap, new Matrix(-1, 0, 0, 1, 0, 0)),
        3 => Transform(bitmap, new Matrix(-1, 0, 0, -1, 0, 0)),
        4 => Transform(bitmap, new Matrix(1, 0, 0, -1, 0, 0)),
        5 => Transform(bitmap, new Matrix(0, 1, 1, 0, 0, 0)),
        6 => Transform(bitmap, new Matrix(0, 1, -1, 0, 0, 0)),
        7 => Transform(bitmap, new Matrix(0, -1, -1, 0, 0, 0)),
        8 => Transform(bitmap, new Matrix(0, -1, 1, 0, 0, 0)),
        _ => bitmap
    };

    private static BitmapSource Transform(BitmapSource source, Matrix matrix) =>
        new TransformedBitmap(source, new MatrixTransform(matrix));

    private static BitmapSource CropAndTurn(BitmapSource source, CropState crop)
    {
        if (crop.Region != CropRegion.Full)
        {
            int x = Math.Clamp((int)Math.Round(crop.Region.X * source.PixelWidth, MidpointRounding.AwayFromZero), 0, source.PixelWidth - 1);
            int y = Math.Clamp((int)Math.Round(crop.Region.Y * source.PixelHeight, MidpointRounding.AwayFromZero), 0, source.PixelHeight - 1);
            int w = Math.Clamp((int)Math.Round(crop.Region.Width * source.PixelWidth, MidpointRounding.AwayFromZero), 1, source.PixelWidth - x);
            int h = Math.Clamp((int)Math.Round(crop.Region.Height * source.PixelHeight, MidpointRounding.AwayFromZero), 1, source.PixelHeight - y);
            source = new CroppedBitmap(source, new Int32Rect(x, y, w, h));
        }
        source = Orient(source, crop.QuarterTurns switch { 1 => 8, 2 => 3, 3 => 6, _ => 1 });
        return crop.Mirrored ? Orient(source, 2) : source;
    }

    private static byte[] EncodePng(BitmapSource bitmap)
    {
        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap, null, null, null));
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapSource DecodePng(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var bitmap = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        bitmap.Freeze();
        return bitmap;
    }
}
