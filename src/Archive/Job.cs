using System;
using System.IO;
using System.Threading;
using SharpCompress.Crypto;

namespace FreeRAR;

internal sealed class Job(CancellationToken token = default, Action<string> report = null)
{
    readonly byte[] buffer = new byte[81920];

    public bool Cancelled => token.IsCancellationRequested;
    public CancellationTokenRegistration OnCancel(Action action) => token.Register(action);
    public void Check() => token.ThrowIfCancellationRequested();
    public void Item(string name)
    {
        Check();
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
        }
        return (total, sink.Crc);
    }
}

internal sealed class SourceFile(string path, Job job) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
{
    public override int Read(byte[] buffer, int offset, int count)
    {
        job.Check();
        return base.Read(buffer, offset, count);
    }
}
