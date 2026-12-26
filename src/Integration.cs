using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FreeRAR;

internal static class Integration
{
    public static readonly string[] Extensions = InstallOptions.Extensions
        .Concat(Formats.ReadOnly).ToArray();
    const string Classes = @"Software\Classes\";
    const string Capabilities = @"Software\FreeRAR\Capabilities";
    const string Registered = @"Software\RegisteredApplications";
    internal const string ShellId = "{7a7d0b26-06c7-4072-afa1-ba567e53f4be}";
    const string HandlerKey = @"\shellex\ContextMenuHandlers\FreeRAR";
    const string ComKey = Classes + @"CLSID\" + ShellId;
    internal static bool MachineInstall => Paths.Same(Application.StartupPath,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FreeRAR"));
    static RegistryKey InstallRoot => MachineInstall ? Registry.LocalMachine : Registry.CurrentUser;
    static string ProgramId(string ext) => "FreeRAR" + ext;

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int evt, uint flags, IntPtr item1, IntPtr item2);

    static void Set(RegistryKey root, string key, string name, string value)
    {
        using var target = root.CreateSubKey(key);
        target.SetValue(name, value, RegistryValueKind.String);
    }

    static void DeleteValue(RegistryKey root, string path, string name)
    {
        using var existing = root.OpenSubKey(path);
        if (existing?.GetValue(name) == null) return;
        using var key = root.OpenSubKey(path, true);
        key?.DeleteValue(name, false);
    }

    public static void Configure(RegistryKey root, string exe, string[] selected, bool shell, bool? bind = null)
    {
        if (selected.Except(Extensions, StringComparer.OrdinalIgnoreCase).Any())
            throw new ArgumentException(L.T("Unsupported file association."));
        string command = "\"" + exe + "\"";
        string icon = command + ",0";
        // Remove only our named verbs, ProgIDs and registration values.
        foreach (string ext in Extensions)
        {
            if (selected.Contains(ext, StringComparer.OrdinalIgnoreCase)) continue;
            FileAssociations.Update(root, ext, ProgramId(ext), false);
            root.DeleteSubKeyTree(Classes + ProgramId(ext), false);
            DeleteValue(root, Classes + ext + @"\OpenWithProgids", ProgramId(ext));
        }
        foreach (string kind in new[] { "*", "Directory" })
        {
            root.DeleteSubKeyTree(Classes + kind + @"\shell\FreeRAR", false); // pre-0.3.2 cascade
            root.DeleteSubKeyTree(Classes + kind + HandlerKey, false);
        }
        if (!shell) root.DeleteSubKeyTree(ComKey, false);
        const string applications = Classes + @"Applications\FreeRAR.exe";
        root.DeleteSubKeyTree(applications, false);
        root.DeleteSubKeyTree(Capabilities, false);
        DeleteValue(root, Registered, "FreeRAR");
        if (selected.Length > 0)
        {
            Set(root, applications, "FriendlyAppName", "FreeRAR");
            Set(root, applications + @"\DefaultIcon", "", icon);
            Set(root, applications + @"\shell\open\command", "", command + " \"%1\"");
            Set(root, Registered, "FreeRAR", Capabilities);
            Set(root, Capabilities, "ApplicationName", "FreeRAR");
            Set(root, Capabilities, "ApplicationIcon", icon);
            Set(root, Capabilities, "ApplicationDescription", L.T("Browse, create and extract archives"));
            foreach (string ext in selected)
            {
                Set(root, applications + @"\SupportedTypes", ext, "");
                string id = ProgramId(ext);
                Set(root, Classes + id + @"\shell", "", "open");
                Set(root, Classes + id, "", "FreeRAR " + ext.Substring(1).ToUpperInvariant() + " " + L.T("Archive"));
                Set(root, Classes + id + @"\DefaultIcon", "", icon);
                Set(root, Classes + id + @"\shell\open\command", "", command + " \"%1\"");
                Set(root, Classes + ext + @"\OpenWithProgids", id, "");
                Set(root, Capabilities + @"\FileAssociations", ext, id);
                if (bind.HasValue) FileAssociations.Update(root, ext, id, bind.Value);
            }
        }
        if (shell)
        {
            string dll = Path.Combine(Path.GetDirectoryName(exe), "FreeRAR.Shell.dll");
            Set(root, ComKey, "", "FreeRAR");
            Set(root, ComKey + @"\InprocServer32", "", dll);
            Set(root, ComKey + @"\InprocServer32", "ThreadingModel", "Apartment");
            void Label(string verb, string text) => Set(root, ComKey + @"\Labels", verb, L.T(text));
            Label("add", "Add to archive…");
            Label("rar", "Add to \"{0}\"");
            Label("mail", "Compress and email…");
            Label("mail-rar", "Compress to \"{0}\" and email");
            Label("open", "Open with FreeRAR");
            Label("extract", "Extract files…");
            Label("here", "Extract here");
            Label("folder", "Extract to \"{0}\\\"");
            Label("separate", "Extract each archive to separate folder");
            Label("test", "Test archive");
            Label("zip", "Compress to ZIP");
            Label("7z", "Compress to 7Z");
            Set(root, ComKey + @"\Labels", "Extensions", ";" + string.Join(";", Extensions) + ";");
            Set(root, ComKey + @"\Labels", "Icon", icon);
            foreach (string kind in new[] { "*", "Directory" })
                Set(root, Classes + kind + HandlerKey, "", ShellId);
        }
        if (root == Registry.CurrentUser || root == Registry.LocalMachine)
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    public static void UpdateLabels()
    {
        if (MachineInstall) return; // A personal language change cannot change other users' menus.
        // A portable copy must not take over an installed copy's shell registration.
        using var app = Registry.CurrentUser.OpenSubKey(Capabilities);
        using var shell = Registry.CurrentUser.OpenSubKey(ComKey + @"\Labels");
        var owner = (app?.GetValue("ApplicationIcon") ?? shell?.GetValue("Icon")) as string;
        if (Paths.Same(owner, "\"" + Application.ExecutablePath + "\",0"))
            Configure(Registry.CurrentUser, Application.ExecutablePath, Current(), ShellEnabled());
    }

    internal static bool Bound(string ext)
    {
        using var key = InstallRoot.OpenSubKey(Classes + ext);
        return Paths.Same(key?.GetValue("") as string, ProgramId(ext));
    }

    public static string[] Current()
    {
        using var key = InstallRoot.OpenSubKey(Capabilities + @"\FileAssociations");
        return key?.GetValueNames().Intersect(Extensions).ToArray() ?? Array.Empty<string>();
    }

    public static bool ShellEnabled()
    {
        using var key = InstallRoot.OpenSubKey(Classes + "*" + HandlerKey);
        return key != null;
    }

    static void SaveLanguage(string locale)
    {
        if (locale != L.Auto && !L.Languages.Any(lang => lang.Code == locale)) return;
        var settings = Settings.Load();
        settings.Language = locale;
        settings.Save();
        L.Use(locale);
    }

    internal static void RegisterMachine(RegistryKey root, int bits)
    {
        var options = InstallOptions.Decode(bits);
        L.Use(options.Language);
        Configure(root, Application.ExecutablePath, options.Types, options.Shell, options.Bind);
    }

    public static bool SaveIntegration(string[] selected, bool shell, bool bind)
    {
        if (!MachineInstall)
        {
            Configure(Registry.CurrentUser, Application.ExecutablePath, selected, shell, bind);
            return true;
        }
        if (shell == ShellEnabled() && selected.OrderBy(s => s).SequenceEqual(Current().OrderBy(s => s)) &&
            selected.All(ext => Bound(ext) == bind)) return true;
        string types = string.Join(",", selected);
        try
        {
            using var child = Process.Start(new ProcessStartInfo(Application.ExecutablePath,
                $"--configure-machine \"{types}\" {(shell ? 1 : 0)} {L.Code} {(bind ? 1 : 0)}") {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory
            });
            child.WaitForExit();
            return child.ExitCode == 0;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return false; }
    }

    public static bool InstallerCommand(string[] args)
    {
        if (args.Length > 0 && args[0] is "--register-machine" or "--unregister-machine" or "--configure-machine" or "--finish-machine"
            && !MachineInstall)
        {
            Environment.ExitCode = 87;
            return true;
        }
        if (args.Length == 2 && args[0] == "--register-machine" && MachineInstall)
            RegisterMachine(Registry.LocalMachine, int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
        else if (args.Length == 1 && args[0] == "--unregister-machine" && MachineInstall)
            Configure(Registry.LocalMachine, Application.ExecutablePath, Array.Empty<string>(), false);
        else if (args.Length == 5 && args[0] == "--configure-machine" && MachineInstall)
        {
            L.Use(args[3]);
            Configure(Registry.LocalMachine, Application.ExecutablePath,
                args[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), args[2] == "1", args[4] == "1");
        }
        else if (args.Length == 3 && args[0] == "--finish-machine" && MachineInstall)
        {
            SaveLanguage(args[2]);
            if (args[1] == "1") FileAssociations.Verify(Current());
        }
        else if (args.Length == 1 && args[0] == "--unregister")
            Configure(Registry.CurrentUser, Application.ExecutablePath, Array.Empty<string>(), false);
        else if (args.Length is 4 or 5 && args[0] == "--register")
        {
            if (args.Length == 5) SaveLanguage(args[4]);
            var types = args[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            Configure(Registry.CurrentUser, Application.ExecutablePath, types, args[2] == "1", args[3] == "1");
            if (args[3] == "1") FileAssociations.Verify(types);
        }
        else return false;
        return true;
    }
}

internal sealed class IntegrationDialog : Dialog
{
    public IntegrationDialog() : base(L.T("Windows integration"), 458, 388)
    {
        var current = Integration.Current();
        Caption(this, L.T("Offer FreeRAR for these file types"), 18, 16, 415);
        var boxes = Integration.Extensions.Select((ext, i) => Put(this, new CheckBox {
            Text = ext, Checked = current.Contains(ext) }, 20 + i % 4 * 103, 45 + i / 4 * 28, 100)).ToArray();
        var shell = Put(this, new CheckBox { Text = L.T("Show FreeRAR in the Explorer context menu"),
            Checked = Integration.ShellEnabled() }, 18, 204, 420);
        var defaults = Put(this, new CheckBox { Text = L.T("Open selected file types with FreeRAR"), Checked = current.Any(Integration.Bound) }, 18, 237, 420);
        Caption(this, L.T("Windows may ask you to confirm some choices."), 18, 278, 421, 55);
        if (Integration.MachineInstall) Text += "  •  " + L.T("Administrator approval required");
        Footer(L.T("Save")).Click += (_, _) =>
        {
            var selected = boxes.Where(b => b.Checked).Select(b => b.Text).ToArray();
            if (!Integration.SaveIntegration(selected, shell.Checked, defaults.Checked))
            {
                DialogResult = DialogResult.None;
                return;
            }
            if (defaults.Checked) FileAssociations.Verify(selected, this);
        };
    }
}

internal sealed partial class MainForm
{
    internal static string SelectionStem(string[] inputs)
    {
        string source = Path.GetFullPath(inputs[0]).TrimEnd('\\');
        string parent = Path.GetDirectoryName(source) ?? throw new IOException(L.T("Select files or folders inside the drive."));
        if (inputs.Length > 1)
            return Path.Combine(parent, Directory.GetParent(parent) == null ? "Archive" : new DirectoryInfo(parent).Name);
        string stem = Path.GetFileNameWithoutExtension(source);
        return Directory.Exists(source) || stem.Length == 0 ? source : Path.Combine(parent, stem);
    }

    internal static string ExtractFolder(string archive)
    {
        string stem = Formats.Stem(archive);
        if (Formats.Suffix(archive) == ".rar")
            stem = System.Text.RegularExpressions.Regex.Replace(stem, @"\.part[0-9]+$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        string parent = Path.GetDirectoryName(archive);
        string name = Paths.Member(Path.GetFileName(stem));
        string target = Paths.Target(parent, name);
        for (int i = 1; File.Exists(target); i++) target = Paths.Target(parent, $"{name}~{i}");
        return target;
    }

    void QuickAdd(string[] inputs, string extension)
    {
        string output = SelectionStem(inputs) + extension;
        bool update = extension == ".rar" && File.Exists(output) && !inputs.Any(i => Paths.Same(i, output));
        if (update && !Confirm(L.T("Update this archive and replace matching entries?\r\n") + output + EditNotice())) return;
        if (!update && (File.Exists(output) || Directory.Exists(output))) output = Paths.Unique(output);
        Dialog.Run(this, L.T("Creating archive"), job =>
        {
            if (update) ArchiveEditor.Rewrite(new ArchiveReader(output, password), job, inputs);
            else ArchiveWriter.Create(output, inputs, job);
            return true;
        });
    }

    void Mail(string[] inputs, bool quick)
    {
        string folder = Path.Combine(Path.GetTempPath(), "FreeRAR-mail-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            if (!quick) { Add(inputs, mailFolder: folder); return; }
            string output = Path.Combine(folder, Path.GetFileName(SelectionStem(inputs)) + ".rar");
            Dialog.Run(this, L.T("Creating archive"), job => ArchiveWriter.Create(output, inputs, job));
            ArchiveMail.Compose(Handle, output);
        }
        finally { Directory.Delete(folder, true); }
    }

    void ShellAction(string[] args)
    {
        var inputs = args.Skip(1).Select(Path.GetFullPath).ToArray();
        string path = inputs[0];
        directory = Path.GetDirectoryName(path) ?? directory;
        switch (args[0])
        {
            case "--open": Go(path); return;
            case "--add": LoadDisk(directory, path); Add(inputs); return;
            case "--rar":
            case "--zip":
            case "--7z": QuickAdd(inputs, "." + args[0].Substring(2)); break;
            case "--mail":
            case "--mail-rar": Mail(inputs, args[0] == "--mail-rar"); break;
            case "--extract": Extract(shellPaths: inputs); break;
            case "--here":
            case "--separate":
            case "--folder":
                var folders = ShellFolders(inputs, args[0]);
                for (int i = 0; i < inputs.Length; i++)
                {
                    string current = inputs[i], output = folders[i];
                    WithPassword(() => Dialog.Run(this, L.T("Extracting files"), job =>
                        new ArchiveReader(current, password).Extract(output, job, conflict: Conflict.Ask, ask: AskReplace)));
                }
                break;
            case "--test": TestPaths(inputs); break;
            default: throw new ArgumentException(L.T("Unknown FreeRAR command."));
        }
        Close();
    }

    internal static string[] ShellFolders(string[] inputs, string verb)
    {
        string common = verb == "--folder" ? ExtractFolder(inputs[0]) : null;
        var used = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return inputs.Select(path =>
        {
            if (verb == "--here") return Path.GetDirectoryName(path);
            if (common != null) return common;
            string target = ExtractFolder(path), result = target;
            for (int i = 2; !used.Add(result) || File.Exists(result); i++) result = $"{target} ({i})";
            return result;
        }).ToArray();
    }

    bool AskReplace(string name) => (bool?)Invoke(new Func<bool?>(() =>
    {
        var result = MessageBox.Show(Form.ActiveForm ?? this, L.T("Replace this file?\r\n") + name,
            L.T("Confirm file replacement"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);
        return result == DialogResult.Cancel ? (bool?)null : result == DialogResult.Yes;
    })) ?? throw new OperationCanceledException();
}
