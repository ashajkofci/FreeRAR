using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FreeRAR;

internal enum DropAction { None, Open, Add }

internal sealed partial class MainForm
{
    bool dragging;

    internal static DropAction DropIntent(string[] paths, string current, bool readOnly, bool navigation, bool staged = false)
    {
        if (paths == null || paths.Length == 0 || paths.Any(p => string.IsNullOrWhiteSpace(p) || !Path.IsPathRooted(p)))
            return DropAction.None;
        if (paths.Length == 1 && (current == null || navigation))
        {
            bool folder = Directory.Exists(paths[0]);
            if (folder ? navigation && !staged : Formats.Supported(paths[0])) return DropAction.Open;
        }
        if (current != null && (readOnly || !Formats.Writable(current) || Formats.Suffix(current) == ".gz" ||
            paths.Any(p => Paths.Same(p, current) || current.StartsWith(p.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))))
            return DropAction.None;
        return DropAction.Add;
    }

    internal static bool CanCopy(IDataObject data, DragDropEffects effects, bool ownDrag)
    {
        if (ownDrag || (effects & DragDropEffects.Copy) == 0 || data == null) return false;
        try { return data.GetDataPresent(DataFormats.FileDrop, false); }
        catch (ExternalException) { return false; }
    }

    bool CanEditCurrent => !Inside || (!Nested && Formats.Writable(archive) && Formats.Suffix(archive) != ".gz"
        && !members.Any(m => m.Encrypted));

    void EnableFileDrops(Control target, bool navigation)
    {
        target.AllowDrop = true;
        target.DragEnter += (_, e) =>
        {
            e.Effect = (navigation || CanEditCurrent) && CanCopy(e.Data, e.AllowedEffect, dragging)
                ? DragDropEffects.Copy : DragDropEffects.None;
        };
        target.DragDrop += (_, e) =>
        {
            e.Effect = DragDropEffects.None;
            if (!CanCopy(e.Data, e.AllowedEffect, dragging)) return;
            Guard(() =>
            {
                if (e.Data.GetData(DataFormats.FileDrop, false) is not string[] files) return;
                if (files.Any(p => string.IsNullOrWhiteSpace(p) || !Path.IsPathRooted(p))) return;
                var paths = files.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (paths.Any(p => !File.Exists(p) && !Directory.Exists(p))) return;
                bool staged = e.Data.GetDataPresent(ArchiveDrag.Marker, false);
                switch (DropIntent(paths, archive, Nested || members.Any(m => m.Encrypted), navigation, staged))
                {
                    case DropAction.Open:
                        if (staged) OpenDroppedArchive(paths[0]);
                        else Go(paths[0]);
                        break;
                    case DropAction.Add:
                        if (!Add(paths, fromArchiveDrop: staged)) return;
                        break;
                    default: return;
                }
                e.Effect = DragDropEffects.Copy;
            });
        };
    }

    void OpenDroppedArchive(string source)
    {
        // A drag source can release its files as soon as the drop returns.
        // Give a nested archive its own read-only lifetime.
        string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
            "FreeRAR-view-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string copy = Paths.Target(folder, Path.GetFileName(source));
            Dialog.Run(this, L.T("Copying files"), job =>
            {
                using var input = new SourceFile(source, job);
                using (var output = new FileStream(copy, FileMode.CreateNew, FileAccess.Write)) input.CopyTo(output);
                Origin.Apply(copy, Origin.Read(source));
                return true;
            });
            var cleanup = ArchiveDrag.Track(folder);
            var child = new MainForm(new[] { copy }, directory);
            child.FormClosed += (_, _) => cleanup();
            child.Show(this);
        }
        catch { ArchiveDrag.Remove(folder); throw; }
    }

    int PrepareSelection(ArchiveDrag stage, string title) =>
        Dialog.Run(this, title, job => stage.Prepare(job, password,
            () => (string)Invoke(new Func<string>(() => SetPassword(Form.ActiveForm ?? this) ? password : null))));

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();

    void DragSelection(Member item)
    {
        if (dragging) return;
        var keys = KeysSelected;
        if (!keys.Contains(item.Key)) keys = new[] { item.Key };
        var stage = Inside ? new ArchiveDrag(archive, prefix, keys) : null;
        var data = ArchiveDrag.FileList(stage?.Files ?? keys, stage != null);
        bool accepted = false;
        Exception failure = null;
        void Feedback(object sender, GiveFeedbackEventArgs e) => accepted = (e.Effect & DragDropEffects.Copy) != 0;
        void Continue(object sender, QueryContinueDragEventArgs e)
        {
            if (e.Action != DragAction.Drop || stage == null) return;
            if (!accepted || e.EscapePressed) { e.Action = DragAction.Cancel; return; }
            try
            {
                // The mouse is up. Let the progress buttons and tray receive clicks.
                ReleaseCapture();
                using var progress = new ExtractionProgress(this, false);
                progress.RunForDrop(job => stage.Prepare(job, password,
                    () => progress.Ask(() => SetPassword(progress) ? password : null)), settings.BackgroundExtraction);
            }
            catch (Exception ex)
            {
                failure = ex;
                e.Action = DragAction.Cancel;
            }
        }
        dragging = true;
        list.GiveFeedback += Feedback;
        list.QueryContinueDrag += Continue;
        var result = DragDropEffects.None;
        try { result = list.DoDragDrop(data, DragDropEffects.Copy); }
        finally
        {
            list.QueryContinueDrag -= Continue;
            list.GiveFeedback -= Feedback;
            dragging = false;
            if (stage != null) stage.Finish(this, (result & DragDropEffects.Copy) != 0);
        }
        if (failure != null) throw failure;
    }
}

// Offer paths immediately, but wait for a real drop before decoding. The
// synchronous FileDrop transfer keeps the temporary copies alive through Drop.
internal sealed class ArchiveDrag
{
    internal const string Marker = "FreeRAR.ArchiveSelection";
    readonly string archive, prefix, directory;
    readonly (long size, DateTime modified, long? changed)? original;
    readonly string[] keys;
    bool created;
    Func<bool> removeCopies;
    internal string[] Files { get; }

    internal ArchiveDrag(string archive, string prefix, string[] keys)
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

    internal void Finish(Form owner, bool copied)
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
