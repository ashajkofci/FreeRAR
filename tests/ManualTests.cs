using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace FreeRAR;

internal static class ManualTests
{
    static void Require(bool ok, string failure)
    {
        if (!ok) throw new InvalidOperationException(failure);
    }

    public static void Content()
    {
        try
        {
            foreach (var lang in L.Languages)
            {
                L.Use(lang.Code);
                var topics = ManualTopic.Load();
                var ids = topics.Select(t => t.Id).ToArray();
                Require(ids.Length >= 34 && ids.Distinct().Count() == ids.Length && ids[0] == "quick-start", "Topic ids");
                foreach (var topic in topics)
                {
                    Require(topic.Lines.Any(l => l.Length > 40), "Empty page " + topic.Id);
                    Require(topic.Related.Count > 0 && topic.Related.All(id => id != topic.Id && ids.Contains(id)),
                        "Invalid related topic on " + topic.Id);
                    Require(ManualTopic.Search(topics, new[] { topic.Title }).Contains(topic), "Localized title " + topic.Id);
                }
                Require(topics[0].Lines.Contains(L.T("Use Ctrl+O to open an archive or drag it into the window.")),
                    "Quick start translation " + lang.Code);
                Require(ManualTopic.Search(topics, new[] { L.T("Background extraction") }).First().Id == "background-extraction",
                    "Localized search " + lang.Code);
            }
        }
        finally { L.Use("en"); }

        var book = ManualTopic.Load();
        foreach (var (query, expected) in new[] { ("password", "encryption"), ("UNZIP", "extract-files"),
            ("CRC", "troubleshooting"), ("split volumes", "split-volumes"), ("*.jpg *.png", "file-filters") })
            Require(ManualTopic.Search(book, query.Split(' ')).First().Id == expected, "Search " + query);
        Require(ManualTopic.Search(book, new[] { "*.jpg" }).Select(t => t.Id).OrderBy(id => id)
            .SequenceEqual(new[] { "file-filters", "find-files" }), "Literal wildcard search");
    }

    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    static void Key(Form form, Keys keys)
    {
        var method = form.GetType().GetMethod("ProcessCmdKey", Hidden);
        Require((bool)method.Invoke(form, new object[] { new Message(), keys }), "Unhandled " + keys);
    }

    public static void Reader()
    {
        using var owner = new MainForm(Array.Empty<string>()) { Opacity = 0 };
        using var help = new ManualForm { Opacity = 0, ShowInTaskbar = false };
        help.Show(owner);
        var menu = ((ToolStripMenuItem)owner.MainMenuStrip.Items[5]).DropDownItems.OfType<ToolStripMenuItem>()
            .Single(i => i.ShortcutKeys == Keys.F1);
        menu.PerformClick();
        Require(owner.OwnedForms.OfType<ManualForm>().Single() == help && owner.Enabled, "Duplicate or modal help window");
        var split = help.Controls.OfType<SplitContainer>().Single();
        var query = split.Panel1.Controls.OfType<Panel>().Single().Controls.OfType<TextBox>().Single();
        var tree = split.Panel1.Controls.OfType<TreeView>().Single();
        var page = split.Panel2.Controls.OfType<RichTextBox>().Single();
        var links = split.Panel2.Controls.OfType<FlowLayoutPanel>().Single();
        Require(tree.GetNodeCount(true) >= 34 && page.ReadOnly && help.Current.Id == "quick-start", "Initial help");
        var link = links.Controls.OfType<LinkLabel>().First();
        typeof(LinkLabel).GetMethod("OnLinkClicked", Hidden).Invoke(link,
            new object[] { new LinkLabelLinkClickedEventArgs(link.Links[0]) });
        Require(help.Current.Id == "extract-files", "Related link");

        Key(help, Keys.Control | Keys.F);
        query.Text = "pass";
        query.Text = "password";
        Require(help.Current.Id == "encryption" && tree.Nodes.Count > 1, "Live search");
        page.Select(page.Text.IndexOf("password", StringComparison.OrdinalIgnoreCase), 1);
        Require(page.SelectionBackColor != page.BackColor, "Search highlighting");
        Key(help, Keys.F3);
        Require(help.Current.Id != "encryption", "Next search result");
        Key(help, Keys.Shift | Keys.F3);
        Key(help, Keys.Escape);
        Require(help.Current.Id == "encryption" && query.Text == "" && tree.GetNodeCount(true) >= 34, "Clear search");
        Key(help, Keys.Alt | Keys.Home);
        Key(help, Keys.Alt | Keys.Left);
        Require(help.Current.Id == "encryption", "History back");
        Key(help, Keys.Alt | Keys.Right);
        Require(help.Current.Id == "quick-start", "History forward");
        Key(help, Keys.Control | Keys.Add);
        Require(page.ZoomFactor > 1, "Zoom in");
        Key(help, Keys.Control | Keys.D0);
        Require(page.ZoomFactor == 1, "Reset zoom");
        query.Text = "missing-topic-xxxx";
        Require(tree.Nodes.Count == 0 && page.Text.Contains("No matches found."), "No results");
        query.Clear();
        help.Size = help.MinimumSize;
        foreach (var topic in ManualTopic.Load())
        {
            ManualForm.Open(owner, topic.Id);
            Require(help.Current.Id == topic.Id && page.Text.StartsWith(topic.Title) &&
                !page.Text.Contains("**") && !page.Text.Contains("####") && !page.Text.Contains("](#"),
                "Rendered topic " + topic.Id);
            Require(links.Controls.OfType<LinkLabel>().Count() == topic.Related.Count, "Related links " + topic.Id);
        }
        Key(help, Keys.Escape);
        Require(help.IsDisposed && !owner.IsDisposed, "Escape closes only help");
    }

    public static void Context(string root)
    {
        Directory.CreateDirectory(root);
        void Check(Dialog dialog, params string[] pages)
        {
            using (dialog)
            using (var help = new ManualForm { Opacity = 0, ShowInTaskbar = false })
            {
                Require(dialog.HelpButton, "Missing context button " + dialog.Text);
                help.Show(dialog);
                var tabs = dialog.Controls.OfType<TabControl>().SingleOrDefault();
                for (int i = 0; i < pages.Length; i++)
                {
                    if (tabs != null) tabs.SelectedIndex = i;
                    Key(dialog, Keys.F1);
                    Require(help.Current.Id == pages[i], dialog.Text + " help " + i + " " + help.Current.Id);
                }
            }
        }
        Check(new ExtractDialog(root), "extract-files", "file-filters");
        Check(new AddDialog(Path.Combine(root, "demo.zip"), new[] { root }, false),
            "create-a-new-archive", "encryption", "profiles", "backup", "create-a-new-archive", "archive-comment");
        Check(new Preferences(new Settings()), "settings");
        Check(new IntegrationDialog(), "windows-integration");
        using var owner = new Form();
        Check(new ExtractionProgress(owner, false), "background-extraction");
    }
}
