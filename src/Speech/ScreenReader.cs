using System;
using System.Runtime.InteropServices;

namespace InkboundAccess.Speech
{
    /// <summary>Speaks text through the active screen reader (NVDA, JAWS, ...) via Prism, falling back to SAPI/OneCore.</summary>
    public static partial class ScreenReader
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
                var config = Prism.prism_config_init();
                config.Availability = Marshal.GetFunctionPointerForDelegate(AvailabilityChanged);
                config.PollInterval = 1000;
                config.DebounceSamples = 2;
                _context = Prism.Init(ref config);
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
            var next = CreateSelectedBackend();
            if (next == IntPtr.Zero) return;
            string name = Prism.prism_backend_name(next);
            if (_backend != IntPtr.Zero && name == ActiveReader)
            {
                Prism.prism_backend_free(next);
                return;
            }
            FreeBackend();
            _backend = next;
            ActiveReader = name;
            ConfigureBackend();
            Plugin.Log.LogInfo($"Prism backend: {ActiveReader ?? "none"}");
        }

        public static void Shutdown()
        {
            FreeBackend();
            if (_context != IntPtr.Zero) Prism.prism_shutdown(_context);
            _context = IntPtr.Zero;
        }

        // Readouts always queue. Bound actions silence once on their initial key press.
        public static void Say(string text)
        {
            if (!CanSpeak(_gameFocused)) { ModLog.Trace("[speech] Suppressed while unfocused"); return; }
            text = TextUtil.ForSpeech(text);
            if (string.IsNullOrWhiteSpace(text)) return;
            Plugin.Log.LogDebug($"Say: {text}");
            Diagnostics.DebugBridge.RecordSpeech(text, false);
            if (_backend == IntPtr.Zero || Diagnostics.DebugTestMute.Muted)
            {
                ModLog.Trace("[speech] Output unavailable or muted");
                return;
            }

            var result = Prism.prism_backend_output(_backend, text, false);
            if (result == Prism.Error.BackendNotAvailable)
            {
                // The screen reader went away mid-session; fall back to whatever is available now.
                SelectBackend();
                if (_backend != IntPtr.Zero) result = Prism.prism_backend_output(_backend, text, false);
            }
            if (result != Prism.Error.Ok)
                Plugin.Log.LogWarning($"Prism output failed: {Prism.prism_error_string(result)}");
        }

        public static void Silence()
        {
            if (_backend != IntPtr.Zero && !Diagnostics.DebugTestMute.Muted) _ = Prism.prism_backend_stop(_backend);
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
