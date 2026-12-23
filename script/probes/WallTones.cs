using System;
using System.Collections;
using System.Reflection;
using System.Text;
using InkboundAccess;
using InkboundAccess.Audio;

// Read-only runtime diagnostics: center selection, computed gains, and actual loop state.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var nav = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var walls = assembly.GetType("InkboundAccess.Exploration.WallToneSystem");
        var text = new StringBuilder();
        foreach (string property in new[] { "Active", "InCombat", "FollowCursor", "Position", "PlayerPosition", "AudioCenter" })
            text.AppendLine(property + "=" + nav.GetProperty(property, Static).GetValue(null, null));
        text.AppendLine("Failed=" + walls.GetField("_failed", Static).GetValue(null));
        var volumes = (float[])walls.GetField("Volumes", Static).GetValue(null);
        text.AppendLine("Computed N/S/E/W=" + string.Join(",", volumes));
        text.AppendLine("CursorMode=" + walls.GetProperty("CursorMode", Static).GetValue(null, null));
        text.AppendLine("Clearance N/S/E/W=" + string.Join(",", (float[])walls.GetField("Distances", Static).GetValue(null)));
        var audio = (AudioManager)typeof(Plugin).GetField("Audio", Static).GetValue(null);
        var records = (IDictionary)typeof(AudioManager).GetField("_sounds", Instance).GetValue(audio);
        foreach (string id in new[] { "WallNorth", "WallSouth", "WallEast", "WallWest" })
        {
            object record = records[id];
            if (record == null) { text.AppendLine(id + " MISSING"); continue; }
            var sound = (AudioSound)record.GetType().GetField("Sound", Instance).GetValue(record);
            text.AppendLine(id + " playing=" + sound.IsPlaying + " loop=" + sound.Looping
                + " pan=" + sound.Pan + " gain=" + sound.Volume + " pitch=" + sound.Pitch);
        }
        return text.ToString();
    }
}
