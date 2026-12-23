using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using BepInEx.Configuration;

namespace InkboundAccess.Speech
{
    public static partial class ScreenReader
    {
        private static readonly Prism.AvailabilityCallback AvailabilityChanged = (userdata, id, name, available) =>
            Interlocked.Exchange(ref _availabilityDirty, 1);
        private static int _availabilityDirty;
        internal static event Action SettingsChanged;
        private static void NotifySettingsChanged() { SettingsRevision++; SettingsChanged?.Invoke(); }
        private static ConfigFile _settings;
        private static ConfigEntry<string> _output, _voice;
        internal static ConfigEntry<bool> SpeakWhileUnfocused;
        private static bool _gameFocused = true;
        internal static void SetGameFocused(bool focused) => _gameFocused = focused;
        internal static bool CanSpeak(bool focused) => focused || (SpeakWhileUnfocused?.Value ?? true);
        private static ConfigEntry<float> _volume, _rate;
        private static readonly Dictionary<string, ulong> Outputs = new Dictionary<string, ulong>();
        private static readonly List<string> VoiceNames = new List<string>();
        internal static int SettingsRevision { get; private set; }
        internal static ulong Features { get; private set; }
        internal static string Output => _output?.Value ?? "auto";
        internal static IReadOnlyDictionary<string, ulong> AvailableOutputs => Outputs;
        internal static IReadOnlyList<string> Voices => VoiceNames;
        internal static ConfigEntry<float> VolumeSetting => _volume;
        internal static ConfigEntry<float> RateSetting => _rate;
        internal static ConfigEntry<string> VoiceSetting => _voice;
        internal static bool Supports(int bit) => (Features & (1UL << bit)) != 0;

        internal static void InitializeSettings(ConfigFile settings)
        {
            _settings = settings;
            _output = settings.Bind("Speech", "Output", "auto", "Automatic screen-reader detection, or a Prism backend name.");
            SpeakWhileUnfocused = settings.Bind("Speech", "SpeakWhileUnfocused", true, "Allow speech while the game is not focused.");
            if (_context == IntPtr.Zero) return;
            RefreshOutputs();
            SelectBackend();
            // Initialize() has already selected the startup backend before config is loaded.
            ConfigureBackend();
            _output.SettingChanged += (s, e) => { SelectBackend(); NotifySettingsChanged(); };
        }

        internal static void Tick()
        {
            if (_context == IntPtr.Zero || Interlocked.Exchange(ref _availabilityDirty, 0) == 0) return;
            // Native callbacks only set a flag; native handles, config and UI stay on the game thread.
            RefreshOutputs();
            SelectBackend();
            NotifySettingsChanged();
        }

        private static void RefreshOutputs()
        {
            Outputs.Clear();
            int count = checked((int)Prism.prism_registry_count(_context).ToUInt64());
            for (int i = 0; i < count; i++)
            {
                ulong id = Prism.prism_registry_id_at(_context, (UIntPtr)(uint)i);
                string name = Marshal.PtrToStringAnsi(Prism.prism_registry_name(_context, id));
                var candidate = Prism.prism_registry_create(_context, id);
                if (candidate == IntPtr.Zero) continue;
                try
                {
                    if (Prism.prism_backend_initialize(candidate) == Prism.Error.Ok && !string.IsNullOrEmpty(name))
                        Outputs[name] = id;
                }
                finally { Prism.prism_backend_free(candidate); }
            }
        }

        private static IntPtr CreateSelectedBackend()
        {
            if (Output != "auto" && Outputs.TryGetValue(Output, out var id))
            {
                var candidate = Prism.prism_registry_create(_context, id);
                if (candidate != IntPtr.Zero)
                {
                    if (Prism.prism_backend_initialize(candidate) == Prism.Error.Ok) return candidate;
                    Prism.prism_backend_free(candidate);
                }
            }
            return Prism.prism_registry_create_best(_context);
        }

        private static void ConfigureBackend()
        {
            NotifySettingsChanged();
            Features = _backend == IntPtr.Zero ? 0 : Prism.prism_backend_get_features(_backend);
            _volume = null; _rate = null; _voice = null; VoiceNames.Clear();
            if (_settings == null || _backend == IntPtr.Zero) return;
            string section = "Speech " + ActiveReader;
            bool sapi = ActiveReader == "SAPI";
            bool oneCore = ActiveReader == "OneCore";
            if (Supports(10) && Supports(11) && Prism.prism_backend_get_volume(_backend, out float volume) == Prism.Error.Ok)
                _volume = _settings.Bind(section, "Volume", sapi || oneCore ? 1f : volume,
                    new ConfigDescription("Speech volume.", new AcceptableValueRange<float>(0, 1)));
            if (Supports(12) && Supports(13) && Prism.prism_backend_get_rate(_backend, out float rate) == Prism.Error.Ok)
                _rate = _settings.Bind(section, "Rate", sapi ? .7f : oneCore ? .5f : rate,
                    new ConfigDescription("Speech speed.", new AcceptableValueRange<float>(0, 1)));
            if (Supports(17) && Supports(18) && Supports(20) && Supports(21)
                && Prism.prism_backend_count_voices(_backend, out var count) == Prism.Error.Ok)
            {
                Prism.prism_backend_get_voice(_backend, out var current);
                for (ulong i = 0; i < count.ToUInt64(); i++)
                {
                    var result = Prism.prism_backend_get_voice_name(_backend, (UIntPtr)i, out var name);
                    VoiceNames.Add(result == Prism.Error.Ok ? Prism.FromUtf8(name) : "");
                }
                string initial = current.ToUInt64() < (ulong)VoiceNames.Count ? VoiceNames[(int)current.ToUInt64()] : "";
                string preferred = sapi ? "Microsoft David Desktop - English (United States)" : oneCore ? "Microsoft David" : null;
                if (preferred != null && VoiceNames.Contains(preferred)) initial = preferred;
                _voice = _settings.Bind(section, "Voice", initial, "Voice name; session-local voice indices are not persisted.");
            }
            ApplyParameters();
        }

        internal static void SetOutput(string name) { if (_output != null) _output.Value = name; }
        internal static void ApplyParameters()
        {
            if (_backend == IntPtr.Zero) return;
            if (_voice != null)
            {
                int index = VoiceNames.IndexOf(_voice.Value);
                if (index >= 0) CheckParameter(Prism.prism_backend_set_voice(_backend, (UIntPtr)(uint)index));
            }
            if (_volume != null) CheckParameter(Prism.prism_backend_set_volume(_backend, _volume.Value));
            if (_rate != null) CheckParameter(Prism.prism_backend_set_rate(_backend, _rate.Value));
        }

        private static void CheckParameter(Prism.Error error)
        {
            if (error != Prism.Error.Ok) Plugin.Log.LogWarning("[speech:parameter] " + Prism.prism_error_string(error));
        }
    }
}
