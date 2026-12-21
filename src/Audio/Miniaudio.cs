using System;
using System.Runtime.InteropServices;

namespace InkboundAccess.Audio
{
    internal static class Miniaudio
    {
        private const string Dll = "inkbound_miniaudio.dll";

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr ia_error(int result);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_engine_create(out IntPtr engine);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_engine_destroy(IntPtr engine);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_sound_load(IntPtr engine, byte[] data, UIntPtr size, out IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_destroy(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_sound_set_sonar(IntPtr sound, float pan, float rearDB, int enabled);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_sound_play(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_sound_pause(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_sound_stop(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_volume(IntPtr sound, float value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float ia_sound_get_volume(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_pitch(IntPtr sound, float value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float ia_sound_get_pitch(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_pan(IntPtr sound, float value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float ia_sound_get_pan(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_min_distance(IntPtr sound, float value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float ia_sound_get_min_distance(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_max_distance(IntPtr sound, float value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float ia_sound_get_max_distance(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_sound_get_playing(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_sound_get_looping(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_looping(IntPtr sound, int value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_sound_get_spatialized(IntPtr sound);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_spatialized(IntPtr sound, int value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_position(IntPtr sound, float x, float y, float z);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_direction(IntPtr sound, float x, float y, float z);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_velocity(IntPtr sound, float x, float y, float z);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_get_position(IntPtr sound, out float x, out float y, out float z);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_sound_set_attenuation(IntPtr sound, int model);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int ia_engine_set_volume(IntPtr engine, float value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern float ia_engine_get_volume(IntPtr engine);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_listener_set_position(IntPtr engine, float x, float y, float z);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_listener_set_direction(IntPtr engine, float x, float y, float z);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_listener_set_world_up(IntPtr engine, float x, float y, float z);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        internal static extern void ia_listener_set_velocity(IntPtr engine, float x, float y, float z);
    }
}
