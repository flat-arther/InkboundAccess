using System;
using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using InkboundAccess;
using InkboundAccess.Audio;
using InkboundAccess.Input;
using UnityEngine;
using UnityEngine.InputSystem;

// Read-only startup/menu smoke check. Does not move, cast, advance a turn or play cues.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var system = assembly.GetType("InkboundAccess.Exploration.HazardAudioSystem");
        if ((bool)system.GetField("_failed", Static).GetValue(null)) throw new Exception("Hazard audio failed");
        var audio = (AudioManager)typeof(Plugin).GetField("Audio", Static).GetValue(null);
        var records = (IDictionary)typeof(AudioManager).GetField("_sounds", Instance).GetValue(audio);
        int count = 0;
        foreach (var cue in AudioSounds.All)
        {
            if (cue.Tag != "hazard") continue;
            string id = cue.Id; count++;
            if (!records.Contains(id)) throw new Exception("Missing loaded cue " + id);
            if (audio.IsPlaying(id)) throw new Exception("Unexpected hazard cue during menu/startup: " + id);
        }
        bool found = false;
        foreach (object action in (IEnumerable)typeof(ModInput).GetField("_gameActions", Static).GetValue(null))
        {
            if ((string)action.GetType().GetField("Id").GetValue(action) != "HazardAudioToggle") continue;
            var binding = (InkboundAccess.Input.InputBinding)action.GetType().GetField("Default").GetValue(action);
            if (binding.Key != Key.F2 || !binding.Ctrl) throw new Exception("Wrong default hazard chord");
            found = true;
        }
        if (!found) throw new Exception("Missing hazard toggle action");
        uint foregroundPid;
        GetWindowThreadProcessId(GetForegroundWindow(), out foregroundPid);
        if (foregroundPid == System.Diagnostics.Process.GetCurrentProcess().Id)
            throw new Exception("Game owns real desktop foreground");
        return "PASS: " + count + " hazard cues loaded and silent in menu; Ctrl+F2 registered; actual desktop foreground belongs to another process. Unity isFocused=" + Application.isFocused;
    }
}
