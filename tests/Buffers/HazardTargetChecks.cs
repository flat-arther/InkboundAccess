using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using FixedPointy;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;

internal static class HazardTargetChecks
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static int checks;
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }

    static void Set(object instance, string name, object value)
    {
        for (var type = instance.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, Members | BindingFlags.DeclaredOnly);
            if (field == null) continue;
            field.SetValue(instance, value);
            return;
        }
        throw new Exception("Missing field " + name);
    }

    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            foreach (string dir in new[] { "Inkbound_Data/Managed", "BepInEx/plugins/InkboundAccess", "BepInEx/core" })
            {
                string path = Path.Combine(args[0], dir, new AssemblyName(e.Name).Name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try
        {
            Run();
            Console.WriteLine(checks + " hazard target checks passed");
        }
        catch (Exception e) { Console.Error.WriteLine(e); Environment.ExitCode = 1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run()
    {
        var type = Assembly.Load("InkboundAccess").GetType("InkboundAccess.Buffers.HazardBuffers", true);
        var hazard = Activator.CreateInstance(type.GetNestedType("Hazard", BindingFlags.NonPublic), true);
        var affected = type.GetMethod("AffectedTargets", BindingFlags.Static | BindingFlags.NonPublic);
        var world = new WorldState();
        var units = world.GetUnitCombatDB();
        var board = world.GetWorldBoardDB();
        var zone = new EntityHandle(90);
        var player = new EntityHandle(10);
        var ally = new EntityHandle(11);
        var owner = new EntityHandle(20);
        var dummy = new EntityHandle(21);
        var otherEnemy = new EntityHandle(22);
        foreach (var target in new[] { player, ally, owner, dummy, otherEnemy })
        {
            units.RegisterEntity(target);
            units.SetStat(target, "nJj1wHLS", 100);
            units.SetTeam(target, target.Handle < 20 ? Team.Friendly : Team.Enemy);
            units.SetCombatZoneEntityHandle(target, zone);
            board.RegisterEntity(target);
            board.SetEntityPosition(target, new FixVec2(0, 1));
            world.GetStatusEffectDB().RegisterEntity(target);
        }
        board.SetEntityPosition(owner, FixVec2.Zero);

        // Janus's counterattack targets both teams. Its friendly-team action requires
        // the sparring-dummy status; mere geometric overlap is insufficient.
        var marker = new Data.StatusEffectData();
        Set(marker, "id", "fixture:dummy");
        Set(marker, "maxStacks", 1);
        var ability = new Data.AbilityData();
        var info = new Data.TargetInfo();
        info.SetRangeMode(RangeMode.EnemyRadialDistance);
        info.SetWidth(4);
        Set(info, "teamAlignment", TeamAlignment.Friendly | TeamAlignment.Opponent);
        Set(ability, "targetInfo", info);
        var action = new Data.ActionData();
        Set(action, "actionGraph", new Data.ActionGraph());
        Func<TeamAlignment, bool, Data.ActionDataWrapper> wrapper = (team, requireMarker) =>
        {
            object value = new Data.ActionDataWrapper();
            Set(value, "teamAlignment", team);
            Set(value, "actionData", action);
            if (requireMarker) Set(value, "requiredStatusEffectFilter", new List<Data.StatusEffectData> { marker });
            return (Data.ActionDataWrapper)value;
        };
        Set(ability, "actionDataWrappers", new Data.GenericSerializedListData<Data.ActionDataWrapper>(
            new List<Data.ActionDataWrapper> { wrapper(TeamAlignment.Opponent, false), wrapper(TeamAlignment.Friendly, true) }));
        Set(hazard, "Owner", owner);
        Set(hazard, "Ability", ability);
        Set(hazard, "Target", FixVec2.Zero);
        Func<List<EntityHandle>> targets = () => (List<EntityHandle>)affected.Invoke(null, new object[] { hazard, world, player });
        Check(targets().SequenceEqual(new[] { player, ally }), "Unmarked enemies do not count as affected; got "
            + string.Join(",", targets().Select(target => target.Handle)));
        world.GetStatusEffectDB().AddStatusEffect(dummy, owner, EntityHandle.InvalidEntity, 1, 0,
            zone, marker, true, out _, out _, out _);
        Check(targets().SequenceEqual(new[] { player, ally, dummy }), "Marked dummy appears after affected allies");
        Check(!targets().Contains(owner), "Hazard source is not listed as its own target");
        board.SetEntityPosition(dummy, new FixVec2(0, 8));
        Check(!targets().Contains(dummy), "Marked dummy outside the hazard is excluded");
        board.SetEntityPosition(dummy, new FixVec2(0, 1));
        units.SetIsPreSpawned(dummy, true);
        Check(!targets().Contains(dummy), "Pending spawns are excluded");
        units.SetIsPreSpawned(dummy, false);
        units.SetIsDespawned(dummy, true);
        Check(!targets().Contains(dummy), "Despawned dummies are excluded");
        units.SetIsDespawned(dummy, false);
        units.SetIsUnitSuspended(dummy, true);
        Check(!targets().Contains(dummy), "Suspended dummies are excluded");
        units.SetIsUnitSuspended(dummy, false);
        units.SetCombatZoneEntityHandle(dummy, new EntityHandle(91));
        Check(!targets().Contains(dummy), "Other-arena dummies are excluded");
        units.SetCombatZoneEntityHandle(dummy, zone);
        Set(info, "teamAlignment", TeamAlignment.Opponent);
        Check(!targets().Contains(dummy), "Native ability team filter still applies");
        Set(info, "teamAlignment", TeamAlignment.Friendly | TeamAlignment.Opponent);
        Check(targets().Contains(dummy), "Eligible dummy returns after native restrictions clear");

        var actionEligible = type.Assembly.GetType("InkboundAccess.Combat.TeamThreats", true)
            .GetMethod("ActionEligible", BindingFlags.Static | BindingFlags.NonPublic);
        Func<EntityHandle, Data.ActionDataWrapper, bool> eligible = (target, value) =>
            (bool)actionEligible.Invoke(null, new object[] { owner, target, value, world });
        Check(eligible(dummy, wrapper(TeamAlignment.Friendly, true)), "Marked dummy qualifies for its specific action");
        Check(!eligible(otherEnemy, wrapper(TeamAlignment.Friendly, true)), "Unmarked enemy does not inherit another action's eligibility");
        Check(!eligible(dummy, wrapper(TeamAlignment.Opponent, false)), "Opponent-only damage does not apply to the dummy");
        object gated = wrapper(TeamAlignment.Friendly, false);
        Set(gated, "unlockedByStatusEffect", marker);
        Check(!eligible(dummy, (Data.ActionDataWrapper)gated), "Locked action does not inherit an unlocked action's damage");
        world.GetStatusEffectDB().AddStatusEffect(owner, owner, EntityHandle.InvalidEntity, 1, 0,
            zone, marker, true, out _, out _, out _);
        Check(eligible(dummy, (Data.ActionDataWrapper)gated), "Action becomes eligible after the caster unlocks it");
        gated = wrapper(TeamAlignment.Friendly, false);
        Set(gated, "excludedStatusEffectFilter", new List<Data.StatusEffectData> { marker });
        Check(!eligible(dummy, (Data.ActionDataWrapper)gated), "Excluded target status blocks only its specific action");
    }
}
