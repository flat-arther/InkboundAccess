using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Logging;
using InkboundAccess;
using InkboundAccess.Events;
using InkboundAccess.Input;
using InkboundAccess.Localization;
using InkboundAccess.UI;
using InkboundAccess.UI.Widgets;
using UnityEngine.InputSystem;
using Data = ShinyShoe.Ares.SharedSOs;
using InputBinding = InkboundAccess.Input.InputBinding;

// Installed implementation, real widget dispatch, no Unity launch or speech backend initialization.
public static class BindingArtworkChecks
{
    private static readonly BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        checks++;
    }

    private static Data.AbilityData Ability(string id)
    {
        var data = (Data.AbilityData)FormatterServices.GetUninitializedObject(typeof(Data.AbilityData));
        typeof(Data.BaseData).GetField("id", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(data, id);
        return data;
    }

    public static string Run(string pluginDir)
    {
        var log = new ManualLogSource("ArtworkChecks");
        typeof(Plugin).GetField("Log", Static).SetValue(null, log);
        var speech = new List<string>();
        log.LogEvent += (sender, e) => { string text = e.Data.ToString(); if (text.StartsWith("Say: ")) speech.Add(text.Substring(5)); };
        var localization = typeof(LocalizationManager);
        localization.GetField("_root", Static).SetValue(null, System.IO.Path.Combine(pluginDir, "assets", "locale"));
        localization.GetMethod("LoadLanguage", Static).Invoke(null, new[] { (object)"en-US", localization.GetField("_fallbackTables", Static).GetValue(null) });
        Message.LocalizationResolver = LocalizationManager.Get;
        var artwork = typeof(Plugin).Assembly.GetType("InkboundAccess.Screens.BindingArtwork");
        var describe = artwork.GetMethod("Describe", Static);
        var bind = artwork.GetMethod("Bind", Static);
        var select = artwork.GetMethod("UsesAlternateAsset", Static);
        var baseData = Ability("c1MVGCPC");
        var ascension = Ability("XTAUetqg");
        string Text(Data.AbilityData data, bool alternate) => (string)describe.Invoke(null, new object[] { data, alternate });
        Check(Text(baseData, false) == Loc.T("artwork.binding.c1MVGCPC"), "Base binding mismatch");
        Check(Text(baseData, true) == Loc.T("artwork.binding.c1MVGCPC.alternate"), "Alternate binding mismatch");
        Check(Text(ascension, false) == Loc.T("artwork.binding.XTAUetqg"), "Ascension used base art");
        Check(Text(Ability("unknown"), false) == Loc.T("artwork.unavailable"), "Missing description fallback");
        Check(Text(Ability("AA2ASNnV"), true) == Loc.T("artwork.unavailable"), "Missing alternate silently used base art");
        const string alternateAddress = "guid[alternate]";
        bool Select(string requested, string assigned) => (bool)select.Invoke(null, new object[] { requested, assigned, alternateAddress });
        Check(Select(alternateAddress, "base"), "Pending alternate waited for image loading");
        Check(!Select("guid[base]", "alternate"), "Stale assigned sprite overrode pending base art");
        Check(Select("", "alternate") && !Select("", "base"), "Assigned sprite identity mismatch");

        var manager = new UIManager();
        var root = new Panel("artwork");
        var row = root.Add(new TreeItem("binding"));
        var details = row.Add(new StaticText("details"));
        var unrelated = root.Add(new Button("unrelated"));
        int stats = 0;
        root.Bind(new InputBinding { Id = "Stats", Key = Key.F2, AllowRepeat = false, Action = e => { stats++; e.Prevent(); } });
        Data.AbilityData current = baseData;
        bool alternate = false;
        bind.Invoke(null, new object[] { row, (Func<Data.AbilityData>)(() => current), (Func<bool>)(() => alternate), null, null });
        row.Expand(silent: true, skipAnnouncement: true);
        manager.Add(root, announce: false, focusTarget: details);
        void Send(bool repeat = false, InputPhase phase = InputPhase.Press)
        {
            var input = new InputEvent();
            foreach (var pair in new[] { ("Key", (object)Key.F2), ("Phase", (object)phase), ("IsRepeat", (object)repeat) })
                typeof(InputEvent).GetProperty(pair.Item1).SetValue(input, pair.Item2);
            manager.Dispatch(input);
        }
        Send();
        Check(stats == 1 && speech.Count == 0, "F2 should retain stats behavior on bindings");
        Check(manager.FocusedWidget == details, "Buffer registration moved focus");
        Send(true); Send(false, InputPhase.Release);
        Check(speech.Count == 0 && stats == 1, "Repeat or release ran stats");
        current = ascension; alternate = true;
        Send();
        Check(stats == 2 && speech.Count == 0, "Artwork must not be spoken through F2");
        manager.SetFocus(unrelated, announce: false); Send();
        Check(stats == 3 && speech.Count == 0, "Stats unavailable outside binding context");
        current = null;
        manager.SetFocus(details, announce: false); Send();
        Check(stats == 4 && speech.Count == 0, "Departed binding blocked stats");
        manager.Clear();
        return checks + " binding artwork checks passed";
    }
}
