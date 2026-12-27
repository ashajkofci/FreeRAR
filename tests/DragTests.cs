using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace FreeRAR;

internal static class DragTests
{
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static void Routes(string root)
    {
        var a = Path.Combine(root, "a.zip");
        var b = Path.Combine(root, "b.rar");
        var text = Path.Combine(root, "read me.txt");
        DropAction Intent(string current, bool navigation, params string[] paths) =>
            MainForm.DropIntent(paths, current, false, navigation);
        Require(Intent(null, false, a) == DropAction.Open, "Open archive");
        Require(Intent(null, false, a, b) == DropAction.Add, "Multiple archives");
        Require(Intent(null, false, text, root) == DropAction.Add, "File and directory");
        Require(Intent(null, false, root) == DropAction.Add && Intent(null, true, root) == DropAction.Open, "Directory");
        Require(Intent(a, true, b) == DropAction.Open && Intent(a, false, b) == DropAction.Add, "Drop zone");
        Require(Intent(a, true, text) == DropAction.Add, "Toolbar file");
        Require(Intent(a, false, a) == DropAction.None && Intent(a, false, root) == DropAction.None, "Self add");
        Require(Intent(a, false, "relative") == DropAction.None && Intent(a, false) == DropAction.None, "Invalid input");
        Require(Intent(a + ".gz", false, text) == DropAction.None && Intent(a + ".xz", false, text) == DropAction.None,
            "Read-only format");
        Require(MainForm.DropIntent(new[] { b }, a, true, false) == DropAction.None &&
            MainForm.DropIntent(new[] { b }, a, true, true) == DropAction.Open, "Read-only navigation");
        Require(MainForm.DropIntent(new[] { root }, null, false, true, true) == DropAction.Add, "Temporary directory");

        var plain = new DataObject(DataFormats.Text, a);
        var data = StagedSelection.FileList(new[] { a, b }, false);
        Require(!MainForm.CanCopy(plain, DragDropEffects.All, false) &&
            !MainForm.CanCopy(data, DragDropEffects.Move, false) &&
            !MainForm.CanCopy(data, DragDropEffects.Copy, true), "Text, move or self drag was accepted");
        Require(MainForm.CanCopy(data, DragDropEffects.Copy, false) && !data.GetDataPresent(StagedSelection.Marker),
            "File drop not offered");
    }

    static string Build(string root, string suffix)
    {
        string source = Directory.CreateDirectory(Path.Combine(root, "Trip")).FullName;
        Directory.CreateDirectory(Path.Combine(source, "旅", "empty"));
        File.WriteAllText(Path.Combine(source, "旅", "é & 漢.txt"), "inside");
        File.WriteAllText(Path.Combine(source, "map.txt"), "one");
        File.WriteAllBytes(Path.Combine(source, "zero.bin"), Array.Empty<byte>());
        File.WriteAllText(Path.Combine(source, "omit.txt"), "not selected");
        return ArchiveWriter.Create(Path.Combine(root, "sample" + suffix), new[] { source }, new Job());
    }

    public static void Transfer(string root, string suffix)
    {
        string archive = Build(root, suffix);
        byte[] source = File.ReadAllBytes(archive);
        var drag = new StagedSelection(archive, "Trip", new[] { "Trip/旅", "Trip/map.txt", "Trip/zero.bin" });
        string folder = Path.GetDirectoryName(drag.Files[0]);
        try
        {
            Require(!Directory.Exists(folder), "Started extracting on hover");
            var job = new Job { Meter = new ExtractionMeter() };
            Require(drag.Prepare(job) == 3, "Wrong count");
            var progress = job.Meter.Read(job.Bytes, 1);
            Require(progress.archive == Path.GetFileName(archive) && progress.estimate == (suffix == ".tar.gz"),
                "Wrong drag archive or estimate");
            Require(job.Bytes == 9 && (progress.estimate || progress.total == 9), "Total includes unselected entries");
            Require(File.ReadAllText(Path.Combine(drag.Files[0], "é & 漢.txt")) == "inside" &&
                Directory.Exists(Path.Combine(drag.Files[0], "empty")), "Lost folder contents");
            Require(File.ReadAllText(drag.Files[1]) == "one" && new FileInfo(drag.Files[2]).Length == 0,
                "Wrong content or empty file");
            Require(Directory.GetFileSystemEntries(folder).Length == 3 && File.ReadAllBytes(archive).SequenceEqual(source),
                "Changed selection or original archive");
        }
        finally { Require(drag.Cleanup() && !Directory.Exists(folder), "Orphaned drag"); }
    }

    public static void Progress(string root)
    {
        string archive = Build(root, ".zip");
        using var browser = new Form { Opacity = 0, ShowInTaskbar = false };
        browser.Show();
        foreach (bool background in new[] { false, true })
        {
            var drag = new StagedSelection(archive, "Trip", new[] { "Trip/map.txt" });
            using var view = new ExtractionProgress(browser, false) { Opacity = 0 };
            void Click(string name) => view.Controls.OfType<Button>().Single(b => b.Text == L.T(name)).PerformClick();
            try
            {
                view.RunForDrop(job =>
                {
                    int count = drag.Prepare(job);
                    browser.Invoke(new Action(() =>
                    {
                        Require(!browser.Enabled && view.InBackground == background && browser.Visible != background,
                            "Wrong initial state for drag extraction");
                        view.RestoreProgress();
                        var bars = view.Controls.OfType<Panel>().Single().Controls.OfType<ProgressBar>();
                        Require(bars.Select(b => b.Value).OrderBy(x => x).SequenceEqual(new[] { 99, 100 }),
                            "Missing current file or total progress");
                        Click("Pause");
                        Click("Background");
                        Require(view.InBackground && !browser.Visible && !view.Visible, "Drag did not enter tray");
                        view.RestoreProgress();
                        Click(background ? "Cancel" : "Continue");
                        if (!background) Click("Background");
                    }));
                    // Even a late cancellation must stop the handoff to Explorer.
                    if (background) return count;
                    return view.Ask(() =>
                    {
                        Require(view.Visible && browser.Visible && !view.InBackground, "Hidden password prompt");
                        return count;
                    });
                }, background);
                Require(!background && File.ReadAllText(drag.Files[0]) == "one", "Wrong drop result");
            }
            catch (OperationCanceledException) when (background) { }
            finally { drag.FinishDrop(browser, false); }
            Require(browser.Visible && browser.Enabled && !view.InBackground && !view.Visible, "Owner not restored");
            Require(!Directory.Exists(Path.GetDirectoryName(drag.Files[0])), "Cancelled drag left temporary files");
        }
    }

    public static void WindowTargets(string root)
    {
        string first = Build(root, ".zip");
        string second = Path.Combine(root, "second.zip");
        File.Copy(first, second);
        using var browser = new MainForm(Array.Empty<string>()) { ShowInTaskbar = false, Opacity = 0 };
        var list = browser.Controls.OfType<ListView>().Single();
        var bar = browser.Controls.OfType<ToolStrip>().Single(b => b.GetType() == typeof(ToolStrip));
        var address = browser.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<ComboBox>()).Single();
        void Drop(Control control, string archive, DragDropEffects offered = DragDropEffects.Copy)
        {
            Require(control.AllowDrop, "Target is not registered");
            var args = new DragEventArgs(StagedSelection.FileList(new[] { archive }, false), 1, 0, 0,
                offered, DragDropEffects.None);
            foreach (string eventName in new[] { "OnDragEnter", "OnDragDrop" })
            {
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(Control).GetMethod(eventName, flags).Invoke(control, new object[] { args });
                Require(args.Effect == (offered & DragDropEffects.Copy), eventName + " wrong effect");
            }
            if (offered == DragDropEffects.Copy)
                Require(address.Text == archive, "Archive was not opened");
        }
        Drop(list, first);
        Drop(bar, second);
        Drop(address, first);
        Drop(browser, second, DragDropEffects.Move);
        Require(address.Text == first, "A move-only drop changed the active archive");
    }

    public static void SingleStream(string root)
    {
        string source = Path.Combine(Directory.CreateDirectory(root).FullName, "one.txt");
        File.WriteAllText(source, "GZ sample");
        string archive = ArchiveWriter.Create(source + ".gz", new[] { source }, new Job());
        var drag = new StagedSelection(archive, "", new[] { "one.txt" });
        try
        {
            var job = new Job { Meter = new ExtractionMeter() };
            Require(drag.Prepare(job) == 1 && File.ReadAllText(drag.Files[0]) == "GZ sample", "GZ payload");
            Require(job.Meter.Read(job.Bytes, 1).estimate, "GZ progress must be approximate");
        }
        finally { Require(drag.Cleanup(), "GZ cleanup failed"); }
    }

    public static void Cancel(string root)
    {
        string archive = Build(root, ".zip");
        var drag = new StagedSelection(archive, "Trip", new[] { "Trip/旅" });
        using var cancel = new CancellationTokenSource();
        try
        {
            drag.Prepare(new Job(cancel.Token, _ => cancel.Cancel()));
            throw new Exception("Ignored cancellation");
        }
        catch (OperationCanceledException) { }
        finally { Require(drag.Cleanup(), "Cancelled cleanup failed"); }
        var changed = new StagedSelection(archive, "Trip", new[] { "Trip/map.txt" });
        File.AppendAllText(archive, "changed");
        try { changed.Prepare(new Job()); throw new Exception("Stale archive"); }
        catch (IOException) { }
        finally { Require(changed.Cleanup(), "Changed cleanup failed"); }
        Require(!Directory.Exists(Path.GetDirectoryName(drag.Files[0])) &&
            !Directory.Exists(Path.GetDirectoryName(changed.Files[0])), "Leaked staging directory");
    }

    public static void Protected(string root, string suffix)
    {
        string source = Path.Combine(Directory.CreateDirectory(root).FullName, "message.txt");
        File.WriteAllText(source, "encrypted sample");
        const string password = "drag sample";
        string archive = ArchiveWriter.Create(Path.Combine(root, "protected" + suffix), new[] { source },
            new Job(), rar: new RarOptions { Password = password, HideNames = suffix == ".rar" });
        foreach (bool decline in new[] { true, false })
        {
            var drag = new StagedSelection(archive, "", new[] { "message.txt" });
            int prompts = 0;
            try
            {
                drag.Prepare(new Job(), prompt: () => { prompts++; return decline ? null : password; });
                Require(!decline && File.ReadAllText(drag.Files[0]) == "encrypted sample", "Encrypted drag");
            }
            catch (OperationCanceledException) when (decline) { }
            finally { Require(drag.Cleanup() && !File.Exists(drag.Files[0]), "Password cleanup"); }
            Require(prompts == 1, "Password prompt count");
        }
    }

    public static void AddToFolder(string root)
    {
        string from = Build(root, ".rar");
        string to = Path.Combine(root, "destination.zip");
        string existing = Path.Combine(root, "map.txt");
        File.WriteAllText(existing, "previous");
        ArchiveWriter.Create(to, new[] { existing }, new Job());
        var drag = new StagedSelection(from, "Trip", new[] { "Trip/旅", "Trip/map.txt" });
        try
        {
            drag.Prepare(new Job());
            ArchiveEditor.Rewrite(new ArchiveReader(to), new Job(), drag.Files, "photos");
        }
        finally { Require(drag.Cleanup(), "Archive-to-archive cleanup"); }
        string output = Path.Combine(root, "result");
        new ArchiveReader(to).Extract(output, new Job());
        Require(File.ReadAllText(Path.Combine(output, "photos", "map.txt")) == "one" &&
            File.ReadAllText(Path.Combine(output, "map.txt")) == "previous" &&
            File.ReadAllText(Path.Combine(output, "photos", "旅", "é & 漢.txt")) == "inside",
            "Archive folder boundaries");
    }

    public static void Cleanup(string root)
    {
        string archive = Build(root, ".zip");
        var drag = new StagedSelection(archive, "Trip", new[] { "Trip/map.txt" });
        drag.Prepare(new Job());
        using (File.OpenRead(drag.Files[0])) Require(!drag.Cleanup(), "Discarded an in-use file");
        Require(drag.Cleanup() && drag.Cleanup(), "Retry and repeated cleanup");
        var folder = new StagedSelection(archive, "Trip", new[] { "Trip/旅" });
        folder.Prepare(new Job());
        var added = Path.Combine(folder.Files[0], "user-created.txt");
        var edited = Path.Combine(folder.Files[0], "é & 漢.txt");
        File.WriteAllText(added, "keep");
        File.WriteAllText(edited, "edited copy");
        folder.Cleanup();
        Require(File.Exists(added), "Cleanup removed a file created by the recipient.");
        Require(File.ReadAllText(edited) == "edited copy", "Cleanup deleted an edited file.");
        File.Delete(added);
        File.Delete(edited);
        Require(folder.Cleanup(), "Final cleanup");
        using var owner = new Form { Opacity = 0, ShowInTaskbar = false };
        owner.Show();
        var delayed = new StagedSelection(archive, "Trip", new[] { "Trip/map.txt" });
        delayed.Prepare(new Job());
        delayed.FinishDrop(owner, true);
        Require(File.ReadAllText(delayed.Files[0]) == "one", "Late reader lost the copy");
        owner.Close();
        Require(!Directory.Exists(Path.GetDirectoryName(delayed.Files[0])), "Window close left a temporary copy");
    }

    // Exercise the real Windows folder drop target on the test STA, without
    // registering a shell extension, moving the mouse or using the clipboard.
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IDropTarget target);
    }

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDropTarget
    {
        void DragEnter(ComData data, int keys, long point, ref int effect);
        void DragOver(int keys, long point, ref int effect);
        void DragLeave();
        void Drop(ComData data, int keys, long point, ref int effect);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string name, IntPtr context, ref Guid iid, out IShellItem item);

    public static void Explorer(string root, int cycles = 12)
    {
        Application.OleRequired();
        var archives = new[] { ".zip", ".rar", ".7z", ".tar", ".tar.gz" }
            .Select(ext => Build(Path.Combine(root, ext.Substring(1)), ext)).ToArray();
        var itemId = typeof(IShellItem).GUID;
        var handler = new Guid("3981e225-f559-11d3-8e3a-00c04f6837d5");
        var targetId = typeof(IDropTarget).GUID;
        for (int i = 0; i < cycles; ++i)
        {
            string dest = Directory.CreateDirectory(Path.Combine(root, "drop " + i)).FullName;
            SHCreateItemFromParsingName(dest, IntPtr.Zero, ref itemId, out IShellItem item);
            item.BindToHandler(IntPtr.Zero, ref handler, ref targetId, out IDropTarget target);
            var drag = new StagedSelection(archives[i % archives.Length], "Trip", new[] { "Trip/旅", "Trip/map.txt", "Trip/zero.bin" });
            var data = StagedSelection.FileList(drag.Files, true);
            int copy = (int)DragDropEffects.Copy;
            try
            {
                int effect = copy;
                target.DragEnter(data, 1, 0, ref effect);
                Require(effect == copy, "Explorer rejected drag");
                target.DragOver(1, 0, ref effect);
                Require(effect == copy && !Directory.Exists(Path.GetDirectoryName(drag.Files[0])), "Hover extracted data");
                if (i % 3 == 0)
                {
                    target.DragLeave();
                    Require(!Directory.EnumerateFileSystemEntries(dest).Any(), "Cancelled drop wrote files");
                    continue;
                }
                drag.Prepare(new Job());
                target.Drop(data, 0, 0, ref effect);
                Require(effect == copy && File.Exists(drag.Files[1]), "Move instead of copy");
                Require(File.ReadAllText(Path.Combine(dest, "旅", "é & 漢.txt")) == "inside" &&
                    Directory.Exists(Path.Combine(dest, "旅", "empty")) &&
                    File.ReadAllText(Path.Combine(dest, "map.txt")) == "one" &&
                    new FileInfo(Path.Combine(dest, "zero.bin")).Length == 0, "Explorer copy mismatch");
            }
            finally
            {
                Marshal.ReleaseComObject(target);
                Marshal.ReleaseComObject(item);
                Require(drag.Cleanup(), "Explorer cleanup failed");
            }
        }
    }
}
