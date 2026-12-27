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
    void ApplySettings()
    {
        string previous = L.Code;
        L.Use(settings.Language);
        RefreshUpdateLink();
        if (previous == L.Code) { RefreshView(); return; }
        foreach (var window in Application.OpenForms.OfType<MainForm>().ToArray())
        {
            window.settings = settings;
            window.BeginInvoke(new Action(() => window.Guard(window.RefreshLanguage)));
        }
        Integration.UpdateLabels();
    }

    internal void RefreshLanguage()
    {
        var selected = KeysSelected;
        list.ContextMenuStrip?.Dispose();
        foreach (var bar in new ToolStrip[] { menus, toolbar })
            while (bar.Items.Count != 0) bar.Items[0].Dispose();
        L.Direction(this);
        address.AccessibleName = L.T("Address");
        BuildCommands(68 * DeviceDpi / 96);
        Render(selected);
    }

    void BuildCommands(int width)
    {
        ToolStripMenuItem Command(ToolStripItemCollection items, string text, Keys keys, Action run)
        {
            var item = new ToolStripMenuItem(L.T(text), null, (_, _) => Guard(run)) { ShortcutKeys = keys };
            items.Add(item);
            return item;
        }
        var favorites = new ToolStripMenuItem(L.T("&Favorites"));
        var file = new ToolStripMenuItem(L.T("&File"));
        var commands = new ToolStripMenuItem(L.T("&Commands"));
        var tools = new ToolStripMenuItem(L.T("&Tools"));
        var options = new ToolStripMenuItem(L.T("&Options"));
        var help = new ToolStripMenuItem(L.T("&Help"));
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
            else if (Clipboard.ContainsText() && File.Exists(Clipboard.GetText())) Go(Clipboard.GetText());
        });
        Command(file.DropDownItems, "Select &all", Keys.Control | Keys.A, () => SelectRows(true));
        Command(file.DropDownItems, "Select group…", Keys.None, () => SelectMask(true)).ShortcutKeyDisplayString = "Num +";
        Command(file.DropDownItems, "Deselect group…", Keys.None, () => SelectMask(false)).ShortcutKeyDisplayString = "Num -";
        Command(file.DropDownItems, "&Invert selection", Keys.None, () => SelectRows(false)).ShortcutKeyDisplayString = "Num *";
        file.DropDownItems.Add(new ToolStripSeparator());
        Command(file.DropDownItems, "E&xit", Keys.Alt | Keys.F4, Close);

        var context = new ContextMenuStrip();
        list.ContextMenuStrip = context;
        (ToolStripMenuItem Item, ToolStripButton Button) ActionItem(ToolStripMenuItem parent, string label,
            string text, Keys keys, Action action)
        {
            Command(parent.DropDownItems, text, keys, action);
            var copy = Command(context.Items, text, Keys.None, action);
            if (keys != Keys.None) copy.ShortcutKeyDisplayString = new KeysConverter().ConvertToString(keys);
            if (label == null) return (copy, null);
            var button = new ToolStripButton(L.T(label), Artwork.Draw(label, toolbar.ImageScalingSize.Width),
                (_, _) => Guard(action)) {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                TextImageRelation = TextImageRelation.ImageAboveText,
                AutoSize = false, Width = Math.Max(width, TextRenderer.MeasureText(L.T(label), toolbar.Font).Width + 12), Height = toolbar.ImageScalingSize.Height + Font.Height + 10,
                ToolTipText = L.T(text) + (keys == Keys.None ? "" : "  (" + copy.ShortcutKeyDisplayString + ")")
            };
            if (parent == commands) toolbar.Items.Add(button);
            return (copy, button);
        }
        var add = ActionItem(commands, "Add", "Add files to archive…", Keys.Alt | Keys.A, () => Add());
        var extract = ActionItem(commands, "Extract To", "Extract to the specified folder…", Keys.Alt | Keys.E, () => Extract());
        var test = ActionItem(commands, "Test", "Test archived files", Keys.Alt | Keys.T, Test);
        var view = ActionItem(commands, "View", "View file", Keys.Alt | Keys.V, () => Preview(First()));
        var delete = ActionItem(commands, "Delete", "Delete files…", Keys.Delete, Delete);
        var rename = ActionItem(commands, null, "Rename file…", Keys.F2, Rename);
        Command(commands.DropDownItems, "Print file…", Keys.Control | Keys.I, Print);
        Command(commands.DropDownItems, "Extract without confirmation", Keys.Alt | Keys.W, () => Extract(true));
        commands.DropDownItems.Add(new ToolStripSeparator());
        Command(commands.DropDownItems, "Add archive comment…", Keys.Alt | Keys.M, () => Metadata("Comment"));
        Command(commands.DropDownItems, "Protect archive from damage…", Keys.Alt | Keys.P, () => Metadata("Protect"));
        Command(commands.DropDownItems, "Lock archive…", Keys.Alt | Keys.L, () => Metadata("Lock"));
        toolbar.Items.Add(new ToolStripSeparator());
        context.Items.Add(new ToolStripSeparator());
        var wizard = ActionItem(tools, "Wizard", "Wizard…", Keys.None, Wizard);
        Command(tools.DropDownItems, "Scan archive for viruses…", Keys.Alt | Keys.D, Scan);
        Command(tools.DropDownItems, "Convert archives…", Keys.Alt | Keys.Q, () => ConvertArchive(false));
        var repair = ActionItem(tools, "Repair", "Repair archive…", Keys.Alt | Keys.R, () => ConvertArchive(true));
        Command(tools.DropDownItems, "Convert archive to SFX…", Keys.Alt | Keys.X, Sfx);
        var find = ActionItem(tools, "Find", "Find files…", Keys.F3, Find);
        var info = ActionItem(tools, "Info", "Show information", Keys.Alt | Keys.I, Info);
        toolbar.Items.AddRange(new ToolStripItem[] { find.Button, wizard.Button, info.Button, new ToolStripSeparator(), repair.Button });
        Command(tools.DropDownItems, "Generate report…", Keys.Alt | Keys.G, Report);
        Command(tools.DropDownItems, "Benchmark", Keys.Alt | Keys.B, Benchmark);
        Command(context.Items, "Refresh", Keys.None, RefreshView);
        context.Opening += (_, _) =>
        {
            var items = Selection;
            bool single = items.Length == 1;
            bool archives = Inside || (items.Length > 0 && items.All(m => !m.Folder && Formats.Supported(m.Key)));
            bool editable = CanEditCurrent;
            add.Item.Enabled = editable;
            extract.Item.Enabled = test.Item.Enabled = archives;
            view.Item.Enabled = single && !items[0].Folder;
            // Rebuilding an archive with no remaining entries is unsupported.
            delete.Item.Enabled = editable && items.Length > 0 && (!Inside || prefix != "" || items.Length < rows.Count);
            rename.Item.Enabled = editable && single;
            repair.Item.Enabled = Inside || (archives && single);
        };

        Command(favorites.DropDownItems, "Add to favorites", Keys.Control | Keys.F, () =>
        {
            CheckNested();
            if (!settings.Favorites.Contains(LocationText, StringComparer.OrdinalIgnoreCase))
            { settings.Favorites.Add(LocationText); settings.Save(); RebuildFavorites(); }
            status.Text = L.T("Saved to Favorites");
        });
        Command(favorites.DropDownItems, "Organize favorites…", Keys.None, () =>
        {
            int index = Dialog.Choose(this, L.T("Organize favorites"), settings.Favorites.ToArray(), L.T("Remove"));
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
            ApplySettings();
        });
        Command(options.DropDownItems, "Windows integration…", Keys.None, () =>
        {
            using var dialog = new IntegrationDialog();
            dialog.ShowDialog(this);
        });
        var transfer = new ToolStripMenuItem(L.T("Import and export"));
        options.DropDownItems.Add(transfer);
        Command(transfer.DropDownItems, "Export settings…", Keys.None, () => TransferSettings(false));
        Command(transfer.DropDownItems, "Import settings…", Keys.None, () => { TransferSettings(true); RebuildFavorites(); });
        Command(options.DropDownItems, "Folder tree", Keys.None, () =>
        {
            settings.FolderTree = !settings.FolderTree;
            settings.Save();
            Render(KeysSelected);
        });
        Command(options.DropDownItems, "Toggle dark file list", Keys.None, () =>
        {
            settings.DarkList = !settings.DarkList;
            settings.Save();
            Render(KeysSelected);
        });
        Command(options.DropDownItems, "View log…", Keys.Control | Keys.L, () =>
            Dialog.ViewText(this, L.T("Session log"), string.Join(Environment.NewLine, log)));
        Command(options.DropDownItems, "Clear log", Keys.None, () => log.Clear());
        Command(options.DropDownItems, "Refresh", Keys.F5, RefreshView);
        Command(options.DropDownItems, "File list", Keys.None, () =>
        {
            settings.ListView = !settings.ListView;
            settings.Save();
            Render(KeysSelected);
        });
        Command(help.DropDownItems, "Help topics", Keys.F1, HelpTopics);
        Command(help.DropDownItems, "Check for updates…", Keys.None, CheckForUpdates).Enabled = nestedPath == null;
        Command(help.DropDownItems, "About FreeRAR…", Keys.None, () => MessageBox.Show(this,
            "FreeRAR 0.3.9\r\nMIT  •  FreeRAR contributors\r\n\r\n" +
            L.T("This project is independent of RARLAB and win.rar GmbH.") +
            "\r\n\r\nbitplane/rars (Apache-2.0)\r\nSharpCompress, SharpZipLib (MIT)",
            L.T("About FreeRAR"), MessageBoxButtons.OK, MessageBoxIcon.Information));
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
            WithPassword(() => Dialog.Run(this, L.T("Copying files"), job =>
                new ArchiveReader(archive, password).Extract(stage, job, keys, prefix: prefix)));
            files = Directory.GetFileSystemEntries(stage);
        }
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, files);
        data.SetText(string.Join(Environment.NewLine, keys));
        Clipboard.SetDataObject(data, true);
        status.Text = Inside ? L.T("Copied files  •  Paste before closing FreeRAR") : L.T("Files copied");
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
        if (keyData == (Keys.Control | Keys.W)) { Close(); return true; }
        if (list.Focused && keyData is Keys.Add or Keys.Subtract) { Guard(() => SelectMask(keyData == Keys.Add)); return true; }
        if (keyData == Keys.F4)
        { address.Focus(); address.SelectAll(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    bool Confirm(string text) => MessageBox.Show(this, text, "FreeRAR", MessageBoxButtons.YesNo,
        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    Member First() => Selection.FirstOrDefault() ?? throw new IOException(L.T("Select a file or folder first."));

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

    bool SetPassword(Form owner = null)
    {
        string value = Dialog.Prompt(owner ?? this, L.T("Archive password"), L.T("Password for reading archives (leave blank to clear)"), "", true);
        if (value == null) return false;
        password = value.Length == 0 ? null : value;
        status.Text = password == null ? L.T("Password cleared") : L.T("Password set for this session");
        return password != null;
    }

    T WithPassword<T>(Func<T> operation)
    {
        try { return operation(); }
        catch (Exception e) when (ArchiveReader.NeedsPassword(e))
        {
            if (!SetPassword()) throw new OperationCanceledException();
            return operation();
        }
    }

    bool Add(string[] inputs = null, bool create = false, string mailFolder = null, bool fromArchiveDrop = false)
    {
        bool editing = Inside && !create;
        if (editing) CheckNested();
        if (editing && !Formats.Writable(archive)) throw new IOException(L.T("Save a copy with a supported extension first."));
        if (editing && Formats.Suffix(archive) == ".gz")
            throw new IOException(L.T("GZ holds one file. Create a TAR.GZ archive to combine files."));
        if (inputs == null && !Inside) inputs = KeysSelected;
        if (inputs == null || inputs.Length == 0)
        {
            using var pick = new OpenFileDialog { Multiselect = true, Title = L.T("Select files to add"), InitialDirectory = directory };
            if (pick.ShowDialog(this) != DialogResult.OK) return false;
            inputs = pick.FileNames;
        }
        inputs = inputs.Select(Path.GetFullPath).ToArray();
        string stem = SelectionStem(inputs);
        if (fromArchiveDrop && !editing)
            stem = Path.Combine(directory, inputs.Length > 1 ? L.T("Archive") : Path.GetFileName(stem));
        if (mailFolder != null) stem = Path.Combine(mailFolder, Path.GetFileName(stem));
        string initial = editing ? archive : stem + settings.Format;
        if (!editing && inputs.Any(f => Paths.Same(initial, f))) initial = stem + " (new)" + settings.Format;
        using var dialog = new AddDialog(initial, inputs, inputs.Length == 1 && File.Exists(inputs[0]), editing, settings);
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;
        inputs = dialog.Sources;
        string path = editing ? archive : dialog.Destination;
        if (dialog.Timestamp) path = Formats.Stem(path) + DateTime.Now.ToString("-yyyyMMdd-HHmmss") + Formats.Suffix(path);
        var options = dialog.Options;
        if (mailFolder != null && options.VolumeBytes != 0) throw new IOException(L.T("Email requires a single archive."));
        bool backup = dialog.Backup;
        bool replace = File.Exists(path) && options.VolumeBytes == 0;
        bool merge = replace && dialog.Merge;
        if (editing && !replace) throw new IOException(L.T("The open archive no longer exists."));
        if (merge && !Confirm(L.T("Update this archive and replace matching entries?\r\n") + path +
            EditNotice())) return false;
        if (!merge && replace && !Confirm(L.T("Replace the entire existing archive?\r\n") + path)) return false;
        int level = dialog.Level;
        bool verify = dialog.Verify;
        Dialog.Run(this, L.T("Creating archive"), job =>
        {
            if (backup && replace)
            {
                string copy = Formats.Stem(path) + DateTime.Now.ToString("-yyyyMMdd-HHmmss") + Formats.Suffix(path);
                if (File.Exists(copy)) copy = Paths.Unique(copy);
                Paths.Publish(copy, false, temp =>
                {
                    using var source = new SourceFile(path, job);
                    using (var file = File.Create(temp)) source.CopyTo(file);
                    Origin.Apply(temp, Origin.Read(path));
                });
            }
            if (merge) ArchiveEditor.Rewrite(new ArchiveReader(path, password), job, inputs, editing ? prefix : "",
                level: level, rar: options);
            else path = ArchiveWriter.Create(path, inputs, job, level, replace, verify, options);
            return true;
        });
        if (mailFolder != null) { ArchiveMail.Compose(Handle, path); return true; }
        if (options.Password != null) password = options.Password;
        if (editing || dialog.OpenAfter) OpenArchive(path, editing ? prefix : "");
        else LoadDisk(Path.GetDirectoryName(path), path);
        status.Text = L.T("Archive saved  •  ") + Path.GetFileName(path);
        return true;
    }

    static string EditNotice() => L.T("\r\n\r\nRebuilding can change compression and other archive metadata.");

    void Extract(bool quick = false, string[] shellPaths = null, string shellVerb = null, bool background = false)
    {
        string[] paths = shellPaths ?? TargetArchives();
        bool batch = paths.Length > 1;
        bool shell = shellPaths != null;
        string target = batch || (shell && quick) ? directory : Paths.ExtractFolder(paths[0], OutputFolder(paths[0]));
        background |= settings.BackgroundExtraction;
        var conflict = shell ? Conflict.Ask : Conflict.Skip;
        var update = FreeRAR.Update.All;
        bool display = false, flatten = false, preserve = true;
        string include = "*", exclude = "";
        if (!quick)
        {
            using var dialog = new ExtractDialog(target, batch, background);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                if (shell) Close();
                return;
            }
            background = dialog.BackgroundExtraction;
            target = dialog.Destination;
            conflict = dialog.Conflict;
            update = dialog.UpdateMode;
            display = dialog.ShowFolder;
            flatten = dialog.Flatten;
            include = dialog.Include;
            exclude = dialog.Exclude;
            preserve = dialog.Preserve;
            if (dialog.Password.Length > 0) password = dialog.Password;
        }
        string[] selected = Inside ? KeysSelected : null;
        string[] folders = quick && shell ? ShellFolders(paths, shellVerb)
            : batch ? Paths.BatchFolders(target, paths) : new[] { target };
        string selectedPrefix = prefix;
        RunExtraction();

        async void RunExtraction()
        {
            try
            {
                using var progress = new ExtractionProgress(this, shell);
                int count = await progress.RunAsync(job =>
                {
                    job.Meter.Prepare(job, paths, password, ArchiveReader.ExtractionFilter(selected, selectedPrefix, include, exclude));
                    int total = 0;
                    for (int i = 0; i < paths.Length; i++)
                    {
                        job.Meter.Begin(i, job.Bytes);
                        job.Item(Path.GetFileName(paths[i]));
                        total += new ArchiveReader(paths[i], password).Extract(
                            folders[i], job, selected, conflict, progress.AskReplace, update, flatten,
                            selectedPrefix, include: include, exclude: exclude, preserve: preserve,
                            requestPassword: () => progress.Ask(() => SetPassword(progress) ? password : null));
                    }
                    return total;
                }, background);
                if (!Inside && !shell) LoadDisk(directory, paths[0]);
                status.Text = $"{L.T("Extracted files")}   {count:N0}  •  {progress.Elapsed}  •  {target}";
                if (display && Directory.Exists(target)) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (OperationCanceledException) { status.Text = L.T("Cancelled"); }
            catch (Exception e) { ShowError(e); }
            finally { if (shell) Close(); }
        }
    }

    void Test() => TestPaths(TargetArchives());

    void TestPaths(string[] paths)
    {
        string[] selected = Inside ? KeysSelected : null;
        int count = 0;
        foreach (string path in paths)
            count += WithPassword(() => Dialog.Run(this, L.T("Testing archive"), job =>
                new ArchiveReader(path, password).Test(job, selected)));
        string label = paths.Length == 1 ? paths[0] : $"{L.T("Archives")}   {paths.Length}";
        MessageBox.Show(this, $"{L.T("No errors found")}  •  {L.T("Items")}   {count:N0}\r\n{label}", L.T("Archive test"),
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void Preview(Member m) => Dialog.ViewText(this, m.Name + "  –  " + L.T("FreeRAR Viewer"), PreviewText(m));

    string PreviewText(Member m)
    {
        if (m.Folder) throw new IOException(L.T("Select a file to view."));
        byte[] bytes;
        if (Inside) bytes = WithPassword(() => Dialog.Run(this, L.T("Opening viewer"), job =>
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
        return body;
    }
}
