using System;
using System.Collections;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Audio;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;

// Gameplay integration check. Temporarily opens a modal root and simulates app focus loss;
// restores both before returning. Run with debug-game.ps1 -Command probe -ProbeSource ...
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var nav = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        if (!(bool)nav.GetProperty("Active", Static).GetValue(null, null))
            throw new InvalidOperationException("Run in active gameplay.");
        var wall = assembly.GetType("InkboundAccess.Exploration.WallToneSystem");
        var tick = wall.GetMethod("Tick", Static);
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel")
            .GetField("Application", Static).GetValue(null);
        var audio = (AudioManager)typeof(Plugin).GetField("Audio", Static).GetValue(null);
        var records = (IDictionary)typeof(AudioManager).GetField("_sounds", Instance).GetValue(audio);
        Action<bool> check = muted =>
        {
            foreach (string id in new[] { "WallNorth", "WallSouth", "WallEast", "WallWest" })
            {
                object record = records[id];
                var sound = (AudioSound)record.GetType().GetField("Sound", Instance).GetValue(record);
                if (!sound.IsPlaying || !sound.Looping || sound.Pitch != 1 || (muted && sound.Volume != 0))
                    throw new InvalidOperationException("Unexpected loop state: " + id);
            }
            if ((bool)wall.GetField("_failed", Static).GetValue(null))
                throw new InvalidOperationException("Wall tones failed.");
        };
        tick.Invoke(null, null);
        check(false);
        var focus = UIManager.Instance.FocusedWidget;
        try
        {
            var panel = new Dialog("probe:walltones:modal") { Layer = 9999 };
            panel.AddChild(new StaticText("probe:walltones:text"));
            UIManager.Instance.Add(panel, announce: false);
            tick.Invoke(null, null);
            check(true);
        }
        finally
        {
            UIManager.Instance.Remove("probe:walltones:modal", destroy: true, announce: false);
            focus.Focus(announce: false);
        }
        bool appFocus = app.Input.AppHasFocus;
        try
        {
            app.Input.AppHasFocus = false;
            tick.Invoke(null, null);
            check(true);
        }
        finally { app.Input.AppHasFocus = appFocus; }
        tick.Invoke(null, null);
        check(false);
        return "PASS: all four loops, menu mute, focus-loss mute, resume; original focus restored.";
    }
}
