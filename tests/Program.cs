using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using FreeRAR;

internal static class Program
{
    static readonly string Root = Path.Combine(Path.GetTempPath(), "FreeRAR-check-" + Guid.NewGuid().ToString("N"));
    static string Data => Path.Combine(Root, "My data");
    static string Sample => Path.Combine(Data, "sample.txt");
    static readonly Job Job = new();
    static int failed, passed;

    static void Check(string name, Action test)
    {
        try { test(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + " " + e); }
    }

    static void Assert(bool condition, string message = "assertion failed")
    {
        if (!condition) throw new Exception(message);
    }

    static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    static void External(string exe, string args)
    {
        var settings = new ProcessStartInfo(exe, args) {
            UseShellExecute = false, WorkingDirectory = Root, CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        using var proc = Process.Start(settings);
        string log = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit();
        Assert(proc.ExitCode == 0, log);
    }

    static void RoundTrip(string suffix, bool external, bool compress = false)
    {
        bool single = suffix == ".gz";
        string path = Path.Combine(Root, (compress ? "compressed" : "archive") + suffix);
        string destination = path + ".out";
        ArchiveWriter.Create(path, new[] { single ? Sample : Data }, Job, useRarTool: compress);
        var reader = new ArchiveReader(path);
        string key = single ? "sample.txt" : "My data/sample.txt";
        var entries = reader.List(Job);
        Assert(entries.Any(e => e.Key == key), string.Join(", ", entries.Select(e => e.Key)));
        Assert(reader.Preview(key, Job).SequenceEqual(File.ReadAllBytes(Sample)));
        Assert(reader.Extract(destination, Job, new[] { key }) == 1);
        Assert(File.ReadAllBytes(Path.Combine(destination, key)).SequenceEqual(File.ReadAllBytes(Sample)));
        if (!single)
        {
            Assert(!Directory.Exists(Path.Combine(destination, "My data", "empty")));
            Assert(reader.Extract(destination, Job) == 2);
            Assert(Directory.Exists(Path.Combine(destination, "My data", "empty")));
            Assert(File.ReadAllText(Path.Combine(destination, "My data", "élément 長.txt")) == "Hello");
        }
        if (external)
        {
            External(@"C:\Program Files\7-Zip\7z.exe", $"t -y \"{path}\"");
            if (suffix == ".rar") External(@"C:\Program Files\WinRAR\UnRAR.exe", $"t -p- \"{path}\"");
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool external = args.Contains("--interop");
        Directory.CreateDirectory(Path.Combine(Data, "empty"));
        try
        {
            File.WriteAllText(Sample, new string('a', 150000));
            File.WriteAllText(Path.Combine(Data, "élément 長.txt"), "Hello");
            File.WriteAllBytes(Path.Combine(Data, "zero.bin"), Array.Empty<byte>());
            Check("Windows forms and menus", () =>
            {
                System.Windows.Forms.Application.EnableVisualStyles();
                using var form = new MainForm(Array.Empty<string>());
                using var add = new AddDialog(Path.Combine(Root, "archive.7z"), new[] { Data }, false);
                using var extract = new ExtractDialog(Data);
                using var settings = new Preferences(new Settings());
                Assert(form.MainMenuStrip.Items.Count == 6 && add.Level == 5 && extract.Conflict == Conflict.Ask);
                Assert(add.Destination.EndsWith(".7z") && extract.Destination == Data);
            });
            foreach (string suffix in Formats.Extensions)
                Check("round trip " + suffix, () => RoundTrip(suffix, external));
            if (external) Check("compressed RAR", () => RoundTrip(".rar", true, true));
            Check("edit and convert", () =>
            {
                string file = Path.Combine(Root, "edit.7z");
                File.Copy(Path.Combine(Root, "archive.7z"), file);
                var reader = new ArchiveReader(file);
                ArchiveEditor.Rewrite(reader, Job, new[] { Sample }, "My data/empty",
                    new[] { "My data/zero.bin" }, "My data/sample.txt", "renamed.txt");
                var keys = reader.List(Job).Select(e => e.Key).ToArray();
                Assert(keys.Contains("My data/renamed.txt") && keys.Contains("My data/empty/sample.txt"));
                Assert(!keys.Contains("My data/zero.bin"));
                string dest = Path.Combine(Root, "convert.rar");
                ArchiveEditor.Rewrite(reader, Job, copyTo: dest);
                Assert(new ArchiveReader(dest).Test(Job) == keys.Length);
                var bytes = File.ReadAllBytes(file);
                Reject<IOException>(() => ArchiveEditor.Rewrite(reader, Job, remove: new[] { "My data" }));
                Assert(bytes.SequenceEqual(File.ReadAllBytes(file)));
            });
            Check("extraction conflict modes", () =>
            {
                var reader = new ArchiveReader(Path.Combine(Root, "archive.7z"));
                string[] key = { "My data/sample.txt" };
                string dest = Path.Combine(Root, "conflict");
                Directory.CreateDirectory(dest);
                string file = Path.Combine(dest, "sample.txt");
                File.WriteAllText(file, "old");
                Assert(reader.Extract(dest, Job, key, Conflict.Skip, flatten: true) == 0);
                Assert(reader.Extract(dest, Job, key, Conflict.Ask, _ => false, flatten: true) == 0);
                Assert(reader.Extract(dest, Job, key, Conflict.Rename, flatten: true) == 1);
                Assert(File.Exists(Path.Combine(dest, "sample (1).txt")) && File.ReadAllText(file) == "old");
                Assert(reader.Extract(dest, Job, key, Conflict.Replace, prefix: "My data") == 1);
                Assert(File.ReadAllText(file) == File.ReadAllText(Sample));
            });
            Check("corruption and recovery", () =>
            {
                string file = Path.Combine(Root, "broken.rar");
                var bytes = File.ReadAllBytes(Path.Combine(Root, "archive.rar"));
                bytes[5000] ^= 1;
                File.WriteAllBytes(file, bytes);
                var reader = new ArchiveReader(file);
                Reject<Exception>(() => reader.Test(Job));
                string dest = Path.Combine(Root, "recover.zip");
                var log = new System.Collections.Generic.List<string>();
                ArchiveEditor.Rewrite(reader, Job, copyTo: dest, recoveryLog: log);
                Assert(log.SequenceEqual(new[] { "My data/sample.txt" }));
                Assert(new ArchiveReader(dest).Test(Job) == 4);
                Assert(bytes.SequenceEqual(File.ReadAllBytes(file)));
            });
            Check("path validation", () =>
            {
                foreach (string name in new[] { "../file", "/abs", "dir\\..\\escape", "LPT1.txt",
                    "C:/file", "x:stream", "CON", "a/.../file", "dir /file", "\\\\server\\file" })
                    Reject<InvalidDataException>(() => Paths.Target(Root, name));
                Assert(Paths.Member("./docs/test") == "docs/test");
            });
            Check("reject traversal archive", () =>
            {
                string path = Path.Combine(Root, "bad.zip");
                using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
                    zip.CreateEntry("../outside.txt");
                Reject<InvalidDataException>(() => new ArchiveReader(path).Extract(Path.Combine(Root, "dest"), Job));
                Assert(!File.Exists(Path.Combine(Root, "outside.txt")));
            });
            Check("preserve source and existing archive", () =>
            {
                string path = Path.Combine(Root, "existing.zip");
                File.WriteAllText(path, "original");
                Reject<IOException>(() => ArchiveWriter.Create(path, new[] { path }, Job, replace: true));
                Reject<IOException>(() => ArchiveWriter.Create(Path.Combine(Data, "self.rar"), new[] { Data }, Job));
                Reject<IOException>(() => ArchiveWriter.Create(path + ".gz", new[] { Data }, Job));
                using var stop = new CancellationTokenSource();
                var cancel = new Job(stop.Token, name => { if (name == "My data") stop.Cancel(); });
                Reject<OperationCanceledException>(() => ArchiveWriter.Create(path, new[] { Data }, cancel, replace: true));
                Assert(File.ReadAllText(path) == "original");
            });
        }
        finally { Directory.Delete(Root, true); }
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
