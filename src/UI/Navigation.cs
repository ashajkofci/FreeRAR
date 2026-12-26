using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FreeRAR;

internal sealed partial class MainForm
{
    void TransferSettings(bool import)
    {
        using FileDialog file = import ? new OpenFileDialog() : new SaveFileDialog { FileName = "FreeRAR.xml" };
        file.Filter = L.T("FreeRAR settings") + "|*.xml";
        if (file.ShowDialog(this) != DialogResult.OK) return;
        if (!import)
        {
            settings.Export(file.FileName);
            status.Text = L.T("Settings exported");
            return;
        }
        var loaded = Settings.Read(file.FileName);
        if (!Confirm(L.T("Replace your saved preferences, profiles and favorites with the settings in this file?"))) return;
        loaded.Save();
        settings = loaded;
        ApplySettings();
    }

    static TreeNode AddNode(TreeNodeCollection parent, string text, string key)
    {
        var node = parent.Add(text);
        node.Tag = key;
        node.Nodes.Add("…");
        return node;
    }

    void ExpandNode(TreeNode node)
    {
        if (node.Nodes.Count != 1 || node.Nodes[0].Tag != null) return;
        node.Nodes.Clear();
        string path = (string)node.Tag;
        if (Inside)
        {
            foreach (var child in Children(members, path).Where(m => m.Folder).OrderBy(m => m.Name))
                AddNode(node.Nodes, child.Name, child.Key);
        }
        else
        {
            foreach (var folder in new DirectoryInfo(path).EnumerateDirectories().OrderBy(d => d.Name))
            {
                if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (!settings.Hidden && (folder.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                AddNode(node.Nodes, folder.Name, folder.FullName);
            }
        }
    }

    void PopulateTree()
    {
        tree.BeginUpdate();
        try
        {
            tree.Nodes.Clear();
            var root = AddNode(tree.Nodes, Inside ? Path.GetFileName(archive) : directory, Inside ? "" : directory);
            if (Inside) root.ImageIndex = root.SelectedImageIndex = 2;
            root.Expand();
            var current = root;
            if (Inside && prefix != "")
            {
                foreach (string part in prefix.Split('/'))
                {
                    var child = current.Nodes.Cast<TreeNode>().FirstOrDefault(n => Paths.Same(n.Text, part));
                    if (child == null) break;
                    current = child;
                    current.Expand();
                }
            }
            if (!Inside)
                foreach (var drive in DriveInfo.GetDrives())
                    if (!Paths.Same(drive.Name, directory)) AddNode(tree.Nodes, drive.Name, drive.Name);
            tree.SelectedNode = current;
            current.EnsureVisible();
        }
        finally { tree.EndUpdate(); }
    }
}
