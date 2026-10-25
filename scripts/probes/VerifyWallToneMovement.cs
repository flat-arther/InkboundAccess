using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using FixedPointy;
using InkboundAccess;
using ShinyShoe;
using ShinyShoe.Ares;
using Volatile;

// Prologue regression: predicted clearance, cursor geometry, and physics state isolation.
public static class InkboundProbe
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var app = (ClientApplicationState)assembly.GetType("InkboundAccess.Exploration.WorldModel")
            .GetField("Application", Flags).GetValue(null);
        var world = app.GetWorldClientRo().GetPredictedWorldStateRo();
        var physics = (VoltWorld)world.GetPhysicsRo().GetType().GetField("physicsSystemImpl", Flags).GetValue(world.GetPhysicsRo());
        var player = app.GetNetworkRo().LocalEntityHandleInWorld;
        var before = world.GetWorldBoardDBRo().GetEntityPosition(player);
        var properties = new[] { "Position", "Angle", "LinearVelocity", "AngularVelocity", "Force", "Torque",
            "Mass", "Inertia", "InvMass", "InvInertia", "BiasVelocity", "BiasRotation" };
        var states = new Dictionary<VoltBody, object[]>();
        foreach (var body in physics.Bodies)
        {
            var values = new object[properties.Length];
            for (int i = 0; i < values.Length; i++) values[i] = typeof(VoltBody).GetProperty(properties[i], Flags).GetValue(body, null);
            states.Add(body, values);
        }
        var contactsBefore = new List<EntityHandle>();
        world.GetPhysicsRo().OverlapPointCollision2D(before, contactsBefore);
        var oldTime = physics.DeltaTime;
        var measure = assembly.GetType("InkboundAccess.Exploration.MovementPrediction").GetMethod("Measure", Flags);
        var text = new StringBuilder();
        var clock = Stopwatch.StartNew();
        int queries = 0;
        Action<string, float, float, float, float, float, float> check = (label, x, z, dx, dz, min, max) =>
        {
            float actual = (float)measure.Invoke(null, new object[] {
                new FixVec2(x.ToFix(), z.ToFix()), new FixVec2(dx.ToFix(), dz.ToFix()), 4.572f });
            queries++;
            if (actual < min || actual > max)
                throw new InvalidOperationException(label + ": expected " + min + ".." + max + " meters, got " + actual);
            text.AppendLine("PASS " + label + " clearance=" + actual);
        };
        check("Blocked south edge", 28.504639f, -8.701416f, 0, -1, 0, .05f);
        check("Mostly sideways east slide still reads a nearby obstruction", 28.504639f, -8.701416f, 1, 0, 0, .5f);
        check("Open north", 28.504639f, -8.701416f, 0, 1, 4, 4.572f);
        check("Old north grazing ray does not block walking", 18.897461f, -10.563232f, 0, 1, 2, 4.572f);
        check("Old south grazing ray does not block immediately", 18.897461f, -9.532959f, 0, -1, .5f, 4.572f);
        check("West wall", 18.897461f, -9.532959f, -1, 0, 0, .5f);
        check("South ahead while on east edge", 28.55957f, -8.20752f, 0, -1, .1f, 1);
        check("East remains obstructed on edge", 28.55957f, -8.20752f, 1, 0, 0, .5f);
        check("Near south wall", 26.53833f, -8.499268f, 0, -1, .1f, .4f);
        check("At south wall", 34.421875f, -6.000977f, 0, -1, 0, .05f);
        check("East wall ahead", 34.421875f, -6.000977f, 1, 0, 1.3f, 1.9f);
        // Along the straight north boundary, this diagonal request loses about
        // 6% of its forward component every step. The old 5% rule rejected it;
        // the full walk should follow the boundary within the allowed envelope.
        float diagonalLength = (float)Math.Sqrt(1 + .25f * .25f);
        check("Shallow wall slide remains open over the whole walk", 11.063232f, -3.900635f,
            1 / diagonalLength, .25f / diagonalLength, 4.5f, 4.572f);
        clock.Stop();
        var cursor = assembly.GetType("InkboundAccess.Exploration.WallToneSystem").GetMethod("CursorDistance", Flags);
        float geometric = (float)cursor.Invoke(null, new object[] { new FixVec2(18.897461f.ToFix(), (-10.563232f).ToFix()),
            new FixVec2(Fix.Zero, Fix.One), 4.572f });
        if (geometric < .8f || geometric > 1.1f) throw new InvalidOperationException("Cursor geometry changed: " + geometric);
        text.AppendLine("PASS cursor keeps geometric boundary distance=" + geometric);
        if (world.GetWorldBoardDBRo().GetEntityPosition(player) != before || physics.DeltaTime != oldTime)
            throw new InvalidOperationException("Prediction changed player position or physics timing.");
        foreach (var entry in states)
            for (int i = 0; i < properties.Length; i++)
                if (!Equals(entry.Value[i], typeof(VoltBody).GetProperty(properties[i], Flags).GetValue(entry.Key, null)))
                    throw new InvalidOperationException("Prediction changed " + entry.Key.EntityHandle + " " + properties[i]);
        var contactsAfter = new List<EntityHandle>();
        world.GetPhysicsRo().OverlapPointCollision2D(before, contactsAfter);
        if (!new HashSet<EntityHandle>(contactsBefore).SetEquals(contactsAfter))
            throw new InvalidOperationException("Prediction changed collision broadphase results.");
        text.AppendLine("PASS all body states, position, physics timing and collision query restored");
        text.AppendLine("Mean prediction query: " + (clock.Elapsed.TotalMilliseconds / queries).ToString("F3") + " ms (includes reflection/JIT)");
        return text.ToString();
    }
}
