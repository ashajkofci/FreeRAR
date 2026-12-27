using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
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
    readonly Label archive, current, amount, filePercent, totalPercent, elapsed, remaining, speed;
    readonly ProgressBar bar, overall;
    readonly Stopwatch clock = new();
    double lastSample, rate;
    long lastBytes;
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
    internal TimeSpan ActiveTime => clock.Elapsed;
    internal string Elapsed => Duration(ActiveTime.TotalSeconds);

    public ExtractionProgress(Form browser, bool shell) : base(L.T("Extracting files"), 536, 300)
    {
        this.browser = browser;
        this.shell = shell;
        EnableHelp(() => "background-extraction");
        job = new Job(cancel.Token, name => Volatile.Write(ref message, name), resume) { Meter = new ExtractionMeter() };
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = ShowIcon = shell;
        Icon = browser.Icon ?? SystemIcons.Application;
        var body = Put(this, new Panel { BackColor = SystemColors.Window, ForeColor = SystemColors.WindowText },
            0, 0, 536, 239);
        var symbol = Artwork.Draw("Extract To", 48);
        Put(body, new PictureBox { Image = symbol, SizeMode = PictureBoxSizeMode.Zoom }, 19, 16, 36, 36);
        var strong = new Font(Font, FontStyle.Bold);
        var metric = new Font(Font.FontFamily, Font.SizeInPoints + 2, FontStyle.Bold);
        archive = Caption(body, L.T("Reading archive…"), 65, 13, 450, 21);
        archive.Font = strong;
        current = Caption(body, "", 65, 35, 380, 22);
        archive.AutoEllipsis = current.AutoEllipsis = true;
        filePercent = Caption(body, "", 446, 35, 70, 22);
        bar = Put(body, new ProgressBar { Style = ProgressBarStyle.Marquee, AccessibleName = L.T("File") },
            20, 64, 496, 16);

        Label Metric(string title, int x)
        {
            var label = Caption(body, title, x, 101, 158, 21);
            if (!SystemInformation.HighContrast) label.ForeColor = SystemColors.ControlDarkDark;
            var value = Caption(body, "—", x, 123, 158, 29);
            value.Font = metric;
            value.AccessibleName = title;
            return value;
        }
        speed = Metric(L.T("Speed"), 20);
        elapsed = Metric(L.T("Elapsed time"), 189);
        remaining = Metric(L.T("Time remaining"), 358);

        var total = Caption(body, L.T("Overall progress"), 20, 169, 210, 22);
        total.Font = strong;
        amount = Caption(body, "", 230, 169, 210, 22);
        totalPercent = Caption(body, "", 440, 169, 76, 22);
        totalPercent.Font = strong;
        filePercent.TextAlign = totalPercent.TextAlign = amount.TextAlign = ContentAlignment.TopRight;
        overall = Put(body, new ProgressBar { Style = ProgressBarStyle.Marquee, AccessibleName = total.Text },
            20, 195, 496, 21);
        if (L.Rtl)
        {
            // The form mirrors its direct children, but the panel keeps its
            // own coordinates. Keep numeric values and units together.
            foreach (Control control in body.Controls) control.Left = body.ClientSize.Width - control.Right;
            foreach (var label in new[] { amount, filePercent, totalPercent, speed, elapsed, remaining })
            {
                label.RightToLeft = RightToLeft.No;
                label.TextAlign = label == speed || label == elapsed || label == remaining
                    ? ContentAlignment.TopRight : ContentAlignment.TopLeft;
            }
            bar.RightToLeftLayout = overall.RightToLeftLayout = true;
        }

        ButtonAt(this, L.T("Background"), 20, 255, SendToTray, 185);
        pause = ButtonAt(this, L.T("Pause"), 229, 255, TogglePause, 140);
        stop = ButtonAt(this, L.T("Cancel"), 381, 255, CancelJob, 135);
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
            symbol.Dispose();
            strong.Dispose();
            metric.Dispose();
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
        clock.Stop();
        pause.Enabled = stop.Enabled = pauseItem.Enabled = cancelItem.Enabled = false;
        cancel.Cancel(); // Interrupts a paused worker too.
        RefreshStatus();
    }

    internal void TogglePause()
    {
        if (!running || job.Cancelled) return;
        if (resume.IsSet) { resume.Reset(); clock.Stop(); }
        else { clock.Start(); resume.Set(); }
        pause.Text = pauseItem.Text = L.T(resume.IsSet ? "Pause" : "Continue");
        Text = L.T(resume.IsSet ? "Extracting files" : "Paused");
        bar.MarqueeAnimationSpeed = overall.MarqueeAnimationSpeed = resume.IsSet ? 100 : 0;
        RefreshStatus();
    }

    internal static string SizeText(double bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (1L << 30):N2} GiB" :
        bytes >= 1 << 20 ? $"{bytes / (1 << 20):N1} MiB" :
        bytes >= 1024 ? $"{bytes / 1024:N1} KiB" : $"{bytes:N0} B";

    internal static string Duration(double seconds)
    {
        if (seconds < 0 || seconds > TimeSpan.MaxValue.TotalSeconds - 1) return "—";
        var span = TimeSpan.FromSeconds(Math.Floor(seconds));
        return $"{(long)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}";
    }

    static void ShowProgress(ProgressBar progress, Label label, int percent, bool estimate = false)
    {
        progress.Style = percent < 0 ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
        if (percent >= 0 && progress.Value != percent)
        {
            // Windows animates increases. Finish with a one-step decrease so
            // fast updates reach the printed percentage without trailing it.
            if (percent > progress.Value && percent < progress.Maximum) progress.Value = percent + 1;
            progress.Value = percent;
        }
        label.Text = percent < 0 ? "—" : (estimate ? "≈ " : "") + percent + "%";
    }

    void RefreshStatus()
    {
        long bytes = job.Bytes;
        double seconds = clock.Elapsed.TotalSeconds;
        var batch = job.Meter.Read(bytes, seconds);
        if (batch.archive.Length > 0) archive.Text = batch.archive;
        current.Text = Volatile.Read(ref message);
        ShowProgress(bar, filePercent, job.Percent);
        ShowProgress(overall, totalPercent, batch.percent, batch.estimate);
        amount.Text = batch.estimate || batch.total == 0 ? SizeText(bytes) : $"{SizeText(batch.done)} / {SizeText(batch.total)}";
        double interval = seconds - lastSample;
        if (interval >= 0.3)
        {
            double sample = (bytes - lastBytes) / interval;
            rate = lastSample == 0 ? sample : rate + (sample - rate) * (1 - Math.Exp(-interval / 2));
            lastSample = seconds;
            lastBytes = bytes;
        }
        speed.Text = SizeText(clock.IsRunning ? rate : 0) + "/s";
        elapsed.Text = Duration(seconds);
        remaining.Text = Duration(Math.Ceiling(batch.remaining));
        if (InBackground)
        {
            string tip = $"FreeRAR  •  {totalPercent.Text}  •  {(clock.IsRunning ? speed.Text : Text)}  •  {remaining.Text}\n{archive.Text}";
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
            clock.Stop();
            try { RestoreProgress(); return question(); }
            finally { if (resume.IsSet && !job.Cancelled) clock.Start(); }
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

    [DllImport("user32.dll")]
    static extern bool WaitMessage();

    // OLE needs the files before QueryContinueDrag can return. RunAsync disables
    // the source window. Keep pumping progress, tray and password messages even
    // when both windows are hidden, sleeping between messages.
    internal void RunForDrop(Func<Job, int> extract, bool background)
    {
        var work = RunAsync(extract, background);
        while (!work.IsCompleted)
        {
            Application.DoEvents();
            if (!work.IsCompleted) WaitMessage();
        }
        work.GetAwaiter().GetResult();
        // Cancellation can arrive after the last file is written but before
        // the UI handles the worker's completion.
        cancel.Token.ThrowIfCancellationRequested();
    }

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
            clock.Start();
            if (shell) browser.Hide();
            if (background) SendToTray();
            timer.Start();
            int count = await Task.Run(() => extract(job));
            job.Meter.Finish();
            RefreshStatus();
            return count;
        }
        finally
        {
            running = false;
            clock.Stop();
            timer.Stop();
            browser.FormClosing -= PreventClose;
            browser.Enabled = true;
            Hide();
            RestoreBrowser();
        }
    }
}
