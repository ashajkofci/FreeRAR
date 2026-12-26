using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FreeRAR;

// A modeless progress window keeps the UI thread pumping even when both
// windows are hidden. One tray icon and one cancellation scope cover a batch.
internal sealed class ExtractionProgress : Dialog
{
    readonly Form browser;
    readonly bool shell;
    readonly Label current, amount;
    readonly ProgressBar bar;
    readonly Button pause, stop;
    readonly NotifyIcon tray;
    readonly ToolStripItem pauseItem, cancelItem;
    readonly CancellationTokenSource cancel = new();
    readonly ManualResetEventSlim resume = new(true);
    readonly Job job;
    string message = "";
    readonly Stack<Action> restoreWindows = new();
    bool running;
    internal bool InBackground => tray.Visible;

    public ExtractionProgress(Form browser, bool shell) : base(L.T("Extracting files"), 482, 140)
    {
        this.browser = browser;
        this.shell = shell;
        job = new Job(cancel.Token, name => Volatile.Write(ref message, name), resume);
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = ShowIcon = shell;
        Icon = browser.Icon ?? SystemIcons.Application;
        current = Caption(this, "", 16, 14, 340, 24);
        current.AutoEllipsis = true;
        amount = Caption(this, "", 356, 14, 110, 24);
        amount.TextAlign = ContentAlignment.TopRight;
        bar = Put(this, new ProgressBar { Style = ProgressBarStyle.Marquee }, 16, 46, 450, 17);
        ButtonAt(this, L.T("Background"), 16, 94, SendToTray, 176);
        pause = ButtonAt(this, L.T("Pause"), 202, 94, TogglePause, 128);
        stop = ButtonAt(this, L.T("Cancel"), 340, 94, CancelJob, 126);
        CancelButton = stop;

        var menu = new ContextMenuStrip { RightToLeft = RightToLeft };
        menu.Items.Add(L.T("Restore"), null, (_, _) => RestoreProgress());
        pauseItem = menu.Items.Add(pause.Text, null, (_, _) => TogglePause());
        cancelItem = menu.Items.Add(stop.Text, null, (_, _) => CancelJob());
        tray = new NotifyIcon { Icon = Icon, Text = "FreeRAR", ContextMenuStrip = menu };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) RestoreProgress(); };
        FormClosing += PreventClose;
        Disposed += (_, _) =>
        {
            tray.Dispose();
            menu.Dispose();
            cancel.Dispose();
            resume.Dispose();
        };
    }

    void PreventClose(object sender, FormClosingEventArgs e)
    {
        if (!running) return;
        e.Cancel = true;
        CancelJob();
    }

    internal void CancelJob()
    {
        if (!running || job.Cancelled) return;
        Text = L.T("Cancelling…");
        pause.Enabled = stop.Enabled = pauseItem.Enabled = cancelItem.Enabled = false;
        cancel.Cancel(); // Interrupts a paused worker too.
        RefreshStatus();
    }

    internal void TogglePause()
    {
        if (!running || job.Cancelled) return;
        if (resume.IsSet) resume.Reset();
        else resume.Set();
        pause.Text = pauseItem.Text = L.T(resume.IsSet ? "Pause" : "Continue");
        Text = L.T(resume.IsSet ? "Extracting files" : "Paused");
        bar.MarqueeAnimationSpeed = resume.IsSet ? 100 : 0;
        RefreshStatus();
    }

    void RefreshStatus()
    {
        current.Text = Volatile.Read(ref message);
        int percent = job.Percent;
        bar.Style = percent < 0 ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
        if (percent >= 0) bar.Value = percent;
        amount.Text = $"{job.Bytes / 1048576.0:N1} MiB";
        if (InBackground)
        {
            string position = percent < 0 ? amount.Text : $"{percent}%  •  {amount.Text}";
            string tip = $"FreeRAR  •  {Text}  •  {position}\n{current.Text}";
            // .NET Framework NotifyIcon limits the tooltip to 63 UTF-16 units.
            if (tip.Length > 63) tip = tip.Substring(0, char.IsHighSurrogate(tip[61]) ? 61 : 62) + "…";
            if (tray.Text != tip) tray.Text = tip;
        }
    }

    internal void SendToTray()
    {
        if (!running || InBackground) return;
        tray.Visible = true;
        RefreshStatus();
        Hide();
        if (shell) return;
        for (var window = browser; window != null && window.Visible; window = window.Owner)
        {
            if (!window.Modal)
            {
                restoreWindows.Push(window.Show);
                window.Hide();
                break;
            }
            // Hiding a modal nested archive ends its dialog and deletes its source.
            var nested = window;
            var state = nested.WindowState;
            restoreWindows.Push(() => nested.WindowState = state);
            nested.WindowState = FormWindowState.Minimized;
        }
    }

    void RestoreBrowser()
    {
        tray.Visible = false;
        while (restoreWindows.Count != 0) restoreWindows.Pop()();
    }

    internal void RestoreProgress()
    {
        if (!running) return;
        RestoreBrowser();
        RefreshStatus();
        if (!Visible) Show(shell ? null : browser);
        Activate();
    }

    // Called on the worker. Bring questions out of the notification area
    // before asking and never block the UI thread on the pause gate.
    public T Ask<T>(Func<T> question)
    {
        job.Check();
        var result = (T)browser.Invoke(new Func<T>(() =>
        {
            if (job.Cancelled) return default;
            RestoreProgress();
            return question();
        }));
        job.Check();
        return result;
    }

    public bool AskReplace(string name) => Ask(() => MessageBox.Show(this,
        L.T("Replace this file?\r\n") + name, L.T("Confirm file replacement"),
        MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)) switch
    {
        DialogResult.Cancel => throw new OperationCanceledException(),
        DialogResult.Yes => true,
        _ => false
    };

    public async Task<int> RunAsync(Func<Job, int> extract, bool background)
    {
        using var timer = new System.Windows.Forms.Timer { Interval = 150 };
        timer.Tick += (_, _) =>
        {
            if (!InBackground && !Visible) RestoreProgress();
            else RefreshStatus();
        };
        browser.FormClosing += PreventClose;
        running = true;
        try
        {
            browser.Enabled = false;
            if (shell) browser.Hide();
            if (background) SendToTray();
            timer.Start();
            return await Task.Run(() => extract(job));
        }
        finally
        {
            running = false;
            timer.Stop();
            browser.FormClosing -= PreventClose;
            browser.Enabled = true;
            Hide();
            RestoreBrowser();
        }
    }
}
