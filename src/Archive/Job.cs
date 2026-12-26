using System;
using System.IO;
using System.Threading;
using SharpCompress.Crypto;

namespace FreeRAR;

internal sealed class Job(CancellationToken token = default, Action<string> report = null,
    ManualResetEventSlim resume = null)
{
    readonly byte[] buffer = new byte[81920];
    long bytes, itemStart, itemSize = -1;

    public ExtractionMeter Meter { get; set; }
    public long Bytes => Interlocked.Read(ref bytes);
    public int Percent
    {
        get
        {
            long size = Interlocked.Read(ref itemSize);
            long done = Bytes - Interlocked.Read(ref itemStart);
            return size <= 0 ? -1 : (int)Math.Max(0, Math.Min(100, 100.0 * done / size));
        }
    }
    public bool Cancelled => token.IsCancellationRequested;
    public Job Fork() => new(token, resume: resume); // independent copy buffer, shared cancellation and pause
    public CancellationTokenRegistration OnCancel(Action action) => token.Register(action);
    public void Check()
    {
        token.ThrowIfCancellationRequested();
        if (resume != null && !resume.IsSet) resume.Wait(token);
    }
    public void Item(string name, long size = -1)
    {
        Check();
        Interlocked.Exchange(ref itemStart, Bytes);
        Interlocked.Exchange(ref itemSize, size);
        report?.Invoke(name);
    }

    public (long size, uint crc) Copy(Stream input, Stream output, long limit = long.MaxValue)
    {
        using var sink = new Crc32Stream(output);
        long total = 0;
        while (total < limit)
        {
            Check();
            int count = input.Read(buffer, 0, (int)Math.Min(limit - total, buffer.Length));
            if (count == 0) break;
            sink.Write(buffer, 0, count);
            total += count;
            Interlocked.Add(ref bytes, count);
        }
        return (total, sink.Crc);
    }
}

internal sealed class SourceFile(string path, Job job) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
{
    public override int Read(byte[] buffer, int offset, int count)
    {
        job.Check();
        int read = base.Read(buffer, offset, count);
        job.Meter?.Input(read);
        return read;
    }
}
