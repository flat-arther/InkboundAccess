using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Setup;

record Asset(string Name, [property:JsonPropertyName("browser_download_url")] string Url, string? Digest);
record Release([property:JsonPropertyName("tag_name")] string Tag, string? Body, bool Prerelease, Asset[] Assets);

static class Releases
{
    static string Metadata(string key) => typeof(Releases).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == key)?.Value ?? "";
    public static readonly string TestTag = Metadata("TestTag");
    static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(90) };
    const string Api = "https://api.github.com/repos/flat-arther/InkboundAccess/releases";
    static Releases() => Client.DefaultRequestHeaders.UserAgent.ParseAdd("InkboundAccessSetup/1.0");

    public static async Task<List<Release>> Fetch()
    {
        if (TestTag.Length > 0) return [await Client.GetFromJsonAsync<Release>(Api + "/tags/" + TestTag)
                                      ?? throw new InvalidDataException()];
        var result = new List<Release>();
        for (int page = 1; ; page++)
        {
            var batch = await Client.GetFromJsonAsync<Release[]>($"{Api}?per_page=100&page={page}") ?? [];
            result.AddRange(batch.Where(r => !r.Prerelease && Regex.IsMatch(r.Tag,@"^v\d+\.\d+\.\d+$")));
            if (batch.Length < 100) return result.OrderByDescending(r => Version.Parse(r.Tag[1..])).ToList();
        }
    }

    public static string PackageName(string version) => $"InkboundAccess-{version}-win-x64.zip";
    public static string BundledVersion => typeof(Releases).Assembly.GetName().Version!.ToString(3);
    static string Local => Path.Combine(AppContext.BaseDirectory,PackageName(BundledVersion));
    public static bool OfflineAvailable => File.Exists(Local) && Metadata("PackageHash").Length == 64;
    public static async Task<byte[]> Download(Release? release, string version)
    {
        if (version == BundledVersion && OfflineAvailable)
        {
            var bytes = await File.ReadAllBytesAsync(Local);
            if (Installation.Hash(bytes).Equals(Metadata("PackageHash"),StringComparison.OrdinalIgnoreCase)) return bytes;
        }
        var asset = release?.Assets.Single(a => a.Name == PackageName(version)) ?? throw new InvalidDataException();
        var zip = await Client.GetByteArrayAsync(asset.Url);
        if (!string.Equals("sha256:" + Installation.Hash(zip),asset.Digest,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        return zip;
    }
}

static class Steam
{
    public static string Detect()
    {
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string ??
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath",null) as string;
        return steam == null ? "" : Find(steam);
    }

    public static string Find(string steam)
    {
        var vdf = Path.Combine(steam,"steamapps","libraryfolders.vdf");
        var paths = new List<string>{steam};
        if (File.Exists(vdf)) paths.AddRange(Values(File.ReadAllText(vdf),"path"));
        foreach (var path in paths)
        {
            try
            {
                var apps = Path.Combine(path,"steamapps");
                var acf = Path.Combine(apps,"appmanifest_1062810.acf");
                if (!File.Exists(acf)) continue;
                var name = Values(File.ReadAllText(acf),"installdir").FirstOrDefault();
                if (string.IsNullOrEmpty(name) || name != Path.GetFileName(name)) continue;
                var folder = Path.GetFullPath(Path.Combine(apps,"common",name));
                if (Installation.Valid(folder)) return folder;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return "";
    }

    static IEnumerable<string> Values(string text,string key) =>
        Regex.Matches(text,"\"" + key + "\"\\s*\"([^\"]+)\"",RegexOptions.IgnoreCase)
            .Select(m => m.Groups[1].Value.Replace(@"\\",@"\"));
}
