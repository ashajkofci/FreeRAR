using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FreeRAR;

// Edits rebuild from a private staging directory. A failed rebuild leaves the original intact.
internal static class ArchiveEditor
{
    public static void Rewrite(ArchiveReader reader, Job job, string[] add = null, string folder = "",
        string[] remove = null, string rename = null, string newName = null, string copyTo = null,
        List<string> recoveryLog = null, int level = 5, RarOptions rar = null)
    {
        string path = reader.FileName;
        if (copyTo == null && !Formats.Writable(path)) throw new IOException(L.T("This format is read-only. Convert it to edit."));
        var original = new FileInfo(path);
        long size = original.Length;
        var date = original.LastWriteTimeUtc;
        if (copyTo != null && Paths.Same(Path.GetFullPath(copyTo), Path.GetFullPath(path)))
            throw new IOException(L.T("Choose a different destination for the copy."));
        if (Formats.Suffix(path) == ".rar" && recoveryLog == null)
        {
            var info = reader.Info(job);
            if (info.Split || info.Hidden || (copyTo == null && info.Locked))
                throw new IOException(L.T("Locked, split and encrypted archives cannot be edited. Extract a copy first."));
            if (copyTo == null)
            {
                rar ??= new RarOptions { Solid = info.Solid };
                rar.Comment ??= info.Comment;
                if (info.Protected && rar.Recovery == 0) rar.Recovery = 3;
            }
        }
        if (Formats.Suffix(path) == ".zip" && copyTo == null)
        {
            rar ??= new RarOptions();
            rar.Comment ??= ArchiveActions.Comment(path, job, null);
        }
        if (reader.List(job).Any(m => m.Encrypted))
            throw new IOException(L.T("Editing an encrypted archive could remove protection. Extract it first."));
        string stage = Path.Combine(Path.GetTempPath(), "FreeRAR-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            reader.Extract(stage, job, recoveryLog: recoveryLog);
            foreach (string key in remove ?? Array.Empty<string>())
            {
                string target = Paths.Target(stage, key);
                if (Directory.Exists(target)) Directory.Delete(target, true);
                else File.Delete(target);
            }
            if (rename != null)
            {
                if (Path.GetFileName(newName) != newName) throw new IOException(L.T("Enter a single file name."));
                string from = Paths.Target(stage, rename);
                string to = Paths.Target(stage, Paths.Join(Paths.Parent(rename), newName));
                if (Directory.Exists(from)) Directory.Move(from, to);
                else File.Move(from, to);
            }
            var inputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string source in add ?? Array.Empty<string>())
            {
                if (!inputs.Add(Path.GetFileName(source))) throw new IOException(L.T("Duplicate input name: ") + source);
                string full = Path.GetFullPath(source).TrimEnd('\\');
                if (Paths.Same(full, path) || path.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase))
                    throw new IOException(L.T("Cannot add an archive to itself."));
                Import(source, stage, Paths.Join(folder, Path.GetFileName(source)), job);
            }
            original.Refresh();
            if (copyTo == null && (original.Length != size || original.LastWriteTimeUtc != date))
                throw new IOException(L.T("Archive changed during editing. Refresh and try again."));
            string[] roots = Directory.GetFileSystemEntries(stage);
            if (roots.Length == 0) throw new IOException(L.T("The result would be empty. The original archive is unchanged."));
            ArchiveWriter.Create(copyTo ?? path, roots, job, level, replace: copyTo == null, rar: rar,
                zone: Origin.Read(path));
        }
        finally { Directory.Delete(stage, true); }
    }

    static void Import(string source, string stage, string key, Job job)
    {
        job.Item(key);
        Paths.NoLink(source);
        string target = Paths.Target(stage, key);
        if (Directory.Exists(source))
        {
            if (stage.StartsWith(Path.GetFullPath(source).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.T("The source includes the temporary workspace."));
            Directory.CreateDirectory(target);
            foreach (string child in Directory.EnumerateFileSystemEntries(source))
                Import(child, stage, Paths.Join(key, Path.GetFileName(child)), job);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using (var input = new SourceFile(source, job))
            using (var output = File.Create(target)) input.CopyTo(output);
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(source));
        }
    }
}
