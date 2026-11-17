using System;
using System.Linq;
using System.Collections;
using System.Reflection;
using ShinyShoe.Ares;
using InkboundAccess;
using static InkboundAccess.Diagnostics.DevContext;

// Read-only snapshot for a live encounter; no retained world objects or focus changes.
public static class InkboundQuery
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    public static object Run()
    {
        var asm = typeof(Plugin).Assembly;
        var nav = asm.GetType("InkboundAccess.Exploration.NavigationCursor");
        var scanner = asm.GetType("InkboundAccess.Exploration.Scanner");
        var anchor = nav.GetField("Anchor", Flags).GetValue(null);
        var world = App.WorldClient.GetPredictedWorldStateRo();
        var local = App.Network.LocalEntityHandleInWorld;
        var units = world.GetUnitCombatDBRo();
        var board = world.GetWorldBoardDBRo();
        var zone = units.GetCombatZoneEntityHandle(local);
        world.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat);
        var items = ((IEnumerable)asm.GetType("InkboundAccess.Exploration.WorldModel").GetMethod("Collect", Flags)
            .Invoke(null, new object[] { null, true, false, null, false })).Cast<object>().ToArray();
        return Object("combat", zone.IsValid, "turn", zone.IsValid
                ? combat.GetTurnPhaseStateMachineRo().GetCurrentTurn() : -1,
            "playerTurn", App.Movement.IsPlayerTurn, "player", local.Handle,
            "playerDetails", asm.GetType("InkboundAccess.Buffers.GameBufferSources").GetMethod("PlayerLines", Flags).Invoke(null, null),
            "hp", UnitCombatDBHelper.GetHpEnergyShieldStats(local, units).ToString(),
            "position", board.GetEntityPosition(local).ToString(),
            "cursor", nav.GetProperty("Position", Flags).GetValue(null).ToString(),
            "walking", nav.GetProperty("WalkDirection", Flags).GetValue(null).ToString(),
            "followsPlayer", anchor.GetType().GetProperty("FollowsPlayer", Flags).GetValue(anchor),
            "targetId", anchor.GetType().GetProperty("TargetId", Flags).GetValue(anchor),
            "aiming", App.Targeting.IsTargeting, "valid", App.Targeting.TargetIsValid,
            "category", scanner.GetProperty("NodeKey", Flags).GetValue(null),
            "ability", App.Targeting.AbilityId,
            "targets", App.Targeting.GetTargetUnitHandles().Select(x => x.Handle).ToArray(),
            "objects", items.Select(x => {
                int id = (int)x.GetType().GetField("Id").GetValue(x);
                var handle = new EntityHandle(id);
                return Object("id", id, "name", x.GetType().GetField("Name").GetValue(x),
                    "nodes", ((IEnumerable)x.GetType().GetField("Nodes").GetValue(x)).Cast<string>().ToArray(),
                    "position", x.GetType().GetField("Position").GetValue(x).ToString(),
                    "hp", units.GetUnits().Contains(handle) ? UnitCombatDBHelper.GetHpEnergyShieldStats(handle, units).ToString() : null);
            }).ToArray());
    }
}
