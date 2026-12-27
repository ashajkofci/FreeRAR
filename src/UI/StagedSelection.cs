using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FreeRAR;

internal sealed partial class MainForm
{
    // A nested viewer needs the files until its dialog returns. Clipboard
    // recipients and external viewers can read them until this window closes.
    void WithSelection(string[] keys, string title, Action<string[]> use, bool singleFile, bool keepUntilClose)
    {
        if (!Inside) { use(keys); return; }

        var stage = new StagedSelection(archive, prefix, keys);
        bool retained = false;
        try
        {
            int count = Dialog.Run(this, title, job => stage.Prepare(job, password,
                () => (string)Invoke(new Func<string>(() => SetPassword(Form.ActiveForm ?? this) ? password : null))));
            if (singleFile && (count != 1 || !File.Exists(stage.Files[0])))
                throw new FileNotFoundException(Path.GetFileName(keys[0]));

            use(stage.Files);
            if (keepUntilClose && !IsDisposed)
            {
                Disposed += (_, _) => stage.Cleanup();
                retained = true;
            }
        }
        finally { if (!retained) stage.Cleanup(); }
    }
}

// Offer paths immediately for a drag, but only decode when the recipient is ready.
internal sealed class StagedSelection
{
    internal const string Marker = "FreeRAR.ArchiveSelection";
    readonly string archive, prefix, directory;
    readonly (long size, DateTime modified, long? changed)? original;
    readonly string[] keys;
    bool created;
    Func<bool> removeCopies;
    internal string[] Files { get; }

    internal StagedSelection(string archive, string prefix, string[] keys)
    {
        if (keys.Length == 0) throw new InvalidOperationException(L.T("Select a file or folder first."));
        this.archive = archive;
        original = Paths.Snapshot(archive);
        this.prefix = prefix;
        this.keys = keys;
        directory = Path.Combine(Path.GetTempPath(), "FreeRAR-drop-" + Guid.NewGuid().ToString("N"));
        Files = keys.Select(key =>
        {
            if (!Paths.Same(Paths.Parent(key), prefix)) throw new InvalidDataException(key);
            return Paths.Target(directory, Path.GetFileName(Paths.Member(key)));
        }).ToArray();
    }

    internal static DataObject FileList(string[] files, bool staged)
    {
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, false, files);
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
        if (staged) data.SetData(Marker, new MemoryStream(new byte[] { 1 }));
        return data;
    }

    internal int Prepare(Job job, string password = null, Func<string> prompt = null)
    {
        job.Check();
        if (original == null || original != Paths.Snapshot(archive))
            throw new IOException(L.T("Archive changed during extraction. Try again."));
        if (created || Directory.Exists(directory)) throw new IOException(directory);
        Directory.CreateDirectory(directory);
        created = true;
        if (job.Meter != null)
        {
            job.Meter.Prepare(job, new[] { archive }, password, ArchiveReader.ExtractionFilter(keys, prefix, "*", ""));
            job.Meter.Begin(0, job.Bytes);
            job.Item(Path.GetFileName(archive));
        }
        int count = new ArchiveReader(archive, password).Extract(directory, job, keys, prefix: prefix, requestPassword: prompt);
        job.Check();
        if (original != Paths.Snapshot(archive) || Files.Any(path => !File.Exists(path) && !Directory.Exists(path)))
            throw new IOException(L.T("Archive changed during extraction. Try again."));
        removeCopies = Track(directory, job);
        return count;
    }

    // Once another application receives these paths it can add, edit or move
    // files. Only remove unchanged copies and empty directories we created.
    internal static Func<bool> Track(string root, Job job = null)
    {
        var files = new List<(string key, (long size, DateTime modified, long? changed)? stamp)>();
        var folders = new List<string>();
        void Record(string dir)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(dir))
            {
                job?.Check();
                Paths.NoLink(path);
                string key = path.Substring(root.Length + 1);
                if (Directory.Exists(path))
                {
                    Record(path);
                    folders.Add(key);
                }
                else files.Add((key, Paths.Snapshot(path)));
            }
        }
        Record(root);
        return () =>
        {
            bool ok = true;
            foreach (var (key, stamp) in files)
            {
                try
                {
                    string path = Paths.Target(root, key);
                    if (stamp.HasValue && Paths.Snapshot(path) == stamp) File.Delete(path);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ok = false; }
            }
            foreach (var key in folders.Concat(new[] { "" }))
            {
                try
                {
                    string path = key.Length == 0 ? root : Paths.Target(root, key);
                    Paths.NoLink(path);
                    if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                        Directory.Delete(path);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ok = false; }
            }
            return ok;
        };
    }

    internal static bool Remove(string folder)
    {
        try
        {
            Paths.NoLink(folder);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal bool Cleanup() => !created || (removeCopies?.Invoke() ?? Remove(directory));

    internal void FinishDrop(Form owner, bool copied)
    {
        if (!created || (!copied && Cleanup())) return;
        if (owner.IsDisposed) { Cleanup(); return; }
        // Give delayed drop targets time to open the files. A still-open
        // file gets a second cleanup attempt when the source window closes.
        var timer = new Timer { Interval = 60000 };
        void Closing(object sender, FormClosedEventArgs e)
        {
            timer.Dispose();
            Cleanup();
        }
        owner.FormClosed += Closing;
        timer.Tick += async (_, _) =>
        {
            timer.Dispose();
            owner.FormClosed -= Closing;
            if (!await System.Threading.Tasks.Task.Run(Cleanup) && !owner.IsDisposed) owner.FormClosed += Closing;
        };
        timer.Start();
    }
}
