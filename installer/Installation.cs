using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Setup;

record Manifest(int Schema, string Version, string TestTag, string Commit, Dictionary<string,string> Files);
record Receipt(string Version, Dictionary<string,string> Files, string? OriginalConfig);

sealed class Installation(string root, Func<bool> isRunning)
{
    public Installation(string root) : this(root, () => Running) { }
    internal const string Plugin = "BepInEx/plugins/InkboundAccess/";
    const string Config = "doorstop_config.ini";
    const string Record = Plugin + "installed.json";
    static readonly string[] Settings = [
        "BepInEx/config/inkbound.access.cfg",
        "BepInEx/config/inkbound.access.cfg.bak",
        "BepInEx/config/InkboundAccess/InputBindings.json",
        "BepInEx/config/InkboundAccess/InputBindings.json.bak"
    ];
    const string Pending = ".inkbound-access-transaction";
    static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
    public static bool Valid(string path) => Path.IsPathFullyQualified(path) &&
        File.Exists(Path.Combine(path, "Inkbound.exe")) &&
        File.Exists(Path.Combine(path, "Inkbound_Data", "Managed", "Assembly-CSharp.dll"));
    public static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
    public static bool Running => Process.GetProcessesByName("Inkbound").Length != 0;

    // Also validate paths loaded from an older installation or interrupted transaction.
    string Resolve(string name, bool allowSettings = false)
    {
        if (!((allowSettings && Settings.Contains(name)) ||
              name is Config or "winhttp.dll" or ".doorstop_version" ||
              name.StartsWith(Plugin, StringComparison.Ordinal) ||
              Regex.IsMatch(name, @"^BepInEx/(core|UnstrippedLibs)/[\w.-]+\.dll\z")))
            throw new InvalidDataException();
        string path = root;
        foreach (var segment in name.Split('/'))
        {
            if (segment.Length == 0 || segment.EndsWith('.') || segment.EndsWith(' ') ||
                segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException();
            path = Path.Combine(path, segment);
            if ((File.Exists(path) || Directory.Exists(path)) &&
                File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException();
        }
        return path;
    }

    static T Read<T>(byte[] bytes) => JsonSerializer.Deserialize<T>(bytes) ?? throw new InvalidDataException();
    public Receipt? Installed => File.Exists(Resolve(Record)) ? Read<Receipt>(File.ReadAllBytes(Resolve(Record))) : null;
    public bool Interrupted => File.Exists(Path.Combine(root, Pending));
    public bool Unmanaged => Installed == null && File.Exists(Resolve(Plugin + "InkboundAccess.dll"));

    static byte[] Configure(byte[] source)
    {
        var text = new UTF8Encoding(false,true).GetString(source);
        foreach (var (key,value) in new[] { ("enabled","true"), ("target_assembly",@"BepInEx\core\BepInEx.Preloader.dll"),
                                            ("dll_search_path_override",@"BepInEx\UnstrippedLibs") })
        {
            var pattern = new Regex(@"(?im)^[ \t]*" + key + @"[ \t]*=[^\r\n]*");
            if (pattern.Matches(text).Count != 1) throw new InvalidDataException();
            text = pattern.Replace(text, key + " = " + value);
        }
        return Encoding.UTF8.GetBytes(text);
    }

    public static (Manifest Manifest, Dictionary<string,byte[]> Data) Open(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip));
        var data = new Dictionary<string,byte[]>(IgnoreCase);
        foreach (var entry in archive.Entries)
        {
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            data.Add(entry.FullName.Replace('\\','/'), buffer.ToArray());
        }
        var manifest = Read<Manifest>(data["manifest.json"]);
        data.Remove("manifest.json");
        if (manifest.Schema != 1 || manifest.Files.Count != data.Count ||
            !Version.TryParse(manifest.Version, out _) ||
            manifest.Files.Any(f => Hash(data[f.Key]) != f.Value) ||
            data.ContainsKey(Record) || !data.ContainsKey(Plugin + "InkboundAccess.dll") ||
            !data.ContainsKey(Plugin + "InkboundAccess.Host.dll"))
            throw new InvalidDataException();
        return (manifest,data);
    }

    public void Apply(byte[]? package, string testTag = "", string? expectedVersion = null, bool removeSettings = false)
    {
        if (!Valid(root) || isRunning()) throw new IOException();
        Recover();
        var old = Installed;
        var changes = new Dictionary<string,byte[]?>(IgnoreCase);
        var owned = new Dictionary<string,string>(IgnoreCase);
        var original = old?.OriginalConfig;
        if (package != null)
        {
            var (manifest,data) = Open(package);
            if (manifest.TestTag != testTag || (expectedVersion != null && manifest.Version != expectedVersion) ||
                (old != null && Version.Parse(old.Version) > Version.Parse(manifest.Version)))
                throw new InvalidDataException();
            foreach (var (name,bytes) in data)
            {
                var path = Resolve(name);
                var existing = File.Exists(path) ? File.ReadAllBytes(path) : null;
                var content = bytes;
                if (name == Config)
                {
                    content = Configure(existing ?? bytes);
                    if (existing != null && (old == null || !old.Files.TryGetValue(name,out var prior) || prior != Hash(existing)))
                        original = Convert.ToBase64String(existing);
                }
                else if (!name.StartsWith(Plugin, StringComparison.Ordinal) && existing != null &&
                         (old == null || !old.Files.TryGetValue(name,out var hash) || Hash(existing) != hash))
                {
                    // Never take ownership of a shared runtime installed by another mod.
                    if (!bytes.SequenceEqual(existing)) throw new RuntimeConflict();
                    continue;
                }
                owned.Add(name,Hash(content));
                if (existing == null || !existing.SequenceEqual(content)) changes.Add(name,content);
            }
            changes[Record] = JsonSerializer.SerializeToUtf8Bytes(new Receipt(manifest.Version,owned,original));
        }
        else if (old == null) return;
        else
        {
            changes[Record] = null;
            if (removeSettings)
                foreach (var name in Settings)
                    if (File.Exists(Resolve(name, allowSettings:true))) changes[name] = null;
        }

        if (old != null)
        {
            bool shared = OtherMods();
            foreach (var (name,hash) in old.Files)
            {
                if (owned.ContainsKey(name) || (shared && !name.StartsWith(Plugin,StringComparison.Ordinal))) continue;
                var path = Resolve(name);
                if (File.Exists(path) && Hash(File.ReadAllBytes(path)) == hash)
                    changes[name] = name == Config && original != null ? Convert.FromBase64String(original) : null;
            }
        }
        Commit(changes);
    }

    bool OtherMods()
    {
        foreach (var folder in new[]{"plugins","patchers"})
        {
            var path = Path.Combine(root,"BepInEx",folder);
            if (Directory.Exists(path) && Directory.EnumerateFiles(path,"*.dll",new EnumerationOptions {
                RecurseSubdirectories=true, AttributesToSkip=FileAttributes.ReparsePoint
            }).Any(f => !f.StartsWith(Path.Combine(root,Plugin.Replace('/','\\')),StringComparison.OrdinalIgnoreCase))) return true;
        }
        return false;
    }

    // Publish the complete undo journal before touching any destination. Recovery is idempotent.
    void Commit(Dictionary<string,byte[]?> changes)
    {
        var undo = changes.Keys.ToDictionary(n => n,n => {
            var path = Resolve(n, allowSettings:true);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        });
        var journal = Path.Combine(root,Pending);
        var temp = journal + Guid.NewGuid().ToString("N");
        File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(undo));
        File.Move(temp,journal);
        try
        {
            foreach (var (name,bytes) in changes) Write(name,bytes);
            File.Delete(journal);
        }
        catch { Recover(); throw; }
    }

    void Write(string name,byte[]? bytes)
    {
        var path = Resolve(name, allowSettings:true);
        if (bytes == null) { if (File.Exists(path)) File.Delete(path); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try { File.WriteAllBytes(temp,bytes); File.Move(temp,path,true); }
        finally { File.Delete(temp); }
    }

    public void Recover()
    {
        var path = Path.Combine(root,Pending);
        if (!File.Exists(path)) return;
        if (isRunning() || !Valid(root)) throw new IOException();
        foreach (var (name,bytes) in Read<Dictionary<string,byte[]?>>(File.ReadAllBytes(path)))
        {
            var destination = Resolve(name, allowSettings:true);
            if (bytes != null && File.Exists(destination) && File.ReadAllBytes(destination).SequenceEqual(bytes)) continue;
            Write(name,bytes);
        }
        File.Delete(path);
    }
}

sealed class RuntimeConflict : Exception;
