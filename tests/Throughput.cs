using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace FreeRAR;

// Process entry points used only by Compare.ps1. Fixture generation and full
// tree verification deliberately run outside the timed child processes.
internal static class Throughput
{
    public static int Run(string[] args)
    {
        try
        {
            switch (args[1])
            {
                case "prepare":
                    Generate(args[2], int.Parse(args[3]), int.Parse(args[4]));
                    break;
                case "create":
                case "create-tested":
                    ArchiveWriter.Create(args[2], new[] { args[3] }, new Job(), verify: args[1] == "create-tested");
                    break;
                case "extract":
                    new ArchiveReader(args[2]).Extract(args[3], new Job(), requestPassword: () => null);
                    break;
                case "check":
                    if (!File.ReadLines(args[2]).SequenceEqual(Manifest(args[3])))
                        throw new InvalidDataException("Path, length or SHA-256 mismatch: " + args[3]);
                    break;
                default: return 2;
            }
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    static string[] Manifest(string directory)
    {
        var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        var results = new string[files.Length];
        Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 },
            SHA256.Create, (i, _, hash) =>
            {
                string p = files[i];
                using var file = File.OpenRead(p);
                results[i] = $"{p.Substring(directory.Length + 1)}\t{file.Length}\t{Convert.ToBase64String(hash.ComputeHash(file))}";
                return hash;
            }, hash => hash.Dispose());
        return results;
    }

    static void Generate(string root, int mib, int files)
    {
        var random = new Random(3501);
        var record = Encoding.ASCII.GetBytes("2026-01-24T12:00:00Z INFO host=local task=export status=ok bytes=123456\n");
        var noise = new byte[3072];
        var block = new byte[8192];
        for (int i = 0; i < 2048; i++) block[6144 + i] = record[i % record.Length];
        void Write(string path, int blocks)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072);
            for (int i = 0; i < blocks; i++)
            {
                random.NextBytes(noise);
                Buffer.BlockCopy(noise, 0, block, 0, noise.Length);
                Buffer.BlockCopy(noise, 0, block, noise.Length, noise.Length);
                file.Write(block, 0, block.Length);
            }
        }
        string large = Path.Combine(root, "large");
        string small = Path.Combine(root, "small");
        Write(Path.Combine(large, "data", "payload.bin"), checked(mib * 128));
        for (int i = 0; i < files; i++)
            Write(Path.Combine(small, "data", $"folder{i / 100:D4}", $"item{i:D6}.bin"), 1);
        foreach (string directory in new[] { large, small })
            File.WriteAllLines(directory + ".sha256", Manifest(directory));
    }
}
