using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using UnityEngine;

namespace InkboundAccess
{
    /// <summary>Announce startup once the process's Unity window is actually shown.</summary>
    internal static class StartupAnnouncement
    {
        private delegate bool EnumWindowCallback(IntPtr window, IntPtr parameter);
        private static bool _announced;

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int capacity);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);

        internal static void Skip() => _announced = true;

        internal static void Tick()
        {
            if (_announced || !ScreenReader.CanSpeak(Application.isFocused)) return;
            bool shown = false;
            uint ownProcess;
            using (var process = Process.GetCurrentProcess()) ownProcess = (uint)process.Id;
            EnumWindows((window, parameter) =>
            {
                GetWindowThreadProcessId(window, out uint processId);
                if (processId != ownProcess || !IsWindowVisible(window) || IsIconic(window)) return true;
                var className = new StringBuilder(256);
                GetClassName(window, className, className.Capacity);
                if (className.ToString() != "UnityWndClass") return true;
                shown = true;
                return false;
            }, IntPtr.Zero);
            if (!shown) return;
            _announced = true;
            ScreenReader.Say(Loc.T("mod.loaded", new { name = Plugin.Name, version = Plugin.Version }));
        }
    }
}
