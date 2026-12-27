using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SharpCompress.Archives;
using SharpCompress.Archives.GZip;
using SharpCompress.Common;
using SharpCompress.Readers;
using System.Text;

namespace FreeRAR;

internal enum Conflict { Ask, Replace, Skip, Rename }
internal enum Update { All, Newer, Freshen }

internal sealed class Member
{
    public string Key;
    public bool Folder;
    public long Size;
    public long Packed;
    public DateTime? Modified;
    public uint? Crc;
    public bool Encrypted;
    public bool Gzip;
    public long? UnixTime { get; set; }
    public string Name => Path.GetFileName(Key);
    public string Kind => Folder ? L.T("Folder") : Formats.Supported(Name)
        ? Formats.Suffix(Name).TrimStart('.').ToUpperInvariant() + " " + L.T("Archive")
        : (Path.GetExtension(Name).TrimStart('.').ToUpperInvariant() + " " + L.T("File")).Trim();
}

internal sealed class ArchiveReader(string path, string password = null)
{
    public string FileName => path;
    public RarInfo Info(Job job) => RarEngine.Info(path, password, job);
    public const int PreviewLimit = 512 * 1024;

    delegate void VisitEntry(Member member, Func<Stream> open);

    void Visit(Job job, bool readData, VisitEntry visit, bool salvage = false, bool allMembers = false)
    {
        if (!salvage && Formats.Suffix(path) == ".rar")
        {
            RarEngine.Visit(path, password, job, readData, visit.Invoke);
            return;
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Accept(IEntry entry, ArchiveType type, Func<Stream> open, List<Member> listing = null)
        {
            job.Check();
            if (!string.IsNullOrEmpty(entry.LinkTarget))
                throw new InvalidDataException(L.T("Archive links are not supported: ") + entry.Key);
            string key = entry.Key;
            if (type == ArchiveType.GZip && string.IsNullOrEmpty(key))
                key = Path.GetFileNameWithoutExtension(path);
            if (entry.IsDirectory && (key == "./" || key == ".")) return;
            key = Paths.Member(key ?? "");
            if (!seen.Add(key))
                throw new InvalidDataException(L.T("Duplicate Windows archive name: ") + key);

            uint? crc = null;
            if (!entry.IsDirectory && !entry.IsEncrypted && type != ArchiveType.Tar)
            {
                try
                {
                    if (type != ArchiveType.SevenZip || entry.Crc != 0) crc = unchecked((uint)entry.Crc);
                }
                catch (ArgumentNullException) when (type == ArchiveType.Rar) { } // optional RAR5 CRC
            }
            var member = new Member {
                Key = key, Folder = entry.IsDirectory, Size = entry.Size, Gzip = type == ArchiveType.GZip,
                Packed = type == ArchiveType.GZip ? new FileInfo(path).Length : entry.CompressedSize,
                Modified = entry.LastModifiedTime, Encrypted = entry.IsEncrypted,
                Crc = crc
            };
            if (listing == null) visit(member, open);
            else listing.Add(member);
        }

        var options = new ReaderOptions { Password = password, LeaveStreamOpen = true,
            ArchiveEncoding = new ArchiveEncoding { Default = Encoding.UTF8 } };
        using var input = new SourceFile(path, job);
        string suffix = Formats.Suffix(path);
        if (suffix == ".zip" && readData && password == null && !salvage)
            options.Providers = SharpCompress.Providers.CompressionProviderRegistry.Default.With(
                new SharpCompress.Providers.System.SystemDeflateCompressionProvider());
        if (suffix is ".tar.xz" or ".txz" or ".tar.bz2" or ".tbz2" or ".tar.zst" or ".tzst" or ".tar.lz" or ".tar.z" or ".arj" or ".arc" or ".ace")
        {
            using var reader = ReaderFactory.OpenReader(input, options);
            while (reader.MoveToNextEntry()) Accept(reader.Entry, reader.Type, reader.OpenEntryStream);
            return;
        }
        if (suffix is ".bz2" or ".xz" or ".zst" or ".lz" or ".z")
        {
            const SharpCompress.Compressors.CompressionMode mode = SharpCompress.Compressors.CompressionMode.Decompress;
            using Stream decoded = suffix switch {
                ".bz2" => SharpCompress.Compressors.BZip2.BZip2Stream.Create(input, mode, true),
                ".xz" => new SharpCompress.Compressors.Xz.XZStream(input),
                ".zst" => new SharpCompress.Compressors.ZStandard.DecompressionStream(input),
                ".lz" => SharpCompress.Compressors.LZMA.LZipStream.Create(input, mode),
                _ => new SharpCompress.Compressors.Lzw.LzwStream(input)
            };
            var item = new Member {
                Key = Paths.Member(Path.GetFileNameWithoutExtension(path)), Packed = input.Length,
                Size = readData ? -1 : job.Copy(decoded, Stream.Null).size
            };
            visit(item, () => decoded);
            return;
        }
        if (suffix == ".zip" && readData && password != null && !salvage)
        {
            using var zip = new ICSharpCode.SharpZipLib.Zip.ZipFile(input) { Password = password };
            if (job.Meter?.NeedsCatalog == true)
                job.Meter.Catalog(zip.Cast<ICSharpCode.SharpZipLib.Zip.ZipEntry>().Select(e =>
                    new Member { Key = Paths.Member(e.Name), Size = e.Size, Folder = e.IsDirectory }), job);
            foreach (ICSharpCode.SharpZipLib.Zip.ZipEntry entry in zip)
            {
                job.Check();
                string key = Paths.Member(entry.Name);
                if (!seen.Add(key)) throw new InvalidDataException(L.T("Duplicate name in ZIP: ") + key);
                var item = new Member { Key = key, Folder = entry.IsDirectory, Size = entry.Size,
                    Packed = entry.CompressedSize, Modified = entry.DateTime, Encrypted = entry.IsCrypted,
                    Crc = entry.AESKeySize == 0 && !entry.IsDirectory ? (uint)entry.Crc : null };
                visit(item, () => zip.GetInputStream(entry));
            }
            return;
        }
        if (suffix is ".tar.gz" or ".tgz")
        {
            // Read through the end of the gzip member, including data past TAR's end markers.
            using var wrapper = GZipArchive.OpenArchive(input, options);
            var member = wrapper.Entries.Single();
            job.Meter?.Gzip(member.Size, true);
            using var data = member.OpenEntryStream();
            using var tar = new CheckedTarStream(data, job);
            using var reader = ReaderFactory.OpenReader(tar, options);
            while (reader.MoveToNextEntry())
            {
                if (reader.Type != ArchiveType.Tar) throw new InvalidDataException(L.T("Expected a TAR.GZ archive."));
                Accept(reader.Entry, ArchiveType.Tar, reader.OpenEntryStream);
            }
            tar.CopyTo(Stream.Null);
            if (tar.Crc != (uint)member.Crc || (uint)tar.Position != (uint)member.Size)
                throw new InvalidDataException(L.T("Invalid or missing TAR.GZ trailer."));
            return;
        }
        using IArchive archive = suffix == ".gz" ? GZipArchive.OpenArchive(input, options)
            : ArchiveFactory.OpenArchive(input, options);
        if (job.Meter?.NeedsCatalog == true)
            job.Meter.Catalog(archive.Entries.Where(e => !e.IsDirectory).Select(e =>
                new Member { Key = Paths.Member(e.Key ?? ""), Size = e.Size }), job);
        // Streaming every member is worthwhile only for a full pass. Keep
        // random access for selective extraction, previews and filters.
        if (allMembers && !salvage && archive.Type == ArchiveType.SevenZip && password == null &&
            (input.Length >= 8 << 20 || archive.Entries.Any(e => e.Size >= 8 << 20)))
        {
            var listing = new List<Member>();
            foreach (var entry in archive.Entries) Accept(entry, archive.Type, null, listing);
            if (!listing.Any(m => m.Encrypted) && RarEngine.StreamMembers(path, null, job, listing, visit.Invoke, true)) return;
            seen.Clear();
        }
        if (readData && archive.IsSolid)
        {
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry()) Accept(reader.Entry, archive.Type, reader.OpenEntryStream);
        }
        else
        {
            foreach (var entry in archive.Entries) Accept(entry, archive.Type, entry.OpenEntryStream);
        }
    }

    public List<Member> List(Job job)
    {
        var items = new List<Member>();
        Visit(job, false, (entry, _) => items.Add(entry));
        return items;
    }

    static void CopyChecked(Member item, Func<Stream> open, Stream output, Job job, long limit = long.MaxValue)
    {
        using var input = open();
        var data = job.Copy(input, output, limit);
        long size = item.Gzip ? (uint)data.size : data.size; // GZip stores size modulo 2^32
        if ((item.Size >= 0 && size != item.Size) || (item.Crc.HasValue && item.Crc != data.crc))
            throw new InvalidDataException(L.T("Length or CRC mismatch: ") + item.Key);
    }

    public int Test(Job job, string[] selection = null)
    {
        int count = 0;
        var selected = SelectionFilter(selection);
        Visit(job, true, (entry, open) =>
        {
            if (selected?.Invoke(entry) == false) return;
            job.Item(entry.Key);
            if (!entry.Folder) CopyChecked(entry, open, Stream.Null, job);
            count++;
        }, allMembers: selected == null);
        return count;
    }

    public void CopyToZip(System.IO.Compression.ZipArchive zip, Job job)
    {
        Visit(job, true, (item, open) =>
        {
            job.Item(item.Key);
            var entry = zip.CreateEntry(item.Key + (item.Folder ? "/" : ""));
            if (item.Modified.HasValue && item.Modified.Value.Year is >= 1980 and <= 2107)
                entry.LastWriteTime = item.Modified.Value;
            if (item.Folder) return;
            using var file = entry.Open();
            CopyChecked(item, open, file, job);
        });
    }

    public string Scan(Job job)
    {
        using var scanner = new Scanner();
        int count = 0;
        var results = new List<string>();
        const int limit = 32 * 1024 * 1024;
        Visit(job, true, (item, open) =>
        {
            if (item.Folder || item.Size == 0) return;
            job.Item(item.Key);
            if (item.Size < 0 || item.Size > limit) { results.Add(L.T("Skipped over 32 MiB  •  ") + item.Key); return; }
            using var buffer = new MemoryStream((int)item.Size);
            using var source = open();
            var copied = job.Copy(source, buffer, item.Size + 1);
            if (copied.size != item.Size) throw new InvalidDataException(L.T("Unexpected length: ") + item.Key);
            string result = scanner.Scan(item.Key, buffer.ToArray());
            if (result != null) results.Add(result);
            count++;
        });
        string header = $"Windows AMSI   •   {L.T("Submitted files")}   {count}";
        return header + "\r\n\r\n" + string.Join("\r\n", results);
    }

    public byte[] Preview(string key, Job job)
    {
        using var buffer = new MemoryStream();
        bool found = false;
        Visit(job, true, (entry, open) =>
        {
            if (entry.Folder || !Paths.Same(key, entry.Key)) return;
            using var stream = open();
            job.Copy(stream, buffer, PreviewLimit);
            found = true;
        });
        if (!found) throw new FileNotFoundException(key);
        return buffer.ToArray();
    }

    static Func<Member, bool> SelectionFilter(string[] selection)
    {
        if (selection == null || selection.Length == 0) return null;
        if (selection.Length == 1)
        {
            string key = selection[0];
            return entry => Paths.Within(entry.Key, key);
        }

        // A selected directory includes all its descendants. Look up the
        // entry and its parents instead of scanning every selected path.
        var selected = new HashSet<string>(selection, StringComparer.OrdinalIgnoreCase);
        return entry =>
        {
            for (string key = entry.Key; key.Length > 0; key = Paths.Parent(key))
                if (selected.Contains(key)) return true;
            return false;
        };
    }

    internal static bool NeedsPassword(Exception e) =>
        e is SharpCompress.Common.CryptographicException or System.Security.Cryptography.CryptographicException ||
        (e is ICSharpCode.SharpZipLib.Zip.ZipException && e.Message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0) ||
        (e is InvalidDataException && (e.Message.EndsWith("a password is required", StringComparison.OrdinalIgnoreCase) ||
            e.Message.EndsWith("wrong password or corrupt encrypted data", StringComparison.OrdinalIgnoreCase)));

    // Only verified, distinct small files enter this queue. The decoder can
    // build one window while the previous window is being written. Never
    // leave a writer running after a decode failure or cancellation.
    sealed class FileWrites(Job job) : IDisposable
    {
        const int Window = 32;
        readonly ParallelOptions options = new() { MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 8) };
        readonly List<Action> pending = new(Window);
        Task active;

        public void Add(Action write)
        {
            pending.Add(write);
            if (pending.Count < Window) return;
            Join();
            var batch = pending.ToArray();
            pending.Clear();
            active = Task.Run(() => Write(batch));
        }

        void Join()
        {
            var previous = active;
            active = null;
            previous?.GetAwaiter().GetResult();
        }

        void Write(IList<Action> batch)
        {
            try
            {
                if (batch.Count == 1) batch[0]();
                else Parallel.ForEach(batch, options, write => write());
            }
            catch (AggregateException e)
            {
                job.Check();
                throw e.Flatten().InnerExceptions[0];
            }
        }

        public void Flush()
        {
            Join();
            if (pending.Count == 0) return;
            try { Write(pending); }
            finally { pending.Clear(); }
        }

        public void Dispose() => Join();
    }

    internal static Func<Member, bool> ExtractionFilter(string[] selection, string prefix, string include, string exclude)
    {
        string[] Patterns(string value) => value.Split(';').Select(m => m.Trim()).Where(m => m.Length > 0).ToArray();
        var includes = Patterns(include);
        var excludes = Patterns(exclude);
        bool filtered = excludes.Length > 0 || (includes.Length > 0 && !includes.Contains("*"));
        var selected = SelectionFilter(selection);
        if (!filtered && prefix.Length == 0) return selected;
        return entry => selected?.Invoke(entry) != false &&
            (prefix.Length == 0 || Paths.Within(entry.Key, prefix) && !Paths.Same(entry.Key, prefix)) &&
            (!filtered || !entry.Folder && (includes.Length == 0 || includes.Any(m => MainForm.Matches(entry.Name, m))) &&
                !excludes.Any(m => MainForm.Matches(entry.Name, m)));
    }

    public int Extract(string destination, Job job, string[] selection = null,
        Conflict conflict = Conflict.Skip, Func<string, bool> ask = null,
        Update update = Update.All, bool flatten = false, string prefix = "",
        List<string> recoveryLog = null, string include = "*", string exclude = "", bool preserve = true,
        Func<string> requestPassword = null)
    {
        int count = 0;
        var filter = ExtractionFilter(selection, prefix, include, exclude);
        byte[] zone = Origin.Read(path);
        using var pending = new FileWrites(job);
        bool canBatch = !flatten && recoveryLog == null && Environment.ProcessorCount > 1;

        void ExtractMember(Member entry, Func<Stream> open)
        {
            if (filter != null && !filter(entry)) return;
            string key = prefix.Length == 0 ? entry.Key : entry.Key.Substring(prefix.Length + 1);
            if (entry.Gzip) job.Meter?.Gzip(entry.Size, false);
            job.Item(key, entry.Gzip ? -1 : entry.Size);
            if (entry.Folder && flatten) return;
            string target = Paths.Target(destination, flatten ? entry.Name : key);
            if (Paths.Same(target, Path.GetFullPath(path))) throw new IOException(L.T("Cannot overwrite the open archive."));
            if (entry.Folder)
            {
                pending.Flush();
                if (update != Update.Freshen) Directory.CreateDirectory(target);
                return;
            }

            var original = Paths.Snapshot(target);
            bool exists = original.HasValue;
            string requested = target;
            bool UpToDate() => update != Update.All && (!entry.Modified.HasValue ||
                File.GetLastWriteTimeUtc(requested) >= entry.Modified.Value.ToUniversalTime());
            if (!exists && update == Update.Freshen) { job.Meter?.Skip(entry.Size); return; }
            if (exists)
            {
                pending.Flush();
                if (UpToDate() || conflict == Conflict.Skip || (conflict == Conflict.Ask && ask?.Invoke(target) != true))
                {
                    job.Meter?.Skip(entry.Size);
                    return;
                }
                if (conflict == Conflict.Rename) target = Paths.Unique(target);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target));
            try
            {
                (string, bool) OnCollision()
                {
                    job.Check();
                    if (UpToDate()) return default;
                    if (conflict == Conflict.Rename) return (Paths.Unique(requested), false);
                    if (conflict == Conflict.Ask)
                    {
                        lock (pending)
                        {
                            job.Check();
                            if (ask?.Invoke(requested) == true) return (requested, true);
                        }
                    }
                    return default;
                }
                void Publish(byte[] data)
                {
                    if (data != null) job.Check();
                    bool written = Paths.Publish(target, exists && conflict != Conflict.Rename, temp =>
                    {
                        using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                        {
                            if (data == null) CopyChecked(entry, open, file, job);
                            else file.Write(data, 0, (int)entry.Size);
                        }
                        job.Check();
                        Origin.Apply(temp, zone);
                        if (preserve && entry.Modified.HasValue) File.SetLastWriteTimeUtc(temp, entry.Modified.Value.ToUniversalTime());
                        job.Check();
                    }, conflict == Conflict.Replace ? null : OnCollision, original);
                    job.Meter?.Resolved();
                    if (written) Interlocked.Increment(ref count);
                }
                if (canBatch && !exists && !entry.Gzip && entry.Size is >= 0 and <= 65536)
                {
                    using var data = new MemoryStream((int)entry.Size);
                    // Read one extra byte to reject understated sizes without unbounded buffering.
                    CopyChecked(entry, open, data, job, entry.Size + 1);
                    byte[] buffer = data.GetBuffer();
                    pending.Add(() => Publish(buffer));
                }
                else
                {
                    pending.Flush();
                    Publish(null);
                }
            }
            catch (Exception e) when (recoveryLog != null &&
                (e is InvalidDataException || e is SharpCompressException || e is EndOfStreamException))
            {
                recoveryLog.Add(key);
            }
        }

        // A password can be required partway through a mixed archive. Reopen
        // the reader once, retaining the earlier writes and skip decisions.
        bool all = filter == null;
        if (requestPassword == null) Visit(job, true, ExtractMember, recoveryLog != null, all);
        else
        {
            var source = Paths.Snapshot(path);
            var completed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Visit(job, true, (entry, open) =>
                {
                    ExtractMember(entry, open);
                    completed.Add(entry.Key);
                }, recoveryLog != null, all);
            }
            catch (Exception e) when (NeedsPassword(e))
            {
                pending.Flush();
                job.Check();
                string retry = requestPassword() ?? throw new OperationCanceledException();
                job.Check();
                if (source != Paths.Snapshot(path))
                    throw new IOException(L.T("Archive changed during extraction. Try again."));
                new ArchiveReader(path, retry).Visit(job, true, (entry, open) =>
                {
                    if (!completed.Contains(entry.Key)) ExtractMember(entry, open);
                }, recoveryLog != null);
            }
        }
        pending.Flush();
        return count;
    }
}

// Account for every byte of the TAR stream, including padding skipped by the TAR reader.
internal sealed class CheckedTarStream(Stream source, Job job) : Stream
{
    readonly SharpCompress.Crypto.Crc32Stream checksum = new(Stream.Null);
    long total;
    public uint Crc => checksum.Crc;
    public override long Position { get => total; set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count)
    {
        job.Check();
        int n = source.Read(buffer, offset, count);
        checksum.Write(buffer, offset, n);
        total += n;
        job.Meter?.TarPosition(total);
        return n;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) checksum.Dispose();
        base.Dispose(disposing);
    }
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
