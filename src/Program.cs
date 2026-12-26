using System;
using System.Windows.Forms;

namespace FreeRAR;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            if (Integration.InstallerCommand(args)) return;
            L.Use(Settings.Load().Language);
            Application.Run(new MainForm(args));
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "FreeRAR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.ExitCode = 1;
        }
    }
}
