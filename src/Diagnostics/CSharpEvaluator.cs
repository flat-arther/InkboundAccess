#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using Microsoft.CodeAnalysis.Scripting.Hosting;

namespace InkboundAccess.Diagnostics
{
    /// <summary>Game-thread Roslyn REPL, reset when the active module generation changes.</summary>
    internal sealed class CSharpEvaluator
    {
        private readonly ModuleLoader _loader;
        private ScriptState<object> _state;
        private ScriptOptions _options;
        private InteractiveAssemblyLoader _assemblyLoader;

        public CSharpEvaluator(ModuleLoader loader) { _loader = loader; }

        /// <summary>Drop REPL state so the next Eval rebuilds it (picks up freshly reloaded module types).</summary>
        public void Reset()
        {
            _state = null;
            _options = null;
            _assemblyLoader?.Dispose();
            _assemblyLoader = null;
        }

        private void Initialize()
        {
            // Loaded BCL assemblies take precedence over Unity's stripped copies.
            var refs = new List<MetadataReference>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.IsDynamic)
                    continue;
                string location;
                try
                {
                    location = asm.Location;
                }
                catch
                {
                    continue;
                }
                if (string.IsNullOrEmpty(location) || !seen.Add(location))
                    continue;
                try
                {
                    refs.Add(MetadataReference.CreateFromFile(location));
                    names.Add(asm.GetName().Name);
                }
                catch
                {
                    // unreadable / not real metadata; skip
                }
            }

            // Include Unity/game assemblies before lazy loading has touched their types.
            foreach (string dll in Directory.GetFiles(BepInEx.Paths.ManagedPath, "*.dll"))
            {
                // Loaded BCL assemblies above take precedence over Unity's stripped files.
                if (seen.Contains(dll) || names.Contains(Path.GetFileNameWithoutExtension(dll))) continue;
                try { refs.Add(MetadataReference.CreateFromFile(dll)); }
                catch (BadImageFormatException) { }
            }

            // Reference and resolve the byte-loaded live module, including its current statics.
            _assemblyLoader = new InteractiveAssemblyLoader();
            Assembly module = _loader.ModuleAssembly;
            byte[] moduleBytes = _loader.ModuleBytes;
            if (module != null && moduleBytes != null)
            {
                refs.Add(MetadataReference.CreateFromImage(moduleBytes));
                _assemblyLoader.RegisterDependency(module);
            }

            _options = ScriptOptions.Default
                .WithReferences(refs)
                .WithImports("System", "System.Linq", "System.Reflection",
                    "System.Collections.Generic", "UnityEngine", "ShinyShoe",
                    "InkboundAccess.Diagnostics");
            _state = Run("using static InkboundAccess.Diagnostics.DevContext;");
        }

        public Func<bool> CompilePredicate(string expression)
        {
            if (_options == null) Initialize();
            _state = Run("(System.Func<bool>)(() => (" + expression + "))");
            return (Func<bool>)_state.ReturnValue;
        }

        private ScriptState<object> Run(string code)
        {
            if (_state == null)
                return CSharpScript.Create(code, _options, null, _assemblyLoader).RunAsync().GetAwaiter().GetResult();
            return _state.ContinueWithAsync(code, _options).GetAwaiter().GetResult();
        }

        public object Eval(string code)
        {
            if (_options == null) Initialize();
            _state = Run(code);
            return _state.ReturnValue;
        }
    }
}
#endif
