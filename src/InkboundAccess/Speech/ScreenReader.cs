using System;
using System.Runtime.InteropServices;

namespace InkboundAccess.Speech
{
    /// <summary>Speaks text through the active screen reader (NVDA, JAWS, ...) via Prism, falling back to SAPI/OneCore.</summary>
    public static class ScreenReader
    {
        private static IntPtr _context;
        private static IntPtr _backend;

        public static string ActiveReader { get; private set; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string path);

        public static void Initialize(string pluginDir)
        {
            if (_context != IntPtr.Zero) return;
            try
            {
                // prism.dll ships next to the plugin, not in the game root.
                SetDllDirectory(pluginDir);
                _context = Prism.prism_init(IntPtr.Zero);
                if (_context == IntPtr.Zero)
                {
                    Plugin.Log.LogError("prism_init failed");
                    return;
                }
                SelectBackend();
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is BadImageFormatException)
            {
                Plugin.Log.LogError($"Failed to load Prism from {pluginDir}: {e.Message}");
            }
        }

        /// <summary>Picks the best available backend again, e.g. after the user starts or quits their screen reader.</summary>
        public static void SelectBackend()
        {
            if (_context == IntPtr.Zero) return;
            FreeBackend();
            _backend = Prism.prism_registry_create_best(_context);
            ActiveReader = _backend == IntPtr.Zero ? null : Prism.prism_backend_name(_backend);
            Plugin.Log.LogInfo($"Prism backend: {ActiveReader ?? "none"}");
        }

        public static void Shutdown()
        {
            FreeBackend();
            Prism.prism_shutdown(_context);
            _context = IntPtr.Zero;
        }

        public static void Say(string text, bool interrupt = true)
        {
            text = TextUtil.StripRichText(text);
            if (string.IsNullOrWhiteSpace(text)) return;
            Plugin.Log.LogDebug($"Say: {text}");
            Diagnostics.DebugBridge.RecordSpeech(text, interrupt);
            if (_backend == IntPtr.Zero) return;

            var result = Prism.prism_backend_output(_backend, text, interrupt);
            if (result == Prism.Error.BackendNotAvailable)
            {
                // The screen reader went away mid-session; fall back to whatever is available now.
                SelectBackend();
                if (_backend != IntPtr.Zero) result = Prism.prism_backend_output(_backend, text, interrupt);
            }
            if (result != Prism.Error.Ok)
                Plugin.Log.LogWarning($"Prism output failed: {Prism.prism_error_string(result)}");
        }

        public static void Silence()
        {
            if (_backend != IntPtr.Zero) _ = Prism.prism_backend_stop(_backend);
        }

        private static void FreeBackend()
        {
            if (_backend == IntPtr.Zero) return;
            Prism.prism_backend_free(_backend);
            _backend = IntPtr.Zero;
            ActiveReader = null;
        }
    }
}
