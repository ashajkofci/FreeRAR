using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FreeRAR;

// Only the container's own Windows zone is propagated. Archive entries cannot name streams.
internal static class Origin
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security,
        FileMode mode, uint attributes, IntPtr template);

    [StructLayout(LayoutKind.Sequential)]
    struct FileBasicInfo
    {
        public long CreationTime, LastAccessTime, LastWriteTime, ChangeTime;
        public uint Attributes;
    }

    [DllImport("kernel32.dll")]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass,
        out FileBasicInfo info, int size);

    // Restoring an archive timestamp changes NTFS ChangeTime even when the
    // new file has exactly the old size and last-write time.
    public static long? ChangeTime(string path)
    {
        using var handle = CreateFile(path, 0x80 /* FILE_READ_ATTRIBUTES */, FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        return !handle.IsInvalid && GetFileInformationByHandleEx(handle, 0 /* FileBasicInfo */,
            out var info, Marshal.SizeOf<FileBasicInfo>()) ? info.ChangeTime : null;
    }

    static FileStream Open(string path, bool write)
    {
        var handle = CreateFile(Path.GetFullPath(path) + ":Zone.Identifier", write ? 0x40000000u : 0x80000000u,
            FileShare.Read, IntPtr.Zero, write ? FileMode.Create : FileMode.Open, 0, IntPtr.Zero);
        if (!handle.IsInvalid) return new FileStream(handle, write ? FileAccess.Write : FileAccess.Read);
        int error = Marshal.GetLastWin32Error();
        handle.Dispose();
        // Filesystems without named streams, or an archive without a zone.
        if ((!write && error == 2) || error is 1 or 50 or 123) return null;
        throw new IOException(L.T("Cannot access the file's download zone."), new Win32Exception(error));
    }

    public static byte[] Read(string path)
    {
        using var input = Open(path, false);
        if (input == null) return null;
        if (input.Length > 65536) throw new IOException(L.T("Unexpectedly large download zone."));
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        return buffer.ToArray();
    }

    public static void Apply(string path, byte[] zone)
    {
        if (zone == null) return;
        using var output = Open(path, true);
        output?.Write(zone, 0, zone.Length);
    }
}
