using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ICSharpCode.SharpZipLib.Zip;
using ICSharpCode.SharpZipLib.Zip.Compression;
using ICSharpCode.SharpZipLib.Zip.Compression.Streams;

namespace FreeRAR;

// Compress independent members into a bounded window. Only the caller writes
// ZIP headers and the central directory, in the original traversal order.
internal sealed class ZipBatch
{
    const int Window = 64;
    const int MaxMember = 256 * 1024;
    readonly (ZipEntry entry, MemoryStream data)[] ready = new (ZipEntry, MemoryStream)[Window];
    readonly (Deflater codec, Job job)[] workers;
    readonly Job job;

    // Passthrough ZIP headers require the final compressed size and CRC. Use
    // a single temporary member on roomy local volumes, otherwise stream.
    public static bool TryLarge(ZipOutputStream zip, ZipEntry entry, SourceFile source, string archive, int level, Job job)
    {
        if (level <= 0 || entry.Size < 8 << 20 || Environment.ProcessorCount < 2) return false;
        string root = Path.GetPathRoot(archive);
        if (root.StartsWith(@"\\")) return false;
        try
        {
            if (new DriveInfo(root).AvailableFreeSpace / 3 < entry.Size) return false;
        }
        catch (IOException) { return false; }
        string spool = Path.ChangeExtension(archive, ".tmp");
        try
        {
            entry.Crc = RarEngine.Deflate(source.Name, spool, level, job);
            using var data = new SourceFile(spool, job);
            if (data.Length >= entry.Size)
            {
                // A compressed representation can expand high-entropy data.
                // The original is still open and protected from concurrent writes.
                entry.CompressionMethod = CompressionMethod.Stored;
                entry.CompressedSize = entry.Size;
                zip.PutNextEntry(entry);
                source.CopyTo(zip);
            }
            else
            {
                entry.CompressedSize = data.Length;
                zip.PutNextPassthroughEntry(entry);
                data.CopyTo(zip);
            }
            zip.CloseEntry();
            return true;
        }
        finally { File.Delete(spool); }
    }

    public ZipBatch(int level, Job job)
    {
        this.job = job;
        workers = new (Deflater, Job)[Math.Min(8, Environment.ProcessorCount)];
        for (int i = 0; i < workers.Length; ++i)
            workers[i] = (new Deflater(level, true), job.Fork());
    }

    public bool TryWrite(ZipOutputStream zip, List<(string path, string key, bool folder)> items, int index)
    {
        int slot = index % Window;
        if (slot == 0)
        {
            int next = -1, length = Math.Min(Window, items.Count - index);
            try
            {
                Parallel.For(0, workers.Length, w =>
                {
                    var (codec, local) = workers[w];
                    int i;
                    while ((i = Interlocked.Increment(ref next)) < length)
                    {
                        local.Check();
                        var item = items[index + i];
                        if (item.folder) continue;
                        using var source = new SourceFile(item.path, local);
                        if (source.Length is 0 or > MaxMember) continue;
                        var data = new MemoryStream((int)source.Length);
                        codec.Reset();
                        var entry = new ZipEntry(item.key) { IsUnicodeText = true,
                            DateTime = File.GetLastWriteTime(item.path), Size = source.Length };
                        using (var deflate = new DeflaterOutputStream(data, codec) { IsStreamOwner = false })
                            entry.Crc = local.Copy(source, deflate).crc;
                        entry.CompressedSize = data.Length;
                        ready[i] = (entry, data);
                    }
                });
            }
            catch (AggregateException e)
            {
                job.Check();
                throw e.Flatten().InnerExceptions[0];
            }
        }

        var (header, payload) = ready[slot];
        if (header == null) return false; // directories, empty and large entries stream normally
        ready[slot] = default;
        job.Check();
        zip.PutNextPassthroughEntry(header);
        payload.WriteTo(zip);
        zip.CloseEntry();
        return true;
    }
}
