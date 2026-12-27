using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace FreeRAR;

internal static class UpdateTests
{
    static void Require(bool success)
    {
        if (!success) throw new InvalidOperationException("Update check failed.");
    }

    static void Reject(Action operation)
    {
        try { operation(); }
        catch (CryptographicException) { return; }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Accepted invalid update.");
    }

    public static void Releases()
    {
        static Version Parse(string tag, bool draft = false, bool pre = false) => Updates.Newer(
            "{\"tag_name\":\"" + tag + "\",\"draft\":" + (draft ? "true" : "false") +
            ",\"prerelease\":" + (pre ? "true" : "false") + "}", new Version(0, 3, 9, 0));
        Require(Parse("v0.3.10") == new Version(0, 3, 10));
        foreach (var bad in new[] { "v0.3.9", "v0.1.5", "v0.03.10", "v1.0.0-beta", "1.0.0", "v1.0.1/other", "v0.4.2.0" })
            Require(Parse(bad) == null);
        Require(Parse("v1.0.0", draft: true) == null && Parse("v1.0.0", pre: true) == null);
        Reject(() => Updates.Newer("{}", Updates.Current));
        Require(Updates.Allowed(new Uri("https://release-assets.githubusercontent.com/file")));
        foreach (var url in new[] { "https://github.com.invalid/file", "http://github.com/file",
            "https://github.com:8443/file", "https://example.org@github.com/file", "file:///C:/test" })
            Require(!Updates.Allowed(new Uri(url)));
        DateTime now = DateTime.UtcNow;
        Require(!Updates.Due(now.AddHours(-23), now) && Updates.Due(now.AddDays(-1), now));
        Require(Updates.Arguments("U", "u", "m", 42) == "/S /UPDATE=user /WAITPID=42");
        Require(Updates.Arguments("M", "u", "m", 42) == "/S /UPDATE=machine /WAITPID=42");
        Require(Updates.Arguments(@"E:\My Tools", "u", "m", 42) == @"/S /UPDATE=portable /WAITPID=42 /D=E:\My Tools");
        try { Updates.Install(Updates.Current, new Job()); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Reinstall was allowed.");
    }

    public static void Cache(string root)
    {
        string directory = Directory.CreateDirectory(Path.Combine(root, "update cache")).FullName;
        string stamp = Path.Combine(directory, "checked");
        var next = new Version(90, 1, 0);
        int requests = 0;
        Version Fetch(Job _) { requests++; return next; }
        var job = new Job();
        File.WriteAllText(stamp, "");
        Require(Updates.CheckVersion(job, directory, false, Fetch) == null && requests == 0);
        Require(Updates.CheckVersion(job, directory, true, Fetch) == next && requests == 1);
        Require(Updates.CheckVersion(job, directory, false, Fetch) == next && requests == 1);
        File.SetLastWriteTimeUtc(stamp, DateTime.UtcNow.AddHours(-25));
        Require(Updates.CheckVersion(job, directory, false, Fetch) == next && requests == 2);
        File.WriteAllText(stamp, "invalid cached value");
        Require(Updates.CheckVersion(job, directory, false, Fetch) == next && requests == 3);
        using (File.Open(stamp, FileMode.Open, FileAccess.Read, FileShare.None))
            Require(Updates.CheckVersion(job, directory, true, Fetch) == next && requests == 4);
        using var stop = new System.Threading.CancellationTokenSource();
        try
        {
            Updates.CheckVersion(new Job(stop.Token), directory, true, _ => { stop.Cancel(); return null; });
            throw new InvalidOperationException("Cancellation was ignored.");
        }
        catch (OperationCanceledException) { }
        Require(File.ReadAllText(stamp) == "v" + next);
        Require(Updates.CheckVersion(job, directory, true, _ => null) == null && File.ReadAllText(stamp) == "");
    }

    public static void Signatures()
    {
        using var production = Updates.PublicKey();
        Require(production.KeySize == 3072);
        using var key = RSA.Create();
        key.KeySize = 2048;
        var version = new Version(10, 20, 30);
        byte[] payload = Encoding.ASCII.GetBytes("test installer");
        using var sha = SHA256.Create();
        string hash = BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", "").ToLowerInvariant();
        byte[] manifest = Encoding.ASCII.GetBytes($"{hash}  FreeRAR-{version}-setup.exe\r\n{hash}  FreeRAR-{version}-windows.zip\r\n");
        byte[] Sign(byte[] data) => key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        byte[] signature = Sign(manifest);
        string expected = Updates.VerifyManifest(version, manifest, signature, key);
        Updates.VerifyInstaller(new MemoryStream(payload), expected);
        Reject(() => Updates.VerifyManifest(version, manifest, signature, production));
        Reject(() => Updates.VerifyManifest(new Version(10, 20, 31), manifest, signature, key));
        var duplicate = manifest.Concat(manifest).ToArray();
        Reject(() => Updates.VerifyManifest(version, duplicate, Sign(duplicate), key));
        payload[0] ^= 1;
        Reject(() => Updates.VerifyInstaller(new MemoryStream(payload), expected));
        manifest[0] ^= 1;
        Reject(() => Updates.VerifyManifest(version, manifest, signature, key));
        manifest[0] ^= 1;
        signature[0] ^= 1;
        Reject(() => Updates.VerifyManifest(version, manifest, signature, key));
    }

    public static void SettingsRoundTrip(string root)
    {
        string path = Path.Combine(root, "old-settings.xml");
        File.WriteAllText(path, "<Settings><Language>fr</Language><Format>.zip</Format><Favorites><string>D:\\Photos</string></Favorites></Settings>");
        var prefs = Settings.Read(path);
        Require(prefs.CheckForUpdates && prefs.Language == "fr" && prefs.Format == ".zip");
        prefs.CheckForUpdates = false;
        prefs.Export(path);
        prefs = Settings.Read(path);
        Require(!prefs.CheckForUpdates && prefs.Favorites.Single() == @"D:\Photos" && prefs.Language == "fr");
    }
}
