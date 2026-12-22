using System.Runtime.InteropServices;

namespace REViceEditor.Controls;

internal static class MediaFoundationInterop
{
    internal const int AllStreams = -2;
    internal const int FirstVideoStream = -4;
    internal const uint ReaderError = 1;
    internal const uint EndOfStream = 2;

    internal static readonly Guid AdvancedVideoProcessing = new("0f81da2c-b537-4672-a8b2-a681b17307a3");
    internal static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    internal static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    internal static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    internal static readonly Guid PresentationDuration = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
    internal static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    internal static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");
    internal static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");

    [DllImport("mfplat.dll", PreserveSig = false)]
    internal static extern void MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll", PreserveSig = false)]
    internal static extern void MFShutdown();

    [DllImport("mfplat.dll", PreserveSig = false)]
    internal static extern void MFCreateAttributes(out Attributes attributes, uint capacity);

    [DllImport("mfplat.dll", PreserveSig = false)]
    internal static extern void MFCreateMediaType(out MediaType type);

    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
    internal static extern void MFCreateSourceReaderFromURL(string path, Attributes attributes, out SourceReader reader);

    [DllImport("ole32.dll")]
    internal static extern int PropVariantClear(ref SeekPosition value);

    // PROPVARIANT with VT_I8. Source Reader uses 100-nanosecond offsets for GUID_NULL.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct SeekPosition
    {
        [FieldOffset(0)] internal ushort Type;
        [FieldOffset(8)] internal long Ticks;
    }

    // The named vtable gaps skip unused methods in the Windows SDK interfaces.
    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface Attributes
    {
        void _VtblGap1_4();
        [PreserveSig] int GetUInt32(in Guid key, out uint value);
        void GetUInt64(in Guid key, out ulong value);
        void _VtblGap2_10();
        void DeleteItem(in Guid key);
        void _VtblGap3_1();
        void SetUInt32(in Guid key, uint value);
        void SetUInt64(in Guid key, ulong value);
        void _VtblGap4_1();
        void SetGuid(in Guid key, in Guid value);
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface MediaType { }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface SourceReader
    {
        void _VtblGap1_1();
        void SetStreamSelection(int streamIndex, [MarshalAs(UnmanagedType.Bool)] bool selected);
        void GetNativeMediaType(int streamIndex, uint typeIndex, out MediaType type);
        void GetCurrentMediaType(int streamIndex, out MediaType type);
        void SetCurrentMediaType(int streamIndex, nint reserved, MediaType type);
        void SetCurrentPosition(in Guid timeFormat, in SeekPosition position);
        void ReadSample(int streamIndex, uint controlFlags, out int actualStreamIndex, out uint streamFlags,
            out long timestamp, out Sample? sample);
        void _VtblGap2_2();
        void GetPresentationAttribute(int streamIndex, in Guid key, out SeekPosition value);
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface Sample
    {
        // IMFAttributes (30 methods) plus the first eight IMFSample members.
        void _VtblGap1_38();
        void ConvertToContiguousBuffer(out MediaBuffer buffer);
    }

    [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface MediaBuffer
    {
        void Lock(out nint data, out uint capacity, out uint length);
        void Unlock();
    }

    [ComImport, Guid("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface MediaBuffer2D
    {
        void Lock2D(out nint scanline, out int stride);
        void Unlock2D();
    }
}
