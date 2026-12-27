using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FreeRAR;

internal sealed partial class MainForm
{
    readonly ToolStripStatusLabel updateLink = new() { IsLink = true, Visible = false };
    Version available;
    CancellationTokenSource startupCheck;

    async void CheckAutomatically()
    {
        if (!settings.CheckForUpdates) return;
        using var stop = new CancellationTokenSource();
        startupCheck = stop;
        void CancelCheck(object sender, FormClosedEventArgs e) => stop.Cancel();
        FormClosed += CancelCheck;
        try
        {
            var newer = await Task.Run(() => Updates.DailyCheck(new Job(stop.Token)));
            if (stop.IsCancellationRequested || IsDisposed || !settings.CheckForUpdates || newer == null) return;
            available = newer;
            RefreshUpdateLink();
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Startup must still work offline. The manual check reports errors.
        }
        finally { startupCheck = null; FormClosed -= CancelCheck; }
    }

    void RefreshUpdateLink()
    {
        if (available != null)
            updateLink.Text = string.Format(L.T("Update to {0} and restart"), available);
        updateLink.Visible = available != null;
    }

    void CheckForUpdates()
    {
        startupCheck?.Cancel();
        available = Dialog.Run(this, L.T("Checking for updates…"), Updates.Check);
        RefreshUpdateLink();
        if (available == null)
            MessageBox.Show(this, L.T("FreeRAR is up to date."), "FreeRAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
        else if (Confirm(updateLink.Text + "?")) InstallUpdate();
    }

    void InstallUpdate()
    {
        var version = available;
        if (version == null) return;
        using var self = Process.GetCurrentProcess();
        var running = Process.GetProcessesByName(self.ProcessName);
        try
        {
            if (running.Any(p => p.Id != self.Id))
                throw new IOException(L.T("Close other FreeRAR windows before updating."));
        }
        finally { foreach (var process in running) process.Dispose(); }
        Dialog.Run(this, L.T("Downloading and verifying update…"), job =>
        {
            Updates.Install(version, job);
            return true;
        });
        Close();
    }
}
