using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace FreeRAR;

internal sealed class ManualForm : Form
{
    readonly string language = L.Code;
    readonly List<ManualTopic> topics = ManualTopic.Load();
    readonly TextBox search = new() { Dock = DockStyle.Fill, AccessibleName = L.T("Search help"), MaxLength = 160 };
    readonly TreeView tree = new() {
        Dock = DockStyle.Fill, HideSelection = false, BorderStyle = BorderStyle.None, ShowLines = false,
        FullRowSelect = true, ShowNodeToolTips = true, AccessibleName = L.T("Contents")
    };
    readonly RichTextBox page = new() {
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ReadOnly = true, DetectUrls = false,
        BackColor = SystemColors.Window, ForeColor = SystemColors.WindowText, ScrollBars = RichTextBoxScrollBars.Vertical,
        AccessibleName = L.T("Help topics"), RightToLeft = RightToLeft.No
    };
    readonly FlowLayoutPanel related = new() { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true };
    readonly Label contents = new() { Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft };
    readonly ToolStripButton back, forward, scale;
    readonly List<ManualTopic> history = new();
    readonly Dictionary<ManualTopic, TreeNode> nodes = new();
    readonly Font normal, bold, heading, title, code, space, category;
    readonly Color accent = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(18, 84, 142);
    int position = -1;
    bool updating, preview;
    string[] terms = Array.Empty<string>();
    internal ManualTopic Current { get; private set; }

    internal static void Open(Form owner, string id = null)
    {
        var window = owner.OwnedForms.OfType<ManualForm>().FirstOrDefault();
        if (window != null && window.language != L.Code) { window.Close(); window = null; }
        if (window == null)
        {
            window = new ManualForm { Icon = owner.Icon };
            window.Show(owner);
        }
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        if (id != null) window.Visit(window.Topic(id));
        window.Activate();
    }

    internal ManualForm()
    {
        Text = L.T("FreeRAR help");
        Font = SystemFonts.MessageBoxFont;
        L.Direction(this);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(972, 650);
        MinimumSize = new Size(690, 440);
        normal = new Font(Font.FontFamily, 11f);
        bold = new Font(normal, FontStyle.Bold);
        heading = new Font(Font.FontFamily, 12f, FontStyle.Bold);
        title = new Font(Font.FontFamily, 19f, FontStyle.Bold);
        code = new Font(FontFamily.GenericMonospace, 10.5f);
        space = new Font(Font.FontFamily, 6f);
        category = new Font(Font, FontStyle.Bold);
        int size = 16 * DeviceDpi / 96;
        var icons = new ImageList { ImageSize = new Size(size, size), ColorDepth = ColorDepth.Depth32Bit };
        _ = icons.Handle;
        foreach (string kind in new[] { "File", "View", "Archive", "Find", "Extract To", "Add", "Wizard", "Test", "Info", "Repair" })
        {
            using var image = Artwork.Draw(kind, size);
            icons.Images.Add(kind, image);
        }
        tree.ImageList = icons;
        Disposed += (_, _) =>
        {
            icons.Dispose();
            foreach (var f in new[] { normal, bold, heading, title, code, space, category }) f.Dispose();
        };

        var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, RenderMode = ToolStripRenderMode.System,
            Padding = new Padding(7, 5, 8, 5) };
        ToolStripButton Button(string text, string hint, Action run)
        {
            var item = new ToolStripButton(text, null, (_, _) => run()) {
                Padding = new Padding(5, 2, 5, 2), AccessibleName = hint, ToolTipText = hint
            };
            bar.Items.Add(item);
            return item;
        }
        back = Button("←  " + L.T("Back"), L.T("Back") + "  (Alt+←)", () => MoveHistory(-1));
        forward = Button(L.T("Forward") + "  →", L.T("Forward") + "  (Alt+→)", () => MoveHistory(1));
        bar.Items.Add(new ToolStripSeparator());
        Button(L.T("Quick start"), L.T("Quick start") + "  (Alt+Home)", () => Visit(topics[0]));
        bar.Items.Add(new ToolStripSeparator());
        Button("A−", L.T("Zoom out") + "  (Ctrl+−)", () => Zoom(-1));
        scale = Button("100%", "100%  (Ctrl+0)", () => Zoom(0));
        Button("A+", L.T("Zoom in") + "  (Ctrl++)", () => Zoom(1));
        bar.Items.Add(new ToolStripLabel("FreeRAR  " + Updates.Current.ToString(3)) { Alignment = ToolStripItemAlignment.Right });

        var split = new SplitContainer {
            Dock = DockStyle.Fill, Size = ClientSize, SplitterDistance = 282, SplitterWidth = 5,
            Panel1MinSize = 190, Panel2MinSize = 350, FixedPanel = FixedPanel.Panel1, BackColor = SystemColors.Control
        };
        split.Panel1.BackColor = split.Panel2.BackColor = SystemColors.Window;
        split.Panel1.Padding = new Padding(12, 14, 10, 10);
        split.Panel2.Padding = new Padding(24, 16, 18, 12);
        var label = new Label { Text = L.T("Search help") + "   (Ctrl+F)", Dock = DockStyle.Top,
            ForeColor = accent, Font = category, Height = 24 };
        search.Font = Font;
        var field = new Panel { Dock = DockStyle.Top, Height = search.PreferredHeight };
        var clear = new Button { Text = "×", AccessibleName = L.T("Clear search"), Dock = DockStyle.Right, Width = 28 };
        clear.Click += (_, _) => { search.Clear(); search.Focus(); };
        field.Controls.AddRange(new Control[] { search, clear });
        contents.Height = 38;
        contents.Font = category;
        contents.ForeColor = accent;
        // TreeView measures labels with its base font, including bold chapters.
        tree.Font = category;
        tree.ItemHeight = 25;
        tree.Indent = 14;
        tree.TabIndex = 1;
        split.Panel1.Controls.AddRange(new Control[] { tree, contents, field, label });
        related.Padding = new Padding(0, 9, 0, 0);
        split.Panel2.Controls.AddRange(new Control[] { page, related });
        Controls.AddRange(new Control[] { split, bar });

        tree.AfterSelect += (_, e) => { if (!updating) Display((ManualTopic)e.Node.Tag); };
        search.TextChanged += (_, _) =>
        {
            clear.Enabled = search.TextLength > 0;
            if (!updating) Populate();
        };
        clear.Enabled = false;
        Populate();
    }

    ManualTopic Topic(string id) => topics.Single(t => t.Id == id);

    protected override void OnLoad(EventArgs e)
    {
        var area = Screen.FromControl(Owner ?? this).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        CenterToScreen();
        base.OnLoad(e);
    }

    void Populate(ManualTopic target = null, bool record = true)
    {
        updating = true;
        tree.BeginUpdate();
        try
        {
            if (target != null) search.Clear();
            terms = search.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var matches = ManualTopic.Search(topics, terms).ToList();
            contents.Text = L.T(terms.Length == 0 ? "Contents" : "Help topics") + "   ·   " + matches.Count;
            tree.Nodes.Clear();
            nodes.Clear();
            foreach (var topic in matches)
            {
                bool child = terms.Length == 0 && topic.Parent != null;
                var items = child ? nodes[topic.Parent].Nodes : tree.Nodes;
                var node = items.Add(topic.Title);
                node.ImageKey = node.SelectedImageKey = topic.Id switch
                {
                    "quick-start" or "view-file" => "View",
                    "open-archive" or "archive-format" => "Archive",
                    "find-files" => "Find",
                    "extract-files" => "Extract To",
                    "create-a-new-archive" => "Add",
                    "tools" => "Wizard",
                    "test-archive" => "Test",
                    "settings" => "Info",
                    "troubleshooting" or "repair-archive" => "Repair",
                    _ => "File"
                };
                if (topic.Parent != null) node.NodeFont = Font;
                node.ToolTipText = topic.Title;
                node.Tag = topic;
                nodes.Add(topic, node);
            }
            tree.ExpandAll();
            target ??= terms.Length == 0 ? (position >= 0 ? history[position] : topics[0]) : matches.FirstOrDefault();
            if (target != null) tree.SelectedNode = nodes[target];
        }
        finally { tree.EndUpdate(); updating = false; }
        tree.SelectedNode?.EnsureVisible();
        Display(target, record, terms.Length != 0);
    }

    void Visit(ManualTopic topic) => Populate(topic);

    void MoveHistory(int step)
    {
        int next = position + step;
        if (next < 0 || next >= history.Count) return;
        position = next;
        Populate(history[position], false);
    }

    void Display(ManualTopic topic, bool record = true, bool typing = false)
    {
        if (record && topic != null && (position < 0 || history[position] != topic))
        {
            if (typing && preview) history[position] = topic;
            else
            {
                history.RemoveRange(position + 1, history.Count - position - 1);
                history.Add(topic);
                position++;
            }
            preview = typing;
        }
        else if (!typing) preview = false;
        Current = topic;
        back.Enabled = position > 0;
        forward.Enabled = position + 1 < history.Count;
        RenderPage(topic);

        related.SuspendLayout();
        while (related.Controls.Count > 0) related.Controls[0].Dispose();
        if (topic != null && topic.Related.Count > 0)
        {
            related.Controls.Add(new Label { AutoSize = true, Font = category, Text = L.T("Related topics"),
                Margin = new Padding(0, 3, 9, 3) });
            foreach (string id in topic.Related)
            {
                var next = Topic(id);
                var link = new LinkLabel { AutoSize = true, Text = next.Title, Margin = new Padding(0, 3, 12, 3),
                    LinkColor = SystemInformation.HighContrast ? SystemColors.HotTrack : accent };
                link.LinkClicked += (_, _) => Visit(next);
                related.Controls.Add(link);
            }
        }
        related.ResumeLayout(true);
    }

    void RenderPage(ManualTopic topic)
    {
        void Write(string text, Font font, Color color)
        {
            page.SelectionFont = font;
            page.SelectionColor = color;
            page.AppendText(text);
        }
        var ink = SystemColors.WindowText;
        page.Clear();
        page.SelectionBackColor = page.BackColor;
        Write((topic?.Title ?? L.T("No matches found.")) + "\n", title, accent);
        if (topic == null) return;
        foreach (var raw in topic.Lines)
        {
            if (raw.Length == 0) { Write("\n", space, ink); continue; }
            if (raw.StartsWith("#### ")) { Write(raw.Substring(5) + "\n", heading, accent); continue; }
            string line = raw.StartsWith("- ") ? "•  " + raw.Substring(2) : raw;
            int start = 0;
            foreach (Match match in ManualTopic.Inline.Matches(line))
            {
                if (match.Index > start) Write(line.Substring(start, match.Index - start), normal, ink);
                bool strong = match.Groups[1].Success;
                Write(match.Groups[strong ? 1 : 2].Value, strong ? bold : code, strong ? ink : accent);
                start = match.Index + match.Length;
            }
            Write(line.Substring(start) + "\n", normal, ink);
        }
        string text = page.Text;
        int first = text.Length;
        foreach (string term in terms)
        {
            int from = 0, found;
            while ((found = text.IndexOf(term, from, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                page.Select(found, term.Length);
                page.SelectionBackColor = SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(255, 234, 151);
                page.SelectionColor = SystemInformation.HighContrast ? SystemColors.HighlightText : Color.Black;
                first = Math.Min(first, found);
                from = found + term.Length;
            }
        }
        page.Select(first == text.Length ? 0 : first, 0);
        page.ScrollToCaret();
    }

    void Zoom(int delta)
    {
        page.ZoomFactor = delta == 0 ? 1 : Math.Max(.8f, Math.Min(2f, page.ZoomFactor + delta * .1f));
        scale.Text = Math.Round(page.ZoomFactor * 100) + "%";
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.F: search.Focus(); search.SelectAll(); return true;
            case Keys.Alt | Keys.Left: MoveHistory(-1); return true;
            case Keys.Alt | Keys.Right: MoveHistory(1); return true;
            case Keys.Alt | Keys.Home: Visit(topics[0]); return true;
            case Keys.Control | Keys.Add:
            case Keys.Control | Keys.Shift | Keys.Oemplus:
            case Keys.Control | Keys.Oemplus: Zoom(1); return true;
            case Keys.Control | Keys.Subtract:
            case Keys.Control | Keys.OemMinus: Zoom(-1); return true;
            case Keys.Control | Keys.D0: Zoom(0); return true;
            case Keys.F3:
            case Keys.Shift | Keys.F3:
                if (terms.Length == 0) { search.Focus(); return true; }
                if (tree.SelectedNode != null)
                {
                    int i = tree.SelectedNode.Index + (keyData == Keys.F3 ? 1 : -1);
                    tree.SelectedNode = tree.Nodes[(i + tree.Nodes.Count) % tree.Nodes.Count];
                }
                return true;
            case Keys.Enter when search.Focused:
            case Keys.Down when search.Focused: tree.Focus(); return true;
            case Keys.Escape:
                if (search.TextLength > 0) search.Clear();
                else Close();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
