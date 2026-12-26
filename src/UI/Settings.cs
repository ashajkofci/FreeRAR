using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace FreeRAR;

public sealed class CompressionProfile
{
    public string Name, Format, Method;
    public bool Solid, QuickOpen, StrongHash, Verify, Timestamp, Backup;
    public int Recovery, Volumes, Dictionary;
    public override string ToString() => Name;
}

public sealed class Settings
{
    public string Format = ".rar";
    public bool Hidden, ListView, HideToolbar, FolderTree, DarkList;
    public List<CompressionProfile> Profiles = new();
    public List<string> Favorites = new();
    static string FileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeRAR", "settings.xml");

    internal static Settings Load()
    {
        if (!File.Exists(FileName)) return new Settings();
        try
        {
            return Read(FileName);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException)
        { return new Settings(); }
    }

    internal static Settings Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > 1024 * 1024) throw new InvalidDataException("Settings file is too large.");
        var value = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(file);
        if (value == null || !Formats.Extensions.Contains(value.Format) || value.Format == ".gz" ||
            value.Favorites == null || value.Favorites.Any(string.IsNullOrWhiteSpace) ||
            value.Profiles == null || value.Profiles.Any(p => p == null || !Formats.Extensions.Contains(p.Format) ||
                p.Dictionary is < 0 or > 4 || p.Recovery is < 0 or > 100 || p.Volumes is < 0 or > 1048576 ||
                string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Method)))
            throw new InvalidDataException("Invalid FreeRAR settings.");
        return value;
    }

    internal void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        Export(FileName);
    }

    internal void Export(string path)
    {
        Paths.Publish(path, true, temp =>
        {
            using var stream = File.Create(temp);
            new XmlSerializer(typeof(Settings)).Serialize(stream, this);
        });
    }
}

internal sealed class Preferences : Dialog
{
    public Preferences(Settings settings) : base("Settings", 410, 240)
    {
        var group = Put(this, new GroupBox { Text = "General" }, 12, 10, 386, 174);
        Caption(group, "Default archive format", 16, 28, 170);
        string[] formats = { ".7z", ".zip", ".rar", ".tar", ".tar.gz" };
        var type = Choices(group, formats, Array.IndexOf(formats, settings.Format), 202, 24, 155);
        var bar = Put(group, new CheckBox { Text = "Show toolbar", Checked = !settings.HideToolbar }, 16, 63, 335);
        var hidden = Put(group, new CheckBox { Text = "Show hidden files", Checked = settings.Hidden }, 16, 95, 335);
        var list = Put(group, new CheckBox { Text = "Use compact list view", Checked = settings.ListView }, 16, 127, 335);
        Footer().Click += (_, _) =>
        {
            settings.Format = type.Text;
            settings.Hidden = hidden.Checked;
            settings.ListView = list.Checked;
            settings.HideToolbar = !bar.Checked;
        };
    }
}
