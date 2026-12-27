using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FreeRAR;

internal static class FileOpeningTests
{
    static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }

    public static void Routing()
    {
        foreach (var name in new[] { "README", "Makefile", "NOTES.TxT", "log.md", ".gitignore", "code.py",
            "source.cpp", "test.cs", "script.ps1", "index.html", "job.cmd", "values.json", "info.xml" })
            Require(MainForm.OpenAsText(name), name);
        foreach (var name in new[] { "photo.JpG", "song.mp3", "movie.mp4", "form.pdf", "image.png", "book.xlsx", "note.docx" })
            Require(!MainForm.OpenAsText(name) && !MainForm.CanLaunchProgram(name), name);
        foreach (var name in new[] { "picture.jpg.EXE", "installer.msi", "shortcut.Lnk", "launch.url", "app.scr" })
            Require(MainForm.CanLaunchProgram(name), name);
    }

    public static void Documents(string root)
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, "inside")).FullName;
        string source = Path.Combine(folder, "Résumé & 漢.pdf");
        byte[] data = new byte[ArchiveReader.PreviewLimit + 100];
        new Random(17).NextBytes(data);
        File.WriteAllBytes(source, data);
        File.WriteAllText(Path.Combine(folder, "omit.txt"), "unselected");
        string zip = ArchiveWriter.Create(Path.Combine(root, "docs.zip"), new[] { folder }, new Job());
        var zone = System.Text.Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
        Origin.Apply(zip, zone);
        string temporary = null, edited = null, failed = null;
        using (var form = new MainForm(Array.Empty<string>()))
        {
            form.OpenAssociated(new Member { Key = source }, start =>
                Require(start.UseShellExecute && start.FileName == source && start.Arguments == "", "Disk path changed"));
            form.Go(zip + "\\inside");
            var entry = new Member { Key = "inside/" + Path.GetFileName(source) };
            form.OpenAssociated(entry, start =>
            {
                temporary = start.FileName;
                Require(start.UseShellExecute && start.ErrorDialog && start.Arguments == "" &&
                    Path.GetFileName(temporary) == entry.Name && temporary != source, "Association request");
                Require(Directory.GetFileSystemEntries(Path.GetDirectoryName(temporary)).Length == 1, "Extracted a sibling");
                Require(File.ReadAllBytes(temporary).SequenceEqual(data) && Origin.Read(temporary).SequenceEqual(zone),
                    "Lost data or download zone");
            });
            form.OpenAssociated(entry, start => edited = start.FileName);
            File.WriteAllText(edited, "user edit");
            try
            {
                form.OpenAssociated(entry, start => { failed = start.FileName; throw new Win32Exception(1223); });
                throw new Exception("Ignored cancellation");
            }
            catch (OperationCanceledException) { }
            Require(!Directory.Exists(Path.GetDirectoryName(failed)) && File.Exists(temporary), "Wrong cancellation cleanup");
        }
        Require(!Directory.Exists(Path.GetDirectoryName(temporary)), "Unchanged copy was left behind");
        Require(File.ReadAllText(edited) == "user edit" && File.ReadAllBytes(source).SequenceEqual(data), "Lost edit");
        File.Delete(edited);
        Directory.Delete(Path.GetDirectoryName(edited));
    }

    public static void ClipboardFiles(string root)
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, "inside")).FullName;
        string source = Path.Combine(folder, "Résumé & 漢.txt");
        File.WriteAllText(source, "original");
        File.WriteAllText(Path.Combine(folder, "omit.txt"), "omit");
        string zip = ArchiveWriter.Create(Path.Combine(root, "docs.zip"), new[] { folder }, new Job());
        string edited = null, failed = null, extra;
        using (var form = new MainForm(Array.Empty<string>()))
        {
            var list = form.Controls.OfType<ListView>().Single();
            _ = list.Handle;
            void SelectFile(string location)
            {
                form.Go(location);
                list.Items.Cast<ListViewItem>().Single(i => i.Text == Path.GetFileName(source)).Selected = true;
            }
            SelectFile(folder);
            form.CopySelection(data => Require(!data.GetDataPresent(StagedSelection.Marker) &&
                data.GetFileDropList()[0] == source, "Disk copy was staged"));
            SelectFile(zip + "\\inside");
            try
            {
                form.CopySelection(data =>
                {
                    failed = data.GetFileDropList()[0];
                    throw new InvalidOperationException("Clipboard busy");
                });
                throw new Exception("Clipboard error hidden");
            }
            catch (InvalidOperationException e) when (e.Message == "Clipboard busy") { }
            Require(!Directory.Exists(Path.GetDirectoryName(failed)), "Failed clipboard copy leaked files");
            form.CopySelection(data =>
            {
                var files = (string[])data.GetData(DataFormats.FileDrop, false);
                Require(files.Length == 1 && data.GetDataPresent(StagedSelection.Marker, false), "Missing staged selection");
                Require(data.GetText() == "inside/" + Path.GetFileName(source), "Lost path text");
                edited = files[0];
                Require(File.ReadAllText(edited) == "original" && !Paths.Same(edited, source), "Wrong contents");
                Require(MainForm.SelectionStem(files, root) == Path.Combine(root, Path.GetFileNameWithoutExtension(source)),
                    "Pasted archive would be saved in a temporary folder");
            });
            File.WriteAllText(edited, "changed");
            extra = Path.Combine(Path.GetDirectoryName(edited), "added.txt");
            File.WriteAllText(extra, "keep");
        }
        Require(File.ReadAllText(edited) == "changed" && File.ReadAllText(extra) == "keep" &&
            File.ReadAllText(source) == "original", "Clipboard cleanup lost user data");
        File.Delete(edited);
        File.Delete(extra);
        Directory.Delete(Path.GetDirectoryName(edited));
    }

    // Use a unique, temporary file type on the disposable Windows runner.
    public static void Association(string root)
    {
        string id = "FreeRARTest" + Guid.NewGuid().ToString("N");
        string ext = "." + id;
        const string classes = @"Software\Classes\";
        string file = Path.Combine(root, "Test & 漢" + ext);
        Directory.CreateDirectory(root);
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, id);
        try
        {
            using (var type = Registry.CurrentUser.CreateSubKey(classes + ext)) type.SetValue("", id);
            using (var command = Registry.CurrentUser.CreateSubKey(classes + id + @"\shell\open\command"))
                command.SetValue("", $"\"{Application.ExecutablePath}\" --view-binding \"%1\"");
            File.WriteAllText(file, id);
            string zip = ArchiveWriter.Create(Path.Combine(root, "sample.zip"), new[] { file }, new Job());
            using var form = new MainForm(Array.Empty<string>());
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var list = form.Controls.OfType<ListView>().Single();
            _ = list.Handle;
            foreach (string path in new[] { root, zip })
            {
                form.Go(path);
                var row = list.Items.Cast<ListViewItem>().Single(i => i.Text == Path.GetFileName(file));
                row.Selected = row.Focused = true;
                if (path == root) typeof(ListView).GetMethod("OnItemActivate", flags).Invoke(list, new object[] { EventArgs.Empty });
                else list.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == L.T("View file")).PerformClick();
                Require(signal.WaitOne(15000), "Windows did not open the selected document in " + path);
            }
            Console.WriteLine("PASS Windows opened disk and archive files with the registered handler");
            // Exercise the actual clipboard only on the disposable runner.
            form.CopySelection(data => Clipboard.SetDataObject(data, true));
            try
            {
                var data = Clipboard.GetDataObject();
                Require(data.GetDataPresent(StagedSelection.Marker, false) &&
                    data.GetData(DataFormats.FileDrop, false) is string[] { Length: 1 } files &&
                    File.ReadAllText(files[0]) == id, "Clipboard lost the archive selection");
                Console.WriteLine("PASS Windows clipboard retained the temporary file and selection marker");
            }
            finally { Clipboard.Clear(); }
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(classes + ext, false);
            Registry.CurrentUser.DeleteSubKeyTree(classes + id, false);
            File.Delete(file);
            File.Delete(Path.Combine(root, "sample.zip"));
            Directory.Delete(root);
        }
    }

    public static int Receive(string path)
    {
        string id = Path.GetExtension(path).TrimStart('.');
        if (!id.StartsWith("FreeRARTest", StringComparison.Ordinal) || File.ReadAllText(path) != id) return 2;
        using var signal = EventWaitHandle.OpenExisting(id);
        signal.Set();
        return 0;
    }
}
