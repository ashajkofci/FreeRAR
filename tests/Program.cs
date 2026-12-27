extern alias Installer;
using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using FreeRAR;

internal static class Program
{
    static readonly string Root = Path.Combine(Path.GetTempPath(), "FreeRAR-check-" + Guid.NewGuid().ToString("N"));
    static string Data => Path.Combine(Root, "My data");
    static string Sample => Path.Combine(Data, "sample.txt");
    static readonly Job Job = new();
    static int failed, passed;

    static void Check(string name, Action test)
    {
        try { test(); passed++; Console.WriteLine("PASS " + name); }
        catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + " " + e); }
    }

    static void Assert(bool condition, string message = "assertion failed")
    {
        if (!condition) throw new Exception(message);
    }

    static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    static void External(string exe, string args)
    {
        var settings = new ProcessStartInfo(exe, args) {
            UseShellExecute = false, WorkingDirectory = Root, CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        using var proc = Process.Start(settings);
        string log = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit();
        Assert(proc.ExitCode == 0, $"{exe} returned {proc.ExitCode}. {log}");
    }

    static void RoundTrip(string suffix, bool external, bool compress = false)
    {
        bool single = suffix == ".gz";
        string path = Path.Combine(Root, (compress ? "compressed" : "archive") + suffix);
        string destination = path + ".out";
        ArchiveWriter.Create(path, new[] { single ? Sample : Data }, Job, level: suffix == ".rar" && !compress ? 0 : 5);
        var reader = new ArchiveReader(path);
        string key = single ? "sample.txt" : "My data/sample.txt";
        var entries = reader.List(Job);
        Assert(entries.Any(e => e.Key == key), string.Join(", ", entries.Select(e => e.Key)));
        Assert(reader.Preview(key, Job).SequenceEqual(File.ReadAllBytes(Sample)));
        Assert(reader.Extract(destination, Job, new[] { key }) == 1);
        Assert(File.ReadAllBytes(Path.Combine(destination, key)).SequenceEqual(File.ReadAllBytes(Sample)));
        if (!single)
        {
            Assert(!Directory.Exists(Path.Combine(destination, "My data", "empty")));
            Assert(reader.Extract(destination, Job) == 2);
            Assert(Directory.Exists(Path.Combine(destination, "My data", "empty")));
            Assert(File.ReadAllText(Path.Combine(destination, "My data", "élément 長.txt")) == "Hello");
        }
        if (external)
        {
            External(@"C:\Program Files\7-Zip\7z.exe", $"t -y \"{path}\"");
            if (suffix == ".rar") External(@"C:\Program Files\WinRAR\UnRAR.exe", $"t -p- \"{path}\"");
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length != 0 && args[0] == "--perf") return Throughput.Run(args);
        if (args.Length == 1 && args[0] == "--installed-bindings") return InstalledBindings();
        if (args.Length == 2 && args[0] == "--view-binding" && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
            return FileOpeningTests.Receive(args[1]);
        bool external = args.Contains("--interop");
        Directory.CreateDirectory(Path.Combine(Data, "empty"));
        try
        {
            if (args.Contains("--stress"))
            {
                Check("120 native Explorer drag cycles", () => DragTests.Explorer(Path.Combine(Root, "drag-stress"), 120));
                Check("100 paused RAR cancellations", () => ExtractionTests.CancelPaused(Path.Combine(Root, "cancel"), ".rar", 100));
                Check("mixed archive concurrency", () => ExtractionTests.Stress(Path.Combine(Root, "stress")));
                return failed == 0 ? 0 : 1;
            }
            Check("native worker limits", () =>
            {
                Assert(RarEngine.WorkerCount(24, 32UL << 30, null) == 8);
                Assert(RarEngine.WorkerCount(32, 8UL << 30, null, true) == 24);
                Assert(RarEngine.WorkerCount(24, 3UL << 30, null, true) == 3);
                Assert(RarEngine.WorkerCount(8, 512UL << 20, null) == 1);
                Assert(RarEngine.WorkerCount(4, 8UL << 30, "2") == 2);
                Assert(RarEngine.WorkerCount(1, 8UL << 30, "8") == 1);
            });
            Check("stable GitHub updates, cadence and scope", UpdateTests.Releases);
            Check("update cache refresh, expiry, lock and cancellation", () => UpdateTests.Cache(Root));
            Check("signed update integrity, wrong keys and replay", UpdateTests.Signatures);
            Check("update settings survive upgrades", () => UpdateTests.SettingsRoundTrip(Root));
            foreach (var suffix in new[] { ".7z", ".zip" })
                Check("parallel blocks, metadata and cancellation " + suffix, () =>
                {
                    string folder = Path.Combine(Root, "parallel" + suffix);
                    ExtractionTests.ParallelArchive(folder, suffix);
                    if (external) External(@"C:\Program Files\7-Zip\7z.exe", $"t -y \"{Path.Combine(folder, "packed" + suffix)}\"");
                });
            Check("mixed ZIP password retry in all four conflict modes", () => ExtractionTests.PasswordRetry(Path.Combine(Root, "mixed")));
            foreach (var mode in new[] { Conflict.Skip, Conflict.Rename, Conflict.Ask })
            {
                Check("eight concurrent writers " + mode, () => ExtractionTests.Collision(Path.Combine(Root, mode.ToString()), mode));
                Check("eight small-file writers " + mode,
                    () => ExtractionTests.Collision(Path.Combine(Root, "small" + mode), mode, 8192));
            }
            Check("late confirmation rechecks the competing file", () =>
            {
                string file = Path.Combine(Root, "late.bin");
                void Write(string temp)
                {
                    File.WriteAllText(temp, "new data");
                    File.WriteAllText(file, "existing");
                }
                Reject<IOException>(() => Paths.Publish(file, false, Write, () =>
                {
                    File.WriteAllText(file, "another writer");
                    return (file, true);
                }));
                Assert(File.ReadAllText(file) == "another writer");
                File.Delete(file);
                Assert(Paths.Publish(file, false, Write, () => (file, true)));
                Assert(File.ReadAllText(file) == "new data");
            });
            Check("overwrite question preserves changes made while waiting", () =>
            {
                string folder = Directory.CreateDirectory(Path.Combine(Root, "question")).FullName;
                string file = Path.Combine(folder, "payload.bin");
                string archive = Path.Combine(Root, "question.zip");
                File.WriteAllText(file, "original");
                ArchiveWriter.Create(archive, new[] { file }, new Job());
                Reject<IOException>(() => new ArchiveReader(archive).Extract(folder, new Job(), conflict: Conflict.Ask,
                    ask: path => { File.WriteAllText(path, "newer version"); return true; }));
                Assert(File.ReadAllText(file) == "newer version");
            });
            Check("NTFS overwrite question preserves same-size edits with restored times", () =>
            {
                string folder = Directory.CreateDirectory(Path.Combine(Root, "same-size")).FullName;
                string file = Path.Combine(folder, "payload.bin");
                string archive = Path.Combine(Root, "same-size.zip");
                File.WriteAllText(file, "original");
                ArchiveWriter.Create(archive, new[] { file }, new Job());
                var stamp = File.GetLastWriteTimeUtc(file);
                Reject<IOException>(() => new ArchiveReader(archive).Extract(folder, new Job(), conflict: Conflict.Ask,
                    ask: path =>
                    {
                        Thread.Sleep(25);
                        File.WriteAllText(path, "revision");
                        File.SetLastWriteTimeUtc(path, stamp);
                        return true;
                    }));
                Assert(File.ReadAllText(file) == "revision" && Directory.GetFiles(folder).Length == 1);
            });
            foreach (var suffix in new[] { ".zip", ".rar" })
                Check("cancel paused write " + suffix, () => ExtractionTests.CancelPaused(Path.Combine(Root, "paused" + suffix), suffix));
            File.WriteAllText(Sample, new string('a', 150000));
            File.WriteAllText(Path.Combine(Data, "élément 長.txt"), "Hello");
            File.WriteAllBytes(Path.Combine(Data, "zero.bin"), Array.Empty<byte>());
            Check("Windows forms and menus", () =>
            {
                System.Windows.Forms.Application.EnableVisualStyles();
                using var form = new MainForm(Array.Empty<string>());
                using var add = new AddDialog(Path.Combine(Root, "archive.7z"), new[] { Data }, false);
                using var extract = new ExtractDialog(Data);
                using var settings = new Preferences(new Settings());
                Assert(form.MainMenuStrip.Items.Count == 6 && add.Level == 5 && extract.Conflict == Conflict.Ask);
                var tools = (System.Windows.Forms.ToolStripMenuItem)form.MainMenuStrip.Items[2];
                Assert(tools.DropDownItems.Count == 9 && tools.DropDownItems[0].Text == "Wizard…" &&
                    tools.DropDownItems[8].Text == "Benchmark");
                Assert(add.Destination.EndsWith(".7z") && extract.Destination == Data && add.Merge);
            });
            Check("manual contents, cross-links and multilingual search", ManualTests.Content);
            Check("manual window, live search and navigation", ManualTests.Reader);
            Check("context help in dialogs", () => ManualTests.Context(Path.Combine(Root, "manual")));
            Check("context menu selection, read-only archives and languages", () =>
                ContextMenuTests.Selection(Path.Combine(Root, "menu")));
            Check("text, code, document and program routing", FileOpeningTests.Routing);
            Check("associated documents, temporary copies and cancellation", () =>
                FileOpeningTests.Documents(Path.Combine(Root, "documents")));
            Check("clipboard selection, paste location and guarded cleanup", () =>
                FileOpeningTests.ClipboardFiles(Path.Combine(Root, "clipboard")));
            Check("drag and drop targets, effects and rejected actions", () => DragTests.Routes(Root));
            Check("drag into file list, toolbar and address bar", () => DragTests.WindowTargets(Path.Combine(Root, "drop-ui")));
            Check("drag out a GZ stream", () => DragTests.SingleStream(Path.Combine(Root, "drop-gz")));
            Check("drag extraction progress, tray, prompt and late cancellation", () =>
                DragTests.Progress(Path.Combine(Root, "drop-progress")));
            foreach (string ext in new[] { ".rar", ".zip", ".7z", ".tar", ".tar.gz" })
                Check("drag out selected entries " + ext, () => DragTests.Transfer(Path.Combine(Root, "drag" + ext), ext));
            Check("cancelled and changed archive drags", () => DragTests.Cancel(Path.Combine(Root, "drag-cancel")));
            foreach (var ext in new[] { ".rar", ".zip" })
                Check("password and cancelled drag " + ext, () => DragTests.Protected(Path.Combine(Root, "drag-pass" + ext), ext));
            Check("drag between archives into a subfolder", () => DragTests.AddToFolder(Path.Combine(Root, "drag-between")));
            Check("drag cleanup retry and recipient files", () => DragTests.Cleanup(Path.Combine(Root, "drag-cleanup")));
            Check("twelve native Explorer drops and drag leaves", () => DragTests.Explorer(Path.Combine(Root, "drag-shell")));
            Check("selection boundaries, descendants and overlapping entries", () =>
                ExtractionTests.Selections(Path.Combine(Root, "selections")));
            Check("overall progress, filters, skips and time estimates", () => ExtractionTests.Totals(Path.Combine(Root, "totals")));
            Check("overall progress on streaming and indexed formats", () => ExtractionTests.ProgressFormats(Path.Combine(Root, "meters")));
            Check("background, restore, pause, prompt and shell cancel", () => ExtractionTests.Progress(Root));
            Check("Windows display language, aliases and fallback", () =>
            {
                string Resolve(string name) => L.Resolve(L.Auto, System.Globalization.CultureInfo.GetCultureInfo(name));
                Assert(Resolve("fr-CH") == "fr" && Resolve("pt-BR") == "pt" && Resolve("ar-EG") == "ar");
                Assert(Resolve("zh-CN") == "zh-Hans" && Resolve("zh-HK") == "zh-Hant" && Resolve("zh-TW") == "zh-Hant");
                Assert(Resolve("fi-FI") == "en" && L.Resolve("de", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) == "de");
                Assert(L.Languages.Select(x => x.Code.Split('-')[0]).Distinct().Count() >= 21);
            });
            Check("localized menus, dialogs, toolbar and language persistence", () =>
            {
                using var main = new MainForm(Array.Empty<string>());
                try
                {
                    foreach (var lang in L.Languages)
                    {
                        L.Use(lang.Code);
                        main.RefreshLanguage();
                        using var progress = new ExtractionProgress(main, false);
                        var labels = progress.Controls.OfType<System.Windows.Forms.Panel>().Single().Controls
                            .OfType<System.Windows.Forms.Label>().Where(l => l.Text.Length > 1);
                        foreach (var label in labels)
                            Assert(System.Windows.Forms.TextRenderer.MeasureText(label.Text, label.Font).Width <= label.Width,
                                lang.Code + " clipped extraction label " + label.Text);
                        var prefs = new Settings { Language = lang.Code, BackgroundExtraction = true };
                        using var settings = new Preferences(prefs);
                        var auto = settings.Controls.OfType<System.Windows.Forms.GroupBox>().Single().Controls
                            .OfType<System.Windows.Forms.CheckBox>().Single(b => b.Text == L.T("Check for updates automatically"));
                        Assert(auto.Checked && System.Windows.Forms.TextRenderer.MeasureText(auto.Text, auto.Font).Width < auto.Width - 17, lang.Code);
                        Assert(string.Format(L.T("Update to {0} and restart"), "1.2.3").Contains("1.2.3"), lang.Code);
                        var combo = (System.Windows.Forms.ComboBox)settings.Controls.Find("Language", true).Single();
                        Assert(!combo.Parent.Controls.OfType<System.Windows.Forms.Label>()
                            .Any(label => label.Bounds.IntersectsWith(combo.Bounds)), "Language label overlaps the selector");
                        Assert(L.Selection(combo) == lang.Code && combo.Items.Count == L.Languages.Length + 1, lang.Code);
                        string file = Path.Combine(Root, "lang.xml");
                        prefs.Export(file);
                        Assert(Settings.Read(file).Language == lang.Code && Settings.Read(file).BackgroundExtraction);
                        Assert(main.MainMenuStrip.Items[0].Text == L.T("&File") && main.MainMenuStrip.Items.Count == 6);
                        var bar = main.Controls.OfType<System.Windows.Forms.ToolStrip>().Single(b => b.GetType() == typeof(System.Windows.Forms.ToolStrip));
                        Assert(bar.Items[0].Text == L.T("Add") && bar.Items[1].Text == L.T("Extract To"));
                        Assert(lang.Code == "en" || L.T("Language") != "Language", lang.Code);
                        using var add = new AddDialog(Path.Combine(Root, "example.rar"), new[] { Data }, false);
                        using var extract = new ExtractDialog(Data, startInBackground: true);
                        Assert(extract.BackgroundExtraction);
                        Assert(add.Level == 5 && add.Destination.EndsWith(".rar") && extract.Conflict == Conflict.Ask);
                        Assert(add.RightToLeftLayout == (lang.Code == "ar"));
                        var buttons = add.Controls.OfType<System.Windows.Forms.TabControl>().Single().TabPages
                            .Cast<System.Windows.Forms.TabPage>().SelectMany(tab => tab.Controls.OfType<System.Windows.Forms.Button>());
                        foreach (string title in new[] { L.T("Save as…"), L.T("Browse…") })
                        {
                            var button = buttons.Single(b => b.Text == title);
                            int needed = System.Windows.Forms.TextRenderer.MeasureText(title, button.Font).Width;
                            Assert(button.Width >= needed, lang.Code + " clipped button " + title);
                        }
                    }
                    L.Use("fr");
                    Assert(L.T("Settings…") == "Paramètres…" && L.T("Extract To") == "Extraire vers");
                }
                finally { L.Use("en"); }
            });
            Check("installer locale changes preserve file type and shell choices", () =>
            {
                using var page = new Installer::FreeRAR.InstallPage();
                Assert(page.Choices().Contains("Types=.rar,.zip,.7z,.tar,.gz,.tgz\r\nShell=1\r\nShortcut=0\r\nDefaults=1"));
                var panel = page.Controls.OfType<System.Windows.Forms.Panel>().Single();
                var zip = panel.Controls.OfType<System.Windows.Forms.CheckBox>().Single(c => c.Text == ".zip");
                zip.Checked = false;
                foreach (var lang in L.Languages)
                {
                    page.Localize(lang.Code);
                    Assert(page.Choices().Contains("Locale=" + lang.Code + "\r\n") && !zip.Checked);
                    Assert(page.Text.Contains("FreeRAR"), lang.Code);
                }
                page.Localize("auto");
                Assert(page.Choices().Contains("Locale=auto\r\n"));
                foreach (var type in panel.Controls.OfType<System.Windows.Forms.CheckBox>().Where(t => t.Text.StartsWith(".")))
                    type.Checked = false;
                Assert(page.Choices().Contains("Types=\r\n") && page.Choices().Contains("Defaults=0\r\n"));
            });
            Check("all-users setup requires explicit selection and Windows elevation", () =>
            {
                using var page = new Installer::FreeRAR.InstallPage();
                var toggle = (System.Windows.Forms.CheckBox)page.Controls.Find("AllUsers", true).Single();
                Assert(!page.AllUsers && page.Choices().Contains("AllUsers=0"));
                string installer = Path.Combine(Data, "FreeRAR setup.exe");
                Reject<InvalidOperationException>(() => page.ElevationRequest(installer));
                Assert(page.Approve(installer, _ => throw new Exception("Unexpected elevation")));
                toggle.Checked = true;
                var panel = page.Controls.OfType<System.Windows.Forms.Panel>().Single();
                panel.Controls.OfType<System.Windows.Forms.CheckBox>().Single(c => c.Text == ".zip").Checked = false;
                foreach (var lang in L.Languages)
                {
                    page.Localize(lang.Code);
                    var request = page.ElevationRequest(installer);
                    Assert(request.UseShellExecute && request.Verb == "runas" && request.FileName == installer);
                    Assert(request.Arguments.StartsWith("/ALLUSERS=") && page.Choices().Contains("AllUsers=1"));
                    var options = InstallOptions.Decode(int.Parse(request.Arguments.Substring("/ALLUSERS=".Length)));
                    Assert(options.Language == lang.Code && options.Shell && options.Types.Length == 5 && options.Bind);
                    Assert(!options.Types.Contains(".zip") && !string.IsNullOrWhiteSpace(toggle.Text));
                }
                var before = page.Choices();
                Assert(!page.Approve(installer, _ => throw new System.ComponentModel.Win32Exception(1223)));
                Assert(before == page.Choices() && page.AllUsers);
                Reject<IOException>(() => page.Approve(installer, _ => 1));
                Assert(page.Approve(installer, _ => 0));
                toggle.Checked = false;
                Assert(!page.AllUsers && !page.Choices().Contains(".zip"));
                Reject<ArgumentOutOfRangeException>(() => InstallOptions.Decode(-1));
                Reject<ArgumentOutOfRangeException>(() => InstallOptions.Decode(23 << 8));
                Assert(!InstallOptions.Decode(197).Bind);
                Assert(InstallOptions.Decode(197 | InstallOptions.Bind).Bind);
            });
            Check("machine and user registrations can be removed independently", () =>
            {
                string path = @"Software\FreeRAR-Scope-Test-" + Guid.NewGuid().ToString("N");
                try
                {
                    using var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path);
                    using var machine = root.CreateSubKey("Machine");
                    using var user = root.CreateSubKey("User");
                    const string caps = @"Software\FreeRAR\Capabilities\FileAssociations";
                    const string menu = @"Software\Classes\*\shellex\ContextMenuHandlers\FreeRAR";
                    Integration.Configure(user, Path.Combine(Data, "FreeRAR.exe"), new[] { ".zip" }, false);
                    Integration.RegisterMachine(machine, 197); // RAR, 7Z, Explorer, desktop
                    using var shared = machine.OpenSubKey(caps);
                    Assert(shared.GetValueNames().Length == 2 && shared.GetValue(".rar") != null &&
                        shared.GetValue(".7z") != null && shared.GetValue(".zip") == null);
                    using var explorer = machine.OpenSubKey(menu);
                    Assert(explorer != null && user.OpenSubKey(menu) == null);
                    Integration.Configure(machine, "", Array.Empty<string>(), false);
                    using var personal = user.OpenSubKey(caps);
                    Assert(machine.OpenSubKey(caps) == null && personal.GetValue(".zip") != null);
                }
                finally
                {
                    Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(path, false);
                    L.Use("en");
                }
            });
            Check("embedded translation catalog integrity", () =>
            {
                var assembly = typeof(MainForm).Assembly;
                var keys = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".tsv")))
                {
                    using var reader = new StreamReader(assembly.GetManifestResourceStream(resource));
                    var locales = reader.ReadLine().Split('\t');
                    Assert(locales.Length == L.Languages.Length && locales[0] == "en");
                    Assert(L.Languages.All(lang => locales.Contains(lang.Code)));
                    while (reader.ReadLine() is string line)
                    {
                        var row = line.Split('\t');
                        Assert(row.Length == locales.Length && keys.Add(row[0]), row[0]);
                        Assert(row.All(s => !string.IsNullOrWhiteSpace(s) && !s.Contains("&apos;") &&
                            !s.Contains("@info") && !s.Contains("�")), row[0]);
                    }
                }
                Assert(keys.Count >= 380);
            });
            foreach (string suffix in Formats.Extensions)
                Check("round trip " + suffix, () => RoundTrip(suffix, external));
            Check("compressed RAR", () =>
            {
                RoundTrip(".rar", external, true);
                Assert(new FileInfo(Path.Combine(Root, "compressed.rar")).Length < 75000);
            });
            foreach (string suffix in new[] { ".rar", ".zip" })
                Check("encrypted " + suffix, () =>
                {
                    string path = Path.Combine(Root, "secret" + suffix);
                    var opts = new RarOptions { Password = "test-archive", HideNames = suffix == ".rar",
                        Solid = true, QuickOpen = true, Comment = "Archive note" };
                    ArchiveWriter.Create(path, new[] { Data }, Job, rar: opts);
                    var reader = new ArchiveReader(path, opts.Password);
                    Assert(reader.Test(Job) == 5);
                    Assert(new ArchiveReader(path).Extract(path + ".prompt", Job, requestPassword: () => opts.Password) == 3);
                    Assert(reader.Extract(path + ".out", Job) == 3);
                    Assert(File.ReadAllText(Path.Combine(path + ".out", "My data", "sample.txt")) == File.ReadAllText(Sample));
                    Reject<Exception>(() => new ArchiveReader(path, "incorrect").Test(Job));
                    Reject<IOException>(() => ArchiveEditor.Rewrite(reader, Job, remove: new[] { "My data/sample.txt" }));
                    if (suffix == ".rar") Assert(reader.Info(Job).Hidden && reader.Info(Job).Comment == opts.Comment);
                    if (external) External(@"C:\Program Files\7-Zip\7z.exe", $"t -ptest-archive \"{path}\"");
                });
            Check("split RAR", () =>
            {
                string path = Path.Combine(Root, "set.rar");
                var opts = new RarOptions { VolumeBytes = 65536 };
                var first = ArchiveWriter.Create(path, new[] { Data }, Job, level: 0, rar: opts);
                var reader = new ArchiveReader(first);
                Assert(reader.Info(Job).Volumes > 1);
                Assert(reader.Extract(path + ".out", Job) == 3);
                Assert(File.ReadAllText(Path.Combine(path + ".out", "My data", "sample.txt")) == File.ReadAllText(Sample));
                Reject<IOException>(() => ArchiveWriter.Create(path, new[] { Data }, Job, level: 0, rar: opts));
                if (external) External(@"C:\Program Files\7-Zip\7z.exe", $"t \"{first}\"");
            });
            Check("repair RAR using recovery data", () =>
            {
                string path = Path.Combine(Root, "protected.rar");
                var opts = new RarOptions { Recovery = 10, StrongHash = true, Comment = "Hello" };
                ArchiveWriter.Create(path, new[] { Sample }, Job, level: 0, rar: opts);
                Assert(new ArchiveReader(path).Info(Job).Protected);
                var bytes = File.ReadAllBytes(path);
                bytes[8200] ^= 1;
                File.WriteAllBytes(path, bytes);
                Reject<Exception>(() => new ArchiveReader(path).Test(Job));
                string dest = Path.Combine(Root, "fixed.rar");
                RarEngine.Repair(path, dest, null, Job);
                Assert(new ArchiveReader(dest).Preview("sample.txt", Job).SequenceEqual(File.ReadAllBytes(Sample)));
                Assert(bytes.SequenceEqual(File.ReadAllBytes(path)));
            });
            Check("plain GZ and GZ with non-ASCII file name", () =>
            {
                string output = Path.Combine(Root, "unicode.gz");
                string source = Path.Combine(Data, "élément 長.txt");
                ArchiveWriter.Create(output, new[] { source }, Job);
                Assert(new ArchiveReader(output).List(Job).Single().Name == Path.GetFileName(source));
                string gzip = Path.Combine(Root, "no-header.txt.gz");
                using (var stream = new GZipStream(File.Create(gzip), CompressionMode.Compress))
                    stream.WriteByte(45);
                Assert(new ArchiveReader(gzip).List(Job).Single().Name == "no-header.txt");
                Assert(new ArchiveReader(gzip).Test(Job) == 1);
            });
            Check("corrupt compressed TAR trailer", () =>
            {
                string bad = Path.Combine(Root, "bad.tgz");
                var bytes = File.ReadAllBytes(Path.Combine(Root, "archive.tar.gz"));
                bytes[bytes.Length - 8] ^= 1;
                File.WriteAllBytes(bad, bytes);
                Reject<Exception>(() => new ArchiveReader(bad).Test(Job));
            });
            Check("truncated TAR.GZ", () =>
            {
                string truncated = Path.Combine(Root, "cut.tar.gz");
                var bytes = File.ReadAllBytes(Path.Combine(Root, "archive.tar.gz"));
                File.WriteAllBytes(truncated, bytes.Take(bytes.Length - 8).ToArray());
                Reject<Exception>(() => new ArchiveReader(truncated).Test(Job));
            });
            Check("nested selection", () =>
            {
                var members = new[] {
                    new Member { Key = "abc/nested/name", Size = 75 }, new Member { Key = "abc/visible", Size = 4 },
                    new Member { Key = "abc2/file", Size = 100 }, new Member { Key = "abc/nested", Folder = true }
                };
                var children = MainForm.Children(members, "abc");
                Assert(children.Count == 2 && children.Single(m => m.Folder).Key == "abc/nested");
                Assert(children.Sum(m => m.Size) == 79 && members[3].Size == 0);
            });
            if (external)
            {
                Check("independent XZ, BZIP2, TAR.XZ and JAR", () =>
                {
                    foreach (string ext in new[] { "xz", "bz2" })
                    {
                        string format = ext == "bz2" ? "bzip2" : "xz";
                        External(@"C:\Program Files\7-Zip\7z.exe", $"a -t{format} sample.txt.{ext} \"My data/sample.txt\"");
                        var reader = new ArchiveReader(Path.Combine(Root, "sample.txt." + ext));
                        Assert(reader.List(Job).Single().Size == 150000 && reader.Test(Job) == 1);
                        string dest = Path.Combine(Root, ext);
                        reader.Extract(dest, Job);
                        Assert(File.ReadAllBytes(Path.Combine(dest, "sample.txt")).SequenceEqual(File.ReadAllBytes(Sample)));
                    }
                    External(@"C:\Program Files\7-Zip\7z.exe", "a -txz foreign.tar.xz archive.tar");
                    Assert(new ArchiveReader(Path.Combine(Root, "foreign.tar.xz")).Test(Job) == 5);
                    string jar = Path.Combine(Root, "example.jar");
                    File.Copy(Path.Combine(Root, "archive.zip"), jar);
                    Assert(new ArchiveReader(jar).Test(Job) == 5);
                });
                Check("independent solid 7Z and password", () =>
                {
                    External(@"C:\Program Files\7-Zip\7z.exe", "a -t7z -ms=on -psample -mhe=on locked.7z \"My data\"");
                    string path = Path.Combine(Root, "locked.7z");
                    var reader = new ArchiveReader(path, "sample");
                    Assert(reader.List(Job).Count == 5 && reader.Test(Job) == 5);
                    Assert(new ArchiveReader(path).Extract(path + ".prompt", Job, requestPassword: () => "sample") == 3);
                    Assert(reader.Extract(Path.Combine(Root, "one"), Job, new[] { "My data/sample.txt" }) == 1);
                    Reject<Exception>(() => new ArchiveReader(path, "incorrect").Test(Job));
                    Reject<IOException>(() => ArchiveEditor.Rewrite(reader, Job, remove: new[] { "My data/sample.txt" }));
                });
                Check("independent TAR.GZ", () =>
                {
                    External(Path.Combine(Environment.SystemDirectory, "tar.exe"), "czf foreign.tgz \"My data/sample.txt\"");
                    Assert(new ArchiveReader(Path.Combine(Root, "foreign.tgz")).Test(Job) == 1);
                });
            }
            Check("edit and convert", () =>
            {
                string file = Path.Combine(Root, "edit.7z");
                File.Copy(Path.Combine(Root, "archive.7z"), file);
                var reader = new ArchiveReader(file);
                ArchiveEditor.Rewrite(reader, Job, new[] { Sample }, "My data/empty",
                    new[] { "My data/zero.bin" }, "My data/sample.txt", "renamed.txt");
                var keys = reader.List(Job).Select(e => e.Key).ToArray();
                Assert(keys.Contains("My data/renamed.txt") && keys.Contains("My data/empty/sample.txt"));
                Assert(!keys.Contains("My data/zero.bin"));
                string dest = Path.Combine(Root, "convert.rar");
                ArchiveEditor.Rewrite(reader, Job, copyTo: dest);
                Assert(new ArchiveReader(dest).Test(Job) == keys.Length);
                var bytes = File.ReadAllBytes(file);
                Reject<IOException>(() => ArchiveEditor.Rewrite(reader, Job, remove: new[] { "My data" }));
                Assert(bytes.SequenceEqual(File.ReadAllBytes(file)));
            });
            Check("extraction conflict modes", () =>
            {
                var reader = new ArchiveReader(Path.Combine(Root, "archive.7z"));
                string[] key = { "My data/sample.txt" };
                string dest = Path.Combine(Root, "conflict");
                Directory.CreateDirectory(dest);
                string file = Path.Combine(dest, "sample.txt");
                File.WriteAllText(file, "old");
                Assert(reader.Extract(dest, Job, key, Conflict.Skip, flatten: true) == 0);
                Assert(reader.Extract(dest, Job, key, Conflict.Ask, _ => false, flatten: true) == 0);
                Assert(reader.Extract(dest, Job, key, Conflict.Rename, flatten: true) == 1);
                Assert(File.Exists(Path.Combine(dest, "sample (1).txt")) && File.ReadAllText(file) == "old");
                Assert(reader.Extract(dest, Job, key, Conflict.Replace, prefix: "My data") == 1);
                Assert(File.ReadAllText(file) == File.ReadAllText(Sample));
            });
            Check("corruption and recovery", () =>
            {
                string file = Path.Combine(Root, "broken.rar");
                var bytes = File.ReadAllBytes(Path.Combine(Root, "archive.rar"));
                bytes[5000] ^= 1;
                File.WriteAllBytes(file, bytes);
                var reader = new ArchiveReader(file);
                Reject<Exception>(() => reader.Test(Job));
                string dest = Path.Combine(Root, "recover.zip");
                var log = new System.Collections.Generic.List<string>();
                ArchiveEditor.Rewrite(reader, Job, copyTo: dest, recoveryLog: log);
                Assert(log.SequenceEqual(new[] { "My data/sample.txt" }));
                Assert(new ArchiveReader(dest).Test(Job) == 4);
                Assert(bytes.SequenceEqual(File.ReadAllBytes(file)));
            });
            Check("concurrent edit retains the newer archive", () =>
            {
                string file = Path.Combine(Root, "changed.zip");
                File.Copy(Path.Combine(Root, "archive.zip"), file);
                var job = new Job(default, message =>
                {
                    if (message == "Testing archive…") File.WriteAllText(file, "other update");
                });
                Reject<IOException>(() => ArchiveEditor.Rewrite(new ArchiveReader(file), job, new[] { Sample }));
                Assert(File.ReadAllText(file) == "other update");
            });
            Check("archive edit preserves an equal-length replacement with restored timestamp", () =>
            {
                string file = Path.Combine(Root, "edited.zip");
                File.Copy(Path.Combine(Root, "archive.zip"), file);
                var stamp = File.GetLastWriteTimeUtc(file);
                var replacement = File.ReadAllBytes(file);
                replacement[0] ^= 1;
                string add = Path.Combine(Root, "added.txt");
                File.WriteAllText(add, "new");
                bool changed = false;
                var job = new Job(default, key =>
                {
                    if (key != "added.txt" || changed) return;
                    changed = true;
                    Thread.Sleep(25);
                    File.WriteAllBytes(file, replacement);
                    File.SetLastWriteTimeUtc(file, stamp);
                });
                Reject<IOException>(() => ArchiveEditor.Rewrite(new ArchiveReader(file), job, new[] { add }));
                Assert(changed && File.ReadAllBytes(file).SequenceEqual(replacement));
            });
            Check("reject self-add and duplicate import names", () =>
            {
                string file = Path.Combine(Root, "archive.zip");
                var reader = new ArchiveReader(file);
                var original = File.ReadAllBytes(file);
                Reject<IOException>(() => ArchiveEditor.Rewrite(reader, Job, new[] { Root }));
                Reject<IOException>(() => ArchiveEditor.Rewrite(reader, Job, new[] { Sample, Sample }));
                Assert(File.ReadAllBytes(file).SequenceEqual(original));
            });
            Check("failed extraction preserves an existing file", () =>
            {
                string dest = Path.Combine(Root, "protect");
                Directory.CreateDirectory(dest);
                string existing = Path.Combine(dest, "sample.txt");
                File.WriteAllText(existing, "keep this");
                string path = Path.Combine(Root, "damaged.rar");
                byte[] bytes = File.ReadAllBytes(Path.Combine(Root, "archive.rar"));
                bytes[5000] ^= 1;
                File.WriteAllBytes(path, bytes);
                Reject<Exception>(() => new ArchiveReader(path).Extract(dest, Job,
                    new[] { "My data/sample.txt" }, Conflict.Replace, flatten: true));
                Assert(File.ReadAllText(existing) == "keep this" && Directory.GetFiles(dest).Length == 1);
            });
            Check("propagate download zone on NTFS", () =>
            {
                string file = Path.Combine(Root, "download.zip");
                File.Copy(Path.Combine(Root, "archive.zip"), file);
                var zone = System.Text.Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
                Origin.Apply(file, zone);
                string dest = Path.Combine(Root, "marked");
                new ArchiveReader(file).Extract(dest, Job);
                Assert(Origin.Read(Path.Combine(dest, "My data", "sample.txt")).SequenceEqual(zone));
            });
            Check("relative paths and batch name collisions", () =>
            {
                Assert(Paths.Resolve(Data, "sample.txt") == Sample);
                Assert(Paths.Resolve(Data, Root) == Root);
                var targets = Paths.BatchFolders(Root, new[] { "Docs.7z", "docs.tar.gz", "Photos.rar" });
                Assert(targets.Select(Path.GetFileName).SequenceEqual(new[] { "Docs", "docs (2)", "Photos" }));
            });
            Check("batch extraction avoids files and matches Explorer folder names", () =>
            {
                string parent = Directory.CreateDirectory(Path.Combine(Root, "batch")).FullName;
                string source = Path.Combine(parent, "readme.txt");
                File.WriteAllText(source, "keep");
                File.WriteAllText(source + "~1", "keep");
                File.WriteAllText(source + "~2 (2)", "keep");
                var inputs = new[] { source + ".zip", source + ".part01.rar" };
                ArchiveWriter.Create(inputs[0], new[] { source }, new Job());
                var folders = Paths.BatchFolders(parent, inputs);
                Assert(folders.SequenceEqual(new[] { source + "~2", source + "~2 (3)" }));
                Assert(MainForm.ShellFolders(inputs, "--separate").SequenceEqual(folders));
                Assert(new ArchiveReader(inputs[0]).Extract(folders[0], new Job()) == 1);
                Assert(File.ReadAllText(Path.Combine(folders[0], "readme.txt")) == "keep");
                Assert(File.ReadAllText(source) == "keep" && File.ReadAllText(source + "~1") == "keep");
            });
            Check("bind selected file types and restore previous owners safely", () =>
            {
                string sandbox = @"Software\FreeRAR-Binding-Test-" + Guid.NewGuid().ToString("N");
                const string classes = @"Software\Classes\";
                try
                {
                    using var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(sandbox);
                    using var zip = root.CreateSubKey(classes + ".zip");
                    using var rar = root.CreateSubKey(classes + ".rar");
                    using var tar = root.CreateSubKey(classes + ".tar");
                    zip.SetValue("", "Existing.Program");
                    tar.SetValue("", "System.Tar");
                    string exe = Path.Combine(Data, "FreeRAR.exe");
                    void Bind(params string[] ext) => Integration.Configure(root, exe, ext, false, true);
                    Bind(".rar", ".zip");
                    Bind(".rar", ".zip");
                    Assert((string)zip.GetValue("") == "FreeRAR.zip" && (string)rar.GetValue("") == "FreeRAR.rar");
                    Assert((string)tar.GetValue("") == "System.Tar");
                    using var program = root.OpenSubKey(classes + @"Applications\FreeRAR.exe\SupportedTypes");
                    Assert(program.GetValueNames().Length == 2);
                    Bind(".rar");
                    Assert((string)zip.GetValue("") == "Existing.Program");
                    Integration.Configure(root, exe, new[] { ".rar" }, false, false);
                    Assert(rar.GetValue("") == null);
                    Bind(".rar", ".zip");
                    zip.SetValue("", "Another.Program");
                    Bind();
                    Assert((string)zip.GetValue("") == "Another.Program" && rar.GetValue("") == null);
                    Assert(root.OpenSubKey(classes + @"Applications\FreeRAR.exe") == null);
                    var pending = FileAssociations.Pending(new[] { ".rar", ".zip", ".gz" }, exe,
                        ext => ext == ".rar" ? exe.ToUpperInvariant() : ext == ".zip" ? "Other.exe" : "");
                    Assert(pending.SequenceEqual(new[] { ".zip", ".gz" }));
                }
                finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(sandbox, false); }
            });
            Check("large Explorer selection preserves order and clears child variables", () =>
            {
                const string first = "FreeRAR.Selection.0", second = "FreeRAR.Selection.1";
                var paths = new[] { Sample, Path.Combine(Data, "é & 漢.txt"), Data };
                Environment.SetEnvironmentVariable(first, paths[0] + "\n" + paths[1]);
                Environment.SetEnvironmentVariable(second, paths[2]);
                Assert(MainForm.ShellSelection("2").SequenceEqual(paths));
                Assert(Environment.GetEnvironmentVariable(first) == null && Environment.GetEnvironmentVariable(second) == null);
                Reject<InvalidDataException>(() => MainForm.ShellSelection("1"));
                Reject<InvalidDataException>(() => MainForm.ShellSelection("0"));
                Environment.SetEnvironmentVariable(first, "relative.txt");
                Reject<InvalidDataException>(() => MainForm.ShellSelection("1"));
            });
            Check("Explorer selection naming and multi-archive destinations", () =>
            {
                var folder = Directory.CreateDirectory(Path.Combine(Root, "Books.2026")).FullName;
                Assert(MainForm.SelectionStem(new[] { folder }) == folder);
                var parts = new[] { Path.Combine(folder, "Report.part01.rar"), Path.Combine(folder, "Report.tar.gz") };
                Assert(MainForm.SelectionStem(parts) == Path.Combine(folder, "Books.2026"));
                string target = Path.Combine(folder, "Report");
                Assert(MainForm.ShellFolders(parts, "--here").SequenceEqual(new[] { folder, folder }));
                Assert(MainForm.ShellFolders(parts, "--folder").SequenceEqual(new[] { target, target }));
                Assert(MainForm.ShellFolders(parts, "--separate").SequenceEqual(new[] { target, target + " (2)" }));
                File.WriteAllText(target, "original");
                Assert(Paths.ExtractFolder(parts[0]) == target + "~1" && File.ReadAllText(target) == "original");
                Assert(Paths.ExtractFolder(Path.Combine(folder, ".zip")) == Path.Combine(folder, "Archive"));
                Assert(Paths.ExtractFolder(Path.Combine(folder, "Notes..zip")) == Path.Combine(folder, "Notes"));
            });
            Check("translated Explorer verbs preserve filename placeholders", () =>
            {
                try
                {
                    foreach (var lang in L.Languages)
                    {
                        L.Use(lang.Code);
                        foreach (var template in new[] { "Add to \"{0}\"", "Extract to \"{0}\\\"", "Compress to \"{0}\" and email" })
                        {
                            var result = string.Format(L.T(template), "My & Work");
                            Assert(result.Contains("My & Work"), lang.Code);
                        }
                    }
                    L.Use("fr");
                    Assert(L.T("Extract to \"{0}\\\"") == "Extraire vers \"{0}\\\"");
                    Assert(L.T("Open selected file types with FreeRAR").StartsWith("Ouvrir"));
                }
                finally { L.Use("en"); }
            });
            Check("isolated Explorer registration and uninstall", () =>
            {
                const string classes = @"Software\Classes\";
                string sandbox = @"Software\FreeRAR-Test-" + Guid.NewGuid().ToString("N");
                try
                {
                    using var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(sandbox);
                    string exe = Path.Combine(Data, "FreeRAR.exe");
                    using var zip = root.CreateSubKey(classes + ".zip");
                    zip.SetValue("", "Existing.Handler");
                    using var legacy = root.CreateSubKey(classes + @"*\shell\FreeRAR");
                    legacy.SetValue("MUIVerb", "FreeRAR");
                    Integration.Configure(root, exe, new[] { ".rar", ".zip" }, true);
                    Assert(root.OpenSubKey(classes + @"*\shell\FreeRAR") == null);
                    using var capabilities = root.OpenSubKey(@"Software\FreeRAR\Capabilities\FileAssociations");
                    Assert(capabilities.GetValueNames().Length == 2 && capabilities.GetValue(".tar") == null);
                    foreach (string kind in new[] { "*", "Directory" })
                    {
                        using var handler = root.OpenSubKey(classes + kind + @"\shellex\ContextMenuHandlers\FreeRAR");
                        Assert((string)handler.GetValue("") == Integration.ShellId);
                    }
                    using var server = root.OpenSubKey(classes + @"CLSID\" + Integration.ShellId + @"\InprocServer32");
                    Assert((string)server.GetValue("") == Path.Combine(Data, "FreeRAR.Shell.dll"));
                    Assert((string)server.GetValue("ThreadingModel") == "Apartment");
                    Integration.Configure(root, exe, Array.Empty<string>(), false);
                    Assert(root.OpenSubKey(classes + "FreeRAR.rar") == null);
                    Assert(root.OpenSubKey(classes + @"*\shell\FreeRAR") == null);
                    Assert(root.OpenSubKey(classes + @"CLSID\" + Integration.ShellId) == null);
                    Assert((string)zip.GetValue("") == "Existing.Handler");
                }
                finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(sandbox, false); }
            });
            Check("RAR comments, protection and lock", () =>
            {
                string path = Path.Combine(Root, "lock.rar");
                ArchiveWriter.Create(path, new[] { Data }, Job, rar: new RarOptions { Comment = "First" });
                var reader = new ArchiveReader(path);
                Assert(reader.Info(Job).Comment == "First");
                ArchiveEditor.Rewrite(reader, Job, rar: new RarOptions { Comment = "Revised" });
                Assert(reader.Info(Job).Comment == "Revised");
                ArchiveActions.Lock(path, Job);
                Assert(reader.Info(Job).Locked && reader.Test(Job) == 5);
                Reject<IOException>(() => ArchiveEditor.Rewrite(reader, Job, remove: new[] { "My data/sample.txt" }));
                if (external) External(@"C:\Program Files\7-Zip\7z.exe", $"t \"{path}\"");
            });
            Check("ZIP comment", () =>
            {
                string path = Path.Combine(Root, "note.zip");
                ArchiveWriter.Create(path, new[] { Sample }, Job, rar: new RarOptions { Comment = "Zip note" });
                Assert(ArchiveActions.Comment(path, Job, null) == "Zip note");
                ArchiveEditor.Rewrite(new ArchiveReader(path), Job, rar: new RarOptions { Comment = "" });
                Assert(string.IsNullOrEmpty(ArchiveActions.Comment(path, Job, null)));
            });
            Check("self-extractor has a valid ZIP payload", () =>
            {
                string sfx = Path.Combine(Root, "bundle.exe");
                ArchiveActions.SelfExtracting(new ArchiveReader(Path.Combine(Root, "archive.rar")), sfx, Job);
                External(sfx, "--verify");
                using var zip = new ZipArchive(File.OpenRead(sfx), ZipArchiveMode.Read);
                using var stream = zip.GetEntry("My data/sample.txt").Open();
                using var text = new StreamReader(stream);
                Assert(text.ReadToEnd() == File.ReadAllText(Sample));
            });
            Check("selection masks and benchmark", () =>
            {
                Assert(MainForm.Matches("docs.txt", "d?cs.T*") && MainForm.Matches("LICENSE", "*.*"));
                Assert(!MainForm.Matches("file.docx", "*.doc"));
                Assert(MainForm.Measure(Job).Contains(".rar"));
            });
            Check("extract include and exclude masks", () =>
            {
                var reader = new ArchiveReader(Path.Combine(Root, "compressed.rar"));
                var dest = Path.Combine(Root, "filtered");
                Assert(reader.Extract(dest, Job, include: "*.txt;*.log", exclude: "s*") == 1);
                Assert(File.ReadAllText(Path.Combine(dest, "My data", "élément 長.txt")) == "Hello");
            });
            Check("profile settings export and import", () =>
            {
                string file = Path.Combine(Root, "settings.xml");
                var settings = new Settings { Format = ".rar", FolderTree = true };
                settings.Profiles.Add(new CompressionProfile { Name = "Backup", Format = ".rar", Method = "Best", Recovery = 6 });
                settings.Export(file);
                var copy = Settings.Read(file);
                Assert(copy.FolderTree && copy.Format == ".rar" && copy.Profiles.Single().Recovery == 6);
                Assert(!File.ReadAllText(file).Contains("Password"));
                settings.Profiles[0].Dictionary = int.MaxValue;
                settings.Export(file);
                Reject<InvalidDataException>(() => Settings.Read(file));
            });
            Check("conflicting RAR part numbers", () =>
            {
                string other = Path.Combine(Root, "names.part001.rar");
                File.WriteAllText(other, "keep");
                Reject<IOException>(() => ArchiveWriter.Create(Path.Combine(Root, "names.rar"), new[] { Data },
                    Job, level: 0, rar: new RarOptions { VolumeBytes = 65536 }));
                Assert(File.ReadAllText(other) == "keep" && !File.Exists(Path.Combine(Root, "names.part01.rar")));
            });
            Check("RAR failure cleans native staging", () =>
            {
                var target = Path.Combine(Root, "cancelled.rar");
                using var stop = new CancellationTokenSource();
                var cancel = new Job(stop.Token, n => { if (n == "Creating RAR archive…") stop.Cancel(); });
                Reject<OperationCanceledException>(() => ArchiveWriter.Create(target, new[] { Data }, cancel));
                Assert(!File.Exists(target) && Directory.GetDirectories(Root, ".FreeRAR-*").Length == 0);
            });
            Check("RAR helper with a UTF-8 console", () =>
            {
                var prior = Console.InputEncoding;
                try
                {
                    Console.InputEncoding = System.Text.Encoding.UTF8;
                    string file = Path.Combine(Root, "résumé-長.rar");
                    ArchiveWriter.Create(file, new[] { Sample }, Job);
                    Assert(new ArchiveReader(file).Test(Job) == 1);
                }
                finally { Console.InputEncoding = prior; }
            });
            Check("nested archive copy", () =>
            {
                var outer = Path.Combine(Root, "outer.7z");
                ArchiveWriter.Create(outer, new[] { Path.Combine(Root, "compressed.rar") }, Job);
                string stage = Path.Combine(Root, "nested");
                var reader = new ArchiveReader(outer);
                Assert(reader.Extract(stage, Job, new[] { "compressed.rar" }, flatten: true) == 1);
                Assert(new ArchiveReader(Path.Combine(stage, "compressed.rar")).Test(Job) == 5);
            });
            Check("self-extractor rejects a damaged payload", () =>
            {
                string file = Path.Combine(Root, "bundle.exe");
                byte[] bytes = File.ReadAllBytes(file);
                bytes[bytes.Length - 1] ^= 1;
                string bad = Path.Combine(Root, "bad-bundle.exe");
                File.WriteAllBytes(bad, bytes);
                using var child = Process.Start(new ProcessStartInfo(bad, "--verify") {
                    WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true
                });
                Assert(child.WaitForExit(15000) && child.ExitCode == 1);
            });
            Check("path validation", () =>
            {
                foreach (string name in new[] { "../file", "/abs", "dir\\..\\escape", "LPT1.txt",
                    "C:/file", "x:stream", "CON", "a/.../file", "dir /file", "\\\\server\\file" })
                    Reject<InvalidDataException>(() => Paths.Target(Root, name));
                Assert(Paths.Member("./docs/test") == "docs/test");
            });
            Check("reject traversal archive", () =>
            {
                string path = Path.Combine(Root, "bad.zip");
                using (var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create))
                    zip.CreateEntry("../outside.txt");
                Reject<InvalidDataException>(() => new ArchiveReader(path).Extract(Path.Combine(Root, "dest"), Job));
                Assert(!File.Exists(Path.Combine(Root, "outside.txt")));
            });
            Check("preserve source and existing archive", () =>
            {
                string path = Path.Combine(Root, "existing.zip");
                File.WriteAllText(path, "original");
                Reject<IOException>(() => ArchiveWriter.Create(path, new[] { path }, Job, replace: true));
                Reject<IOException>(() => ArchiveWriter.Create(Path.Combine(Data, "self.rar"), new[] { Data }, Job));
                Reject<IOException>(() => ArchiveWriter.Create(path + ".gz", new[] { Data }, Job));
                using var stop = new CancellationTokenSource();
                var cancel = new Job(stop.Token, name => { if (name == "My data") stop.Cancel(); });
                Reject<OperationCanceledException>(() => ArchiveWriter.Create(path, new[] { Data }, cancel, replace: true));
                Assert(File.ReadAllText(path) == "original");
            });
        }
        finally { Directory.Delete(Root, true); }
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    // Exercise real HKCU registrations only in the disposable installer job.
    static int InstalledBindings()
    {
        if (Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted" ||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return 2;
        string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "FreeRAR", "FreeRAR.exe");
        if (!File.Exists(exe)) return 2;
        var user = Microsoft.Win32.Registry.CurrentUser;
        string[] types = InstallOptions.Extensions;
        Integration.Configure(user, exe, types, true, true);
        string[] pending = FileAssociations.Pending(types, exe, ext => FileAssociations.Handler(ext));
        foreach (string ext in types)
        {
            using var key = user.OpenSubKey(@"Software\Classes\" + ext);
            string id = (string)key.GetValue("");
            Assert(id == "FreeRAR" + ext, "Incorrect mapping " + ext);
            using var verb = user.OpenSubKey(@"Software\Classes\" + id + @"\shell\open\command");
            Assert((string)verb.GetValue("") == $"\"{exe}\" \"%1\"", "Incorrect command " + ext);
            string active = FileAssociations.Handler(ext);
            Assert(pending.Contains(ext) == !Paths.Same(active, exe), "Wrong confirmation state " + ext);
            Console.WriteLine($"Windows {ext}: {active}  confirmation required = {pending.Contains(ext)}");
        }
        Console.WriteLine("PASS per-user extension bindings and pending confirmations");
        FileOpeningTests.Association(Root);
        return 0;
    }
}
