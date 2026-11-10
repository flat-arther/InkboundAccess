using System;
using System.Collections.Generic;
using System.Reflection;
using InkboundAccess;
using ShinyShoe;
using ShinyShoe.Ares;

// Run while the player has control in combat. Only copied prediction flags are changed.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var type = assembly.GetType("InkboundAccess.Combat.IncomingThreats");
        var model = assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var app = (ClientApplicationState)model.GetField("Application", Static).GetValue(null);
        var saved = new Dictionary<FieldInfo, object>();
        foreach (var field in type.GetFields(Static)) if (!field.IsLiteral && !field.IsInitOnly) saved[field] = field.GetValue(null);
        var world = app.WorldClient.GetPredictedWorldStateRo();
        var local = app.Network.LocalEntityHandleInWorld;
        var state = new CombatPreviewSystem.State { SimulationIsEnabled = true, IsInCombat = true, IsPlayerTurn = true,
            CanSimulate = false, MaxSimulationFrequencyMs = 0, TriggerAbilitySimulationUpdate = true };
        state.TriggerStopwatch.Start();
        var comps = new CombatPreviewSystem.Components { networkRo = app.Network, worldStateRo = world,
            predictedWorldStateRo = world, combatPrediction = state };
        var schedule = type.GetMethod("Schedule", Static);
        var restore = type.GetMethod("RestoreBindingPreview", Static);
        try
        {
            type.GetMethod("Request", Static).Invoke(null, new object[] { false, false });
            // Simulate a wait much longer than the old three-second cutoff without blocking Unity.
            type.GetField("_requestedAt", Static).SetValue(null, UnityEngine.Time.unscaledTime - 30f);
            type.GetField("_waitingSpoken", Static).SetValue(null, true);
            type.GetMethod("Tick", Static).Invoke(null, null);
            Check((bool)type.GetField("_requested", Static).GetValue(null), "A long wait abandoned the request");
            var args = new object[] { comps, false };
            schedule.Invoke(null, args);
            Check(!(bool)args[1] && state.TriggerAbilitySimulationUpdate && !state.TriggerTurnPhaseSimulationUpdate,
                "Unready simulation flags were changed");
            state.CanSimulate = true;
            schedule.Invoke(null, args);
            Check((bool)args[1] && state.TriggerTurnPhaseSimulationUpdate && !state.TriggerAbilitySimulationUpdate,
                "Pending turn forecast was starved by the ability preview");
            restore.Invoke(null, new object[] { comps, args[1], null });
            Check(state.TriggerAbilitySimulationUpdate, "Queued binding preview was lost");
            state.TriggerTurnPhaseSimulationUpdate = false;
            schedule.Invoke(null, args);
            Check(state.TriggerTurnPhaseSimulationUpdate, "Consumed/lost request was not reasserted");
            restore.Invoke(null, new object[] { comps, args[1], new Exception("copied-world scheduler fixture") });
            Check(state.TriggerAbilitySimulationUpdate && (int)type.GetField("_failures", Static).GetValue(null) == 1,
                "Failure did not preserve binding work and record retry");
            state.TriggerTurnPhaseSimulationUpdate = false;
            args[1] = false;
            schedule.Invoke(null, args);
            Check(!state.TriggerTurnPhaseSimulationUpdate && !(bool)args[1], "Failure backoff was ignored");
            var disabled = type.GetMethod("DisabledReason", Static);
            Check((string)disabled.Invoke(null, new object[] { world, false }) == "game-configuration-disabled", "Disabled config not classified");
            return "PASS: 30-second pending request survives; unready native state is untouched; turn forecast gets a slot; binding work restored on success/failure; lost request reasserted; failure retry is throttled; disabled config classified.";
        }
        finally { foreach (var pair in saved) pair.Key.SetValue(null, pair.Value); }
    }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
