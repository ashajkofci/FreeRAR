using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FreeRAR;

internal class Dialog : Form
{
    protected Dialog(string title, int width, int height)
    {
        L.Direction(this);
        Text = title;
        Font = SystemFonts.MessageBoxFont;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
        ClientSize = new Size(width, height);
    }

    protected void EnableHelp(Func<string> topic)
    {
        HelpButton = true;
        HelpButtonClicked += (_, e) => { e.Cancel = true; ManualForm.Open(this, topic()); };
        HelpRequested += (_, e) => { e.Handled = true; ManualForm.Open(this, topic()); };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.F1 || !HelpButton) return base.ProcessCmdKey(ref msg, keyData);
        OnHelpRequested(new HelpEventArgs(Point.Empty));
        return true;
    }

    protected static T Put<T>(Control parent, T control, int x, int y, int w, int h = 24) where T : Control
    {
        control.SetBounds(x, y, w, h);
        parent.Controls.Add(control);
        return control;
    }

    protected static Label Caption(Control parent, string text, int x, int y, int width, int height = 19) =>
        Put(parent, new Label { Text = text, UseMnemonic = false }, x, y, width, height);

    protected static Button ButtonAt(Control parent, string text, int x, int y, Action click = null, int w = 88)
    {
        var button = Put(parent, new Button { Text = text, UseVisualStyleBackColor = true }, x, y, w, 27);
        if (click != null) button.Click += (_, _) => click();
        return button;
    }

    protected Button Footer(string ok = "OK")
    {
        int x = ClientSize.Width - 102, y = ClientSize.Height - 40;
        var accept = ButtonAt(this, ok, x - 96, y);
        var cancel = ButtonAt(this, L.T("Cancel"), x, y);
        accept.DialogResult = DialogResult.OK;
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = accept;
        CancelButton = cancel;
        return accept;
    }

    protected static ComboBox Choices(Control parent, string[] list, int index, int x, int y, int w)
    {
        var result = Put(parent, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, x, y, w);
        result.Items.AddRange(list);
        result.SelectedIndex = Math.Max(0, index);
        return result;
    }

    public static string EditComment(Form owner, string text)
    {
        using var form = new Dialog(L.T("Archive comment"), 510, 306);
        var box = Put(form, new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true, Text = text, MaxLength = 16000 }, 14, 14, 482, 236);
        form.Footer();
        return form.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
    }

    public static string Prompt(Form owner, string title, string label, string initial = "", bool password = false)
    {
        using var form = new Dialog(title, 430, 126);
        Caption(form, label, 14, 13, 402);
        var value = Put(form, new TextBox { Text = initial, UseSystemPasswordChar = password }, 14, 37, 402);
        form.Footer();
        return form.ShowDialog(owner) == DialogResult.OK ? value.Text : null;
    }

    public static int Choose(Form owner, string title, string[] options, string action = "OK")
    {
        using var form = new Dialog(title, 480, 240);
        var list = Put(form, new ListBox { HorizontalScrollbar = true, IntegralHeight = false, ItemHeight = 22 },
            12, 12, 456, 174);
        list.Items.AddRange(options);
        if (options.Length != 0) list.SelectedIndex = 0;
        var ok = form.Footer(action);
        ok.Enabled = options.Length != 0;
        list.DoubleClick += (_, _) => ok.PerformClick();
        return form.ShowDialog(owner) == DialogResult.OK ? list.SelectedIndex : -1;
    }

    public static T Run<T>(Form owner, string title, Func<Job,T> work)
    {
        using var cancel = new CancellationTokenSource();
        string message = title;
        var job = new Job(cancel.Token, name => Volatile.Write(ref message, name));
        var task = Task.Run(() => work(job));
        if (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(130))
        {
            using var form = new Dialog(title, 456, 128);
            var current = Caption(form, "", 16, 15, 424, 24);
            current.AutoEllipsis = true;
            Put(form, new ProgressBar { Style = ProgressBarStyle.Marquee }, 16, 44, 424, 17);
            var stop = ButtonAt(form, L.T("Cancel"), 352, 85, form.Close);
            form.CancelButton = stop;
            form.FormClosing += (_, e) =>
            {
                if (task.IsCompleted) return;
                e.Cancel = true;
                cancel.Cancel();
                stop.Enabled = false;
                form.Text = L.T("Cancelling…");
            };
            using var timer = new System.Windows.Forms.Timer { Interval = 80 };
            timer.Tick += (_, _) =>
            {
                current.Text = Volatile.Read(ref message);
                if (task.IsCompleted) form.Close();
            };
            timer.Start();
            form.ShowDialog(owner);
        }
        return task.GetAwaiter().GetResult();
    }

    public static void ViewText(Form owner, string title, string text)
    {
        using var form = new Form {
            Text = title, Size = new Size(760, 510), StartPosition = FormStartPosition.CenterParent,
            Icon = owner.Icon, KeyPreview = true, ShowInTaskbar = false
        };
        using var font = new Font("Consolas", 10);
        L.Direction(form);
        form.Controls.Add(new TextBox {
            ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = font,
            BackColor = SystemColors.Window, Dock = DockStyle.Fill, Text = text.Replace("\r\n", "\n").Replace("\n", "\r\n")
        });
        form.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) form.Close(); };
        form.ShowDialog(owner);
    }
}

internal sealed class AddDialog : Dialog
{
    readonly TextBox name;
    readonly ComboBox method, mode;
    readonly CheckBox verify, open;
    readonly RadioButton[] formats;
    string suffix;
    readonly string directory;
    public string Destination => Formats.Change(Paths.Resolve(directory, name.Text), suffix);
    public bool Merge => mode.SelectedIndex == 0;
    public bool Verify => verify.Checked;
    public bool OpenAfter => open.Checked;
    public RarOptions Options { get; private set; }
    public bool Timestamp { get; private set; }
    public bool Backup { get; private set; }
    public string[] Sources { get; private set; }
    public int Level => method.SelectedItem as string == "Fast" ? 1 : method.SelectedItem as string == "Best" ? 9 :
        method.SelectedIndex == 0 && (suffix == ".rar" || suffix == ".tar") ? 0 : 5;

    public AddDialog(string initial, string[] sources, bool canGzip, bool editing = false, Settings settings = null)
        : base(L.T("Archive name and parameters"), 550, 389)
    {
        directory = Path.GetDirectoryName(Path.GetFullPath(initial));
        suffix = Formats.Suffix(initial);
        if (suffix == ".tgz") suffix = ".tar.gz";
        var tabs = Put(this, new TabControl(), 12, 12, 526, 322);
        var page = new TabPage(L.T("General")) { UseVisualStyleBackColor = true };
        tabs.TabPages.Add(page);
        var advanced = new TabPage(L.T("Advanced")) { UseVisualStyleBackColor = true };
        var comments = new TabPage(L.T("Comment")) { UseVisualStyleBackColor = true };
        tabs.TabPages.Add(advanced);
        var protection = Put(advanced, new GroupBox { Text = L.T("Encryption") }, 15, 10, 484, 122);
        Caption(protection, L.T("Password"), 13, 24, 193);
        Caption(protection, L.T("Confirm password"), 250, 24, 193);
        var secret = Put(protection, new TextBox { UseSystemPasswordChar = true }, 14, 45, 216);
        var repeat = Put(protection, new TextBox { UseSystemPasswordChar = true }, 250, 45, 216);
        var hide = Put(protection, new CheckBox { Text = L.T("Encrypt file names") }, 14, 79, 225);
        var show = Put(protection, new CheckBox { Text = L.T("Show password") }, 250, 79, 215);
        show.CheckedChanged += (_, _) => secret.UseSystemPasswordChar = repeat.UseSystemPasswordChar = !show.Checked;

        var rar = Put(advanced, new GroupBox { Text = L.T("RAR 5 options") }, 15, 140, 484, 141);
        var solid = Put(rar, new CheckBox { Text = L.T("Create solid archive") }, 14, 22, 190);
        var quick = Put(rar, new CheckBox { Text = L.T("Quick open record") }, 14, 53, 190);
        var hash = Put(rar, new CheckBox { Text = L.T("BLAKE2sp checksums") }, 14, 84, 190);
        Caption(rar, L.T("Recovery (%)"), 207, 26, 143);
        var recovery = Put(rar, new NumericUpDown { Maximum = 100 }, 353, 22, 110);
        Caption(rar, L.T("Split volumes (MiB)"), 207, 58, 143);
        var volumes = Put(rar, new NumericUpDown { Maximum = 1048576, Enabled = !editing }, 353, 54, 110);
        Caption(rar, L.T("Dictionary"), 207, 90, 143);
        var dictionary = Choices(rar, new[] { L.T("Automatic"), "1 MiB", "4 MiB", "16 MiB", "32 MiB" }, 0, 353, 86, 110);
        Caption(rar, L.T("Use zero to disable recovery or splitting."), 14, 116, 460);

        Caption(comments, L.T("Archive comment"), 15, 14, 420);
        var note = Put(comments, new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true, MaxLength = 16000 }, 15, 36, 484, 242);
        var profileTab = new TabPage(L.T("Profiles")) { UseVisualStyleBackColor = true };
        tabs.TabPages.Add(profileTab);
        var backups = new TabPage(L.T("Backup")) { UseVisualStyleBackColor = true };
        tabs.TabPages.Add(backups);
        var timestamp = Put(backups, new CheckBox { Text = L.T("Append the date and time to the archive name"), Enabled = !editing }, 17, 22, 480);
        var backup = Put(backups, new CheckBox { Text = L.T("Keep a dated copy before updating an existing archive") }, 17, 56, 480);
        Caption(backups, L.T("Backup copies are stored alongside the original. FreeRAR leaves all source files in place."), 18, 101, 455, 50);
        var files = new TabPage(L.T("Files")) { UseVisualStyleBackColor = true };
        EnableHelp(() =>
        {
            if (tabs.SelectedTab == advanced)
            {
                if (volumes.Focused) return "split-volumes";
                return rar.ContainsFocus ? "rar-5-options" : "encryption";
            }
            if (tabs.SelectedTab == comments) return "archive-comment";
            if (tabs.SelectedTab == profileTab) return "profiles";
            if (tabs.SelectedTab == backups) return "backup";
            return editing ? "add-files-to-an-existing-archive" : "create-a-new-archive";
        });
        tabs.TabPages.Add(files);
        tabs.TabPages.Add(comments);
        var sourceList = Put(files, new ListBox { IntegralHeight = false, HorizontalScrollbar = true }, 15, 15, 485, 214);
        sourceList.Items.AddRange(sources);
        ButtonAt(files, L.T("Add files…"), 15, 243, () =>
        {
            using var pick = new OpenFileDialog { Multiselect = true };
            if (pick.ShowDialog(this) == DialogResult.OK)
                foreach (string f in pick.FileNames) if (!sourceList.Items.Contains(f)) sourceList.Items.Add(f);
        }, 136);
        ButtonAt(files, L.T("Add folder…"), 160, 243, () =>
        {
            using var pick = new FolderBrowserDialog();
            if (pick.ShowDialog(this) == DialogResult.OK && !sourceList.Items.Contains(pick.SelectedPath))
                sourceList.Items.Add(pick.SelectedPath);
        }, 136);
        ButtonAt(files, L.T("Remove"), 413, 243, () =>
        {
            if (sourceList.SelectedIndex >= 0) sourceList.Items.RemoveAt(sourceList.SelectedIndex);
        });

        Caption(page, L.T("Archive name"), 15, 14, 470);
        name = Put(page, new TextBox { Text = initial, ReadOnly = editing }, 16, 36, 359);
        ButtonAt(page, L.T("Browse…"), 383, 33, () =>
        {
            using var dialog = new SaveFileDialog { FileName = name.Text, Filter = Formats.Filter, OverwritePrompt = false };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            name.Text = dialog.FileName;
            int index = Array.IndexOf(Formats.Extensions, Formats.Suffix(name.Text));
            if (index >= 0 && formats[index].Enabled) formats[index].Checked = true;
        }, 117).Enabled = !editing;

        var group = Put(page, new GroupBox { Text = L.T("Archive format") }, 16, 78, 484, 62);
        formats = Formats.Extensions.Select((ext, i) => Put(group, new RadioButton {
            Text = ext.Substring(1).ToUpperInvariant(), Checked = ext == suffix,
            Enabled = (!editing || suffix == ext) && (ext != ".gz" || canGzip)
        }, 14 + i*77, 23, 77)).ToArray();

        Caption(page, L.T("Compression method"), 16, 158, 220);
        method = Choices(page, new[] { "Normal" }, 0, 16, 180, 219);
        method.FormattingEnabled = true;
        method.Format += (_, e) => e.Value = L.T((string)e.ListItem);
        Caption(page, L.T("If archive exists"), 16, 210, 220);
        mode = Choices(page, new[] { L.T("Add and replace files"), L.T("Replace entire archive") }, 0, 16, 229, 219);
        var options = Put(page, new GroupBox { Text = L.T("Archiving options") }, 251, 151, 249, 92);
        verify = Put(options, new CheckBox { Text = L.T("Test archived files"), Checked = true, Enabled = !editing }, 13, 23, 220);
        open = Put(options, new CheckBox { Text = L.T("Open archive when done"), Checked = editing, Enabled = !editing }, 13, 51, 222);
        var hint = Caption(page, "", 16, 257, 485, 37);
        hint.ForeColor = Color.FromArgb(63, 84, 102);
        void SelectFormat()
        {
            suffix = Formats.Extensions[Array.FindIndex(formats, f => f.Checked)];
            if (!editing)
            {
                name.Text = Formats.Change(name.Text, suffix);
                name.SelectionStart = name.Text.Length;
                name.ScrollToCaret();
            }
            method.Items.Clear();
            if (suffix == ".rar" || suffix == ".tar")
            {
                method.Items.Add("Store (no compression)");
                if (suffix == ".rar") method.Items.AddRange(new[] { "Fast", "Normal", "Best" });
                method.SelectedIndex = suffix == ".rar" ? 2 : 0;
            }
            else
            {
                method.Items.AddRange(suffix == ".zip" ? new[] { "Fast", "Normal" } : new[] { "Fast", "Normal", "Best" });
                method.SelectedIndex = 1;
            }
            rar.Enabled = hide.Enabled = suffix == ".rar";
            protection.Enabled = note.Enabled = suffix is ".rar" or ".zip";
            method.Enabled = method.Items.Count > 1;
            mode.Enabled = !editing && suffix != ".gz";
            mode.SelectedIndex = suffix == ".gz" && !editing ? 1 : 0;
            hint.Text = suffix == ".rar" ? L.T("Advanced includes encryption, solid compression, recovery and split volumes.")
                : suffix == ".gz" ? L.T("GZ compresses one file. Use TAR.GZ for folders or multiple files.")
                : editing ? L.T("Adds files to the current archive and replaces matching names.") : L.T("Selected") + "   " + sourceList.Items.Count.ToString("N0");
        }
        foreach (var f in formats) f.CheckedChanged += (_, _) => { if (f.Checked) SelectFormat(); };
        SelectFormat();
        settings ??= new Settings();
        var profiles = Put(profileTab, new ListBox { IntegralHeight = false }, 16, 15, 482, 168);
        profiles.Items.AddRange(settings.Profiles.ToArray());
        Caption(profileTab, L.T("Profiles save compression, verification and backup options. Passwords, comments and source paths are excluded."), 18, 196, 476, 40);
        ButtonAt(profileTab, L.T("Save as…"), 16, 245, () =>
        {
            string title = Prompt(this, L.T("Save profile"), L.T("Profile name"))?.Trim();
            if (string.IsNullOrEmpty(title)) return;
            var profile = new CompressionProfile {
                Name = title, Format = suffix, Method = (string)method.SelectedItem, Solid = solid.Checked, QuickOpen = quick.Checked,
                StrongHash = hash.Checked, Verify = verify.Checked, Timestamp = timestamp.Checked, Backup = backup.Checked,
                Recovery = (int)recovery.Value, Volumes = (int)volumes.Value, Dictionary = dictionary.SelectedIndex
            };
            settings.Profiles.Add(profile);
            profiles.SelectedIndex = profiles.Items.Add(profile);
            settings.Save();
        }, 145);
        ButtonAt(profileTab, L.T("Apply"), 171, 245, () =>
        {
            if (profiles.SelectedItem is not CompressionProfile p) return;
            var button = formats[Array.IndexOf(Formats.Extensions, p.Format)];
            if (!button.Enabled) { MessageBox.Show(this, L.T("This profile cannot be used for this selection.")); return; }
            button.Checked = true;
            if (method.Items.Contains(p.Method)) method.SelectedItem = p.Method;
            solid.Checked = p.Solid;
            quick.Checked = p.QuickOpen;
            hash.Checked = p.StrongHash;
            verify.Checked = editing || p.Verify;
            timestamp.Checked = !editing && p.Timestamp;
            backup.Checked = p.Backup;
            recovery.Value = p.Recovery;
            volumes.Value = editing ? 0 : p.Volumes;
            dictionary.SelectedIndex = p.Dictionary;
            tabs.SelectedTab = page;
        });
        ButtonAt(profileTab, L.T("Remove"), 410, 245, () =>
        {
            if (profiles.SelectedIndex < 0) return;
            settings.Profiles.RemoveAt(profiles.SelectedIndex);
            profiles.Items.RemoveAt(profiles.SelectedIndex);
            settings.Save();
        });
        var ok = Footer();
        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            Sources = sourceList.Items.Cast<string>().ToArray();
            Timestamp = timestamp.Checked;
            Backup = backup.Checked;
            if (Sources.Length == 0 || (suffix == ".gz" && (Sources.Length != 1 || Directory.Exists(Sources[0]))))
            {
                tabs.SelectedTab = files;
                MessageBox.Show(this, L.T("Choose at least one source. GZ accepts a single file."));
                e.Cancel = true;
                return;
            }
            bool useRar = suffix == ".rar";
            if (!protection.Enabled && (secret.TextLength > 0 || repeat.TextLength > 0))
            {
                if (MessageBox.Show(this, L.T("This format cannot be encrypted. Clear the password and continue without encryption?"),
                    "FreeRAR", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    tabs.SelectedTab = page;
                    e.Cancel = true;
                    return;
                }
                secret.Clear();
                repeat.Clear();
            }
            if (secret.Text != repeat.Text || (hide.Checked && hide.Enabled && secret.TextLength == 0))
            {
                tabs.SelectedTab = advanced;
                MessageBox.Show(this, L.T("Check the password and its confirmation. Choose RAR or ZIP for encryption."));
                e.Cancel = true;
                return;
            }
            Options = new RarOptions {
                Password = secret.TextLength > 0 ? secret.Text : null, HideNames = useRar && hide.Checked,
                Solid = useRar && solid.Checked, QuickOpen = useRar && quick.Checked, StrongHash = useRar && hash.Checked,
                Comment = note.Enabled && note.TextLength > 0 ? note.Text : null,
                Recovery = useRar ? (int)recovery.Value : 0, VolumeBytes = useRar ? (long)volumes.Value << 20 : 0,
                Dictionary = useRar ? (long)new[] { 0, 1, 4, 16, 32 }[dictionary.SelectedIndex] << 20 : 0
            };
        };
        name.TextChanged += (_, _) => ok.Enabled = !string.IsNullOrWhiteSpace(name.Text);
        Shown += (_, _) => { name.Focus(); name.SelectAll(); };
    }
}
