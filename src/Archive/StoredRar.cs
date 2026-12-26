using System;
using System.IO;
using System.Text;
using SharpCompress.Crypto;

namespace FreeRAR;

// Independent implementation of RAR 5.0, method 0, from https://www.rarlab.com/technote.htm
internal sealed class StoredRar
{
    readonly BinaryWriter output;

    public StoredRar(Stream stream)
    {
        output = new BinaryWriter(stream, Encoding.UTF8, true);
        output.Write(new byte[] { 0x52, 0x61, 0x72, 0x21, 0x1a, 7, 1, 0 });
        Block(new byte[] { 1, 0, 0 });
    }

    static void Vint(BinaryWriter writer, long value)
    {
        while (value >= 128)
        {
            writer.Write((byte)((value & 127) | 128));
            value >>= 7;
        }
        writer.Write((byte)value);
    }

    void Block(byte[] body)
    {
        using var header = new MemoryStream();
        using var writer = new BinaryWriter(header);
        Vint(writer, body.Length);
        writer.Write(body);
        var bytes = header.ToArray();
        using var crc = new Crc32Stream(Stream.Null);
        crc.Write(bytes, 0, bytes.Length);
        output.Write(crc.Crc);
        output.Write(bytes);
    }

    public void Write(string key, Stream file, DateTime modified, Job job)
    {
        bool folder = file == null;
        long length = file?.Length ?? 0;
        byte[] name = Encoding.UTF8.GetBytes(key);
        using var header = new MemoryStream();
        using var fields = new BinaryWriter(header);
        Vint(fields, 2); // file header
        Vint(fields, 2); // data size present
        Vint(fields, length);
        Vint(fields, folder ? 3 : 6); // directory + time, or time + CRC
        Vint(fields, length);
        Vint(fields, folder ? 16 : 32); // Windows attributes
        fields.Write((uint)Math.Max(0, Math.Min(uint.MaxValue, new DateTimeOffset(modified).ToUnixTimeSeconds())));
        long crcOffset = header.Position;
        if (!folder) fields.Write(0u);
        Vint(fields, 0); // store
        Vint(fields, 0); // Windows
        Vint(fields, name.Length);
        fields.Write(name);

        // Backfill the CRC after a single streaming pass over the source.
        long start = output.BaseStream.Position;
        Block(header.ToArray());
        if (folder) return;
        var data = job.Copy(file, output.BaseStream);
        if (data.size != length) throw new IOException("File changed while reading: " + key);
        long end = output.BaseStream.Position;
        header.Position = crcOffset;
        fields.Write(data.crc);
        output.BaseStream.Position = start;
        Block(header.ToArray());
        output.BaseStream.Position = end;
    }

    public void Finish() => Block(new byte[] { 5, 0, 0 });
}
