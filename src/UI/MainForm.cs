using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FreeRAR;

internal sealed partial class MainForm : Form
{
    Settings settings = Settings.Load();
    readonly List<string> log = new();
    readonly TreeView tree = new() { Dock = DockStyle.Left, Width = 192, HideSelection = false, ShowLines = false };
    readonly ListView list = new() {
        Dock = DockStyle.Fill, View = View.Details, BorderStyle = BorderStyle.None, FullRowSelect = true,
        HideSelection = false, ShowItemToolTips = true, AllowColumnReorder = true, LabelWrap = false
    };
    readonly ComboBox address = new() { Dock = DockStyle.Fill, AutoCompleteMode = AutoCompleteMode.Suggest,
        AutoCompleteSource = AutoCompleteSource.FileSystem };
    readonly MenuStrip menus = new();
    readonly ToolStrip toolbar = new() { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(5, 3, 0, 4) };
    static readonly string[] Headers = { "Name", "Size", "Packed", "Type", "Modified", "CRC32" };
    readonly ToolStripStatusLabel status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly ToolStripStatusLabel totals = new() { BorderSides = ToolStripStatusLabelBorderSides.Left };
    readonly ImageList icons = new() { ColorDepth = ColorDepth.Depth32Bit };
    string directory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    string prefix = "", archive, password;
    List<Member> members = new(), rows = new();
    int sort;
    bool descending, updating;
    bool Inside => archive != null;
    string LocationText => archive == null ? directory : archive + (prefix == "" ? "" : "\\" + prefix.Replace('/', '\\'));
    Member[] Selection => list.SelectedItems.Cast<ListViewItem>().Select(i => i.Tag).OfType<Member>().ToArray();
    string[] KeysSelected => Selection.Select(i => i.Key).ToArray();

    readonly string nestedPath, outerFolder;
    bool Nested => nestedPath != null && Paths.Same(nestedPath, archive);
    string OutputFolder(string path) => Nested ? outerFolder : Path.GetDirectoryName(path);
    void CheckNested()
    {
        if (Nested) throw new IOException(L.T("This nested archive is temporary. Use Save archive copy as to keep an editable copy."));
    }

    public MainForm(string[] args, string parentFolder = null)
    {
        outerFolder = parentFolder;
        if (parentFolder != null) nestedPath = args[0];
        L.Direction(this);
        Text = "FreeRAR";
        Font = SystemFonts.MessageBoxFont;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleDimensions = new SizeF(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        if (args.Length > 1 && args[0] is "--here" or "--separate" or "--folder")
        {
            // Quick Explorer actions should never flash an empty file manager.
            ShowInTaskbar = false;
            Opacity = 0;
        }
        ClientSize = new Size(960, 572);
        MinimumSize = new Size(610, 345);
        AllowDrop = true;
        int ScalePx(int n) => (int)Math.Round(n * DeviceDpi / 96d);
        int icon = ScalePx(18);
        icons.ImageSize = new Size(icon, icon);
        foreach (string kind in new[] { "File", "Folder", "Archive", "Up" }) icons.Images.Add(Artwork.Draw(kind, icon));
        list.SmallImageList = icons;
        FormClosed += (_, _) => icons.Dispose();
        list.Columns.Add(L.T("Name"), ScalePx(300));
        list.Columns.Add(L.T("Size"), ScalePx(116), HorizontalAlignment.Right);
        list.Columns.Add(L.T("Packed"), ScalePx(108), HorizontalAlignment.Right);
        list.Columns.Add(L.T("Type"), ScalePx(132));
        list.Columns.Add(L.T("Modified"), ScalePx(175));
        list.Columns.Add("CRC32", ScalePx(96));
        list.ColumnClick += (_, e) => {
            descending = sort == e.Column && !descending;
            sort = e.Column;
            Render(KeysSelected);
        };
        list.SelectedIndexChanged += (_, _) => { if (!updating) Status(); };
        list.ItemActivate += (_, _) => Guard(ActivateItem);
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Back || e.KeyCode == Keys.PageUp && e.Control)
            { e.SuppressKeyPress = true; Guard(Up); }
            else if (e.KeyCode == Keys.Insert && list.FocusedItem != null)
            {
                e.SuppressKeyPress = true;
                int next = list.FocusedItem.Index + 1;
                list.FocusedItem.Selected = !list.FocusedItem.Selected;
                if (next < list.Items.Count) { list.Items[next].Focused = true; list.Items[next].EnsureVisible(); }
            }
        };

        menus.RenderMode = toolbar.RenderMode = ToolStripRenderMode.System;
        MainMenuStrip = menus;
        toolbar.ImageScalingSize = new Size(ScalePx(36), ScalePx(36));
        toolbar.BackColor = Color.FromArgb(248, 250, 252);
        BuildCommands(ScalePx(68));
        var bar = new Panel { Dock = DockStyle.Top, Height = 35, Padding = new Padding(4,5,8,5) };
        var up = new Button { Dock = DockStyle.Left, Width = 36, Image = Artwork.Draw("Up", ScalePx(16)),
            FlatStyle = FlatStyle.Flat, AccessibleName = L.T("Up one level"), TabStop = false };
        up.FlatAppearance.BorderSize = 0;
        up.Click += (_, _) => Guard(Up);
        bar.Controls.Add(address);
        bar.Controls.Add(up);
        address.RightToLeft = RightToLeft.No;
        address.AccessibleName = L.T("Address");
        address.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Guard(() => Go(address.Text)); }
            if (e.KeyCode == Keys.Escape) { address.Text = LocationText; list.Focus(); }
        };
        address.SelectionChangeCommitted += (_, _) => BeginInvoke(new Action(() => Guard(() => Go(address.Text))));
        foreach (var drive in DriveInfo.GetDrives()) address.Items.Add(drive.Name);
        var bottom = new StatusStrip { Padding = new Padding(6,1,16,1) };
        bottom.Items.AddRange(new ToolStripItem[] { updateLink, status, totals });
        updateLink.Click += (_, _) => Guard(InstallUpdate);
        if (parentFolder == null && (args.Length <= 1 || args[0] == "--open"))
            Shown += (_, _) => CheckAutomatically();
        Controls.AddRange(new Control[] { list, tree, bar, toolbar, menus, bottom });
        tree.ImageList = icons;
        tree.ImageIndex = tree.SelectedImageIndex = 1;
        tree.BeforeExpand += (_, e) => Guard(() => ExpandNode(e.Node));
        tree.AfterSelect += (_, e) =>
        {
            if (e.Action == TreeViewAction.Unknown || e.Node.Tag is not string path) return;
            Guard(() => { if (Inside) ShowFolder(path); else LoadDisk(path); });
        };

        DragEnter += (_, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) => Guard(() =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            if (!Inside && files.Length == 1 && (Formats.Supported(files[0]) || Directory.Exists(files[0]))) Go(files[0]);
            else Add(files);
        });
        Shown += (_, _) => Guard(() =>
        {
            if (!Directory.Exists(directory)) directory = Application.StartupPath;
            if (args.Length > 1 && args[0].StartsWith("--", StringComparison.Ordinal))
            {
                try { ShellAction(args); }
                catch
                {
                    ShowInTaskbar = true;
                    Opacity = 1;
                    LoadDisk(Directory.Exists(directory) ? directory : Application.StartupPath);
                    throw;
                }
                return;
            }
            if (args.Length == 1)
            {
                try { Go(args[0]); }
                catch { LoadDisk(directory); throw; }
                return;
            }
            LoadDisk(directory);
            if (args.Length > 1) Add(args);
        });
    }

    void Guard(Action action)
    {
        try { action(); }
        catch (OperationCanceledException) { status.Text = L.T("Cancelled"); }
        catch (Exception e) { ShowError(e); }
    }

    void ShowError(Exception e)
    {
        log.Add($"{DateTime.Now:T}  {e.Message}");
        address.Text = LocationText;
        MessageBox.Show(Visible ? this : null, e.Message, "FreeRAR", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void Go(string path)
    {
        path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
        if (Directory.Exists(path)) LoadDisk(path);
        else if (File.Exists(path)) OpenArchive(path);
        else
        {
            string parent = Path.GetDirectoryName(path);
            while (parent != null && !File.Exists(parent)) parent = Path.GetDirectoryName(parent);
            if (parent == null || !Formats.Supported(parent)) throw new DirectoryNotFoundException(path);
            string folder = Paths.Member(path.Substring(parent.Length + 1));
            OpenArchive(parent, folder);
        }
    }

    void LoadDisk(string path, string select = null)
    {
        var folder = new DirectoryInfo(path);
        var next = new List<Member>();
        foreach (var item in folder.EnumerateFileSystemInfos())
        {
            if (!settings.Hidden && (item.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
            next.Add(new Member { Key = item.FullName, Folder = item is DirectoryInfo,
                Size = item is FileInfo file ? file.Length : 0, Modified = item.LastWriteTime });
        }
        directory = folder.FullName;
        archive = null;
        members.Clear();
        prefix = "";
        rows = next;
        Render(new[] { select });
    }

    void OpenArchive(string path, string folder = "", string select = null)
    {
        var entries = WithPassword(() => Dialog.Run(this, L.T("Reading archive"), new ArchiveReader(path, password).List));
        archive = path;
        directory = OutputFolder(path);
        members = entries;
        log.Add($"{DateTime.Now:T}  {L.T("Opened")} {path}");
        if (folder != "" && !members.Any(m => Paths.Within(m.Key, folder) && (m.Folder || !Paths.Same(m.Key, folder))))
            folder = "";
        ShowFolder(folder, select);
    }

    internal static List<Member> Children(IEnumerable<Member> entries, string folder)
    {
        var children = new Dictionary<string, Member>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in entries)
        {
            if (folder != "" && (!Paths.Within(item.Key, folder) || Paths.Same(item.Key, folder))) continue;
            int slash = item.Key.IndexOf('/', folder == "" ? 0 : folder.Length + 1);
            if (slash < 0 && !item.Folder) { children[item.Key] = item; continue; }
            string key = slash < 0 ? item.Key : item.Key.Substring(0, slash);
            if (!children.TryGetValue(key, out Member child))
                children.Add(key, child = new Member { Key = key, Folder = true });
            if (slash < 0) child.Modified = item.Modified;
            else if (!item.Folder) child.Size = checked(child.Size + item.Size);
        }
        return children.Values.ToList();
    }

    void ShowFolder(string folder, string select = null)
    {
        prefix = folder;
        rows = Children(members, folder);
        Render(new[] { select });
    }

    void Render(string[] selected)
    {
        address.Text = LocationText;
        Text = (Inside ? Path.GetFileName(archive) : directory) + (Nested ? " (" + L.T("Read only") + ")" : "") + "  –  FreeRAR";
        toolbar.Visible = !settings.HideToolbar;
        tree.Visible = settings.FolderTree;
        list.BackColor = tree.BackColor = settings.DarkList ? Color.FromArgb(34, 39, 48) : SystemColors.Window;
        list.ForeColor = tree.ForeColor = settings.DarkList ? Color.WhiteSmoke : SystemColors.WindowText;
        if (settings.FolderTree) PopulateTree();
        list.View = settings.ListView ? View.List : View.Details;
        object Value(Member m) => sort switch
        {
            1 => m.Size, 2 => m.Packed, 3 => m.Kind, 4 => m.Modified, 5 => m.Crc, _ => m.Name
        };
        var groups = rows.OrderByDescending(m => m.Folder);
        var ordered = descending ? groups.ThenByDescending(Value) : groups.ThenBy(Value);
        var selection = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
        updating = true;
        list.BeginUpdate();
        try
        {
            list.Items.Clear();
            if (Inside || Directory.GetParent(directory) != null) list.Items.Add(new ListViewItem("..", 3));
            list.Columns[0].Width = (Inside ? 298 : 365) * DeviceDpi / 96;
            list.Columns[2].Width = Inside ? 106 * DeviceDpi / 96 : 0;
            list.Columns[5].Width = Inside ? 96 * DeviceDpi / 96 : 0;
            for (int i = 0; i < list.Columns.Count; i++)
            {
                var col = list.Columns[i];
                col.Text = L.T(Headers[i]) + (sort == i ? (descending ? "  ▾" : "  ▴") : "");
            }
            foreach (var m in ordered)
            {
                var item = new ListViewItem(new[] { m.Name, m.Folder && !Inside ? "" : m.Size.ToString("N0"),
                    m.Packed > 0 ? m.Packed.ToString("N0") : "", m.Kind + (m.Encrypted ? " (" + L.T("Locked") + ")" : ""),
                    m.Modified?.ToLocalTime().ToString("g") ?? "", m.Crc?.ToString("X8") ?? "" },
                    m.Folder ? 1 : Formats.Supported(m.Name) ? 2 : 0) { Tag = m, ToolTipText = m.Key };
                list.Items.Add(item);
                if (selection.Contains(m.Key)) item.Selected = item.Focused = true;
            }
        }
        finally { list.EndUpdate(); updating = false; }
        if (list.SelectedItems.Count != 0) list.SelectedItems[0].EnsureVisible();
        list.Focus();
        Status();
    }

    void Status()
    {
        var selected = Selection;
        status.Text = selected.Length == 0 ? (Inside ? L.T("Archive") + "  •  " + Path.GetFileName(archive) : L.T("Ready"))
            : $"{L.T("Selected")}   {selected.Length:N0}   •   {selected.Sum(m => m.Size):N0} {L.T("Bytes")}";
        int folders = rows.Count(m => m.Folder);
        int files = rows.Count - folders;
        totals.Text = $"   {L.T("Folders")}   {folders:N0}   •   {L.T("Files")}   {files:N0}   •   {rows.Sum(m => m.Size):N0} {L.T("Bytes")}   ";
    }

    void RefreshView()
    {
        if (Inside) OpenArchive(archive, prefix);
        else LoadDisk(directory);
    }

    void ActivateItem()
    {
        if (list.FocusedItem == null) return;
        if (list.FocusedItem.Tag is not Member m) { Up(); return; }
        if (m.Folder)
        {
            if (Inside) ShowFolder(m.Key);
            else LoadDisk(m.Key);
        }
        else if (Formats.Supported(m.Key))
        {
            if (Inside) OpenNested(m);
            else OpenArchive(m.Key);
        }
        else Preview(m);
    }

    void OpenNested(Member item)
    {
        string stage = Path.Combine(Path.GetTempPath(), "FreeRAR-view-" + Guid.NewGuid().ToString("N"));
        string file = Paths.Target(stage, item.Name);
        Directory.CreateDirectory(stage);
        try
        {
            int count = WithPassword(() => Dialog.Run(this, L.T("Opening nested archive"), job =>
                new ArchiveReader(archive, password).Extract(stage, job, new[] { item.Key }, flatten: true)));
            if (count != 1) throw new IOException(L.T("Could not open this archive."));
            using var child = new MainForm(new[] { file }, directory);
            child.ShowDialog(this);
        }
        finally
        {
            File.Delete(file);
            if (!Directory.EnumerateFileSystemEntries(stage).Any()) Directory.Delete(stage);
        }
    }

    void Up()
    {
        if (Inside && prefix != "") ShowFolder(Paths.Parent(prefix), prefix);
        else if (Nested) Close();
        else if (Inside) LoadDisk(directory, archive);
        else if (Directory.GetParent(directory) is DirectoryInfo parent) LoadDisk(parent.FullName, directory);
    }
}
