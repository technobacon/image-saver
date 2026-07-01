using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace ImageSaver;

// Browsers hand over dragged/copied on-page images as "virtual files" (CFSTR_FILEDESCRIPTORW +
// CFSTR_FILECONTENTS) instead of a real file path or a plain bitmap, since the image only exists
// as bytes the browser holds, not a file on disk. This reads that OLE data so those drags work
// the same way a local file drop does.
internal static class VirtualFileDataExtractor
{
    private const string CfFileGroupDescriptorW = "FileGroupDescriptorW";
    private const string CfFileContents = "FileContents";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FILEDESCRIPTOR
    {
        public uint dwFlags;
        public Guid clsid;
        public int cx;
        public int cy;
        public int x;
        public int y;
        public uint dwFileAttributes;
        public FILETIME ftCreationTime;
        public FILETIME ftLastAccessTime;
        public FILETIME ftLastWriteTime;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string cFileName;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern UIntPtr GlobalSize(IntPtr hMem);

    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM pmedium);

    public static bool IsAvailable(System.Windows.Forms.IDataObject? data) =>
        data is not null && data.GetDataPresent(CfFileGroupDescriptorW);

    public static List<(string FileName, byte[] Bytes)> Extract(System.Windows.Forms.IDataObject data)
    {
        var result = new List<(string, byte[])>();

        if (data is not System.Runtime.InteropServices.ComTypes.IDataObject comData)
        {
            return result;
        }

        var names = ReadFileNames(comData);
        for (var i = 0; i < names.Count; i++)
        {
            try
            {
                result.Add((names[i], ReadFileContents(comData, i)));
            }
            catch
            {
                // Skip items whose contents could not be read (unsupported source format, etc.).
            }
        }

        return result;
    }

    private static List<string> ReadFileNames(System.Runtime.InteropServices.ComTypes.IDataObject comData)
    {
        var names = new List<string>();
        var formatEtc = new FORMATETC
        {
            cfFormat = (short)DataFormats.GetFormat(CfFileGroupDescriptorW).Id,
            ptd = IntPtr.Zero,
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL,
        };

        comData.GetData(ref formatEtc, out var medium);
        try
        {
            var ptr = GlobalLock(medium.unionmember);
            if (ptr == IntPtr.Zero)
            {
                return names;
            }

            try
            {
                var count = Marshal.ReadInt32(ptr);
                var itemSize = Marshal.SizeOf<FILEDESCRIPTOR>();
                for (var i = 0; i < count; i++)
                {
                    var itemPtr = IntPtr.Add(ptr, 4 + (i * itemSize));
                    var descriptor = Marshal.PtrToStructure<FILEDESCRIPTOR>(itemPtr);
                    names.Add(descriptor.cFileName);
                }
            }
            finally
            {
                GlobalUnlock(medium.unionmember);
            }
        }
        finally
        {
            ReleaseStgMedium(ref medium);
        }

        return names;
    }

    private static byte[] ReadFileContents(System.Runtime.InteropServices.ComTypes.IDataObject comData, int index)
    {
        var formatEtc = new FORMATETC
        {
            cfFormat = (short)DataFormats.GetFormat(CfFileContents).Id,
            ptd = IntPtr.Zero,
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = index,
            tymed = TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL,
        };

        comData.GetData(ref formatEtc, out var medium);
        try
        {
            return medium.tymed switch
            {
                TYMED.TYMED_ISTREAM => ReadFromStream(medium.unionmember),
                TYMED.TYMED_HGLOBAL => ReadFromHGlobal(medium.unionmember),
                _ => throw new NotSupportedException($"Unsupported TYMED {medium.tymed}"),
            };
        }
        finally
        {
            ReleaseStgMedium(ref medium);
        }
    }

    private static byte[] ReadFromStream(IntPtr streamPtr)
    {
        var stream = (IStream)Marshal.GetObjectForIUnknown(streamPtr);
        try
        {
            stream.Stat(out var stat, 0);
            var length = (int)stat.cbSize;
            var buffer = new byte[length];
            var bytesReadPtr = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                stream.Read(buffer, length, bytesReadPtr);
            }
            finally
            {
                Marshal.FreeHGlobal(bytesReadPtr);
            }

            return buffer;
        }
        finally
        {
            Marshal.ReleaseComObject(stream);
        }
    }

    private static byte[] ReadFromHGlobal(IntPtr hGlobal)
    {
        var ptr = GlobalLock(hGlobal);
        if (ptr == IntPtr.Zero)
        {
            return Array.Empty<byte>();
        }

        try
        {
            var size = (int)GlobalSize(hGlobal);
            var buffer = new byte[size];
            Marshal.Copy(ptr, buffer, 0, size);
            return buffer;
        }
        finally
        {
            GlobalUnlock(hGlobal);
        }
    }
}
