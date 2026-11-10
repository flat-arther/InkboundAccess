using System;
using System.Runtime.InteropServices;
using System.Text;

namespace InkboundAccess.Speech
{
    /// <summary>P/Invoke bindings for Prism (https://github.com/ethindp/prism), the subset this mod uses.</summary>
    internal static class Prism
    {
        private const string Dll = "prism.dll";

        public enum Error
        {
            Ok = 0,
            NotInitialized,
            InvalidParam,
            NotImplemented,
            NoVoices,
            VoiceNotFound,
            SpeakFailure,
            MemoryFailure,
            RangeOutOfBounds,
            Internal,
            NotSpeaking,
            NotPaused,
            AlreadyPaused,
            InvalidUtf8,
            InvalidOperation,
            AlreadyInitialized,
            BackendNotAvailable,
            Unknown,
        }

        // Prism 0.18.3 ABI, include/prism.h. Keep callbacks rooted until shutdown.
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void AvailabilityCallback(IntPtr userdata, ulong id, IntPtr name, [MarshalAs(UnmanagedType.I1)] bool available);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Config
        {
            public byte Version;
            public IntPtr Registry;
            public IntPtr Availability;
            public IntPtr Userdata;
            public uint PollInterval, DebounceSamples, BackoffMax;
            [MarshalAs(UnmanagedType.I1)] public bool AutoPowerManage;
            public IntPtr BaselineCallback;
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Config prism_config_init();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "prism_init")]
        internal static extern IntPtr Init(ref Config config);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern UIntPtr prism_registry_count(IntPtr ctx);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern ulong prism_registry_id_at(IntPtr ctx, UIntPtr index);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr prism_registry_name(IntPtr ctx, ulong id);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr prism_registry_create(IntPtr ctx, ulong id);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_initialize(IntPtr backend);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern ulong prism_backend_get_features(IntPtr backend);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_set_volume(IntPtr backend, float volume);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_get_volume(IntPtr backend, out float volume);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_set_rate(IntPtr backend, float rate);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_get_rate(IntPtr backend, out float rate);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_count_voices(IntPtr backend, out UIntPtr count);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_get_voice_name(IntPtr backend, UIntPtr id, out IntPtr name);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_get_voice(IntPtr backend, out UIntPtr id);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern Error prism_backend_set_voice(IntPtr backend, UIntPtr id);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr prism_init(IntPtr cfg);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void prism_shutdown(IntPtr ctx);

        /// <summary>Highest-priority backend that initializes (screen readers before SAPI/OneCore). Caller frees it.</summary>
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr prism_registry_create_best(IntPtr ctx);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void prism_backend_free(IntPtr backend);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "prism_backend_name")]
        private static extern IntPtr prism_backend_name_ptr(IntPtr backend);

        /// <summary>Speech plus braille on screen reader backends; plain speech on TTS backends.</summary>
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "prism_backend_output")]
        private static extern Error prism_backend_output_utf8(IntPtr backend, byte[] text, [MarshalAs(UnmanagedType.I1)] bool interrupt);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern Error prism_backend_stop(IntPtr backend);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "prism_error_string")]
        private static extern IntPtr prism_error_string_ptr(Error error);

        public static string prism_backend_name(IntPtr backend) => FromUtf8(prism_backend_name_ptr(backend));

        public static Error prism_backend_output(IntPtr backend, string text, bool interrupt) =>
            prism_backend_output_utf8(backend, ToUtf8(text), interrupt);

        public static string prism_error_string(Error error) => FromUtf8(prism_error_string_ptr(error)) ?? error.ToString();

        // net472 has no UTF-8 string marshalling, so convert by hand.
        private static byte[] ToUtf8(string s)
        {
            var bytes = new byte[Encoding.UTF8.GetByteCount(s) + 1];
            Encoding.UTF8.GetBytes(s, 0, s.Length, bytes, 0);
            return bytes;
        }

        internal static string FromUtf8(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return null;
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            var bytes = new byte[len];
            Marshal.Copy(ptr, bytes, 0, len);
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
