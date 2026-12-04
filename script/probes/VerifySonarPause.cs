using System;
using System.Collections;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Audio;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using ShinyShoe;

// Temporarily covers Game View and tests focus loss; restores UI and app state without moving the player.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var system = assembly.GetType("InkboundAccess.Exploration.SonarSystem");
        var model = assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var app = (ClientApplicationState)model.GetField("Application", Static).GetValue(null);
        var audio = (AudioManager)typeof(Plugin).GetField("Audio", Static).GetValue(null);
        var voices = (IDictionary)typeof(AudioManager).GetField("_voices", Instance).GetValue(audio);
        var tick = system.GetMethod("Tick", Static);
        var focused = UIManager.Instance.FocusedWidget;
        Action checkSilent = () => {
            foreach (DictionaryEntry entry in voices)
                if (((string)entry.Key).StartsWith("sonar:")) throw new Exception("Sonar voice survived suspension");
        };
        try
        {
            var modal = new Dialog("probe:sonar:modal") { Layer = 9999 };
            modal.AddChild(new StaticText("probe:sonar:text"));
            UIManager.Instance.Add(modal, announce: false);
            tick.Invoke(null, null); checkSilent();
        }
        finally
        {
            UIManager.Instance.Remove("probe:sonar:modal", destroy: true, announce: false);
            focused.Focus(announce: false);
        }
        tick.Invoke(null, null);
        bool appFocus = app.Input.AppHasFocus;
        try { app.Input.AppHasFocus = false; tick.Invoke(null, null); checkSilent(); }
        finally { app.Input.AppHasFocus = appFocus; }
        tick.Invoke(null, null);
        if ((int)system.GetProperty("CandidateCount", Static).GetValue(null, null) == 0)
            throw new Exception("Sonar did not rebuild candidates on resume");
        return "PASS: menu and app-focus suspension release all sonar voices; resume rebuilds world candidates; original UI restored.";
    }
}
