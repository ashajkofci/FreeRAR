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
    public string Language = L.Auto;
    public string Format = ".rar";
    public bool CheckForUpdates = true;
    public bool Hidden, ListView, HideToolbar, FolderTree, DarkList, BackgroundExtraction;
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
        if (file.Length > 1024 * 1024) throw new InvalidDataException(L.T("Settings file is too large."));
        var value = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(file);
        if (value == null || !Formats.Extensions.Contains(value.Format) || value.Format == ".gz" ||
            value.Favorites == null || value.Favorites.Any(string.IsNullOrWhiteSpace) ||
            value.Profiles == null || value.Profiles.Any(p => p == null || !Formats.Extensions.Contains(p.Format) ||
                p.Dictionary is < 0 or > 4 || p.Recovery is < 0 or > 100 || p.Volumes is < 0 or > 1048576 ||
                string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Method)))
            throw new InvalidDataException(L.T("Invalid FreeRAR settings."));
        if (!L.Languages.Any(x => x.Code == value.Language)) value.Language = L.Auto;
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
    public Preferences(Settings settings) : base(L.T("Settings"), 484, 356)
    {
        EnableHelp(() => "settings");
        var group = Put(this, new GroupBox { Text = L.T("General") }, 12, 10, 460, 290);
        Caption(group, L.T("Default archive format"), 16, 28, 234);
        string[] formats = { ".7z", ".zip", ".rar", ".tar", ".tar.gz" };
        var type = Choices(group, formats, Array.IndexOf(formats, settings.Format), 258, 24, 180);
        Caption(group, L.T("Language"), 16, 68, 130);
        var language = Put(group, new ComboBox { Name = "Language", AccessibleName = L.T("Language"),
            DropDownWidth = 360, MaxDropDownItems = 12, IntegralHeight = true }, 155, 64, 283);
        L.Populate(language, settings.Language);
        var bar = Put(group, new CheckBox { Text = L.T("Show toolbar"), Checked = !settings.HideToolbar }, 16, 107, 420);
        var hidden = Put(group, new CheckBox { Text = L.T("Show hidden files"), Checked = settings.Hidden }, 16, 139, 420);
        var list = Put(group, new CheckBox { Text = L.T("Use compact list view"), Checked = settings.ListView }, 16, 171, 420);
        var background = Put(group, new CheckBox { Text = L.T("Background extraction"),
            Checked = settings.BackgroundExtraction }, 16, 203, 420);
        var updates = Put(group, new CheckBox { Text = L.T("Check for updates automatically"),
            Checked = settings.CheckForUpdates }, 16, 235, 428);
        Footer().Click += (_, _) =>
        {
            settings.Language = L.Selection(language);
            settings.Format = type.Text;
            settings.Hidden = hidden.Checked;
            settings.ListView = list.Checked;
            settings.BackgroundExtraction = background.Checked;
            settings.CheckForUpdates = updates.Checked;
            settings.HideToolbar = !bar.Checked;
        };
    }
}
