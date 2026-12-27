using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using NodeUI;
using UnityEngine.InputSystem;
using InputBinding = NodeUI.InputBinding;

// Run on the bridge's game thread. Intercept output so this check does not disturb the screen reader.
public static class InkboundProbe
{
    private static readonly List<bool> Interrupts = new List<bool>();
    private static int Stops;

    public static string Run()
    {
        // The game also ships Harmony20; use the mod's actual Harmony assembly to avoid ambiguity.
        var harmonyType = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Plugin")
            .GetField("Harmony", BindingFlags.Static | BindingFlags.NonPublic).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.Probe.SpeechInterrupts." + Guid.NewGuid() });
        var previous = UIManager.Instance;
        var instance = typeof(UIManager).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        UIManager manager = null;
        var mute = typeof(NodeUI.KeyboardInput).Assembly.GetType("InkboundAccess.Diagnostics.DebugTestMute")
            .GetField("Muted", BindingFlags.Static | BindingFlags.NonPublic);
        bool wasMuted = (bool)mute.GetValue(null);
        try
        {
            Check(ScreenReader.ActiveReader != null, "A speech backend is required to check queued output");
            Patch(harmony, "prism_backend_output", "Capture");
            Patch(harmony, "Silence", "Stop");
            // Exercise the speech wrapper after installing interceptors. Audio master gain stays muted;
            // this synchronous game-thread probe cannot interleave another frame's output.
            mute.SetValue(null, false);
            Interrupts.Clear(); Stops = 0;
            ScreenReader.Say(Loc.T("nav.ready"));
            Check(Interrupts.Count == 1 && !Interrupts[0], "Speech interrupted by default");
            manager = new UIManager();
            var root = new Widget("speech-probe") { Label = Loc.T("nav.ready"), Role = "silent" };
            manager.Add(root);
            Interrupts.Clear();
            manager.BeginTick(); manager.EndTick();
            Check(Interrupts.Count > 0 && Interrupts.All(x => !x) && Stops == 0, "Automatic focus interrupted speech");
            Interrupts.Clear();
            root.Announce();
            Check(Interrupts.Count == 1 && !Interrupts[0], "Widget update interrupted by default");
            Interrupts.Clear();
            manager.Refocus();
            manager.BeginTick(); manager.EndTick();
            Check(Interrupts.Count == 1 && !Interrupts[0], "Unchanged focus update interrupted");

            int actions = 0;
            root.Bind(new InputBinding { Id = "silent-action", Key = Key.W, Phase = InputPhase.Change,
                Action = e => { actions++; ScreenReader.Say(Loc.T("nav.ready")); e.Prevent(); } });
            manager.BindGesture(new InputBinding { Id = "silent-gesture", Key = Key.F12, Phase = InputPhase.Change,
                Action = e => { actions++; ScreenReader.Say(Loc.T("nav.ready")); e.Prevent(); } });
            Interrupts.Clear();
            foreach (var key in new[] { Key.W, Key.F12 })
            {
                manager.Dispatch(Input(key, InputPhase.Press, false));
                int afterDown = Stops;
                manager.Dispatch(Input(key, InputPhase.Press, true));
                manager.Dispatch(Input(key, InputPhase.Release, false));
                Check(Stops == afterDown, "Repeat or key-up silenced speech");
            }
            Check(actions == 6, "Press/repeat/release did not reach both binding paths");
            Check(Stops == 2 && Interrupts.Count == 6 && Interrupts.All(x => !x), "Bound key-down did not silence once or readouts interrupted");
            root.Enabled = false;
            manager.Dispatch(Input(Key.W, InputPhase.Press, false));
            Check(actions == 6 && Stops == 2, "Disabled binding cut off speech or ran");
            root.Enabled = true;
            manager.Dispatch(Input(Key.F11, InputPhase.Press, false));
            Check(Stops == 2, "Unbound key silenced speech");
            root.Bind(new InputBinding { Id = "unavailable", Key = Key.F10, When = e => false, Action = e => actions++ });
            manager.Dispatch(Input(Key.F10, InputPhase.Press, false));
            Check(Stops == 2 && actions == 6, "Unavailable binding silenced speech or ran");

            root.Bind(new InputBinding { Id = "release", Key = Key.Enter, Phase = InputPhase.Release,
                Action = e => { actions++; ScreenReader.Say(Loc.T("nav.ready")); e.Prevent(); } });
            manager.Dispatch(Input(Key.Enter, InputPhase.Press, false));
            Check(Stops == 3 && actions == 6, "Release action did not silence on key-down");
            manager.Dispatch(Input(Key.Enter, InputPhase.Press, true));
            manager.Dispatch(Input(Key.Enter, InputPhase.Release, false));
            Check(Stops == 3 && actions == 7, "Release action silenced on repeat/up or failed to run");

            root.Bind(new InputBinding { Id = "bubble", Key = Key.F9, Action = e => actions++ });
            manager.Bind(new InputBinding { Id = "bubble-parent", Key = Key.F9, Action = e => { actions++; e.Prevent(); } });
            manager.Dispatch(Input(Key.F9, InputPhase.Press, false));
            Check(Stops == 4 && actions == 9, "Bubbling silenced more than once");

            Check(Interrupts.All(x => !x), "A readout requested interruption");
            return "PASS: queued readouts and focus updates; one silence per bound key-down; no silence on repeat/up, unbound/disabled/unavailable keys; release activation; bubbling. No screen-reader output.";
        }
        finally
        {
            try { if (manager != null) manager.Clear(); }
            finally { mute.SetValue(null, wasMuted); instance.SetValue(null, previous); harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null); }
        }
    }

    private static KeyboardInput Input(Key key, InputPhase phase, bool repeat)
    {
        var input = new KeyboardInput();
        typeof(KeyboardInput).GetProperty("Key").GetSetMethod(true).Invoke(input, new object[] { key });
        typeof(KeyboardInput).GetProperty("Phase").GetSetMethod(true).Invoke(input, new object[] { phase });
        typeof(KeyboardInput).GetProperty("IsRepeat").GetSetMethod(true).Invoke(input, new object[] { repeat });
        return input;
    }

    public static bool Capture(bool interrupt) { Interrupts.Add(interrupt); return false; }
    public static bool Stop() { Stops++; return false; }
    private static void Patch(object harmony, string original, string prefix)
    {
        var type = harmony.GetType();
        var methodType = type.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = type.GetMethods().First(m => m.Name == "Patch" && !m.IsStatic
            && m.GetParameters().Length >= 2 && m.GetParameters()[1].ParameterType == methodType);
        var args = new object[patch.GetParameters().Length];
        args[0] = original == "prism_backend_output"
            ? typeof(ScreenReader).Assembly.GetType("InkboundAccess.Speech.Prism").GetMethod(original)
            : typeof(ScreenReader).GetMethod(original);
        args[1] = Activator.CreateInstance(methodType, new object[] { typeof(InkboundProbe).GetMethod(prefix) });
        patch.Invoke(harmony, args);
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
