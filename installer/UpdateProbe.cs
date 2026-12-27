// Compile against the unmodified previous release for the hosted upgrade test.
using System;
using System.Linq;
using System.Windows.Forms;
using FreeRAR;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

static class UpdateProbe
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        L.Use("en");
        Console.WriteLine("Running FreeRAR " + typeof(MainForm).Assembly.GetName().Version);
        using (var app = new MainForm(new[] { Application.StartupPath }) { Opacity = 0, ShowInTaskbar = false })
        using (var timer = new Timer { Interval = 200 })
        {
            bool clicked = false;
            timer.Tick += delegate
            {
                var link = app.Controls.OfType<StatusStrip>().Single().Items.OfType<ToolStripStatusLabel>().Single(l => l.IsLink);
                if (!link.Visible) return;
                timer.Stop();
                Console.WriteLine(link.Text);
                if (!link.Text.Contains(args[0])) { app.Close(); return; }
                clicked = true;
                link.PerformClick();
            };
            timer.Start();
            Application.Run(app);
            return clicked ? 0 : 1;
        }
    }
}
