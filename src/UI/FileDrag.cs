using System;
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
                bool staged = e.Data.GetDataPresent(StagedSelection.Marker, false);
                switch (DropIntent(paths, archive, Nested || members.Any(m => m.Encrypted), navigation, staged))
                {
                    case DropAction.Open:
                        if (staged) OpenDroppedArchive(paths[0]);
                        else Go(paths[0]);
                        break;
                    case DropAction.Add:
                        if (!Add(paths, stagedInputs: staged)) return;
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
            var cleanup = StagedSelection.Track(folder);
            var child = new MainForm(new[] { copy }, directory);
            child.FormClosed += (_, _) => cleanup();
            child.Show(this);
        }
        catch { StagedSelection.Remove(folder); throw; }
    }

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();

    void DragSelection(Member item)
    {
        if (dragging) return;
        var keys = KeysSelected;
        if (!keys.Contains(item.Key)) keys = new[] { item.Key };
        var stage = Inside ? new StagedSelection(archive, prefix, keys) : null;
        var data = StagedSelection.FileList(stage?.Files ?? keys, stage != null);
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
            if (stage != null) stage.FinishDrop(this, (result & DragDropEffects.Copy) != 0);
        }
        if (failure != null) throw failure;
    }
}
