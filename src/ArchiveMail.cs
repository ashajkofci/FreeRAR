using System;
using System.IO;
using System.Runtime.InteropServices;

namespace FreeRAR;

// No recipients are supplied. The mail client owns the visible compose dialog.
internal static class ArchiveMail
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Attachment
    {
        public uint Reserved, Flags, Position;
        public string Path, Name;
        public IntPtr Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public uint Reserved;
        public IntPtr Subject, Text, Type, Date, Conversation;
        public uint Flags;
        public IntPtr Originator;
        public uint RecipientCount;
        public IntPtr Recipients;
        public uint Count;
        public IntPtr Files;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("mapi32.dll", ExactSpelling = true)]
    static extern uint MAPISendMailW(IntPtr session, IntPtr owner, ref Message message, uint flags, uint reserved);

    public static void Compose(IntPtr owner, string archive)
    {
        var file = new Attachment { Position = uint.MaxValue, Path = archive, Name = Path.GetFileName(archive) };
        var message = new Message { Count = 1, Files = Marshal.AllocHGlobal(Marshal.SizeOf<Attachment>()) };
        try
        {
            Marshal.StructureToPtr(file, message.Files, false);
            const uint dialog = 8, logonUI = 1;
            uint result = MAPISendMailW(IntPtr.Zero, owner, ref message, dialog | logonUI, 0);
            if (result != 0 && result != 1) throw new IOException(L.T("A compatible desktop email app is required.") + $" ({result})");
        }
        finally
        {
            Marshal.DestroyStructure<Attachment>(message.Files);
            Marshal.FreeHGlobal(message.Files);
        }
    }
}
