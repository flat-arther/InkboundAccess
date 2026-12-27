using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using FixedPointy;
using InkboundAccess;
using InkboundAccess.Diagnostics;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

// Read-only: compare native hit testing with the reconstructed audio footprint.
public static class InkboundQuery
{
    const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type Mod(string name) => typeof(Plugin).Assembly.GetType("InkboundAccess." + name, true);
    static object Field(object value, string name) => value.GetType().GetField(name, Members).GetValue(value);
    static object StaticField(Type type, string name) => type.GetField(name, Members).GetValue(null);
    static object Property(Type type, string name) => type.GetProperty(name, Members).GetValue(null, null);
    static object Position(FixVec2 p) => DevContext.Object("x", p.X.ToFloat(), "y", p.Y.ToFloat());
    static object Shape(object shape)
    {
        var center = Field(shape, "Center"); var end = Field(shape, "End");
        return DevContext.Object("kind", Field(shape, "Kind").ToString(),
            "centerX", Field(center, "X"), "centerY", Field(center, "Z"),
            "endX", Field(end, "X"), "endY", Field(end, "Z"),
            "inner", Field(shape, "Inner"), "outer", Field(shape, "Outer"), "width", Field(shape, "Width"));
    }
    public static object Run()
    {
        var nav = Mod("Exploration.NavigationCursor");
        var audio = Mod("Exploration.HazardAudioSystem");
        var current = (WorldState.IReadonly)Property(nav, "World");
        var local = (EntityHandle)Property(nav, "Player");
        var center = (FixVec2)Property(nav, "AudioCenter");
        var world = new WorldState();
        DevContext.App.WorldClient.GetPredictedWorldStateCopy(world);
        world.GetWorldBoardDB().SetEntityPosition(local, center);
        var zones = (IEnumerable)Mod("Combat.ThreatZones").GetMethod("Collect", Members).Invoke(null, new object[] { world, local });
        var rows = new List<object>();
        foreach (object zone in zones)
        {
            var owner = (EntityHandle)Field(zone, "Owner");
            var intent = Field(zone, "Intent");
            var ability = (Data.AbilityData)Field(intent, "Ability");
            var info = ability.GetTargetInfo();
            var shape = Field(zone, "Shape");
            var covers = shape == null ? false : (bool)Mod("Exploration.TelegraphBoundary").GetMethod("ContainsFootprint", Members)
                .Invoke(null, new object[] { world, owner, local, info, shape, center });
            rows.Add(DevContext.Object("owner", owner.Handle, "ability", ability.Guid,
                "name", Mod("Combat.IncomingThreats").GetMethod("SourceName", Members).Invoke(null, new object[] { owner, world }),
                "ownerPosition", Position(world.GetWorldBoardDBRo().GetEntityPosition(owner)),
                "target", Position((FixVec2)Field(zone, "Target")), "mode", info.GetRangeMode().ToString(),
                "min", info.GetRangeRo().GetMinRange().ToFloat(), "max", info.GetRangeRo().GetMaxRange().ToFloat(),
                "width", info.GetWidth().ToFloat(), "nativeHits", Field(intent, "Hits"), "footprintHits", covers,
                "shape", shape == null ? null : Shape(shape)));
        }
        return DevContext.Object("player", Position(current.GetWorldBoardDBRo().GetEntityPosition(local)),
            "cursor", Position((FixVec2)Property(nav, "Position")), "audioCenter", Position(center),
            "followCursor", Property(nav, "FollowCursor"), "active", Property(nav, "Active"),
            "audioInside", StaticField(audio, "_inside"), "audioFailed", StaticField(audio, "_failed"),
            "radius", current.GetUnitCombatDBRo().GetTargetingRadius(local).ToFloat(), "threats", rows,
            "nearby", Sweep(world, local, center));
    }

    static object Sweep(WorldState world, EntityHandle local, FixVec2 center)
    {
        var zones = new List<object>();
        foreach (object zone in (IEnumerable)Mod("Combat.ThreatZones").GetMethod("Collect", Members)
            .Invoke(null, new object[] { world, local })) zones.Add(zone);
        var boundary = Mod("Exploration.TelegraphBoundary");
        var field = Activator.CreateInstance(Mod("Exploration.HazardField"), true);
        Mod("Exploration.HazardAudioSystem").GetMethod("CollectField", Members)
            .Invoke(null, new object[] { world, local, center, field, null, false });
        var contains = field.GetType().GetMethod("Contains", Members);
        var point = Mod("Exploration.ZoneBoundary+Point");
        var danger = Mod("Combat.ThreatZones").GetMethod("DangerAt", Members);
        int clear = 0, unsafeArrivals = 0;
        var mismatches = new List<object>(); int tested = 0, missed = 0;
        // Move only the independent world copy; the real player and saved run stay untouched.
        for (int x = -6; x <= 6; x++) for (int y = -6; y <= 6; y++)
        {
            var position = center + new FixVec2(Fix.Ratio(x, 2), Fix.Ratio(y, 2));
            world.GetWorldBoardDB().SetEntityPosition(local, position);
            var sample = Activator.CreateInstance(point, Members, null,
                new object[] { (double)position.X.ToFloat(), (double)position.Y.ToFloat() }, null);
            if (!(bool)contains.Invoke(field, new[] { sample }))
            {
                clear++;
                if ((bool)danger.Invoke(null, new object[] { world, local, position })) unsafeArrivals++;
            }
            foreach (object zone in zones)
            {
                var owner = (EntityHandle)Field(zone, "Owner");
                var info = ((Data.AbilityData)Field(Field(zone, "Intent"), "Ability")).GetTargetInfo();
                if (info.GetRangeMode() == RangeMode.TeamImmediate) continue;
                var target = (FixVec2)Field(zone, "Target");
                bool ground = (bool)zone.GetType().GetProperty("Ground", Members).GetValue(zone, null);
                object[] args = { world, owner, info, target, null };
                if (!(bool)boundary.GetMethod(ground ? "TryGroundShape" : "TryShape", Members).Invoke(null, args)) continue;
                bool geometry = (bool)boundary.GetMethod("ContainsFootprint", Members)
                    .Invoke(null, new object[] { world, owner, local, info, args[4], position });
                bool native = AIIntentUISystemHelper.HasPredictedTargetInRange(world, owner, local, info, target);
                tested++;
                if (native && !geometry)
                {
                    missed++;
                    if (mismatches.Count < 12) mismatches.Add(DevContext.Object("owner", owner.Handle,
                        "mode", info.GetRangeMode().ToString(), "position", Position(position), "shape", Shape(args[4])));
                }
            }
        }
        return DevContext.Object("tested", tested, "missedHits", missed, "examples", mismatches,
            "audioClear", clear, "dangerousOnArrival", unsafeArrivals);
    }
}
