using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;

namespace FreeRAR;

internal sealed partial class MainForm
{
    void SaveCopy()
    {
        using var save = new SaveFileDialog { FileName = Path.GetFileName(archive), InitialDirectory = directory };
        if (save.ShowDialog(this) != DialogResult.OK || Paths.Same(save.FileName, archive)) return;
        string path = save.FileName;
        Dialog.Run(this, L.T("Saving copy"), job =>
        {
            Paths.Publish(path, true, temp =>
            {
                using var input = new SourceFile(archive, job);
                using (var output = new FileStream(temp, FileMode.CreateNew)) input.CopyTo(output);
                Origin.Apply(temp, Origin.Read(archive));
            });
            return true;
        });
        status.Text = L.T("Saved copy to ") + path;
    }

    void Delete()
    {
        CheckNested();
        var keys = KeysSelected;
        if (keys.Length == 0) throw new IOException(L.T("Select the items to delete."));
        if (Inside)
        {
            if (!Confirm(L.T("Remove the selected items from this archive?") + $"  ({keys.Length})" + EditNotice())) return;
            Dialog.Run(this, L.T("Deleting archived files"), job =>
            {
                ArchiveEditor.Rewrite(new ArchiveReader(archive, password), job, remove: keys);
                return true;
            });
        }
        else
        {
            if (!Confirm(L.T("Move the selected items to the Recycle Bin?") + $"  ({keys.Length})")) return;
            foreach (var key in keys)
            {
                if (Directory.Exists(key))
                    FileSystem.DeleteDirectory(key, UIOption.AllDialogs, RecycleOption.SendToRecycleBin);
                else FileSystem.DeleteFile(key, UIOption.AllDialogs, RecycleOption.SendToRecycleBin);
            }
        }
        RefreshView();
    }

    void Rename()
    {
        CheckNested();
        var item = First();
        string name = Dialog.Prompt(this, L.T("Rename"), L.T("New name"), item.Name);
        if (name == null || name == item.Name) return;
        if (Path.GetFileName(name) != name || Paths.Member(name) != name) throw new IOException(L.T("Enter a single file name."));
        if (Inside)
        {
            if (!Confirm(L.T("Rename this entry?") + EditNotice())) return;
            Dialog.Run(this, L.T("Renaming"), job =>
            {
                ArchiveEditor.Rewrite(new ArchiveReader(archive, password), job, rename: item.Key, newName: name);
                return true;
            });
            OpenArchive(archive, prefix, Paths.Join(prefix, name));
        }
        else
        {
            string target = Path.Combine(directory, name);
            if (item.Folder) Directory.Move(item.Key, target);
            else File.Move(item.Key, target);
            LoadDisk(directory, target);
        }
    }

    void ConvertArchive(bool repair)
    {
        string path = TargetArchive();
        if (repair && Formats.Suffix(path) == ".rar" && RepairRar(path)) return;
        string initial = Path.Combine(Path.GetDirectoryName(path),
            (repair ? "rebuilt." : "converted.") + Path.GetFileName(Formats.Stem(path)) + ".zip");
        if (repair && !Confirm(L.T("Recover readable entries into a new ZIP? This requires a readable file list. Damaged entries will be reported and skipped."))) return;
        using var save = new SaveFileDialog {
            Title = repair ? L.T("Recover readable files") : L.T("Convert archive"),
            FileName = Path.GetFileName(initial), InitialDirectory = OutputFolder(path),
            Filter = repair ? "ZIP|*.zip" : "ZIP|*.zip|7Z|*.7z|TAR|*.tar|TAR.GZ|*.tar.gz|RAR|*.rar",
            OverwritePrompt = false
        };
        string[] extensions = { ".zip", ".7z", ".tar", ".tar.gz", ".rar" };
        save.FileName = Path.GetFileNameWithoutExtension(initial);
        save.AddExtension = false;
        if (save.ShowDialog(this) != DialogResult.OK) return;
        string output = Formats.Change(save.FileName, extensions[save.FilterIndex-1]);
        if (File.Exists(output)) throw new IOException(L.T("Choose a new file name. The destination exists."));
        var errors = repair ? new List<string>() : null;
        Dialog.Run(this, repair ? L.T("Recovering files") : L.T("Converting archive"), job =>
        {
            ArchiveEditor.Rewrite(new ArchiveReader(path, password), job, copyTo: output, recoveryLog: errors);
            return true;
        });
        LoadDisk(Path.GetDirectoryName(output), output);
        if (errors?.Count > 0) Dialog.ViewText(this, L.T("Recovery report"), L.T("Skipped damaged entries\r\n\r\n") + string.Join("\r\n", errors));
        else status.Text = L.T("Saved ") + output;
    }

    void Find()
    {
        string search = Dialog.Prompt(this, L.T("Find files"), Inside ? L.T("File name contains (entire archive)") : L.T("File name contains (current folder)"));
        if (string.IsNullOrEmpty(search)) return;
        var results = (Inside ? members : rows).Where(m => search.Contains("*") || search.Contains("?") ? Matches(m.Name, search) : m.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        if (results.Length == 0) { MessageBox.Show(this, L.T("No matches found."), L.T("Find files")); return; }
        int index = Dialog.Choose(this, L.T("Find files"), results.Select(m => m.Key).ToArray(), L.T("Go to"));
        if (index < 0) return;
        string key = results[index].Key;
        if (Inside) ShowFolder(Paths.Parent(key), key);
        else Render(new[] { key });
    }

    void Wizard()
    {
        switch (Dialog.Choose(this, L.T("FreeRAR wizard"), new[] {
            L.T("Unpack an archive"), L.T("Create a new archive"), L.T("Add files to an existing archive"), L.T("Test an archive")
        }, L.T("Next >")))
        {
            case 0: Extract(); break;
            case 1: Add(create: true); break;
            case 2:
                if (!Inside) OpenArchive(TargetArchive());
                Add();
                break;
            case 3: Test(); break;
        }
    }

    void Info()
    {
        string path = Inside ? archive : Selection.FirstOrDefault()?.Key ?? directory;
        var entries = Inside ? members : File.Exists(path) && Formats.Supported(path)
            ? WithPassword(() => Dialog.Run(this, L.T("Reading archive"), new ArchiveReader(path, password).List))
            : Selection.Length > 0 ? Selection.ToList() : rows;
        string details = $"{path}\r\n\r\n{L.T("Files")}     {entries.Count(e => !e.Folder):N0}\r\n{L.T("Folders")}     {entries.Count(e => e.Folder):N0}" +
            $"\r\n{L.T("Total file size")}     {entries.Sum(e => e.Size):N0} {L.T("Bytes")}";
        if (File.Exists(path)) details += $"\r\n{L.T("Size on disk")}     {new FileInfo(path).Length:N0} {L.T("Bytes")}";
        if (entries.Any(e => e.Encrypted)) details += L.T("\r\nContains encrypted entries");
        if (File.Exists(path) && Formats.Suffix(path) == ".rar")
        {
            var info = WithPassword(() => Dialog.Run(this, L.T("Reading metadata"), j => RarEngine.Info(path, password, j)));
            string YesNo(bool flag) => L.T(flag ? "Yes" : "No");
            details += $"\r\n{L.T("Volumes")}     {info.Volumes}\r\n{L.T("Solid")}     {YesNo(info.Solid)}" +
                $"\r\n{L.T("Recovery record")}     {YesNo(info.Protected)}\r\n{L.T("Locked")}     {YesNo(info.Locked)}";
            if (info.Comment.Length > 0) details += "\r\n\r\n" + info.Comment.Substring(0, Math.Min(500, info.Comment.Length));
        }
        MessageBox.Show(this, details, L.T("Information"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void Report()
    {
        using var save = new SaveFileDialog { FileName = "FreeRAR report.txt", Filter = L.T("Text file") + "|*.txt" };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        string path = save.FileName;
        if (Paths.Same(archive, path)) throw new IOException(L.T("Cannot overwrite the open archive."));
        Paths.Publish(path, true, temp =>
        {
            using var writer = new StreamWriter(temp, false, Encoding.UTF8);
            writer.WriteLine(string.Join("\t", new[] { "Name", "Size", "Modified", "Type" }.Select(L.T)));
            foreach (var item in Inside ? members : rows)
                writer.WriteLine($"{item.Key}\t{item.Size}\t{item.Modified:g}\t{item.Kind}");
        });
        status.Text = L.T("Report saved");
    }
}
