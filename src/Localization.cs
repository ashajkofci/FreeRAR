using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace FreeRAR;

// Labels are never used as command IDs, file names or serialized profile values.
internal static class L
{
    public const string Auto = "auto";
    public static readonly (string Code, string Name)[] Languages = {
        ("en", "English"), ("ar", "العربية"), ("cs", "Čeština"), ("de", "Deutsch"),
        ("es", "Español"), ("fr", "Français"), ("hi", "हिन्दी"), ("id", "Bahasa Indonesia"),
        ("it", "Italiano"), ("ja", "日本語"), ("ko", "한국어"), ("nl", "Nederlands"),
        ("pl", "Polski"), ("pt", "Português"), ("ru", "Русский"), ("sv", "Svenska"),
        ("th", "ไทย"), ("tr", "Türkçe"), ("uk", "Українська"), ("vi", "Tiếng Việt"),
        ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文")
    };
    static readonly CultureInfo WindowsLanguage = CultureInfo.CurrentUICulture;
    static Dictionary<string, string> messages = new(StringComparer.Ordinal);
    public static string Code { get; private set; } = "en";
    public static bool Rtl => Code == "ar";

    public static string Resolve(string preference, CultureInfo system)
    {
        if (!string.IsNullOrEmpty(preference) && preference != Auto)
            return Languages.Any(x => x.Code == preference) ? preference : "en";
        if (system.TwoLetterISOLanguageName == "zh")
            return system.Name is "zh-TW" or "zh-HK" or "zh-MO" or "zh-Hant" or "zh-CHT"
                || system.Name.StartsWith("zh-Hant-", StringComparison.Ordinal) ? "zh-Hant" : "zh-Hans";
        return Languages.Any(x => x.Code == system.TwoLetterISOLanguageName)
            ? system.TwoLetterISOLanguageName : "en";
    }

    public static void Use(string preference)
    {
        string code = Resolve(preference, WindowsLanguage);
        if (code == Code) return;
        var next = new Dictionary<string, string>(StringComparer.Ordinal);
        var assembly = typeof(L).Assembly;
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".tsv")))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name), Encoding.UTF8);
            var codes = reader.ReadLine().Split('\t');
            int column = Array.IndexOf(codes, code);
            if (column < 0) throw new InvalidDataException("Language column missing in " + name);
            while (reader.ReadLine() is string line)
            {
                var fields = line.Split('\t');
                if (fields.Length != codes.Length || string.IsNullOrWhiteSpace(fields[column]))
                    throw new InvalidDataException("Invalid translation for " + fields[0]);
                next.Add(fields[0], fields[column]);
            }
        }
        messages = next;
        Code = code;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
    }

    static readonly char[] Edges = { ' ', '\r', '\n', '•', ':', '…' };

    public static string T(string source)
    {
        if (Code == "en" || string.IsNullOrEmpty(source)) return source;
        string label = source.Trim(Edges);
        if (!messages.TryGetValue(label.Replace("&", ""), out string value)) return source;
        if (label.Contains('&')) value = "&" + value;
        return source.Replace(label, value);
    }

    public static void Direction(Form form)
    {
        form.RightToLeft = Rtl ? RightToLeft.Yes : RightToLeft.No;
        form.RightToLeftLayout = Rtl;
    }

    public static string WindowsLabel => T("Use Windows language") + "  (" +
        Languages.First(l => l.Code == Resolve(Auto, WindowsLanguage)).Name + ")";

    public static void Populate(ComboBox box, string preference)
    {
        box.DropDownStyle = ComboBoxStyle.DropDownList;
        box.BeginUpdate();
        box.Items.Clear();
        box.Items.Add(WindowsLabel);
        foreach (var pair in Languages) box.Items.Add(pair.Name);
        box.SelectedIndex = 1 + Array.FindIndex(Languages, l => l.Code == preference);
        box.EndUpdate();
    }

    public static string Selection(ComboBox box) =>
        box.SelectedIndex <= 0 ? Auto : Languages[box.SelectedIndex - 1].Code;
}
