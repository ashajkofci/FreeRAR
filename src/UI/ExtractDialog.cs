using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FreeRAR;

internal sealed class ExtractDialog : Dialog
{
    readonly TextBox destination;
    readonly RadioButton[] conflict, update;
    readonly CheckBox display, flatten, preserve;
    readonly TextBox include, exclude, password;
    public string Include => include.Text;
    public string Exclude => exclude.Text;
    public string Password => password.Text;
    public bool Preserve => preserve.Checked;
    readonly string directory;
    public string Destination => Paths.Resolve(directory, destination.Text);
    public Conflict Conflict => (Conflict)Array.FindIndex(conflict, r => r.Checked);
    public Update UpdateMode => (Update)Array.FindIndex(update, r => r.Checked);
    public bool ShowFolder => display.Checked;
    public bool Flatten => flatten.Checked;

    public ExtractDialog(string initial, bool batch = false) : base("Extraction path and options", 570, 458)
    {
        directory = batch ? initial : Path.GetDirectoryName(initial);
        var tabs = Put(this, new TabControl(), 12, 12, 546, 390);
        var page = new TabPage("General") { UseVisualStyleBackColor = true };
        tabs.TabPages.Add(page);
        var advanced = new TabPage("Advanced") { UseVisualStyleBackColor = true };
        tabs.TabPages.Add(advanced);
        Caption(advanced, "Include files matching", 17, 20, 460);
        include = Put(advanced, new TextBox { Text = "*" }, 17, 42, 498);
        Caption(advanced, "Exclude files matching", 17, 82, 460);
        exclude = Put(advanced, new TextBox(), 17, 104, 498);
        Caption(advanced, "Use * and ? in file names. Separate patterns with a semicolon.", 17, 142, 502, 40);
        preserve = Put(advanced, new CheckBox { Text = "Restore file modification times", Checked = true }, 17, 190, 494);
        Caption(advanced, "Archive password (blank uses the session password)", 17, 245, 490);
        password = Put(advanced, new TextBox { UseSystemPasswordChar = true }, 17, 268, 498);
        Caption(page, batch ? "Destination path (each archive gets its own subfolder)" : "Destination path (will be created if needed)", 14, 13, 505);
        destination = Put(page, new TextBox { Text = initial }, 15, 35, 410);
        ButtonAt(page, "Browse…", 434, 33, () =>
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = destination.Text };
            if (dialog.ShowDialog(this) == DialogResult.OK) destination.Text = dialog.SelectedPath;
        });

        RadioButton[] Group(string title, int y, params string[] choices)
        {
            var group = Put(page, new GroupBox { Text = title }, 15, y, 252, choices.Length * 23 + 29);
            return choices.Select((text, i) => Put(group, new RadioButton { Text = text, Checked = i == 0 },
                12, 19 + i*23, 232, 23)).ToArray();
        }
        update = Group("Update mode", 75, "Extract and replace files", "Extract and update files", "Freshen existing files only");
        conflict = Group("Overwrite mode", 181, "Ask before overwrite", "Overwrite without prompt",
            "Skip existing files", "Rename automatically");
        display = Put(page, new CheckBox { Text = "Display files in Explorer" }, 18, 307, 245);
        flatten = Put(page, new CheckBox { Text = "Extract without folder paths" }, 18, 330, 245);

        var tree = Put(page, new TreeView { HideSelection = false, ShowLines = false, ItemHeight = 22 },
            279, 82, 243, 265);
        var icons = new ImageList { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        icons.Images.Add(Artwork.Draw("Folder", 16));
        tree.ImageList = icons;
        tree.Disposed += (_, _) => icons.Dispose();
        void Node(TreeNodeCollection nodes, string path, string caption)
        {
            if (path.Length == 0) return;
            var node = nodes.Add(caption);
            node.Tag = path;
            node.Nodes.Add("…");
        }
        Node(tree.Nodes, directory, "Archive folder");
        Node(tree.Nodes, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Desktop");
        Node(tree.Nodes, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documents");
        Node(tree.Nodes, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), "Downloads");
        foreach (var drive in DriveInfo.GetDrives()) Node(tree.Nodes, drive.Name, drive.Name);
        tree.BeforeExpand += (_, e) =>
        {
            var nodes = e.Node.Nodes;
            nodes.Clear();
            try
            {
                foreach (var dir in new DirectoryInfo((string)e.Node.Tag).EnumerateDirectories())
                    if ((dir.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) == 0)
                        Node(nodes, dir.FullName, dir.Name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { e.Cancel = true; }
        };
        tree.AfterSelect += (_, e) => destination.Text = (string)e.Node.Tag;
        var ok = Footer();
        destination.TextChanged += (_, _) => ok.Enabled = !string.IsNullOrWhiteSpace(destination.Text);
        Shown += (_, _) => { destination.Focus(); destination.SelectAll(); };
    }
}
