using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using InkboundAccess;
using ShinyShoe;
using UnityEngine;

// Read-only regression check for the prologue save after the first Nib & Bin conversation.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    public static string Run()
    {
        var model = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var app = (ClientApplicationState)model.GetField("Application", Static).GetValue(null);
        var included = new HashSet<int>();
        foreach (object item in (IEnumerable)model.GetMethod("Collect", Static).Invoke(null, new object[] { null }))
            included.Add((int)item.GetType().GetField("Id").GetValue(item));
        var report = new StringBuilder();
        int checks = 0;
        app.GetAppViewersDBRo().TryGetViewersRo<IDataViewerInteractable>(out var interactables);
        foreach (var viewer in interactables)
        {
            var c = viewer as WorldInteractableController;
            if (c == null) continue;
            bool? expected = null;
            if (c.name == "NibBin_Prologue_1(Clone)") expected = false;
            if (c.name == "NibBin_Prologue_2(Clone)") expected = true;
            if (c.name == "ChunkChoice_Void_IntroBoss_Interactable_Prefab(Clone)") expected = false;
            if (c.name == "CombatStart_Interactable_Prefab(Clone)") expected = true;
            if (!expected.HasValue) continue;
            bool actual = included.Contains(c.EntityHandle.Handle);
            report.AppendLine(c.name + " included=" + actual);
            if (actual != expected.Value) throw new Exception("Visibility regression: " + c.name + " expected=" + expected);
            checks++;
        }
        if (checks != 4) throw new Exception("Expected four prologue regression objects; found " + checks);
        return "Passed " + checks + " live visibility checks.\n" + report;
    }
}
