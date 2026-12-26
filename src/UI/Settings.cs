using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace FreeRAR;

public sealed class Settings
{
    public string Format = ".7z";
    public bool Hidden, ListView, HideToolbar;
    public List<string> Favorites = new();
    static string FileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeRAR", "settings.xml");

    internal static Settings Load()
    {
        if (!File.Exists(FileName)) return new Settings();
        try
        {
            using var file = File.OpenRead(FileName);
            return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(file);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        { return new Settings(); }
    }

    internal void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        Paths.Publish(FileName, true, temp =>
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
