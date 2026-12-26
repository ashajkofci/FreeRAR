using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace FreeRAR;

internal static class Program
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string identifier);

    [STAThread]
    static int Main(string[] args)
    {
        SetCurrentProcessExplicitAppUserModelID("FreeRAR.Windows.Installer");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            L.Use(L.Auto);
            using var form = new InstallPage();
            if (args.Length != 2) return 2;
            while (true)
            {
                if (form.ShowDialog() != DialogResult.OK) return 1;
                if (form.Approve(args[1], RunInstaller)) break;
            }
            using var output = new StreamWriter(new FileStream(args[0], FileMode.CreateNew, FileAccess.Write), Encoding.ASCII);
            output.Write(form.Choices());
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, L.T("Installation failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
    }

    static int RunInstaller(ProcessStartInfo request)
    {
        using var child = Process.Start(request);
        child.WaitForExit();
        return child.ExitCode;
    }
}

internal sealed class InstallPage : Form
{
    internal static readonly Color Ink = Color.FromArgb(20, 42, 57);
    internal static readonly Color Accent = Color.FromArgb(0, 116, 104);
    readonly ComboBox language = new() { Name = "Language", DropDownWidth = 375, MaxDropDownItems = 12 };
    readonly Toggle[] types;
    readonly Toggle everyone, explorer, desktop, defaults;
    readonly Label heading, caption, fileTypes, integration, note, scopeHint;
    readonly Bitmap shield;
    readonly Button all, cancel, install;
    readonly Panel content;

    public InstallPage()
    {
        Font = new Font("Segoe UI", 10);
        using (var icon = new Icon(SystemIcons.Shield, 16, 16)) shield = icon.ToBitmap();
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Color.White;
        ClientSize = new Size(766, 558);

        content = new Panel { Bounds = new Rectangle(238, 0, 528, 558), BackColor = Color.White };
        Controls.Add(content);
        Controls.Add(new Cover { Bounds = new Rectangle(0, 0, 238, 558) });
        content.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(223, 233, 238));
            int y = content.Height * 480 / 558;
            e.Graphics.DrawLine(pen, 0, y, content.Width, y);
        };

        T Put<T>(T control, int x, int y, int w, int h) where T : Control
        {
            control.SetBounds(x, y, w, h);
            content.Controls.Add(control);
            return control;
        }

        Label Title(float size, int x, int y, int w, int h, bool bold = false) =>
            Put(new Label { Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                UseMnemonic = false, ForeColor = bold ? Ink : Color.FromArgb(73, 99, 116),
                TextAlign = ContentAlignment.MiddleLeft }, x, y, w, h);

        heading = Title(19, 28, 21, 471, 42, true);
        caption = Title(10, 30, 78, 124, 29, true);
        Put(language, 163, 78, 332, 30);
        L.Populate(language, L.Auto);
        language.SelectionChangeCommitted += (_, _) => Localize(L.Selection(language));
        everyone = Put(new Toggle(false) { Name = "AllUsers" }, 32, 118, 464, 33);
        scopeHint = Title(9, 30, 149, 465, 26);
        fileTypes = Title(11, 30, 190, 270, 30, true);
        all = Put(new Button { FlatStyle = FlatStyle.Flat, ForeColor = Accent, Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 9), TextAlign = ContentAlignment.MiddleRight }, 305, 190, 195, 30);
        all.FlatAppearance.BorderSize = 0;
        all.FlatAppearance.MouseOverBackColor = Color.White;
        types = InstallOptions.Extensions.Select((ext, i) =>
            Put(new Toggle(true) { Text = ext, Checked = true, AccessibleName = ext }, 32 + i * 78, 229, 71, 36)).ToArray();
        foreach (var box in types) box.CheckedChanged += (_, _) => SelectionChanged();
        all.Click += (_, _) =>
        {
            bool select = types.Any(t => !t.Checked);
            foreach (var type in types) type.Checked = select;
        };
        integration = Title(11, 30, 288, 465, 30, true);
        explorer = Put(new Toggle(false) { Checked = true }, 32, 325, 464, 33);
        desktop = Put(new Toggle(false), 32, 365, 464, 33);
        defaults = Put(new Toggle(false) { Checked = true }, 32, 405, 464, 33);
        note = Title(9, 30, 437, 465, 32);
        defaults.CheckedChanged += (_, _) => SelectionChanged();
        cancel = Put(new Button { FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel,
            BackColor = Color.White, ForeColor = Ink, Cursor = Cursors.Hand }, 194, 500, 119, 38);
        cancel.FlatAppearance.BorderColor = Color.FromArgb(195, 211, 218);
        install = Put(new Button { FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.OK,
            BackColor = Accent, ForeColor = Color.White, Cursor = Cursors.Hand,
            TextImageRelation = TextImageRelation.ImageBeforeText,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) }, 325, 500, 170, 38);
        install.FlatAppearance.BorderSize = 0;
        install.FlatAppearance.MouseOverBackColor = Color.FromArgb(0, 93, 86);
        AcceptButton = install;
        CancelButton = cancel;
        everyone.CheckedChanged += (_, _) => ScopeChanged();
        Disposed += (_, _) => shield.Dispose();
        Localize(L.Auto);
    }

    internal bool AllUsers => everyone.Checked;

    internal bool Approve(string setup, Func<ProcessStartInfo, int> launch)
    {
        if (!AllUsers) return true;
        try
        {
            if (launch(ElevationRequest(setup)) != 0) throw new IOException(L.T("Installation failed"));
            return true;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            // Windows cancelled elevation. Keep every choice for a retry.
            DialogResult = DialogResult.None;
            return false;
        }
    }

    void ScopeChanged()
    {
        scopeHint.Text = L.T(AllUsers ? "Administrator approval required" : "Only your Windows account");
        install.Image = AllUsers ? shield : null;
    }

    internal ProcessStartInfo ElevationRequest(string setup)
    {
        if (!AllUsers) throw new InvalidOperationException();
        // Only a bounded numeric selection crosses the privilege boundary.
        int options = InstallOptions.Encode(types.Select(t => t.Checked).ToArray(),
            explorer.Checked, desktop.Checked, language.SelectedIndex, defaults.Enabled && defaults.Checked);
        return new ProcessStartInfo(setup, "/ALLUSERS=" + options.ToString(System.Globalization.CultureInfo.InvariantCulture)) {
            UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory
        };
    }

    void SelectionChanged()
    {
        all.Text = L.T(types.All(t => t.Checked) ? "Clear all" : "Select all");
        defaults.Enabled = types.Any(t => t.Checked);
        note.Visible = defaults.Enabled && defaults.Checked;
    }

    internal void Localize(string choice)
    {
        L.Use(choice);
        Text = heading.Text = L.T("Install FreeRAR");
        language.AccessibleName = caption.Text = L.T("Language");
        language.Items[0] = L.WindowsLabel;
        language.SelectedIndex = 1 + Array.FindIndex(L.Languages, l => l.Code == choice);
        everyone.Text = L.T("Install for all users");
        ScopeChanged();
        fileTypes.Text = L.T("File types");
        integration.Text = L.T("Windows integration");
        explorer.Text = L.T("Add to File Explorer");
        desktop.Text = L.T("Create desktop shortcut");
        defaults.Text = L.T("Open selected file types with FreeRAR");
        note.Text = L.T("Windows may ask you to confirm some choices.");
        cancel.Text = L.T("Cancel");
        install.Text = L.T("Install");
        content.RightToLeft = L.Rtl ? RightToLeft.Yes : RightToLeft.No;
        int Space(int x) => x * content.Width / 528;
        caption.Left = Space(L.Rtl ? 374 : 30);
        language.Left = Space(L.Rtl ? 32 : 163);
        fileTypes.Left = Space(L.Rtl ? 227 : 30);
        all.Left = Space(L.Rtl ? 28 : 305);
        SelectionChanged();
        Invalidate(true);
    }

    public string Choices()
    {
        string extensions = string.Join(",", types.Where(t => t.Checked).Select(t => t.Text));
        static int Flag(CheckBox box) => box.Enabled && box.Checked ? 1 : 0;
        return $"[Options]\r\nTypes={extensions}\r\nShell={Flag(explorer)}\r\nShortcut={Flag(desktop)}\r\nDefaults={Flag(defaults)}\r\nLocale={L.Selection(language)}\r\nAllUsers={Flag(everyone)}\r\n";
    }
}

internal sealed class Toggle : CheckBox
{
    readonly bool chip;
    bool hot;

    internal Toggle(bool chip)
    {
        this.chip = chip;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", chip ? 9 : 10, chip ? FontStyle.Bold : FontStyle.Regular);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
    protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        bool rtl = RightToLeft == RightToLeft.Yes;
        bool on = Enabled && Checked;
        var accent = InstallPage.Accent;
        var ink = Enabled ? InstallPage.Ink : SystemColors.GrayText;
        float z = DeviceDpi / 96f;
        var state = g.Save();
        g.ScaleTransform(z, z);
        float w = Width/z, h = Height/z;
        using var border = new Pen(on || hot ? accent : Color.FromArgb(201, 217, 222));
        using var fill = new SolidBrush(chip && on ? Color.FromArgb(224, 248, 241) :
            hot && Enabled ? Color.FromArgb(237, 246, 248) : Color.White);
        if (chip)
        {
            using var shape = Cover.Round(1, 1, w - 2, h - 2, 7);
            g.FillPath(fill, shape);
            g.DrawPath(border, shape);
            if (on)
            {
                using var check = new Pen(accent, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLines(check, new[] { new PointF(10,h/2), new PointF(13,h/2+3), new PointF(19,h/2-4) });
            }
        }
        else
        {
            float x = rtl ? 1 : w - 39;
            using var shape = Cover.Round(x, h/2-10, 38, 20, 10);
            using var track = new SolidBrush(on ? accent : Color.FromArgb(167, 185, 196));
            g.FillPath(track, shape);
            g.FillEllipse(Brushes.White, x + (on != rtl ? 21 : 3), h/2 - 7, 14, 14);
        }
        g.Restore(state);
        var rect = chip ? new Rectangle(on ? (int)(16*z) : 0, 0, Width - (on ? (int)(16*z) : 0), Height)
            : new Rectangle(rtl ? (int)(50*z) : 0, 0, Width-(int)(50*z), Height);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            (chip ? TextFormatFlags.HorizontalCenter : rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);
        TextRenderer.DrawText(g, Text, Font, rect, chip && on ? accent : ink, flags);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle,-2,-2));
    }
}
