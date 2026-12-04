using System;
using System.Collections;
using System.Reflection;
using System.Text;
using InkboundAccess;
using InkboundAccess.Audio;

// Read-only world/audio snapshot; no movement, interactions, casts or turn advancement.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    public static string Run()
    {
        var type = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.SonarSystem");
        int candidates = (int)type.GetProperty("CandidateCount", Static).GetValue(null, null);
        int pings = (int)type.GetProperty("PingCount", Static).GetValue(null, null);
        var sources = (IDictionary)type.GetField("Sources", Static).GetValue(null);
        var audio = (AudioManager)typeof(Plugin).GetField("Audio", Static).GetValue(null);
        var voices = (IDictionary)typeof(AudioManager).GetField("_voices", Instance).GetValue(audio);
        var text = new StringBuilder("candidates=" + candidates + " pings=" + pings + " voices=" + voices.Count + "\n");
        foreach (string profileName in new[] { "_combat", "_exploration" })
        {
            object profile = type.GetField(profileName, Static).GetValue(null);
            foreach (string field in new[] { "Enabled", "SelectedOnly" })
            {
                object setting = profile.GetType().GetField(field, Instance).GetValue(profile);
                text.AppendLine(profileName + "." + field + "=" + setting.GetType().GetProperty("Value").GetValue(setting, null));
            }
        }
        foreach (DictionaryEntry entry in sources)
        {
            var source = entry.Value;
            var item = source.GetType().GetField("Item", Instance).GetValue(source);
            text.AppendLine(entry.Key + " " + item.GetType().GetField("Name").GetValue(item) + " cue="
                + source.GetType().GetField("Cue", Instance).GetValue(source)
                + " autoInCombat=" + type.GetMethod("AutomaticCategoryAllowed", Static).Invoke(null, new object[] { item, true })
                + " autoOutOfCombat=" + type.GetMethod("AutomaticCategoryAllowed", Static).Invoke(null, new object[] { item, false }));
        }
        foreach (DictionaryEntry entry in voices)
        {
            var sound = (AudioSound)entry.Value.GetType().GetField("Sound").GetValue(entry.Value);
            text.AppendLine(entry.Key + " playing=" + sound.IsPlaying + " volume=" + sound.Volume
                + " pan=" + sound.Pan + " pitch=" + sound.Pitch);
        }
        return text.ToString();
    }
}
