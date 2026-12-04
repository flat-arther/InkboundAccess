using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using InkboundAccess.Diagnostics;
using Mono.Cecil;

namespace InkboundAccess
{
    internal sealed class ModuleLoader
    {
        private readonly string _path;
        private readonly Func<ConfigFile> _createConfig;
        private readonly ManualLogSource _log;
        private Candidate _live;
        private string _snapshotDirectory;

        private sealed class Candidate
        {
            internal byte[] SourceBytes;
            internal byte[] RuntimeBytes;
            internal DateTime WriteTime;
            internal Assembly Assembly;
            internal IModModule Module;
        }

        internal ModuleLoader(string directory, Func<ConfigFile> createConfig, ManualLogSource log)
        {
            _path = Path.Combine(directory, "InkboundAccess.dll");
            _createConfig = createConfig;
            _log = log;
        }

        internal Assembly ModuleAssembly => _live?.Assembly;
        internal byte[] ModuleBytes => _live?.RuntimeBytes;

        internal IModModule Active => _live?.Module;
        internal int Generation { get; private set; }

        internal void Start() => Activate(ReadCandidate(), null);

        internal void Reload()
        {
            var previous = _live;
            var state = previous?.Module.CaptureReloadState();
            var next = ReadCandidate();
            Stop();
            try { Activate(next, state); }
            catch (Exception error)
            {
                if (previous == null) throw;
                try { Activate(Prepare(previous.SourceBytes, previous.WriteTime), state); }
                catch (Exception restoreError)
                {
                    throw new AggregateException("Reload and recovery both failed.", error, restoreError);
                }
                throw new InvalidOperationException("Reload failed. The previous build was restored.", error);
            }
        }

        private Candidate ReadCandidate()
        {
            byte[] bytes;
            DateTime timestamp;
            using (var file = File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            using (var memory = new MemoryStream())
            {
                file.CopyTo(memory);
                bytes = memory.ToArray();
                timestamp = File.GetLastWriteTimeUtc(_path);
            }
            return Prepare(bytes, timestamp);
        }

        // Unity Mono has no collectible AssemblyLoadContext. Give each byte-loaded image its own
        // identity so Harmony and compiled queries resolve to this generation, even on a same-build reload.
        private Candidate Prepare(byte[] bytes, DateTime timestamp)
        {
            byte[] runtimeBytes;
            using (var resolver = new DefaultAssemblyResolver())
            using (var input = new MemoryStream(bytes))
            using (var output = new MemoryStream())
            {
                resolver.AddSearchDirectory(Paths.ManagedPath);
                resolver.AddSearchDirectory(Paths.BepInExAssemblyDirectory);
                resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location));
                using (var definition = AssemblyDefinition.ReadAssembly(input, new ReaderParameters { AssemblyResolver = resolver }))
                {
                    var id = Guid.NewGuid();
                    definition.Name.Name = "InkboundAccess.Module_" + id.ToString("N");
                    definition.MainModule.Name = definition.Name.Name + ".dll";
                    definition.MainModule.Mvid = id;
                    // A byte-loaded Mono assembly has no directory for resolving its adjacent native DLLs.
                    foreach (var library in definition.MainModule.ModuleReferences)
                        if (library.Name == "prism.dll" || library.Name == "inkbound_miniaudio.dll")
                            library.Name = Path.Combine(Path.GetDirectoryName(_path), library.Name);
                    definition.Write(output);
                    runtimeBytes = output.ToArray();
                }
            }
            var assembly = Assembly.Load(runtimeBytes);
            // Discover dependencies and validate the contract before touching the current generation.
            assembly.GetTypes();
            var entry = assembly.GetType("InkboundAccess.Plugin", throwOnError: true);
            var module = (IModModule)Activator.CreateInstance(entry);
            return new Candidate { SourceBytes = bytes, RuntimeBytes = runtimeBytes, WriteTime = timestamp,
                Assembly = assembly, Module = module };
        }

        private void Activate(Candidate candidate, object state)
        {
            try
            {
                candidate.Module.Start(_log, Path.GetDirectoryName(_path), _createConfig(), state);
                PublishSnapshot(candidate, Generation + 1);
            }
            catch
            {
                candidate.Module.Stop();
                throw;
            }
            _live = candidate;
            Generation++;
            _log.LogInfo("[module] Loaded generation " + Generation + " (" + candidate.WriteTime.ToString("o") + ")");
        }

        internal void Stop()
        {
            var previous = _live;
            _live = null;
            previous?.Module.Stop();
        }

        internal void SetSnapshotDirectory(string directory)
        {
            if (directory == null && _snapshotDirectory != null)
            {
                File.Delete(Path.Combine(_snapshotDirectory, "module.json"));
                foreach (var file in Directory.EnumerateFiles(_snapshotDirectory, "module-*.dll")) File.Delete(file);
            }
            _snapshotDirectory = directory;
            if (_live != null && directory != null) PublishSnapshot(_live, Generation);
        }

        private void PublishSnapshot(Candidate candidate, int generation)
        {
            if (_snapshotDirectory == null) return;
            string filename = "module-" + generation + ".dll";
            File.WriteAllBytes(Path.Combine(_snapshotDirectory, filename), candidate.RuntimeBytes);
            string manifest = Path.Combine(_snapshotDirectory, "module.json");
            string temporary = manifest + ".tmp";
            var json = new System.Text.StringBuilder();
            DevJson.Write(json, new Dictionary<string, object> { ["generation"] = generation, ["assembly"] = filename });
            File.WriteAllText(temporary, json.ToString());
            if (File.Exists(manifest)) File.Replace(temporary, manifest, null);
            else File.Move(temporary, manifest);
        }

        internal object[] FindTypes(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Supply a type name.");
            var matches = AppDomain.CurrentDomain.GetAssemblies()
                .Where(assembly => !assembly.GetName().Name.StartsWith("InkboundAccess.Module_", StringComparison.Ordinal)
                    || assembly == _live?.Assembly)
                .SelectMany(LoadableTypes)
                .Where(type => type.Name == name || type.FullName == name)
                .Take(51).ToArray();
            return matches.Select(type => new Dictionary<string, object>
            {
                ["name"] = type.FullName,
                ["assembly"] = type.Assembly.GetName().Name,
                ["members"] = matches.Length == 1 ? type.GetMembers(BindingFlags.Public | BindingFlags.Instance |
                    BindingFlags.Static | BindingFlags.DeclaredOnly).Take(500).Select(member => member.ToString()).ToArray() : null
            }).ToArray();
        }

        private static IEnumerable<Type> LoadableTypes(Assembly assembly)
        {
            if (assembly.IsDynamic) return Array.Empty<Type>();
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException error) { return error.Types.Where(type => type != null); }
        }

        internal Dictionary<string, object> Status(bool includePatches)
        {
            var result = new Dictionary<string, object>
            {
                ["generation"] = Generation, ["loaded"] = _live != null,
                ["assembly"] = _live?.Assembly.GetName().Name,
                ["path"] = _path,
                ["loadedWriteUtc"] = _live?.WriteTime.ToString("o"),
                ["diskWriteUtc"] = File.Exists(_path) ? File.GetLastWriteTimeUtc(_path).ToString("o") : null,
            };
            if (includePatches && _live != null)
            {
                var methods = Harmony.GetAllPatchedMethods().Select(method =>
                {
                    var info = Harmony.GetPatchInfo(method);
                    int count = info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers)
                        .Count(patch => patch.PatchMethod.Module.Assembly == _live.Assembly);
                    return new { Method = method, Count = count };
                }).Where(entry => entry.Count > 0).ToArray();
                result["patchCount"] = methods.Sum(entry => entry.Count);
                result["patches"] = methods.Select(entry => new Dictionary<string, object>
                {
                    ["method"] = entry.Method.DeclaringType?.FullName + "." + entry.Method.Name,
                    ["count"] = entry.Count
                }).OrderBy(entry => (string)entry["method"], StringComparer.Ordinal).ToArray();
            }
            return result;
        }
    }
}
