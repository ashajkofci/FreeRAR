using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace FreeRAR;

// Keep estimates separate from Job.Bytes. Skipped entries, compressed input
// and time spent waiting for the user must never inflate the transfer rate.
internal sealed class ExtractionMeter
{
    sealed class Part(string path)
    {
        public readonly string Name = Path.GetFileName(path);
        public readonly bool Indexed = Formats.Suffix(path) is ".rar" or ".zip" or ".7z" or ".tar" or ".jar" or ".zipx";
        public long Packed, Files;
        public long Size = -1;
        public long Weight => Size < 0 ? Packed : Size;
    }

    readonly object sync = new();
    Part[] parts;
    Func<Member, bool> filter;
    int index = -1;
    long start, skipped, input, files, resolved;
    long gzipSize, tarPosition;
    double finished, total;
    bool estimated, complete;

    public void Prepare(Job job, string[] paths, string password, Func<Member, bool> select)
    {
        filter = select;
        var plan = paths.Select(p => new Part(p)).ToArray();
        // The first archive supplies its directory as it opens. Look ahead only
        // for subsequent indexed archives, never decompress a stream for an ETA.
        for (int i = 0; i < plan.Length; i++)
        {
            job.Check();
            try
            {
                plan[i].Packed = new FileInfo(paths[i]).Length;
                if (i > 0 && plan[i].Indexed)
                    plan[i].Size = SizeOf(plan[i], new ArchiveReader(paths[i], password).List(job.Fork()), job);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
                NotSupportedException or SharpCompress.Common.SharpCompressException || ArchiveReader.NeedsPassword(e))
            {
                // Estimation must not move an error or password prompt ahead of earlier archives.
                job.Check();
            }
        }
        lock (sync)
        {
            parts = plan;
            total = plan.Sum(p => (double)p.Weight);
            files = plan.Sum(p => p.Files);
            estimated = plan.Any(p => p.Size < 0);
        }
    }

    public void Begin(int next, long bytes)
    {
        lock (sync)
        {
            if (index >= 0) finished += parts[index].Weight;
            index = next;
            start = bytes;
            skipped = 0;
            gzipSize = tarPosition = 0;
            Interlocked.Exchange(ref input, 0);
        }
    }

    long SizeOf(Part part, IEnumerable<Member> entries, Job job)
    {
        long sum = 0, count = 0;
        foreach (var entry in entries)
        {
            job.Check();
            if (entry.Folder || filter?.Invoke(entry) == false) continue;
            if (entry.Size < 0 || entry.Size > long.MaxValue - sum) return -1;
            sum += entry.Size;
            count++;
        }
        part.Files = count;
        return sum;
    }

    // Called from the reader thread before visiting any entries.
    public bool NeedsCatalog => index >= 0 && parts[index].Indexed && parts[index].Size < 0;

    public void Catalog(IEnumerable<Member> entries, Job job)
    {
        if (!NeedsCatalog) return;
        var part = parts[index];
        long bytes = SizeOf(part, entries, job);
        lock (sync)
        {
            files += part.Files;
            total -= part.Weight;
            part.Size = bytes;
            total += part.Weight;
            estimated = parts.Any(p => p.Size < 0);
        }
    }

    public void Input(int count)
    {
        if (index >= 0 && !parts[index].Indexed) Interlocked.Add(ref input, count);
    }

    // Gzip's stored size wraps at 4 GiB. Bound the estimate by both compressed
    // input and decoded output so buffering or wraparound cannot finish it early.
    public void Gzip(long size, bool tar)
    {
        lock (sync)
        {
            gzipSize = (uint)size;
            tarPosition = tar ? 0 : -1;
        }
    }

    public void TarPosition(long position) => Interlocked.Exchange(ref tarPosition, position);

    public void Skip(long size)
    {
        Resolved();
        if (size > 0) lock (sync) skipped += size;
    }

    public void Resolved() => Interlocked.Increment(ref resolved);

    public void Finish() { lock (sync) complete = true; }

    internal (string archive, int percent, bool estimate, double done, double total, double remaining)
        Read(long bytes, double seconds)
    {
        lock (sync)
        {
            if (index < 0) return ("", -1, true, bytes, 0, -1);
            var part = parts[index];
            string title = parts.Length > 1 ? $"{index + 1} / {parts.Length}     {part.Name}" : part.Name;
            double local = part.Size >= 0 ? bytes - start + skipped : Interlocked.Read(ref input);
            if (gzipSize > 0)
            {
                long tar = Interlocked.Read(ref tarPosition);
                local = Math.Min(local, part.Weight * (double)(tar < 0 ? bytes - start : tar) / gzipSize);
            }
            double done = finished + Math.Min(part.Weight, Math.Max(0, local));
            if (complete) return (title, 100, estimated, total, total, 0);
            if (total == 0 && !estimated && files > 0)
            {
                double count = Interlocked.Read(ref resolved);
                return (title, (int)Math.Min(99, 100 * count / files), false, 0, 0,
                    count > 0 && count < files ? seconds * (files - count) / count : -1);
            }
            if (total <= 0 || NeedsCatalog) return (title, -1, true, bytes, 0, -1);
            int percent = (int)Math.Min(99, Math.Floor(100 * done / total));
            double rate = seconds > 0 ? (estimated ? done : bytes) / seconds : 0;
            double remaining = rate > 0 && seconds >= 0.5 && done < total ? (total - done) / rate : -1;
            return (title, percent, estimated, done, total, remaining);
        }
    }
}
