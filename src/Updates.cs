using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace FreeRAR;

internal static class Updates
{
    const string Repo = "ashajkofci/FreeRAR";
    const string Latest = "https://api.github.com/repos/" + Repo + "/releases/latest";
    const int MaxInstaller = 64 * 1024 * 1024;
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
    internal static Version Current => typeof(Updates).Assembly.GetName().Version;
    internal static string Cache => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeRAR", "Updates");
    internal static bool Due(DateTime checkedAt, DateTime now) => checkedAt > now || now - checkedAt >= TimeSpan.FromDays(1);

    internal static Version DailyCheck(Job job) => CheckVersion(job, Cache, false, FetchLatest);
    public static Version Check(Job job) => CheckVersion(job, Cache, true, FetchLatest);

    // A manual check bypasses the daily cache, but both refresh it. The
    // cache is only a notification hint, never authority to run a package.
    internal static Version CheckVersion(Job job, string directory, bool force, Func<Job, Version> fetch)
    {
        job.Check();
        bool CacheError(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException;
        if (!force)
        {
            try
            {
                var stamp = new FileInfo(Paths.Target(directory, "checked"));
                if (stamp.Exists && stamp.Length <= 64 && !Due(stamp.LastWriteTimeUtc, DateTime.UtcNow))
                {
                    string tag = File.ReadAllText(stamp.FullName);
                    if (tag.Length == 0) return null;
                    var cached = ParseTag(tag, Current);
                    if (cached != null) return cached;
                }
            }
            catch (Exception e) when (CacheError(e)) { } // A missing or locked cache is not a network failure.
        }
        var newer = fetch(job);
        job.Check();
        try
        {
            string stamp = Paths.Target(directory, "checked");
            Directory.CreateDirectory(directory);
            Paths.Publish(stamp, true, temp => File.WriteAllText(temp, newer == null ? "" : "v" + newer));
            foreach (string file in Directory.EnumerateFiles(directory, "update-*.exe"))
                if (Regex.IsMatch(Path.GetFileName(file), @"\Aupdate-[0-9a-f]{32}\.exe\z") &&
                    File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-1))
                    File.Delete(file);
        }
        catch (Exception e) when (CacheError(e)) { } // Always show a valid result even if caching fails.
        return newer;
    }

    internal static Version Newer(string json, Version current)
    {
        var info = new JavaScriptSerializer { RecursionLimit = 24, MaxJsonLength = 512 * 1024 }
            .Deserialize<Dictionary<string, object>>(json);
        if (info == null || !info.TryGetValue("draft", out object draft) ||
            !info.TryGetValue("prerelease", out object preview) ||
            !info.TryGetValue("tag_name", out object name) || name is not string tag)
            throw new InvalidDataException(L.T("Could not check for updates."));
        return draft is false && preview is false ? ParseTag(tag, current) : null;
    }

    static Version ParseTag(string tag, Version current)
    {
        if (!Regex.IsMatch(tag, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
            !Version.TryParse(tag.Substring(1), out var candidate) || tag != "v" + candidate) return null;
        return candidate > new Version(current.Major, current.Minor, current.Build) ? candidate : null;
    }

    internal static bool Allowed(Uri address) =>
        address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps && address.IsDefaultPort &&
        address.UserInfo.Length == 0 && address.IdnHost is "github.com" or "api.github.com" or
            "release-assets.githubusercontent.com" or "objects.githubusercontent.com";

    static byte[] Fetch(string url, int limit, Job job)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var stop = job.OnCancel(timeout.Cancel);
        var address = new Uri(url);
        try
        {
            for (int hop = 0; hop <= 4 && Allowed(address); hop++)
            {
                job.Check();
                using var request = new HttpRequestMessage(HttpMethod.Get, address);
                request.Headers.UserAgent.ParseAdd("FreeRAR/" + Current.ToString(3));
                using var response = Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token).GetAwaiter().GetResult();
                if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
                {
                    address = new Uri(address, response.Headers.Location ?? throw new InvalidDataException());
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > limit) break;
                using var stream = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                using var abort = timeout.Token.Register(stream.Dispose);
                using var result = new MemoryStream();
                var buffer = new byte[65536];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    job.Check();
                    if (result.Length + read > limit) throw new InvalidDataException();
                    result.Write(buffer, 0, read);
                }
                job.Check();
                timeout.Token.ThrowIfCancellationRequested();
                return result.ToArray();
            }
        }
        catch (Exception) when (job.Cancelled) { throw new OperationCanceledException(); }
        catch (Exception e) when (e is HttpRequestException or IOException or TimeoutException or OperationCanceledException)
        { throw new IOException(L.T("Could not download the update."), e); }
        throw new IOException(L.T("Could not download the update."));
    }

    static Version FetchLatest(Job job)
    {
        try { return Newer(Encoding.UTF8.GetString(Fetch(Latest, 512 * 1024, job)), Current); }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { throw new IOException(L.T("Could not check for updates."), e); }
    }

    internal static RSA PublicKey()
    {
        using var stream = typeof(Updates).Assembly.GetManifestResourceStream("FreeRAR.UpdateKey.xml");
        using var reader = new StreamReader(stream);
        var rsa = RSA.Create();
        rsa.FromXmlString(reader.ReadToEnd());
        return rsa;
    }

    // This key is independent of each build's self-signed Windows certificate.
    // Verify the exact bytes before interpreting any filename or hash.
    internal static string VerifyManifest(Version version, byte[] manifest, byte[] signature, RSA key)
    {
        if (!key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            throw new CryptographicException(L.T("Update signature verification failed."));
        string filename = $"FreeRAR-{version}-setup.exe";
        var lines = Encoding.ASCII.GetString(manifest).Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        string hash = null;
        foreach (string line in lines)
        {
            if (!line.EndsWith("  " + filename, StringComparison.Ordinal)) continue;
            if (hash != null || line.Length != 66 + filename.Length ||
                !Regex.IsMatch(line, @"\A[a-fA-F0-9]{64}  ")) throw new InvalidDataException();
            hash = line.Substring(0, 64);
        }
        return hash ?? throw new CryptographicException(L.T("Update signature verification failed."));
    }

    internal static void VerifyInstaller(Stream file, string expected)
    {
        using var sha = SHA256.Create();
        var actual = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
            throw new CryptographicException(L.T("Update signature verification failed."));
    }

    internal static string Arguments(string directory, string personal, string shared, int pid)
    {
        string mode = Paths.Same(directory, shared) ? "machine" : Paths.Same(directory, personal) ? "user" : "portable";
        return $"/S /UPDATE={mode} /WAITPID={pid}" + (mode == "portable" ? " /D=" + directory : "");
    }

    internal static (string expected, byte[] setup) Download(Version version, Job job)
    {
        string baseUrl = $"https://github.com/{Repo}/releases/download/v{version}/";
        using var key = PublicKey();
        string expected = VerifyManifest(version, Fetch(baseUrl + "SHA256SUMS.txt", 4096, job),
            Fetch(baseUrl + "SHA256SUMS.txt.sig", 1024, job), key);
        byte[] setup = Fetch(baseUrl + $"FreeRAR-{version}-setup.exe", MaxInstaller, job);
        using var buffer = new MemoryStream(setup, false);
        VerifyInstaller(buffer, expected);
        return (expected, setup);
    }

    public static void Install(Version version, Job job)
    {
        if (version <= Current) throw new InvalidOperationException();
        var (expected, setup) = Download(version, job);
        Directory.CreateDirectory(Cache);
        string path = Paths.Target(Cache, "update-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(setup, 0, setup.Length);
            // Deny modification and replacement from final verification through launch.
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            VerifyInstaller(file, expected);
            job.Check();
            string directory = Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath);
            using var self = Process.GetCurrentProcess();
            string args = Arguments(directory,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FreeRAR"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FreeRAR"), self.Id);
            using var installer = Process.Start(new ProcessStartInfo(path, args) {
                UseShellExecute = false, WorkingDirectory = Cache
            }) ?? throw new IOException(L.T("Could not start the update."));
        }
        catch { File.Delete(path); throw; }
    }
}
