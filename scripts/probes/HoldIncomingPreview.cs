using System;
using System.Reflection;
using InkboundAccess;
using ShinyShoe;

// Temporal regression fixture. Run ReleaseIncomingPreview.Run even if the follow-up check fails.
public static class InkboundProbe
{
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel").GetField("Application", flags).GetValue(null);
        if (!app.CombatPreviewState.SimulationIsEnabled) throw new Exception("Expected previews enabled before temporal fixture");
        app.CombatPreviewState.SimulationIsEnabled = false;
        assembly.GetType("InkboundAccess.Combat.IncomingThreats").GetMethod("Request", flags).Invoke(null, new object[] { false, true });
        return "Held native preview execution; automatic summary requested. Restore with ReleaseIncomingPreview.";
    }
}
