using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace FreeRAR;

// Interactive extraction only. No shell commands, scripts or auto-run options.
internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool verify = args.Length == 1 && args[0] == "--verify";
        Application.EnableVisualStyles();
        L.Use(L.Auto);
        try
        {
            string exe = Application.ExecutablePath;
            using var input = File.OpenRead(exe);
            using var hash = SHA256.Create();
            byte[] buffer = new byte[81920];
            long left = input.Length - 32;
            while (left > 0)
            {
                int n = input.Read(buffer, 0, (int)Math.Min(left, buffer.Length));
                if (n == 0) throw new EndOfStreamException();
                hash.TransformBlock(buffer, 0, n, null, 0);
                left -= n;
            }
            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            if (!hash.Hash.SequenceEqual(new BinaryReader(input).ReadBytes(32)))
                throw new InvalidDataException(L.T("The self-extracting archive is incomplete or damaged."));
            input.Position = 0;
            using var zip = new ZipArchive(input, ZipArchiveMode.Read);
            if (verify)
            {
                foreach (var entry in zip.Entries)
                {
                    Paths.Member(entry.FullName);
                    using var data = entry.Open();
                    data.CopyTo(Stream.Null);
                }
                return;
            }
            using var pick = new FolderBrowserDialog {
                Description = L.T("Extract files to a folder. Existing files will be skipped.") +
                    $"\r\n{zip.Entries.Count:N0} {L.T("Items")}   ·   {zip.Entries.Sum(e => e.Length):N0} {L.T("Bytes")}"
            };
            if (pick.ShowDialog() != DialogResult.OK) return;
            byte[] zone = Origin.Read(exe);
            int count = 0, skipped = 0;
            foreach (var item in zip.Entries)
            {
                string path = Paths.Target(pick.SelectedPath, item.FullName);
                if (item.Name.Length == 0) { Directory.CreateDirectory(path); continue; }
                if (File.Exists(path)) { skipped++; continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Paths.Publish(path, false, temp =>
                {
                    using (var source = item.Open())
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                    {
                        source.CopyTo(output);
                        if (output.Length != item.Length) throw new InvalidDataException(L.T("Incomplete file."));
                    }
                    Origin.Apply(temp, zone);
                    File.SetLastWriteTimeUtc(temp, item.LastWriteTime.UtcDateTime);
                });
                count++;
            }
            MessageBox.Show($"{L.T("Extracted files")}   {count:N0}\r\n{L.T("Existing files skipped")}   {skipped:N0}", "FreeRAR");
        }
        catch (Exception ex)
        {
            Environment.ExitCode = 1;
            if (!verify) MessageBox.Show(ex.Message, "FreeRAR", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
