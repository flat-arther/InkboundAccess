using System;
using System.Reflection;
using System.Text;
using InkboundAccess;
using ShinyShoe;

public static class InkboundProbe
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var nav = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel").GetField("Application", Flags).GetValue(null);
        var report = new StringBuilder();
        foreach (var name in new[] { "Position", "PlayerPosition", "InCombat", "Aiming", "CursorSettled" })
            report.AppendLine(name + "=" + nav.GetProperty(name, Flags).GetValue(null, null));
        var setting = nav.GetField("_polar", Flags).GetValue(null);
        report.AppendLine("Polar=" + setting.GetType().GetProperty("Value").GetValue(setting, null));
        var world = app.WorldClient.GetPredictedWorldStateRo();
        foreach (var handle in world.GetWorldBoardDBRo().GetEntityInWorlds())
        {
            if (!app.GetAppViewersDBRo().TryGetViewer<IDataViewerEntityGeneral>(handle, out var viewer)) continue;
            if (viewer is WorldInteractableController c)
                report.AppendLine(handle + " " + c.name + " pos=" + world.GetWorldBoardDBRo().GetEntityPosition(handle)
                    + " available=" + c.CanInteract + " summoned=" + c.IsSummoned);
        }
        return report.ToString();
    }
}
