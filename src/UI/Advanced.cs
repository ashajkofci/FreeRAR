using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace FreeRAR;

internal sealed partial class MainForm
{
    void Print()
    {
        var item = First();
        if (item.Folder || item.Size > ArchiveReader.PreviewLimit)
            throw new IOException("Select a text file up to 512 KiB.");
        string text = PreviewText(item);
        using var doc = new PrintDocument { DocumentName = item.Name };
        using var font = new Font("Consolas", 10);
        using var layout = new StringFormat { FormatFlags = StringFormatFlags.LineLimit };
        int start = 0;
        doc.BeginPrint += (_, _) => start = 0;
        doc.PrintPage += (sender, e) =>
        {
            string remaining = text.Substring(start);
            e.Graphics.MeasureString(remaining, font, e.MarginBounds.Size, layout, out int fit, out _);
            if (fit == 0) return;
            e.Graphics.DrawString(remaining.Substring(0, fit), font, Brushes.Black, e.MarginBounds, layout);
            start += fit;
            e.HasMorePages = start < text.Length;
        };
        using var dialog = new PrintDialog { Document = doc, UseEXDialog = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) doc.Print();
    }

    void Metadata(string command)
    {
        CheckNested();
        string path = TargetArchive();
        string suffix = Formats.Suffix(path);
        if (suffix != ".rar" && (command != "Comment" || suffix != ".zip"))
            throw new IOException("Use RAR for protection and locking, or RAR and ZIP for comments.");
        var options = new RarOptions();
        if (command == "Comment")
        {
            string old = WithPassword(() => Dialog.Run(this, "Reading comment", j => ArchiveActions.Comment(path, j, password)));
            string value = Dialog.EditComment(this, old);
            if (value == null || value == old) return;
            options.Comment = value;
        }
        if (command == "Protect")
        {
            string value = Dialog.Prompt(this, "Protect archive", "Recovery record size as a percentage (1–100)", "3");
            if (value == null) return;
            if (!int.TryParse(value, out int percent) || percent < 1 || percent > 100)
                throw new ArgumentException("Enter a percentage from 1 to 100.");
            options.Recovery = percent;
        }
        string prompt = command == "Lock"
            ? "Set the permanent RAR edit lock? It discourages editing and does not encrypt the archive."
            : "Apply changes to " + Path.GetFileName(path) + "?" + EditNotice();
        if (!Confirm(prompt)) return;
        Dialog.Run(this, command, job =>
        {
            if (command == "Lock") ArchiveActions.Lock(path, job);
            else ArchiveEditor.Rewrite(new ArchiveReader(path, password), job, rar: options);
            return true;
        });
        RefreshView();
        status.Text = "Updated " + Path.GetFileName(path);
    }

    void Scan()
    {
        string path = TargetArchive();
        if (!Confirm("Submit unpacked files up to 32 MiB each to the Windows antimalware provider? Its own sample submission settings apply.")) return;
        string result = WithPassword(() => Dialog.Run(this, "Scanning archive", new ArchiveReader(path, password).Scan));
        Dialog.ViewText(this, "Antimalware scan", result);
    }

    void Sfx()
    {
        string path = TargetArchive();
        using var save = new SaveFileDialog { Title = "Create self-extracting archive",
            Filter = "Self-extracting archive|*.exe", InitialDirectory = OutputFolder(path),
            FileName = Path.GetFileName(Formats.Stem(path)) + ".exe", OverwritePrompt = false };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        string output = save.FileName;
        if (File.Exists(output)) throw new IOException("Choose a new file name.");
        Dialog.Run(this, "Creating self-extracting archive", job =>
        {
            ArchiveActions.SelfExtracting(new ArchiveReader(path, password), output, job);
            return true;
        });
        LoadDisk(Path.GetDirectoryName(output), output);
        status.Text = "Created self-extracting archive";
    }

    bool RepairRar(string path)
    {
        int mode = Dialog.Choose(this, "Repair archive", new[] {
            "Use the RAR recovery record to repair a separate copy",
            "Salvage readable entries into a new ZIP"
        }, "Next >");
        if (mode < 0) return true;
        if (mode == 1) return false;
        using var save = new SaveFileDialog { Title = "Repair with recovery record",
            InitialDirectory = OutputFolder(path), Filter = "RAR archive|*.rar",
            FileName = "fixed." + Path.GetFileName(path), OverwritePrompt = false };
        if (save.ShowDialog(this) != DialogResult.OK) return true;
        string output = save.FileName;
        if (File.Exists(output)) throw new IOException("Choose an unused destination for the repair.");
        WithPassword(() => Dialog.Run(this, "Repairing archive", job =>
        {
            RarEngine.Repair(path, output, password, job);
            return true;
        }));
        LoadDisk(Path.GetDirectoryName(output), output);
        status.Text = "Repaired and tested " + Path.GetFileName(output);
        return true;
    }

    internal static string Measure(Job job)
    {
        string root = Path.Combine(Path.GetTempPath(), "FreeRAR-benchmark-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var content = new byte[2 * 1024 * 1024];
            new Random(214).NextBytes(content);
            for (int n = 65536; n < content.Length; n += 65536)
                Array.Copy(content, n - 65536, content, n, 49152);
            string file = Path.Combine(root, "benchmark.bin");
            File.WriteAllBytes(file, content);
            var result = new StringBuilder("Format     Packed bytes     Pack MiB/s     Test MiB/s\r\n\r\n");
            foreach (string ext in new[] { ".rar", ".7z", ".zip", ".gz" })
            {
                job.Item("Benchmarking " + ext);
                string output = file + ext;
                var timer = Stopwatch.StartNew();
                ArchiveWriter.Create(output, new[] { file }, job, verify: false);
                double packed = timer.Elapsed.TotalSeconds;
                timer.Restart();
                new ArchiveReader(output).Test(job);
                result.AppendLine($"{ext,-7} {new FileInfo(output).Length,15:N0} {2 / packed,14:F2} {2 / timer.Elapsed.TotalSeconds,14:F2}");
            }
            return result.AppendLine("\r\n2 MiB mixed sample. Includes engine startup and file I/O.").ToString();
        }
        finally { Directory.Delete(root, true); }
    }

    void Benchmark() => Dialog.ViewText(this, "Compression benchmark", Dialog.Run(this, "Benchmark", Measure));

    void SelectMask(bool select)
    {
        string mask = Dialog.Prompt(this, select ? "Select files" : "Deselect files", "Name pattern, using * and ?", "*");
        if (string.IsNullOrEmpty(mask)) return;
        updating = true;
        try
        {
            foreach (ListViewItem item in list.Items)
                if (item.Tag is Member row && Matches(row.Name, mask)) item.Selected = select;
        }
        finally { updating = false; Status(); }
    }

    internal static bool Matches(string name, string mask)
    {
        if (mask == "*.*") return true;
        int n = 0, p = 0, star = -1, retry = 0;
        while (n < name.Length)
        {
            if (p < mask.Length && (mask[p] == '?' || char.ToUpperInvariant(mask[p]) == char.ToUpperInvariant(name[n])))
            { n++; p++; }
            else if (p < mask.Length && mask[p] == '*') { star = p++; retry = n; }
            else if (star >= 0) { p = star + 1; n = ++retry; }
            else return false;
        }
        while (p < mask.Length && mask[p] == '*') p++;
        return p == mask.Length;
    }
}
