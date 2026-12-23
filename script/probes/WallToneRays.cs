using System;
using System.Reflection;
using System.Text;
using FixedPointy;
using InkboundAccess;
using ShinyShoe;
using ShinyShoe.Ares;

// Read-only walltone geometry snapshot, including small hypothetical offsets east.
public static class InkboundProbe
{
    public static string Run()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var assembly = typeof(Plugin).Assembly;
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel")
            .GetField("Application", flags).GetValue(null);
        var cursor = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var center = (FixVec2)cursor.GetProperty("AudioCenter", flags).GetValue(null, null);
        var nav = app.GetWorldClientRo().GetNavigationRo();
        var world = app.GetWorldClientRo().GetPredictedWorldStateRo();
        var player = app.GetNetworkRo().LocalEntityHandleInWorld;
        var surfaceGain = assembly.GetType("InkboundAccess.Exploration.WallToneSystem").GetMethod("SurfaceGain", flags);
        var text = new StringBuilder();
        text.AppendLine("Player=" + cursor.GetProperty("PlayerPosition", flags).GetValue(null, null)
            + " Center=" + center + " FollowCursor=" + cursor.GetProperty("FollowCursor", flags).GetValue(null, null));
        var directions = new[] { new FixVec2(Fix.Zero, Fix.One), new FixVec2(Fix.Zero, -Fix.One),
            new FixVec2(Fix.One, Fix.Zero), new FixVec2(-Fix.One, Fix.Zero) };
        var names = new[] { "N", "S", "E", "W" };
        foreach (var testOrigin in new[] { new FixVec2(18.897461f.ToFix(), (-10.563232f).ToFix()),
            new FixVec2(18.897461f.ToFix(), (-9.532959f).ToFix()) })
        {
            for (int i = 0; i < 2; i++)
            {
                var end = testOrigin + directions[i] * .1f.ToFix();
                bool ok = WorldEngineHelper.TestMoveEntityPosition(player, testOrigin, end, .05f.ToFix(),
                    nav, world.GetWorldBoardDBRo(), out var actual);
                text.AppendLine("Previous graze origin=" + testOrigin + " dir=" + names[i] + " ok=" + ok
                    + " actual=" + actual + " progress=" + (actual - testOrigin).Dot(directions[i]).ToFloat());
            }
        }
        for (int i = 0; i < 4; i++)
        {
            foreach (float step in new[] { .1f, .5f, 1f })
            {
                var requested = center + directions[i] * step.ToFix();
                bool ok = WorldEngineHelper.TestMoveEntityPosition(player, center, requested,
                    .05f.ToFix(), nav, world.GetWorldBoardDBRo(), out var actual);
                var delta = actual - center;
                text.AppendLine("Move " + names[i] + " step=" + step + " ok=" + ok
                    + " actual=" + actual + " delta=" + delta + " progress=" + delta.Dot(directions[i]).ToFloat());
            }
        }
        foreach (float offset in new[] { 0f, .025f, .05f, .1f })
        {
            var origin = center + new FixVec2(offset.ToFix(), Fix.Zero);
            bool sampled = nav.GetClosestPointOnNavMesh(origin, 4.572f.ToFix(), out var nearest);
            text.AppendLine("Origin=" + origin + " Sample=" + sampled + " nearest=" + nearest
                + " snapDistance=" + (nearest - origin).GetMagnitude().ToFloat());
            for (int i = 0; i < 4; i++)
            {
                var end = origin + directions[i] * 4.572f.ToFix();
                var hit = new RaycastResult();
                bool blocked = nav.Raycast(nearest, end, ref hit);
                object facing = surfaceGain == null || !blocked ? null : surfaceGain.Invoke(null,
                    new object[] { directions[i].X.ToFloat(), directions[i].Y.ToFloat(), hit.Normal.X.ToFloat(), hit.Normal.Y.ToFloat() });
                text.AppendLine(names[i] + " blocked=" + blocked + " hit=" + hit.Hit
                    + " pos=" + hit.Position + " delta=" + (hit.Position - origin)
                    + " distance=" + (hit.Position - origin).GetMagnitude().ToFloat() + " normal=" + hit.Normal
                    + " surfaceGain=" + facing);
            }
        }
        return text.ToString();
    }
}
