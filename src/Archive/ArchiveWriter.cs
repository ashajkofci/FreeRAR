using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using SharpCompress.Common;
using SharpCompress.Compressors.LZMA;
using SharpCompress.Writers;
using SharpCompress.Writers.GZip;
using SharpCompress.Writers.SevenZip;
using SharpCompress.Writers.Tar;
using System.IO.Compression;

namespace FreeRAR;

internal static class ArchiveWriter
{
    public static string RarTool => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "WinRAR", "Rar.exe");

    static IWriter Writer(Stream stream, string suffix, int level)
    {
        var encoding = new ArchiveEncoding { Default = Encoding.UTF8 };
        switch (suffix)
        {
            case ".7z":
                var options = new SevenZipWriterOptions {
                    LzmaProperties = new LzmaEncoderProperties(false,
                        level < 5 ? 1 << 18 : level < 8 ? 1 << 20 : 1 << 23, level < 5 ? 16 : 64)
                };
                return WriterFactory.OpenWriter(stream, ArchiveType.SevenZip, options);
            case ".tar":
            case ".tgz":
            case ".tar.gz":
                return WriterFactory.OpenWriter(stream, ArchiveType.Tar,
                    new TarWriterOptions(suffix == ".tar" ? CompressionType.None : CompressionType.GZip, true)
                    { CompressionLevel = level, ArchiveEncoding = encoding });
            case ".gz":
                return WriterFactory.OpenWriter(stream, ArchiveType.GZip, new GZipWriterOptions(level) { ArchiveEncoding = encoding });
            default: throw new NotSupportedException("Choose a supported archive extension.");
        }
    }

    static IEnumerable<(string path, string key, bool folder)> Walk(string path, string key, Job job)
    {
        job.Check();
        Paths.NoLink(path);
        bool folder = Directory.Exists(path);
        yield return (path, Paths.Member(key), folder);
        if (folder)
            foreach (string child in Directory.EnumerateFileSystemEntries(path))
                foreach (var item in Walk(child, key + "/" + Path.GetFileName(child), job))
                    yield return item;
    }

    public static void Create(string destination, string[] sources, Job job, int level = 5,
        bool replace = false, bool verify = true, bool useRarTool = false, byte[] zone = null)
    {
        string path = Path.GetFullPath(destination);
        string suffix = Formats.Suffix(path);
        if (!Formats.Supported(path)) throw new NotSupportedException("Unknown archive format.");
        if (File.Exists(path) && !replace) throw new IOException("That archive already exists.");
        if (sources.Length == 0) throw new IOException("Select at least one file or folder.");
        if (suffix == ".gz" && (sources.Length != 1 || Directory.Exists(sources[0])))
            throw new IOException("GZ holds one file. Choose TAR.GZ for folders or multiple files.");

        var roots = sources.Select(s => Path.GetFullPath(s).TrimEnd('\\')).ToArray();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string root in roots)
        {
            if (Paths.Same(path, root) || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose an output outside the source files and folders.");
            if (!names.Add(Path.GetFileName(root))) throw new IOException("Duplicate source name: " + root);
        }
        job.Item("Reading file list…");
        var items = roots.SelectMany(p => Walk(p, Path.GetFileName(p), job)).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        Paths.Publish(path, replace, temp =>
        {
            if (suffix == ".rar" && useRarTool)
                CompressRar(temp, roots, level, job);
            else
            {
                using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite);
                var rar = suffix == ".rar" ? new StoredRar(stream) : null;
                using var zip = suffix == ".zip" ? new ZipArchive(stream, ZipArchiveMode.Create, true, Encoding.UTF8) : null;
                using var writer = rar == null && zip == null ? Writer(stream, suffix, level) : null;
                foreach (var item in items)
                {
                    job.Item(item.key);
                    var modified = File.GetLastWriteTime(item.path);
                    using var source = item.folder ? null : new SourceFile(item.path, job);
                    if (rar != null) rar.Write(item.key, source, modified, job);
                    else if (zip != null)
                    {
                        var compression = level == 0 ? CompressionLevel.NoCompression :
                            level < 5 ? CompressionLevel.Fastest : CompressionLevel.Optimal;
                        var entry = zip.CreateEntry(item.key + (item.folder ? "/" : ""), compression);
                        if (modified.Year is >= 1980 and <= 2107) entry.LastWriteTime = modified;
                        using var output = entry.Open();
                        source?.CopyTo(output);
                    }
                    else if (item.folder) writer.WriteDirectory(item.key, modified);
                    else writer.Write(item.key, source, modified);
                }
                rar?.Finish();
            }
            if (verify)
            {
                job.Item("Testing archive…");
                if (new ArchiveReader(temp).Test(job) != items.Count)
                    throw new InvalidDataException("Unexpected number of files in the new archive.");
            }
            job.Check();
            Origin.Apply(temp, zone);
        });
    }

    // RAR compression is opt-in. Only use the separately installed console application.
    static void CompressRar(string temp, string[] roots, int level, Job job)
    {
        string folder = Path.GetDirectoryName(roots[0]);
        if (roots.Any(p => !Paths.Same(Path.GetDirectoryName(p), folder)))
            throw new IOException("Compressed RAR inputs must share a parent directory.");
        string names = string.Join(" ", roots.Select(p => "\".\\" + Path.GetFileName(p) + "\""));
        job.Item("Compressing with Rar.exe…");
        var settings = new ProcessStartInfo(RarTool) {
            Arguments = $"a -cfg- -ma5 -m{(level < 5 ? 1 : level < 8 ? 3 : 5)} -idq -y \"{temp}\" {names}",
            CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = folder
        };
        using var process = Process.Start(settings);
        try { while (!process.WaitForExit(100)) job.Check(); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            process.WaitForExit();
            throw;
        }
        if (process.ExitCode != 0) throw new IOException($"Rar.exe failed with exit code {process.ExitCode}.");
    }
}
