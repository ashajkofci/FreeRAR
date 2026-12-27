using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace FreeRAR;

internal static class Paths
{
    static readonly Regex Devices = new(
        @"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Member(string value)
    {
        string name = value.Replace('\\', '/');
        while (name.StartsWith("./", StringComparison.Ordinal)) name = name.Substring(2);
        name = name.TrimEnd('/');
        foreach (string part in name.Split('/'))
        {
            if (part.Length == 0 || part.EndsWith(".") || part.EndsWith(" ") ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Devices.IsMatch(part))
                throw new InvalidDataException(L.T("Unsafe or invalid Windows archive path: ") + value);
        }
        return name;
    }

    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    public static bool Within(string name, string folder) =>
        Same(name, folder) || (name.Length > folder.Length && name[folder.Length] == '/' &&
            name.StartsWith(folder, StringComparison.OrdinalIgnoreCase));
    public static string Parent(string key)
    {
        int slash = key.LastIndexOf('/');
        return slash < 0 ? "" : key.Substring(0, slash);
    }
    public static string Join(string folder, string key) => folder.Length == 0 ? key : folder + "/" + key;

    public static void NoLink(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(L.T("Links and junctions are not supported: ") + path);
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    public static string Target(string directory, string key)
    {
        var root = Path.GetFullPath(directory).TrimEnd('\\') + "\\";
        var path = Path.GetFullPath(Path.Combine(root, Member(key)));
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(L.T("Path leaves the destination folder."));
        for (string current = path; current != null; current = Path.GetDirectoryName(current))
            NoLink(current);
        return path;
    }

    public static string Resolve(string folder, string path) =>
        Path.GetFullPath(Path.Combine(folder, path.Trim().Trim('"')));

    public static string ExtractFolder(string archive, string directory = null)
    {
        string name = Path.GetFileName(Formats.Stem(archive));
        if (Formats.Suffix(archive) == ".rar")
            name = Regex.Replace(name, @"\.part[0-9]+$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        name = name.TrimEnd('.', ' ');
        if (name.Length == 0) name = "Archive";
        directory ??= Path.GetDirectoryName(archive);
        string target = Target(directory, name);
        for (int i = 1; File.Exists(target); i++) target = Target(directory, $"{name}~{i}");
        return target;
    }

    public static string[] BatchFolders(string directory, string[] paths)
    {
        var used = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return paths.Select(path =>
        {
            string target = ExtractFolder(path, directory), result = target;
            for (int i = 2; !used.Add(result) || File.Exists(result); i++) result = $"{target} ({i})";
            NoLink(result);
            return result;
        }).ToArray();
    }

    public static string Unique(string path)
    {
        string stem = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
        for (int i = 1; ; i++)
        {
            string candidate = $"{stem} ({i}){Path.GetExtension(path)}";
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    public static (long size, DateTime modified, long? changed)? Snapshot(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? (file.Length, file.LastWriteTimeUtc, Origin.ChangeTime(file.FullName)) : null;
    }

    // Keep staging files on the destination volume so a successful edit is a single replacement.
    public static bool Publish(string path, bool replace, Action<string> write,
        Func<(string target, bool replace)> onCollision = null,
        (long size, DateTime modified, long? changed)? original = null)
    {
        string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + Formats.Suffix(path));
        if (replace) original ??= Snapshot(path);
        try
        {
            write(temp);
            while (true)
            {
                NoLink(path);
                if (replace)
                {
                    if (original != Snapshot(path))
                        throw new IOException(L.T("The destination changed while writing. Try again: ") + path);
                    if (original.HasValue)
                    {
                        File.Replace(temp, path, null);
                        return true;
                    }
                }
                try { File.Move(temp, path); return true; }
                catch (IOException e) when (onCollision != null && (e.HResult & 0xffff) is 80 or 183)
                {
                    // A competing job claimed this name. Capture its metadata
                    // before prompting and keep the already verified staging file.
                    original = Snapshot(path);
                    if (!original.HasValue) throw;
                    (path, replace) = onCollision();
                    if (path == null) return false;
                }
            }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal static class Formats
{
    public static readonly string[] Extensions = { ".7z", ".zip", ".rar", ".tar", ".tar.gz", ".gz" };
    public static readonly string[] ReadOnly = {
        ".jar", ".zipx", ".bz2", ".xz", ".lz", ".zst", ".z", ".tbz2", ".txz", ".tzst", ".arj", ".arc", ".ace"
    };
    public static string Suffix(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        return extension is ".gz" or ".bz2" or ".xz" or ".lz" or ".zst" or ".z" &&
            path.EndsWith(".tar" + extension, StringComparison.OrdinalIgnoreCase) ? ".tar" + extension : extension;
    }
    public static bool Writable(string path) => Extensions.Contains(Suffix(path)) || Suffix(path) == ".tgz";
    public static bool Supported(string path) => Writable(path) || ReadOnly.Contains(Path.GetExtension(path).ToLowerInvariant());
    public static string Stem(string path) => path.Substring(0, path.Length - Suffix(path).Length);
    public static string Change(string path, string suffix) => (Supported(path) ? Stem(path) : path) + suffix;
    public static string Filter => L.T("Archives") + "|*.rar;*.7z;*.tar;*.gz;*.tgz;*.zip;*" + string.Join(";*", ReadOnly) + "|" + L.T("All files") + "|*.*";
}
