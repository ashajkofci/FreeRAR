using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using SharpCompress.Crypto;

namespace FreeRAR;

internal static class ArchiveActions
{
    public static string Comment(string path, Job job, string password)
    {
        if (Formats.Suffix(path) == ".rar") return RarEngine.Info(path, password, job).Comment;
        if (Formats.Suffix(path) != ".zip") throw new IOException(L.T("Comments require a ZIP or RAR archive."));
        using var zip = new ICSharpCode.SharpZipLib.Zip.ZipFile(path);
        return zip.ZipFileComment;
    }

    // Main archive flag 0x10 in the published RAR 5 format. Do not change protected blocks.
    public static void Lock(string path, Job job)
    {
        var info = RarEngine.Info(path, null, job);
        if (info.Locked || info.Protected || info.Split || info.Hidden)
            throw new IOException(L.T("Lock requires an unlocked, single RAR 5 archive without recovery or encrypted headers."));
        Paths.Publish(path, true, temp =>
        {
            using (var source = new SourceFile(path, job))
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new BinaryWriter(file))
            {
                var reader = new BinaryReader(source);
                var signature = reader.ReadBytes(8);
                if (!signature.SequenceEqual(new byte[] { 82, 97, 114, 33, 26, 7, 1, 0 }))
                    throw new InvalidDataException(L.T("This command requires RAR 5."));
                uint originalCrc = reader.ReadUInt32();
                long start = source.Position;
                int Number()
                {
                    int value = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        byte part = reader.ReadByte();
                        value |= (part & 127) << (7 * i);
                        if (part < 128) return value;
                    }
                    throw new InvalidDataException(L.T("Invalid RAR header."));
                }
                int length = Number();
                long end = source.Position + length;
                if (length > 2097152 || end > source.Length || Number() != 1) throw new InvalidDataException(L.T("Invalid main header."));
                int flags = Number();
                if ((flags & 1) != 0) Number();
                int index = (int)(source.Position - start);
                if (source.Position >= end) throw new InvalidDataException(L.T("Invalid archive flags."));
                source.Position = start;
                byte[] bytes = reader.ReadBytes((int)(end - start));
                uint Crc()
                {
                    using var sink = new Crc32Stream(Stream.Null);
                    sink.Write(bytes, 0, bytes.Length);
                    return sink.Crc;
                }
                if (Crc() != originalCrc) throw new InvalidDataException(L.T("Header CRC mismatch."));
                bytes[index] |= 16;
                writer.Write(signature);
                writer.Write(Crc());
                writer.Write(bytes);
                source.CopyTo(file);
            }
            if (!RarEngine.Info(temp, null, job).Locked) throw new IOException(L.T("Unable to verify the lock."));
            new ArchiveReader(temp).Test(job);
            Origin.Apply(temp, Origin.Read(path));
        });
    }

    public static void SelfExtracting(ArchiveReader reader, string output, Job job)
    {
        if (reader.List(job).Any(m => m.Encrypted))
            throw new IOException(L.T("Extract encrypted data separately before creating an unencrypted self-extractor."));
        Paths.Publish(output, false, temp =>
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                // The user's new executable must not inherit the release signature.
                using var stub = typeof(ArchiveActions).Assembly.GetManifestResourceStream("FreeRAR.Sfx.exe");
                stub.CopyTo(file);
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true, Encoding.UTF8))
                    reader.CopyToZip(zip, job);
                file.Position = 0;
                using var hash = SHA256.Create();
                byte[] digest = hash.ComputeHash(file);
                file.Write(digest, 0, digest.Length);
            }
            Origin.Apply(temp, Origin.Read(reader.FileName));
        });
    }
}

internal sealed class Scanner : IDisposable
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("amsi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int AmsiInitialize(string name, out IntPtr context);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("amsi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int AmsiScanBuffer(IntPtr context, byte[] bytes, uint length, string name, IntPtr session, out int result);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("amsi.dll", ExactSpelling = true)]
    static extern void AmsiUninitialize(IntPtr context);
    readonly IntPtr context;
    public Scanner() => Marshal.ThrowExceptionForHR(AmsiInitialize("FreeRAR", out context));
    public void Dispose() => AmsiUninitialize(context);

    public string Scan(string name, byte[] bytes)
    {
        if (bytes.Length == 0) return null;
        Marshal.ThrowExceptionForHR(AmsiScanBuffer(context, bytes, (uint)bytes.Length, name, IntPtr.Zero, out int result));
        if (result >= 32768) return L.T("Threat reported  •  ") + name;
        if (result >= 16384 && result <= 20479) return L.T("Blocked by policy  •  ") + name;
        return null;
    }
}
