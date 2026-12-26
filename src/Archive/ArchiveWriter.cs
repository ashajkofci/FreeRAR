using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SharpCompress.Common;
using SharpCompress.Compressors.LZMA;
using SharpCompress.Writers;
using SharpCompress.Writers.GZip;
using SharpCompress.Writers.SevenZip;
using SharpCompress.Writers.Tar;
using ICSharpCode.SharpZipLib.Zip;

namespace FreeRAR;

internal static class ArchiveWriter
{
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
            default: throw new NotSupportedException(L.T("Choose a supported archive extension."));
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

    public static string Create(string destination, string[] sources, Job job, int level = 5,
        bool replace = false, bool verify = true, RarOptions rar = null, byte[] zone = null)
    {
        string path = Path.GetFullPath(destination);
        string suffix = Formats.Suffix(path);
        if (!Formats.Writable(path)) throw new NotSupportedException(L.T("Unknown archive format."));
        if (File.Exists(path) && !replace) throw new IOException(L.T("That archive already exists."));
        if (sources.Length == 0) throw new IOException(L.T("Select at least one file or folder."));
        if (suffix == ".gz" && (sources.Length != 1 || Directory.Exists(sources[0])))
            throw new IOException(L.T("GZ holds one file. Choose TAR.GZ for folders or multiple files."));

        var roots = sources.Select(s => Path.GetFullPath(s).TrimEnd('\\')).ToArray();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string root in roots)
        {
            if (Paths.Same(path, root) || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.T("Choose an output outside the source files and folders."));
            if (!names.Add(Path.GetFileName(root))) throw new IOException(L.T("Duplicate source name: ") + root);
        }
        job.Item(L.T("Reading file list…"));
        var items = roots.SelectMany(p => Walk(p, Path.GetFileName(p), job)).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        rar ??= new RarOptions();
        int rarLevel = level == 0 ? 0 : level < 5 ? 1 : level < 8 ? 3 : 5;
        if (suffix == ".rar" && rar.VolumeBytes > 0)
        {
            return RarEngine.Split(path, roots, rarLevel, rar, job);
        }
        Paths.Publish(path, replace, temp =>
        {
            if (suffix == ".rar")
                RarEngine.Create(temp, roots, rarLevel, rar, job);
            // Keep the streaming writer for tiny jobs and manifests which
            // could exceed the worker's 16 MiB request limit after escaping.
            else if (suffix == ".7z" && level > 0 && Environment.ProcessorCount > 1 &&
                (items.Count >= 16 || items.Any(i => !i.folder && new FileInfo(i.path).Length >= 4 << 20)) &&
                items.Sum(i => (long)i.path.Length + i.key.Length + 4) < 2_700_000)
                RarEngine.CreateSevenZip(temp, items, level, job);
            else
            {
                using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite);
                using var zip = suffix == ".zip" ? new ZipOutputStream(stream) : null;
                if (zip != null)
                {
                    zip.SetLevel(level);
                    zip.Password = rar.Password;
                    if (rar.Comment != null) zip.SetComment(rar.Comment);
                }
                using var writer = zip == null ? Writer(stream, suffix, level) : null;
                var batch = zip != null && level > 0 && rar.Password == null && items.Count >= 16 &&
                    Environment.ProcessorCount > 1 ? new ZipBatch(level, job) : null;
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    job.Item(item.key);
                    if (batch != null && batch.TryWrite(zip, items, i)) continue;
                    var modified = File.GetLastWriteTime(item.path);
                    using var source = item.folder ? null : new SourceFile(item.path, job);
                    if (zip != null)
                    {
                        var entry = new ZipEntry(item.key + (item.folder ? "/" : "")) {
                            IsUnicodeText = true, Size = source?.Length ?? 0, DateTime = modified
                        };
                        if (rar.Password == null && ZipBatch.TryLarge(zip, entry, source, temp, level, job)) continue;
                        if (rar.Password != null && !item.folder) entry.AESKeySize = 256;
                        zip.PutNextEntry(entry);
                        source?.CopyTo(zip);
                        zip.CloseEntry();
                    }
                    else if (item.folder) writer.WriteDirectory(item.key, modified);
                    else writer.Write(item.key, source, modified);
                }
            }
            if (verify)
            {
                job.Item(L.T("Testing archive…"));
                if (new ArchiveReader(temp, rar.Password).Test(job) != items.Count)
                    throw new InvalidDataException(L.T("Unexpected number of files in the new archive."));
            }
            job.Check();
            Origin.Apply(temp, zone);
        });
        return path;
    }

}
