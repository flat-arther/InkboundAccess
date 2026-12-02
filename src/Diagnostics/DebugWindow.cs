using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace InkboundAccess.Diagnostics
{
    /// <summary>Visibility control for this process's Unity window; never targets other applications.</summary>
    internal static class DebugWindow
    {
        private delegate bool EnumWindowCallback(IntPtr window, IntPtr parameter);
        private static IntPtr _window;
        private static bool _hidden = true;
        private static double _nextSearch;

        public static void Configure(bool hidden) { _hidden = hidden; }

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int capacity);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);

        public static bool IsForeground => _window != IntPtr.Zero && GetForegroundWindow() == _window;

        public static string Visibility => _window == IntPtr.Zero || !IsWindow(_window)
            ? "pending" : IsWindowVisible(_window) ? "visible" : "hidden";

        public static void Tick()
        {
            if (_window != IntPtr.Zero && IsWindow(_window)) return;
            if (Time.realtimeSinceStartupAsDouble < _nextSearch) return;
            _nextSearch = Time.realtimeSinceStartupAsDouble + 0.25;
            uint ownProcess = (uint)Process.GetCurrentProcess().Id;
            EnumWindows((window, parameter) =>
            {
                GetWindowThreadProcessId(window, out uint processId);
                if (processId != ownProcess) return true;
                var className = new StringBuilder(256);
                GetClassName(window, className, className.Capacity);
                if (className.ToString() != "UnityWndClass") return true;
                _window = window;
                return false;
            }, IntPtr.Zero);
            if (_window != IntPtr.Zero && _hidden) Apply();
        }

        public static string SetVisibility(bool hidden)
        {
            _hidden = hidden;
            Tick();
            if (_window == IntPtr.Zero) throw new InvalidOperationException("Unity game window is not ready.");
            Apply();
            return Visibility;
        }

        private static void Apply()
        {
            ShowWindow(_window, _hidden ? 0 /* SW_HIDE */ : 4 /* SW_SHOWNOACTIVATE */);
            if (IsWindowVisible(_window) == _hidden)
                throw new InvalidOperationException("Could not change Unity window visibility.");
        }
    }
}
