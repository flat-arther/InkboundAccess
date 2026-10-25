using System;
using System.Reflection;
using System.Text;
using FixedPointy;
using InkboundAccess;
using ShinyShoe;
using ShinyShoe.Ares;

// Compact diagnostic for sampling several positions along a wall.
public static class InkboundProbe
{
    public static string Run()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var assembly = typeof(Plugin).Assembly;
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel")
            .GetField("Application", flags).GetValue(null);
        var world = app.GetWorldClientRo().GetPredictedWorldStateRo();
        var nav = app.GetWorldClientRo().GetNavigationRo();
        var player = app.GetNetworkRo().LocalEntityHandleInWorld;
        var origin = world.GetWorldBoardDBRo().GetEntityPosition(player);
        var tones = (float[])assembly.GetType("InkboundAccess.Exploration.WallToneSystem").GetField("Volumes", flags).GetValue(null);
        var text = new StringBuilder("P=" + origin + " tones=" + string.Join(",", tones));
        var dirs = new[] { new FixVec2(Fix.Zero, Fix.One), new FixVec2(Fix.Zero, -Fix.One),
            new FixVec2(Fix.One, Fix.Zero), new FixVec2(-Fix.One, Fix.Zero) };
        var names = new[] { "N", "S", "E", "W" };
        for (int i = 0; i < 4; i++)
        {
            var hit = new RaycastResult();
            bool hasHit = nav.Raycast(origin, origin + dirs[i] * 4.572f.ToFix(), ref hit);
            WorldEngineHelper.TestMoveEntityPosition(player, origin, origin + dirs[i] * .1f.ToFix(),
                .05f.ToFix(), nav, world.GetWorldBoardDBRo(), out var actual);
            text.Append("; " + names[i] + " ray=" + (hasHit ? (hit.Position - origin).GetMagnitude().ToFloat().ToString() : "clear")
                + " normal=" + hit.Normal + " move=" + (actual - origin));
        }
        return text.ToString();
    }
}
