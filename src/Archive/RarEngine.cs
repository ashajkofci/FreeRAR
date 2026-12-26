using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace FreeRAR;

internal sealed class RarOptions
{
    public bool Solid { get; set; }
    public bool HideNames { get; set; }
    public bool QuickOpen { get; set; }
    public bool StrongHash { get; set; }
    public string Comment { get; set; }
    public int Recovery { get; set; }
    public long Dictionary { get; set; }
    public long VolumeBytes { get; set; }
    [ScriptIgnore] public string Password { get; set; }
}

internal sealed class RarInfo
{
    public string Comment { get; set; }
    public bool Locked { get; set; }
    public bool Protected { get; set; }
    public bool Solid { get; set; }
    public bool Hidden { get; set; }
    public bool Split { get; set; }
    public int Volumes { get; set; }
}

internal static class RarEngine
{
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    static JavaScriptSerializer Json() => new() { MaxJsonLength = 16 * 1024 * 1024 };

    // Limit each private process independently. Keep the one-thread memory
    // budget on low-memory machines and honor a lower Rayon user preference.
    internal static int WorkerCount(int processors, ulong available, string preference, bool rarWriter = false)
    {
        // RAR's shared workspace separately limits the number of expensive
        // jobs, so small entries can use more cores with the same memory cap.
        int cap = rarWriter && available >= (6UL << 30) ? 24 : (int)Math.Min(8UL, available >> 30);
        int threads = Math.Min(processors, cap);
        if (int.TryParse(preference, out var limit) && limit > 0) threads = Math.Min(threads, limit);
        return Math.Max(1, threads);
    }

    static string Run(Job job, object request, Action<Stream> consume = null, bool seven = false, bool rarWriter = false)
    {
        job.Check();
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        var start = new ProcessStartInfo(Path.Combine(dir, "freerar-engine.exe")) {
            WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardErrorEncoding = Utf8,
            StandardOutputEncoding = Utf8
        };
        start.EnvironmentVariables["RAYON_NUM_THREADS"] = WorkerCount(Environment.ProcessorCount,
            new Microsoft.VisualBasic.Devices.ComputerInfo().AvailablePhysicalMemory,
            Environment.GetEnvironmentVariable("RAYON_NUM_THREADS"), rarWriter).ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var child = Process.Start(start);
        int stopping = 0;
        void Stop()
        {
            // Cancellation and the reader's finally block can race. Kill is
            // asynchronous, so HasExited alone does not prevent a second kill.
            if (Interlocked.Exchange(ref stopping, 1) != 0) return;
            try { if (!child.HasExited) child.Kill(); }
            catch (InvalidOperationException) { }
            catch (Win32Exception e) when (e.NativeErrorCode == 5 && child.WaitForExit(250)) { }
        }
        using var cancel = job.OnCancel(Stop);
        var errors = child.StandardError.ReadToEndAsync();
        try
        {
            byte[] bytes = Utf8.GetBytes(Json().Serialize(request));
            child.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
            child.StandardInput.Close();
            var stream = child.StandardOutput.BaseStream;
            string result = "";
            if (consume != null) consume(stream);
            else result = child.StandardOutput.ReadToEnd();
            child.WaitForExit();
            job.Check();
            if (child.ExitCode != 0) throw new InvalidDataException(errors.Result.Trim());
            return result;
        }
        catch (IOException) when (job.Cancelled) { throw new OperationCanceledException(); }
        catch (EndOfStreamException)
        {
            job.Check();
            Stop();
            throw new InvalidDataException((seven ? "7Z  " : L.T("RAR read failed. ")) + errors.Result.Trim());
        }
        finally { Stop(); child.WaitForExit(); }
    }

    public static uint Deflate(string source, string path, int level, Job job) =>
        uint.Parse(Run(job, new { operation = "deflate", source, path, level }), System.Globalization.CultureInfo.InvariantCulture);

    public static void CreateSevenZip(string path, List<(string path, string key, bool folder)> items, int level, Job job)
    {
        job.Item(L.T("Creating archive"));
        var entries = items.Select(item => new[] { item.path, item.key, item.folder ? "D" : "F" }).ToArray();
        Run(job, new { operation = "create7z", path, entries, level }, stream =>
        {
            using var reader = new StreamReader(stream, Utf8);
            while (reader.ReadLine() is string name) job.Item(name);
        });
    }

    public static RarInfo Info(string path, string password, Job job) =>
        Json().Deserialize<RarInfo>(Run(job, new { operation = "info", path, password }));

    public static void Repair(string path, string destination, string password, Job job)
    {
        Paths.Publish(destination, false, temp =>
        {
            Run(job, new { operation = "repair", path, destination = temp, password });
            Run(job, new { operation = "test", path = temp, password });
            Origin.Apply(temp, Origin.Read(path));
        });
    }

    static string Write(string path, string[] inputs, int level, RarOptions options, Job job)
    {
        job.Item(L.T("Creating RAR archive…"));
        return Run(job, new { operation = "create", path, inputs, level, options, password = options.Password },
            rarWriter: true);
    }

    // The worker may be killed during compression. Keep its internal scratch files
    // inside a private directory that the parent owns and always removes.
    public static void Create(string path, string[] inputs, int level, RarOptions options, Job job)
    {
        string stage = Path.Combine(Path.GetDirectoryName(path), ".FreeRAR-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            string output = Path.Combine(stage, "bundle.rar");
            Write(output, inputs, level, options, job);
            job.Check();
            File.Move(output, path);
        }
        finally { Directory.Delete(stage, true); }
    }

    public static string Split(string path, string[] inputs, int level, RarOptions options, Job job)
    {
        string directory = Path.GetDirectoryName(path);
        string stage = Path.Combine(directory, ".FreeRAR-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        var moved = new List<string>();
        try
        {
            string target = Path.Combine(stage, "parts.rar");
            string stem = Path.GetFileName(Formats.Stem(path));
            if (Directory.EnumerateFiles(directory, stem + ".part*.rar").Any(file =>
                System.Text.RegularExpressions.Regex.IsMatch(file, @"\.part[0-9]+\.rar$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
                throw new IOException(L.T("A volume set with this name already exists."));
            var files = Json().Deserialize<string[]>(Write(target, inputs, level, options, job));
            string first = files.First();
            job.Item(L.T("Verifying volumes…"));
            Run(job, new { operation = "test", path = first, password = options.Password });
            var targets = files.Select(file => Paths.Target(directory, stem + Path.GetFileName(file).Substring("parts".Length))).ToArray();
            if (targets.Any(File.Exists)) throw new IOException(L.T("Choose another name. A volume already exists."));
            job.Check();
            for (int i = 0; i < files.Length; i++)
            {
                File.Move(files[i], targets[i]);
                moved.Add(targets[i]);
            }
            return targets[0];
        }
        catch
        {
            foreach (string file in moved)
                File.Move(file, Path.Combine(stage, Guid.NewGuid().ToString("N")));
            throw;
        }
        finally { Directory.Delete(stage, true); }
    }

    public static List<Member> List(string path, string password, Job job)
    {
        var result = new List<Member>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var json = Json();
        Run(job, new { operation = "list", path, password }, stream =>
        {
            using var reader = new StreamReader(stream, Utf8);
            while (reader.ReadLine() is string line)
            {
                job.Check();
                var m = json.Deserialize<Member>(line);
                m.Key = Paths.Member(m.Key);
                if (!seen.Add(m.Key)) throw new InvalidDataException(L.T("Duplicate name in RAR: ") + m.Key);
                if (m.UnixTime.HasValue) m.Modified = DateTimeOffset.FromUnixTimeSeconds(m.UnixTime.Value).UtcDateTime;
                result.Add(m);
            }
        });
        return result;
    }

    public static void Visit(string path, string password, Job job, bool data, Action<Member, Func<Stream>> visit)
    {
        var entries = List(path, password, job);
        if (!data) { foreach (var m in entries) visit(m, null); return; }
        job.Meter?.Catalog(entries, job);
        StreamMembers(path, password, job, entries, visit, false);
    }

    public static bool StreamMembers(string path, string password, Job job, List<Member> entries,
        Action<Member, Func<Stream>> visit, bool seven)
    {
        bool accepted = false;
        Run(job, new { operation = seven ? "stream7z" : "stream", path, password }, stream =>
        {
            using var reader = new BinaryReader(stream, Utf8, true);
            if (seven && reader.ReadByte() == 0) return;
            accepted = true;
            byte[] discard = null;
            foreach (var item in entries)
            {
                job.Check();
                if (seven && item.Size == 0)
                {
                    visit(item, () => Stream.Null);
                    continue;
                }
                int length = reader.ReadInt32();
                if (length <= 0 || length > 2 * 1024 * 1024 ||
                    Paths.Member(Utf8.GetString(reader.ReadBytes(length))) != item.Key)
                    throw new InvalidDataException(L.T("Archive changed during extraction. Try again."));
                using var input = new Payload(reader, job);
                visit(item, () => input);
                if (!item.Folder && !input.Ended)
                {
                    discard ??= new byte[81920];
                    while (input.Read(discard, 0, discard.Length) != 0) { }
                }
            }
            if (stream.ReadByte() != -1) throw new InvalidDataException(L.T("Unexpected length"));
        }, seven);
        return accepted;
    }

    sealed class Payload(BinaryReader reader, Job job) : Stream
    {
        int remaining;
        bool ended;
        public bool Ended => ended;
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count == 0 || ended) return 0;
            job.Check();
            if (remaining == 0)
            {
                remaining = reader.ReadInt32();
                if (remaining == 0) { ended = true; return 0; }
                if (remaining < 0 || remaining > 1024 * 1024) throw new InvalidDataException(L.T("Invalid RAR chunk."));
            }
            int n = reader.Read(buffer, offset, Math.Min(remaining, count));
            if (n == 0) throw new EndOfStreamException();
            remaining -= n;
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
