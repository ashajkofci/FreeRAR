using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace FreeRAR;

internal sealed partial class MainForm
{
    void BuildCommands(int width)
    {
        ToolStripMenuItem Command(ToolStripItemCollection items, string text, Keys keys, Action run)
        {
            var item = new ToolStripMenuItem(text, null, (_, _) => Guard(run)) { ShortcutKeys = keys };
            items.Add(item);
            return item;
        }
        var file = new ToolStripMenuItem("&File");
        var commands = new ToolStripMenuItem("&Commands");
        var tools = new ToolStripMenuItem("&Tools");
        var options = new ToolStripMenuItem("&Options");
        var help = new ToolStripMenuItem("&Help");
        menus.Items.AddRange(new ToolStripItem[] { file, commands, tools, favorites, options, help });
        Command(file.DropDownItems, "&Open archive…", Keys.Control | Keys.O, PickArchive);
        var save = Command(file.DropDownItems, "Save archive copy &as…", Keys.None, SaveCopy);
        file.DropDownOpening += (_, _) => save.Enabled = Inside;
        Command(file.DropDownItems, "Change &drive…", Keys.Control | Keys.D, () => { address.Focus(); address.DroppedDown = true; });
        Command(file.DropDownItems, "Set default &password…", Keys.Control | Keys.P, () => SetPassword());
        file.DropDownItems.Add(new ToolStripSeparator());
        Command(file.DropDownItems, "Copy files to clipboard", Keys.Control | Keys.C, CopySelection);
        Command(file.DropDownItems, "Paste files from clipboard", Keys.Control | Keys.V, () =>
        {
            if (Clipboard.ContainsFileDropList()) Add(Clipboard.GetFileDropList().Cast<string>().ToArray());
        });
        Command(file.DropDownItems, "Select &all", Keys.Control | Keys.A, () => SelectRows(true));
        Command(file.DropDownItems, "&Invert selection", Keys.None, () => SelectRows(false)).ShortcutKeyDisplayString = "Num *";
        file.DropDownItems.Add(new ToolStripSeparator());
        Command(file.DropDownItems, "E&xit", Keys.Alt | Keys.F4, Close);

        var context = new ContextMenuStrip();
        list.ContextMenuStrip = context;
        void ActionItem(ToolStripMenuItem parent, string label, string text, Keys keys, Action action)
        {
            Command(parent.DropDownItems, text, keys, action);
            var copy = Command(context.Items, text, Keys.None, action);
            if (keys != Keys.None) copy.ShortcutKeyDisplayString = new KeysConverter().ConvertToString(keys);
            if (label == null) return;
            var button = new ToolStripButton(label, Artwork.Draw(label, toolbar.ImageScalingSize.Width),
                (_, _) => Guard(action)) {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                TextImageRelation = TextImageRelation.ImageAboveText,
                AutoSize = false, Width = width, Height = toolbar.ImageScalingSize.Height + Font.Height + 10,
                ToolTipText = text + (keys == Keys.None ? "" : "  (" + copy.ShortcutKeyDisplayString + ")")
            };
            toolbar.Items.Add(button);
        }
        ActionItem(commands, "Add", "Add files to archive…", Keys.Alt | Keys.A, () => Add());
        ActionItem(commands, "Extract To", "Extract to the specified folder…", Keys.Alt | Keys.E, () => Extract());
        ActionItem(commands, "Test", "Test archived files", Keys.Alt | Keys.T, Test);
        ActionItem(commands, "View", "View file", Keys.Alt | Keys.V, () => Preview(First()));
        ActionItem(commands, "Delete", "Delete files…", Keys.Delete, Delete);
        ActionItem(commands, null, "Rename file…", Keys.F2, Rename);
        Command(commands.DropDownItems, "Extract without confirmation", Keys.Alt | Keys.W, () => Extract(true));
        toolbar.Items.Add(new ToolStripSeparator());
        context.Items.Add(new ToolStripSeparator());
        ActionItem(tools, "Find", "Find files…", Keys.F3, Find);
        ActionItem(tools, "Wizard", "Wizard…", Keys.None, Wizard);
        ActionItem(tools, "Info", "Show information", Keys.Alt | Keys.I, Info);
        toolbar.Items.Add(new ToolStripSeparator());
        ActionItem(tools, "Repair", "Repair archive…", Keys.Alt | Keys.R, () => ConvertArchive(true));
        Command(tools.DropDownItems, "Convert archives…", Keys.Alt | Keys.Q, () => ConvertArchive(false));
        Command(tools.DropDownItems, "Generate report…", Keys.Alt | Keys.G, Report);
        Command(context.Items, "Refresh", Keys.None, RefreshView);

        Command(favorites.DropDownItems, "Add to favorites", Keys.Control | Keys.F, () =>
        {
            if (!settings.Favorites.Contains(LocationText, StringComparer.OrdinalIgnoreCase))
            { settings.Favorites.Add(LocationText); settings.Save(); RebuildFavorites(); }
            status.Text = "Saved to Favorites";
        });
        Command(favorites.DropDownItems, "Organize favorites…", Keys.None, () =>
        {
            int index = Dialog.Choose(this, "Organize favorites", settings.Favorites.ToArray(), "Remove");
            if (index < 0) return;
            settings.Favorites.RemoveAt(index);
            settings.Save();
            RebuildFavorites();
        });
        void RebuildFavorites()
        {
            while (favorites.DropDownItems.Count > 2) favorites.DropDownItems[2].Dispose();
            favorites.DropDownItems.Add(new ToolStripSeparator());
            int i = 0;
            foreach (string path in settings.Favorites)
            {
                Keys shortcut = i < 10 ? Keys.Control | (Keys.D0 + ((i+1) % 10)) : Keys.None;
                Command(favorites.DropDownItems, path.Replace("&", "&&"), shortcut, () => Go(path));
                i++;
            }
        }
        RebuildFavorites();
        Command(options.DropDownItems, "Settings…", Keys.Control | Keys.S, () =>
        {
            using var dialog = new Preferences(settings);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            settings.Save();
            RefreshView();
        });
        Command(options.DropDownItems, "Refresh", Keys.F5, RefreshView);
        Command(options.DropDownItems, "File list", Keys.None, () =>
        {
            settings.ListView = !settings.ListView;
            settings.Save();
            Render(KeysSelected);
        });
        Command(help.DropDownItems, "Help topics", Keys.F1, HelpTopics);
        Command(help.DropDownItems, "About FreeRAR…", Keys.None, () => MessageBox.Show(this,
            "FreeRAR 0.1.0\r\nMIT License  •  FreeRAR contributors\r\n\r\nUses SharpCompress under MIT.\r\nOptional Rar.exe is separately licensed.",
            "About FreeRAR", MessageBoxButtons.OK, MessageBoxIcon.Information));
    }

    void CopySelection()
    {
        var keys = KeysSelected;
        if (keys.Length == 0) return;
        string[] files = keys;
        if (Inside)
        {
            string stage = Path.Combine(Path.GetTempPath(), "FreeRAR-clipboard-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            FormClosed += (_, _) =>
            {
                try { Directory.Delete(stage, true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            };
            WithPassword(() => Dialog.Run(this, "Copying files", job =>
                new ArchiveReader(archive, password).Extract(stage, job, keys, prefix: prefix)));
            files = Directory.GetFileSystemEntries(stage);
        }
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, files);
        data.SetText(string.Join(Environment.NewLine, keys));
        Clipboard.SetDataObject(data, true);
        status.Text = Inside ? "Copied files  •  Paste before closing FreeRAR" : "Files copied";
    }

    void SelectRows(bool all)
    {
        updating = true;
        foreach (ListViewItem item in list.Items) item.Selected = item.Tag != null && (all || !item.Selected);
        updating = false;
        Status();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (address.Focused && keyData is (Keys.Control | Keys.A) or (Keys.Control | Keys.C) or (Keys.Control | Keys.V)
            or Keys.Delete or Keys.Back)
            return false;
        if (keyData == Keys.Multiply && list.Focused) { SelectRows(false); return true; }
        if (keyData == Keys.F4 || keyData == (Keys.Alt | Keys.L))
        { address.Focus(); address.SelectAll(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    bool Confirm(string text) => MessageBox.Show(this, text, "FreeRAR", MessageBoxButtons.YesNo,
        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    Member First() => Selection.FirstOrDefault() ?? throw new IOException("Select a file or folder first.");

    void PickArchive()
    {
        using var dialog = new OpenFileDialog { InitialDirectory = directory, Filter = Formats.Filter };
        if (dialog.ShowDialog(this) == DialogResult.OK) OpenArchive(dialog.FileName);
    }

    string TargetArchive()
    {
        if (Inside) return archive;
        var item = Selection.FirstOrDefault();
        if (item != null && !item.Folder && Formats.Supported(item.Key)) return item.Key;
        using var dialog = new OpenFileDialog { InitialDirectory = directory, Filter = Formats.Filter };
        if (dialog.ShowDialog(this) != DialogResult.OK) throw new OperationCanceledException();
        return dialog.FileName;
    }

    string[] TargetArchives()
    {
        if (!Inside && Selection.Length > 1)
        {
            var files = Selection.Where(item => !item.Folder && Formats.Supported(item.Key)).Select(item => item.Key).ToArray();
            if (files.Length != 0) return files;
        }
        return new[] { TargetArchive() };
    }

    bool SetPassword()
    {
        string value = Dialog.Prompt(this, "Archive password", "Password for reading archives (leave blank to clear)", "", true);
        if (value == null) return false;
        password = value.Length == 0 ? null : value;
        status.Text = password == null ? "Password cleared" : "Password set for this session";
        return password != null;
    }

    T WithPassword<T>(Func<T> operation)
    {
        try { return operation(); }
        catch (Exception e) when (e is SharpCompress.Common.CryptographicException or System.Security.Cryptography.CryptographicException ||
            e.Message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            if (!SetPassword()) throw new OperationCanceledException();
            return operation();
        }
    }

    void Add(string[] inputs = null, bool create = false)
    {
        bool editing = Inside && !create;
        if (editing && !Formats.Supported(archive)) throw new IOException("Save a copy with a supported extension first.");
        if (editing && Formats.Suffix(archive) == ".gz")
            throw new IOException("GZ holds one file. Create a TAR.GZ archive to combine files.");
        if (inputs == null && !Inside) inputs = KeysSelected;
        if (inputs == null || inputs.Length == 0)
        {
            using var pick = new OpenFileDialog { Multiselect = true, Title = "Select files to add", InitialDirectory = directory };
            if (pick.ShowDialog(this) != DialogResult.OK) return;
            inputs = pick.FileNames;
        }
        inputs = inputs.Select(Path.GetFullPath).ToArray();
        string parent = Path.GetDirectoryName(inputs[0]) ?? throw new IOException("Select files or folders inside the drive.");
        string stem = inputs.Length == 1 ? (Directory.Exists(inputs[0]) ? inputs[0] :
            Path.Combine(parent, Path.GetFileNameWithoutExtension(inputs[0]))) : Path.Combine(parent, Directory.GetParent(parent) == null ? "Archive" : new DirectoryInfo(parent).Name);
        string initial = editing ? archive : stem + settings.Format;
        if (!editing && inputs.Any(f => Paths.Same(initial, f))) initial = stem + " (new)" + settings.Format;
        using var dialog = new AddDialog(initial, inputs, inputs.Length == 1 && File.Exists(inputs[0]), editing);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        string path = editing ? archive : dialog.Destination;
        bool replace = File.Exists(path);
        bool merge = replace && dialog.Merge;
        if (editing && !replace) throw new IOException("The open archive no longer exists.");
        if (merge && !Confirm("Update this archive and replace matching entries?\r\n" + path +
            EditNotice(dialog.ExternalRar, path))) return;
        if (!merge && replace && !Confirm("Replace the entire existing archive?\r\n" + path)) return;
        int level = dialog.Level;
        bool verify = dialog.Verify, external = dialog.ExternalRar;
        Dialog.Run(this, "Creating archive", job =>
        {
            if (merge) ArchiveEditor.Rewrite(new ArchiveReader(path, password), job, inputs, editing ? prefix : "",
                level: level, useRarTool: external);
            else ArchiveWriter.Create(path, inputs, job, level, replace, verify, external);
            return true;
        });
        if (editing || dialog.OpenAfter) OpenArchive(path, editing ? prefix : "");
        else LoadDisk(Path.GetDirectoryName(path), path);
        status.Text = "Archive saved  •  " + Path.GetFileName(path);
    }

    string EditNotice(bool compressed = false, string path = null) =>
        "\r\n\r\nRebuilding keeps file contents and may discard archive metadata." +
        (Formats.Suffix(path ?? archive) == ".rar" && !compressed ? " This RAR will use Store mode." : "");

    void Extract(bool quick = false)
    {
        string[] paths = TargetArchives();
        bool batch = paths.Length > 1;
        string target = batch ? directory : Formats.Stem(paths[0]);
        var conflict = Conflict.Skip;
        var update = FreeRAR.Update.All;
        bool display = false, flatten = false;
        if (!quick)
        {
            using var dialog = new ExtractDialog(target, batch);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            target = dialog.Destination;
            conflict = dialog.Conflict;
            update = dialog.UpdateMode;
            display = dialog.ShowFolder;
            flatten = dialog.Flatten;
        }
        string[] selected = Inside ? KeysSelected : null;
        bool Ask(string name) => (bool?)Invoke(new Func<bool?>(() =>
        {
            var result = MessageBox.Show(Form.ActiveForm ?? this, "Replace this file?\r\n" + name,
                "Confirm file replacement", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            return result == DialogResult.Cancel ? (bool?)null : result == DialogResult.Yes;
        })) ?? throw new OperationCanceledException();
        int count = 0;
        string[] folders = batch ? Paths.BatchFolders(target, paths) : new[] { target };
        for (int i = 0; i < paths.Length; i++)
        {
            string path = paths[i], folder = folders[i];
            count += WithPassword(() => Dialog.Run(this, "Extracting files", job =>
                new ArchiveReader(path, password).Extract(folder, job, selected, conflict, Ask, update, flatten, prefix)));
        }
        if (!Inside) LoadDisk(directory, paths[0]);
        status.Text = $"Extracted {count:N0} files to {target}";
        if (display && Directory.Exists(target)) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    void Test()
    {
        var paths = TargetArchives();
        string[] selected = Inside ? KeysSelected : null;
        int count = 0;
        foreach (string path in paths)
            count += WithPassword(() => Dialog.Run(this, "Testing archive", job =>
                new ArchiveReader(path, password).Test(job, selected)));
        string label = paths.Length == 1 ? paths[0] : $"{paths.Length} archives";
        MessageBox.Show(this, $"No errors found in {count:N0} entries.\r\n{label}", "Archive test",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void Preview(Member m)
    {
        if (m.Folder) throw new IOException("Select a file to view.");
        byte[] bytes;
        if (Inside) bytes = WithPassword(() => Dialog.Run(this, "Opening viewer", job =>
            new ArchiveReader(archive, password).Preview(m.Key, job)));
        else
        {
            using var stream = File.OpenRead(m.Key);
            using var buffer = new MemoryStream();
            new Job().Copy(stream, buffer, ArchiveReader.PreviewLimit);
            bytes = buffer.ToArray();
        }
        using var text = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true);
        string body = text.ReadToEnd();
        if (body.IndexOf('\0') >= 0)
            body = string.Join("\r\n", Enumerable.Range(0, (Math.Min(bytes.Length, 16384) + 15) / 16)
                .Select(i => $"{i*16:X8}   " + BitConverter.ToString(bytes, i*16, Math.Min(16,bytes.Length - i*16)).Replace('-', ' ')));
        Dialog.ViewText(this, m.Name + "  –  FreeRAR Viewer (preview)", body);
    }
}
