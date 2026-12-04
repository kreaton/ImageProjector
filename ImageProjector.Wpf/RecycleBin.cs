using System.IO;
using System.Runtime.InteropServices;

namespace ImageProjector.Wpf;

/// <summary>Moves files to the Recycle Bin, so a picture deleted by mistake can be restored.</summary>
internal static class RecycleBin
{
    private const uint FO_DELETE = 3;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    /// <summary>Recycles one file. Returns false, with the reason, if it couldn't.</summary>
    public static bool TrySend(string path, IntPtr owner, out string? error)
    {
        error = null;
        if (!File.Exists(path))
        {
            error = "it was already gone";
            return false;
        }
        var op = new SHFILEOPSTRUCT
        {
            hwnd = owner,
            wFunc = FO_DELETE,
            pFrom = Path.GetFullPath(path) + "\0\0", // the list ends with two nulls
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
        };
        var result = SHFileOperation(ref op);
        if (result != 0 || op.fAnyOperationsAborted != 0 || File.Exists(path))
        {
            error = result != 0 ? $"Windows said no (code {result}); the file may be open in another program" : "it wasn't deleted";
            return false;
        }
        return true;
    }
}
