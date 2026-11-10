using System;
using System.Collections;
using System.Reflection;
using System.Text;
using InkboundAccess;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;

public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    public static string Run()
    {
        var model = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var app = (ClientApplicationState)model.GetField("Application", Static).GetValue(null);
        if (app == null) return "No world";
        var world = app.WorldClient.GetPredictedWorldStateRo();
        var viewers = app.GetAppViewersDBRo();
        var report = new StringBuilder();
        foreach (var handle in world.GetWorldBoardDBRo().GetEntityInWorlds())
        {
            if (!viewers.TryGetViewer<IDataViewerEntityGeneral>(handle, out var viewer)) continue;
            report.AppendLine(handle + " " + viewer.GetType().Name + " visible=" + viewer.GetEntityVisible());
            if (!(viewer is WorldInteractableController c)) continue;
            report.AppendLine("  " + c.name + " state=" + typeof(WorldInteractableController).GetField("currentState", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(c)
                + " override=" + typeof(WorldInteractableController).GetField("visualOverrideState", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(c)
                + " canInteract=" + c.CanInteract + " hiddenCombat=" + c.IsHiddenForCombat
                + " dismissed=" + c.IsDismissedAndHiding + " hiding=" + c.InteractableControllerExtension?.IsHiding
                + " summonable=" + c.CanBeSummoned + " summoned=" + c.IsSummoned
                + " body=" + c.BodyVisual?.name + " active=" + c.BodyVisual?.gameObject.activeInHierarchy);
            foreach (var r in c.GetComponentsInChildren<Renderer>(true))
                report.AppendLine("    " + r.name + " " + r.GetType().Name + " enabled=" + r.enabled
                    + " active=" + r.gameObject.activeInHierarchy + " scale=" + r.transform.lossyScale);
        }
        report.AppendLine("SCANNER:");
        foreach (object item in (IEnumerable)model.GetMethod("Collect", Static).Invoke(null, new object[] { null }))
            report.AppendLine(item.GetType().GetField("Id").GetValue(item) + " " + item.GetType().GetField("Name").GetValue(item));
        return report.ToString();
    }
}
