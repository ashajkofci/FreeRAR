using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FreeRAR;

internal static class ExtractionTests
{
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static byte[] Digest(string path)
    {
        using var input = File.OpenRead(path);
        using var sha = SHA256.Create();
        return sha.ComputeHash(input);
    }

    static string Fixture(string root, int size)
    {
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "payload.bin");
        byte[] data = new byte[size];
        new Random(1234).NextBytes(data);
        // A mix of unique and repeated blocks makes this a reproducible workload.
        for (int offset = 65536; offset < size; offset += 65536)
            Buffer.BlockCopy(data, offset - 65536, data, offset, 49152);
        File.WriteAllBytes(file, data);
        return file;
    }

    static void Together(int workers, Action<int> action)
    {
        using var start = new Barrier(workers);
        var tasks = Enumerable.Range(0, workers).Select(i => Task.Factory.StartNew(() =>
        {
            Require(start.SignalAndWait(TimeSpan.FromSeconds(15)), "Worker startup timeout.");
            action(i);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        Require(Task.WaitAll(tasks, TimeSpan.FromMinutes(2)), "Concurrent extraction timeout.");
    }

    public static void Collision(string root, Conflict mode, int size = 2 << 20)
    {
        const int workers = 8;
        var source = Fixture(root, size);
        string archive = Path.Combine(root, "same.zip");
        ArchiveWriter.Create(archive, new[] { source }, new Job());
        string dest = Directory.CreateDirectory(Path.Combine(root, "out")).FullName;
        if (mode == Conflict.Rename) File.WriteAllText(Path.Combine(dest, "payload.bin"), "keep");
        int count = 0, questions = 0;
        Together(workers, _ =>
        {
            int written = new ArchiveReader(archive).Extract(dest, new Job(), conflict: mode,
                ask: _ => { Interlocked.Increment(ref questions); return false; });
            Interlocked.Add(ref count, written);
        });
        var files = Directory.GetFiles(dest);
        if (mode == Conflict.Rename)
        {
            Require(File.ReadAllText(Path.Combine(dest, "payload.bin")) == "keep", "Replaced the original.");
            files = files.Where(p => Path.GetFileName(p) != "payload.bin").ToArray();
        }
        Require(count == files.Length && count == (mode == Conflict.Rename ? workers : 1), "Unexpected collision count.");
        Require(questions == (mode == Conflict.Ask ? workers - 1 : 0), "Unexpected number of overwrite questions.");
        var hash = Digest(source);
        Require(files.All(p => Digest(p).SequenceEqual(hash)), "Partial output after collision.");
    }

    public static void ParallelArchive(string root, string suffix)
    {
        string source = Directory.CreateDirectory(Path.Combine(root, "data")).FullName;
        var random = new Random(559);
        for (int i = 0; i < 270; ++i)
        {
            string folder = Directory.CreateDirectory(Path.Combine(source, $"part-{i / 90}")).FullName;
            int size = i switch { 0 => 0, 43 => 65536, 64 => 262145, 105 => 65537, _ => 2000 + i };
            var bytes = new byte[size];
            random.NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(folder, $"élément 例{i}.bin"), bytes);
        }
        Directory.CreateDirectory(Path.Combine(source, "empty"));
        string big = Path.Combine(source, "payload.bin");
        var noise = new byte[(9 << 20) + 17];
        random.NextBytes(noise);
        File.WriteAllBytes(big, noise); // incompressible data crosses the native decoder threshold
        if (suffix == ".zip")
        {
            Array.Clear(noise, 1 << 20, noise.Length - (1 << 20));
            File.WriteAllBytes(Path.Combine(source, "compressible.bin"), noise);
        }
        var time = new DateTime(2023, 6, 6, 12, 30, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(big, time);
        string path = Path.Combine(root, "packed" + suffix);
        ArchiveWriter.Create(path, new[] { source }, new Job());
        string dest = Path.Combine(root, "out");
        var reader = new ArchiveReader(path);
        Require(reader.Extract(dest, new Job()) == (suffix == ".zip" ? 272 : 271), "Missing files.");
        if (suffix == ".zip")
        {
            var entries = reader.List(new Job());
            Require(entries.Single(e => e.Name == "payload.bin").Packed <= noise.Length + 8192, "Expanded incompressible file.");
            Require(entries.Single(e => e.Name == "compressible.bin").Packed < noise.Length / 2, "Missed DEFLATE path.");
        }
        Require(Directory.Exists(Path.Combine(dest, "data", "empty")), "Lost empty directory.");
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string output = Path.Combine(dest, file.Substring(root.Length + 1));
            Require(Digest(file).SequenceEqual(Digest(output)), "Wrong bytes for " + file);
        }
        Require(File.GetLastWriteTimeUtc(Path.Combine(dest, "data", "payload.bin")) == time, "Lost modification time.");
        string single = "data/part-2/élément 例264.bin";
        Require(reader.Extract(Path.Combine(root, "one"), new Job(), new[] { single }) == 1,
            "Could not extract one member from a later block.");
        using var cancel = new CancellationTokenSource();
        var stop = new Job(cancel.Token, name => { if (name.EndsWith("例56.bin")) cancel.Cancel(); });
        string interrupted = Path.Combine(root, "stopped");
        try { reader.Extract(interrupted, stop); throw new InvalidOperationException("Cancellation ignored."); }
        catch (OperationCanceledException) { }
        foreach (var file in Directory.GetFiles(interrupted, "*", SearchOption.AllDirectories))
            Require(Digest(file).SequenceEqual(Digest(Path.Combine(root, file.Substring(interrupted.Length + 1)))),
                "Partial or staged file survived cancellation.");
    }

    public static void PasswordRetry(string root)
    {
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "mixed.zip");
        const string key = "sample-key";
        using (var zip = new ICSharpCode.SharpZipLib.Zip.ZipOutputStream(File.Create(path)))
        {
            zip.PutNextEntry(new ICSharpCode.SharpZipLib.Zip.ZipEntry("open.txt"));
            zip.WriteByte(33);
            zip.CloseEntry();
            zip.Password = key;
            zip.PutNextEntry(new ICSharpCode.SharpZipLib.Zip.ZipEntry("protected.txt") { AESKeySize = 256 });
            zip.WriteByte(34);
            zip.CloseEntry();
        }
        foreach (var mode in new[] { Conflict.Ask, Conflict.Skip, Conflict.Rename, Conflict.Replace })
        {
            var dest = Directory.CreateDirectory(Path.Combine(root, mode.ToString())).FullName;
            int prompts = 0, questions = 0;
            var job = new Job();
            int count = new ArchiveReader(path, mode == Conflict.Replace ? "old-password" : null)
                .Extract(dest, job, conflict: mode, ask: _ => { questions++; return false; },
                    requestPassword: () => { prompts++; return key; });
            Require(prompts == 1 && questions == 0 && count == 2, "Replayed a decision in " + mode);
            Require(job.Bytes == 2 && Directory.GetFiles(dest).Length == 2, "Rewrote a file in " + mode);
            Require(File.ReadAllText(Path.Combine(dest, "open.txt")) == "!" &&
                File.ReadAllText(Path.Combine(dest, "protected.txt")) == "\"", "Wrong output after retry.");
        }
        Require(!ArchiveReader.NeedsPassword(new IOException("Access denied: password.txt")) &&
            !ArchiveReader.NeedsPassword(new InvalidDataException("Length or CRC mismatch: password.txt")),
            "Filename was treated as a password error.");
        var changed = Path.Combine(root, "changed");
        string other = Path.Combine(root, "different.zip");
        string file = Path.Combine(root, "different.txt");
        File.WriteAllText(file, "different archive");
        ArchiveWriter.Create(other, new[] { file }, new Job());
        try
        {
            new ArchiveReader(path).Extract(changed, new Job(), requestPassword: () =>
            {
                File.Copy(other, path, true);
                return key;
            });
            throw new InvalidOperationException("Extraction continued from a different archive.");
        }
        catch (IOException e) when (e.Message == L.T("Archive changed during extraction. Try again.")) { }
        Require(File.ReadAllText(Path.Combine(changed, "open.txt")) == "!" &&
            Directory.GetFiles(changed).Length == 1, "Mixed two archives.");
    }

    public static void CancelPaused(string root, string suffix, int runs = 1)
    {
        var source = Fixture(root, 2 << 20);
        string archive = Path.Combine(root, "input" + suffix);
        ArchiveWriter.Create(archive, new[] { source }, new Job(), level: 0);
        string dest = Directory.CreateDirectory(Path.Combine(root, "out")).FullName;
        string target = Path.Combine(dest, "payload.bin");
        File.WriteAllText(target, "original");
        for (int i = 0; i < runs; i++) CancelStaged(archive, dest, target);
    }

    static void CancelStaged(string archive, string dest, string target)
    {
        using var resume = new ManualResetEventSlim(true);
        using var token = new CancellationTokenSource();
        var job = new Job(token.Token, _ => resume.Reset(), resume);
        var result = Task.Run(() =>
        {
            try { new ArchiveReader(archive).Extract(dest, job, conflict: Conflict.Replace); }
            catch (OperationCanceledException) { return true; }
            return false;
        });
        bool staged = SpinWait.SpinUntil(() => Directory.GetFiles(dest).Length == 2 || result.IsCompleted, 10000);
        token.Cancel();
        Require(result.Wait(10000) && result.Result, "Paused worker did not cancel.");
        Require(staged && !resume.IsSet && job.Bytes == 0, "Did not stop at the pause gate.");
        Require(Directory.GetFiles(dest).Length == 1 && File.ReadAllText(target) == "original", "Incomplete rollback.");
    }

    public static void Selections(string root)
    {
        var keys = Enumerable.Range(0, 2048).Select(i => "Trip/Folder" + i).ToArray();
        var filter = ArchiveReader.ExtractionFilter(keys, "Trip", "*", "");
        Require(filter(new Member { Key = "TRIP/folder42/sub/file.txt" }), "Missing descendant");
        Require(!filter(new Member { Key = "Trip/Folder42a/file.txt" }), "Matched a partial folder name");
        Require(!filter(new Member { Key = "Trip/Folder2048" }), "Matched an unselected sibling");
        Require(ArchiveReader.ExtractionFilter(Array.Empty<string>(), "", "*", "") == null, "Empty selection");

        string source = Directory.CreateDirectory(Path.Combine(root, "Trip")).FullName;
        foreach (string name in new[] { "Keep", "Keep old", "Next" })
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(source, name)).FullName, "a.txt"), name);
        string path = ArchiveWriter.Create(Path.Combine(root, "selection.zip"), new[] { source }, new Job());
        var reader = new ArchiveReader(path);
        var selection = new[] { "trip/keep", "Trip/KEEP/a.txt", "TRIP/NEXT/a.txt" };
        var members = reader.List(new Job());
        Require(reader.Test(new Job(), selection) == members.Count(m => selection.Any(s => Paths.Within(m.Key, s))),
            "Test counted a member twice or included a sibling");
        string dest = Path.Combine(root, "result");
        Require(reader.Extract(dest, new Job(), selection, prefix: "Trip") == 2 &&
            File.ReadAllText(Path.Combine(dest, "Keep", "a.txt")) == "Keep" &&
            File.ReadAllText(Path.Combine(dest, "Next", "a.txt")) == "Next" &&
            !Directory.Exists(Path.Combine(dest, "Keep old")), "Wrong extracted selection");
    }

    public static void Totals(string root)
    {
        var data = Directory.CreateDirectory(Path.Combine(root, "data")).FullName;
        string first = Path.Combine(root, "first.zip"), second = Path.Combine(root, "second.7z");
        string file = Path.Combine(data, "keep.txt");
        File.WriteAllBytes(file, new byte[1024]);
        File.WriteAllBytes(Path.Combine(data, "skip.txt"), new byte[333]);
        File.WriteAllBytes(Path.Combine(data, "other.bin"), new byte[999]);
        ArchiveWriter.Create(first, new[] { data }, new Job());
        File.WriteAllBytes(file, new byte[3072]);
        ArchiveWriter.Create(second, new[] { data }, new Job());
        var meter = new ExtractionMeter();
        var job = new Job { Meter = meter };
        var selection = new[] { "data/keep.txt", "data/skip.txt", "data/other.bin" };
        var select = ArchiveReader.ExtractionFilter(selection, "data", "*.txt", "skip*");
        meter.Prepare(job, new[] { first, second }, null, select);
        meter.Begin(0, 0);
        string dest = Path.Combine(root, "out");
        int Extract(string path) => new ArchiveReader(path).Extract(dest, job, selection,
            prefix: "data", include: "*.txt", exclude: "skip*");
        Require(Extract(first) == 1, "Wrong selection.");
        var step = meter.Read(job.Bytes, 2);
        Require(step.percent == 25 && step.total == 4096 && step.remaining == 6 && !step.estimate,
            "Wrong batch total or ETA.");
        meter.Begin(1, job.Bytes);
        Require(meter.Read(job.Bytes, 2).percent == 25 && Extract(second) == 0, "Skipped file or batch boundary.");
        Require(job.Bytes == 1024 && meter.Read(job.Bytes, 2).percent == 99, "Early completion or inflated speed.");
        meter.Finish();
        Require(meter.Read(job.Bytes, 2).percent == 100, "Did not finish.");
        Require(ExtractionProgress.Duration(90061) == "25:01:01" && ExtractionProgress.Duration(-1) == "—",
            "Unknown or long duration.");
        meter = new ExtractionMeter();
        job.Meter = meter;
        meter.Prepare(job, new[] { first }, null, null);
        meter.Begin(0, job.Bytes);
        meter.Catalog(new[] { new Member(), new Member() }, job);
        meter.Resolved();
        Require(meter.Read(job.Bytes, 1).percent == 50, "No progress for a batch of empty files.");
    }

    public static void ProgressFormats(string root)
    {
        string file = Fixture(root, 1 << 20);
        foreach (var ext in Formats.Extensions)
        {
            string path = Path.Combine(root, "archive" + ext);
            ArchiveWriter.Create(path, new[] { file }, new Job());
            var meter = new ExtractionMeter();
            var job = new Job { Meter = meter };
            meter.Prepare(job, new[] { path }, null, null);
            meter.Begin(0, 0);
            Require(new ArchiveReader(path).Extract(path + ".out", job) == 1, ext);
            var result = meter.Read(job.Bytes, 1);
            Require(result.percent == 99 && job.Bytes == 1 << 20, "Wrong counters " + ext);
            Require(result.estimate == (ext == ".gz" || ext == ".tar.gz"), "Incorrect estimate marker " + ext);
            if (!result.estimate) Require(result.total == job.Bytes, "Incorrect header total " + ext);
        }
        // A small compressed stream can fit entirely in the decoder's first
        // read even though almost all the files still have to be extracted.
        string pack = Path.Combine(root, "zeros.tar.gz");
        string[] zeros = Enumerable.Range(0, 16).Select(i => Path.Combine(root, i + ".bin")).ToArray();
        foreach (var path in zeros) File.WriteAllBytes(path, new byte[16384]);
        ArchiveWriter.Create(pack, zeros, new Job());
        var streamMeter = new ExtractionMeter();
        var samples = new System.Collections.Generic.List<int>();
        var streamJob = new Job(report: _ => samples.Add(streamMeter.Read(0, 1).percent)) { Meter = streamMeter };
        streamMeter.Prepare(streamJob, new[] { pack }, null, null);
        streamMeter.Begin(0, 0);
        new ArchiveReader(pack).Extract(pack + ".out", streamJob);
        Require(samples[0] < 10 && samples[8] >= 40 && samples[8] <= 60,
            "Decoder read-ahead distorted progress: " + string.Join(", ", samples));
    }

    public static void Progress(string root)
    {
        string sample = Path.Combine(root, "progress.zip");
        File.WriteAllBytes(sample, Array.Empty<byte>());
        using var browser = new Form { Opacity = 0, ShowInTaskbar = false };
        Exception error = null;
        browser.Shown += async (_, _) =>
        {
            try
            {
                using var view = new ExtractionProgress(browser, false) { Opacity = 0 };
                using var proceed = new ManualResetEventSlim(false);
                var staged = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var task = view.RunAsync(job =>
                {
                    job.Meter.Prepare(job, new[] { sample }, null, null);
                    job.Meter.Begin(0, 0);
                    job.Meter.Catalog(new[] { new Member { Size = 1024 }, new Member { Size = 1024 } }, job);
                    job.Item(new string('x', 100), 1024);
                    staged.SetResult(true);
                    if (!proceed.Wait(10000)) throw new TimeoutException();
                    ready.SetResult(true);
                    job.Copy(new MemoryStream(new byte[512]), Stream.Null);
                    Require(job.Percent == 50, "Wrong file progress.");
                    return view.Ask(() =>
                    {
                        Require(!view.InvokeRequired && view.Visible && browser.Visible && !view.InBackground,
                            "Question hidden in tray or invoked on worker.");
                        var bars = view.Controls.OfType<Panel>().Single().Controls.OfType<ProgressBar>();
                        Require(bars.Select(b => b.Value).OrderBy(x => x).SequenceEqual(new[] { 25, 50 }),
                            "The window must show current and overall percentages.");
                        var active = view.ActiveTime;
                        Thread.Sleep(20);
                        Require(view.ActiveTime == active, "Question time was included.");
                        view.SendToTray();
                        return 7;
                    });
                }, true);
                Require(await Task.WhenAny(staged.Task, Task.Delay(10000)) == staged.Task, "Setup timeout.");
                Require(view.InBackground && !browser.Visible && !view.Visible, "Did not start in tray.");
                view.RestoreProgress();
                Require(view.Visible && browser.Visible && !browser.Enabled && !view.InBackground, "Restore failed.");
                view.Controls.OfType<Button>().Single(b => b.Text == L.T("Pause")).PerformClick();
                view.Controls.OfType<Button>().Single(b => b.Text == L.T("Background")).PerformClick();
                proceed.Set();
                Require(await Task.WhenAny(ready.Task, Task.Delay(10000)) == ready.Task, "Worker startup timeout.");
                var paused = view.ActiveTime;
                await Task.Delay(220);
                Require(paused == view.ActiveTime, "Paused time was included.");
                Require(view.InBackground && !task.IsCompleted, "Pause failed.");
                view.TogglePause();
                Require(await task == 7 && !view.InBackground && !view.Visible && browser.Visible && browser.Enabled,
                    "Progress window or tray survived completion.");
                using var failed = new ExtractionProgress(browser, false) { Opacity = 0 };
                try
                {
                    await failed.RunAsync(_ => throw new InvalidDataException(), true);
                    throw new InvalidOperationException("Worker error hidden.");
                }
                catch (InvalidDataException) { }
                Require(!failed.InBackground && browser.Enabled && browser.Visible, "Browser hidden after failure.");
                using var nested = new Form { Opacity = 0, ShowInTaskbar = false };
                nested.Shown += async (_, _) =>
                {
                    try
                    {
                        using var child = new ExtractionProgress(nested, false) { Opacity = 0 };
                        await child.RunAsync(job =>
                        {
                            job.Check();
                            return (int)nested.Invoke(new Func<int>(() =>
                            {
                                Require(child.InBackground && nested.Modal && !browser.Visible, "Lost nested source.");
                                return 1;
                            }));
                        }, true);
                        Require(browser.Visible && nested.WindowState == FormWindowState.Normal, "Lost nested owner.");
                    }
                    catch (Exception e) { error = e; }
                    finally { nested.Close(); }
                };
                nested.ShowDialog(browser);
                if (error != null) return;
                using var shell = new ExtractionProgress(browser, true) { Opacity = 0, ShowInTaskbar = false };
                using var start = new ManualResetEventSlim(false);
                var shown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                shell.Shown += (_, _) => shown.SetResult(true);
                var second = shell.RunAsync(job =>
                {
                    if (!start.Wait(10000)) throw new TimeoutException();
                    job.Check();
                    return 1;
                }, false);
                await Task.WhenAny(shown.Task, Task.Delay(5000));
                Require(shell.Visible && !browser.Visible, "Shell command showed the browser or lost progress.");
                shell.SendToTray();
                shell.TogglePause();
                start.Set();
                shell.CancelJob();
                try { await second; throw new InvalidOperationException("Cancellation ignored."); }
                catch (OperationCanceledException) { }
                Require(!shell.InBackground && !browser.Visible && browser.Enabled, "Shell cleanup failed.");
            }
            catch (Exception e) { error = e; }
            finally { browser.Close(); }
        };
        Application.Run(browser);
        if (error != null) throw error;
    }

    public static void Stress(string root)
    {
        const int jobs = 24, mib = 8;
        var source = Fixture(root, mib << 20);
        var expected = Digest(source);
        var archives = Formats.Extensions.Select(ext => Path.Combine(root, "data" + ext)).ToArray();
        foreach (string archive in archives)
            ArchiveWriter.Create(archive, new[] { source }, new Job(), level: 1);
        Console.WriteLine("Extraction only, 24 jobs across six formats, 192 MiB output per run.");
        foreach (int workers in new[] { 1, 2, 4, 8 })
        {
            double[] times = new double[3];
            for (int run = 0; run < times.Length; ++run)
            {
                string dest = Directory.CreateDirectory(Path.Combine(root, $"out-{workers}-{run}")).FullName;
                int cursor = -1;
                var timer = Stopwatch.StartNew();
                Together(workers, _ =>
                {
                    int i;
                    while ((i = Interlocked.Increment(ref cursor)) < jobs)
                    {
                        var archive = new ArchiveReader(archives[i % archives.Length]);
                        int count = archive.Extract(Path.Combine(dest, i.ToString()), new Job());
                        Require(count == 1, "Missing output.");
                    }
                });
                times[run] = timer.Elapsed.TotalSeconds;
                foreach (var directory in Directory.GetDirectories(dest))
                {
                    string file = Directory.GetFiles(directory).Single();
                    Require(Digest(file).SequenceEqual(expected), "Bad digest: " + file);
                }
                Require(Directory.GetDirectories(dest).Length == jobs, "Lost a job.");
                Directory.Delete(dest, true);
            }
            double median = times.OrderBy(t => t).ElementAt(1);
            Console.WriteLine($"{workers} workers: {string.Join(", ", times.Select(t => t.ToString("F3")))} s; " +
                $"median {median:F3} s, {jobs * mib / median:F1} MiB/s, 72 files verified");
        }
    }
}
