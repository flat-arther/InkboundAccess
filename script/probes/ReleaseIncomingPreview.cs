using System;
using System.Reflection;
using InkboundAccess;
using ShinyShoe;

public static class InkboundProbe
{
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel").GetField("Application", flags).GetValue(null);
        app.CombatPreviewState.SimulationIsEnabled = true;
        bool pending = (bool)assembly.GetType("InkboundAccess.Combat.IncomingThreats").GetField("_requested", flags).GetValue(null);
        return "Restored native preview execution. Request still pending=" + pending;
    }
}
