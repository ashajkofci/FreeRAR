using System;
using System.Linq;

namespace FreeRAR;

// Private setup protocol. The low byte selects the six extension checkboxes,
// Explorer (bit 6) and desktop (bit 7). The high byte selects the UI language.
internal static class InstallOptions
{
    public static readonly string[] Extensions = { ".rar", ".zip", ".7z", ".tar", ".gz", ".tgz" };
    public const int Explorer = 64, Desktop = 128, Bind = 1 << 16;

    public static int Encode(bool[] types, bool explorer, bool desktop, int language, bool bind = false)
    {
        if (types.Length != Extensions.Length || language < 0 || language > L.Languages.Length)
            throw new ArgumentOutOfRangeException();
        int bits = (bind ? Bind : 0) | (language << 8) | (explorer ? Explorer : 0) | (desktop ? Desktop : 0);
        for (int i = 0; i < types.Length; i++)
            if (types[i]) bits |= 1 << i;
        return bits;
    }

    public static (string[] Types, bool Shell, string Language, bool Bind) Decode(int bits)
    {
        int index = (bits & ~Bind) >> 8;
        if (index < 0 || index > L.Languages.Length) throw new ArgumentOutOfRangeException(nameof(bits));
        var types = Extensions.Where((_, i) => (bits & (1 << i)) != 0).ToArray();
        return (types, (bits & Explorer) != 0, index == 0 ? L.Auto : L.Languages[index - 1].Code, (bits & Bind) != 0);
    }
}
