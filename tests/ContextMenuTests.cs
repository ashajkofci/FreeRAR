using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace FreeRAR;

internal static class ContextMenuTests
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    static void Check(MainForm form, bool edit, bool extract, bool view, bool delete, bool rename, bool repair,
        params string[] selection)
    {
        var list = form.Controls.OfType<ListView>().Single();
        _ = list.Handle;
        foreach (ListViewItem item in list.Items)
            item.Selected = item.Tag is Member m && selection.Contains(m.Name);
        if (list.SelectedItems.Count != selection.Length) throw new Exception("Wrong menu selection");
        var menu = list.ContextMenuStrip;
        typeof(ContextMenuStrip).GetMethod("OnOpening", Hidden).Invoke(menu, new object[] { new CancelEventArgs() });
        void Expect(string text, bool enabled)
        {
            var item = menu.Items.OfType<ToolStripMenuItem>().Single(m => m.Text == L.T(text));
            if (item.Enabled != enabled) throw new Exception($"{L.Code} {text} with [{string.Join(", ", selection)}]");
        }
        Expect("Add files to archive…", edit);
        Expect("Extract to the specified folder…", extract);
        Expect("Test archived files", extract);
        Expect("View file", view);
        Expect("Delete files…", delete);
        Expect("Rename file…", rename);
        Expect("Repair archive…", repair);
        Expect("Refresh", true);
    }

    public static void Selection(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "Folder.zip"));
        var file = Path.Combine(root, "Résumé.txt");
        File.WriteAllText(file, "sample");
        string Make(string ext) => ArchiveWriter.Create(Path.Combine(root, "Test" + ext), new[] { file }, new Job());
        var zip = Make(".zip");
        var gz = Make(".gz");
        var locked = ArchiveWriter.Create(Path.Combine(root, "locked.zip"), new[] { file }, new Job(),
            rar: new RarOptions { Password = "sample" });
        using var form = new MainForm(Array.Empty<string>());
        void Go(string path) => typeof(MainForm).GetMethod("Go", Hidden).Invoke(form, new object[] { path });
        Go(root);
        Check(form, true, false, false, false, false, false);
        Check(form, true, false, false, true, true, false, "Folder.zip");
        Check(form, true, false, true, true, true, false, "Résumé.txt");
        Check(form, true, true, true, true, true, true, "Test.zip");
        Check(form, true, true, false, true, false, false, "Test.zip", "Test.gz");
        Check(form, true, false, false, true, false, false, "Test.zip", "Résumé.txt");
        Go(zip);
        Check(form, true, true, true, false, true, true, "Résumé.txt");
        Go(gz);
        Check(form, false, true, false, false, false, true);
        Go(locked);
        try
        {
            foreach (var language in L.Languages)
            {
                L.Use(language.Code);
                form.RefreshLanguage();
                Check(form, false, true, true, false, false, true, "Résumé.txt");
            }
        }
        finally { L.Use("en"); }
        using var nested = new MainForm(new[] { zip }, root);
        typeof(MainForm).GetMethod("Go", Hidden).Invoke(nested, new object[] { zip });
        Check(nested, false, true, true, false, false, true, "Résumé.txt");
    }
}
