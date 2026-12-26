using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FreeRAR;

internal static class FileAssociations
{
    const string Backup = @"Software\FreeRAR\PreviousAssociations";
    const string Classes = @"Software\Classes\";

    // Only manage the documented extension -> ProgID mapping. Windows owns
    // the separate per-account UserChoice and gives it precedence.
    internal static void Update(RegistryKey root, string ext, string id, bool bind)
    {
        using var before = root.OpenSubKey(Classes + ext);
        object current = before?.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        bool ours = string.Equals(current as string, id, StringComparison.OrdinalIgnoreCase);
        string backupPath = Backup + "\\" + ext;
        if (bind)
        {
            if (ours || (current != null && !(current is string))) return;
            using var target = root.CreateSubKey(Classes + ext);
            using var backup = root.CreateSubKey(backupPath);
            // Distinguish a missing value (inherit from another scope) from an empty one.
            if (current is string previous)
                backup.SetValue("Previous", previous, before.GetValueKind(""));
            else
                backup.DeleteValue("Previous", false);
            target.SetValue("", id, RegistryValueKind.String);
        }
        else
        {
            using var backup = root.OpenSubKey(backupPath);
            if (backup == null) return;
            if (ours)
            {
                using var target = root.OpenSubKey(Classes + ext, true);
                if (backup.GetValue("Previous", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string old)
                    target.SetValue("", old, backup.GetValueKind("Previous"));
                else target.DeleteValue("", false);
            }
            root.DeleteSubKeyTree(backupPath, false);
        }
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int AssocQueryStringW(uint flags, uint query, string extension, string verb,
        StringBuilder value, ref uint length);

    internal static string Handler(string extension, uint query = 2) // ASSOCSTR_EXECUTABLE
    {
        uint size = 32768;
        var buffer = new StringBuilder((int)size);
        return AssocQueryStringW(0, query, extension, "open", buffer, ref size) == 0 ? buffer.ToString() : "";
    }

    public static string[] Pending(string[] extensions, string exe, Func<string, string> handler) =>
        extensions.Where(ext => !Paths.Same(handler(ext), exe)).ToArray();

    public static void Verify(string[] extensions, IWin32Window owner = null)
    {
        if (Pending(extensions, Application.ExecutablePath, ext => Handler(ext)).Length == 0) return;
        using var dialog = new Confirmation(extensions);
        if (owner == null)
        {
            dialog.ShowInTaskbar = true;
            dialog.StartPosition = FormStartPosition.CenterScreen;
        }
        dialog.ShowDialog(owner);
    }

    sealed class Confirmation : Dialog
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool SHObjectProperties(IntPtr owner, uint kind, string file, string page);

        public Confirmation(string[] extensions) : base(L.T("File types"), 536, 342)
        {
            Caption(this, L.T("Windows still uses another app for these types. Select a type, open Properties, then choose Change and FreeRAR."), 16, 14, 504, 66);
            var list = Put(this, new ListBox { IntegralHeight = false, HorizontalScrollbar = true }, 16, 84, 504, 183);
            var change = ButtonAt(this, L.T("Properties"), 16, 292, null, 155);
            ButtonAt(this, L.T("Refresh"), 181, 292, Reload, 145);
            var close = ButtonAt(this, "OK", 405, 292, Close, 115);
            CancelButton = close;
            AcceptButton = change;
            string[] pending = Array.Empty<string>();
            void Reload()
            {
                int index = Math.Max(0, list.SelectedIndex);
                pending = Pending(extensions, Application.ExecutablePath, ext => Handler(ext));
                list.Items.Clear();
                foreach (string ext in pending)
                {
                    string app = Handler(ext, 4); // ASSOCSTR_FRIENDLYAPPNAME
                    list.Items.Add(ext + "      " + (app.Length > 0 ? app : Path.GetFileName(Handler(ext))));
                }
                if (pending.Length == 0) { Close(); return; }
                list.SelectedIndex = Math.Min(index, pending.Length - 1);
            }

            // A temporary empty document targets exactly one extension. Never
            // execute the associated application or open a user's actual files.
            string folder = Path.Combine(Path.GetTempPath(), "FreeRAR-assoc-" + Guid.NewGuid().ToString("N"));
            change.Click += (_, _) =>
            {
                if (list.SelectedIndex < 0) return;
                try
                {
                    Directory.CreateDirectory(folder);
                    string file = Paths.Target(folder, "FreeRAR" + pending[list.SelectedIndex]);
                    if (!File.Exists(file)) File.Open(file, FileMode.CreateNew).Dispose();
                    if (!SHObjectProperties(Handle, 2, file, null))
                        MessageBox.Show(this, L.T("Confirm file associations in Windows."), "FreeRAR");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { MessageBox.Show(this, ex.Message, "FreeRAR"); }
            };
            list.DoubleClick += (_, _) => change.PerformClick();
            Activated += (_, _) => Reload();
            FormClosed += (_, _) =>
            {
                if (!Directory.Exists(folder)) return;
                try
                {
                    foreach (string ext in extensions) File.Delete(Paths.Target(folder, "FreeRAR" + ext));
                    Directory.Delete(folder);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            };
        }
    }
}
