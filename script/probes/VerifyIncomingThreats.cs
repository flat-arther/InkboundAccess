using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using FixedPointy;
using InkboundAccess;
using InkboundAccess.Input;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine.InputSystem;
using Data = ShinyShoe.Ares.SharedSOs;

// Gameplay only. All combat fixtures are copied worlds; no casts, movement or turn changes.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var type = assembly.GetType("InkboundAccess.Combat.IncomingThreats");
        var model = assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var app = (ClientApplicationState)model.GetField("Application", Static).GetValue(null);
        GameText.Localization = app.GetLocalizationRo();
        var local = app.Network.LocalEntityHandleInWorld;
        var fixture = new WorldState();
        app.WorldClient.GetPredictedWorldStateCopy(fixture);
        var units = fixture.GetUnitCombatDB();
        var intents = fixture.GetAIActionIntentDB();
        var board = fixture.GetWorldBoardDB();
        Data.AbilityData ability = null;
        foreach (var data in app.AssetLibrary.GetDataList<Data.AbilityData>())
            if (data.GetTargetInfo().GetRangeMode() == RangeMode.DirectUnitIgnoreRange) { ability = data; break; }
        Check(ability != null, "No direct ability fixture");
        Data.StatusEffectData status = null;
        foreach (var data in app.AssetLibrary.GetDataList<Data.StatusEffectData>()) { status = data; break; }
        Check(status != null, "No status fixture");
        var direct = new EntityHandle(900011);
        var zone = new EntityHandle(900012);
        foreach (var owner in new[] { direct, zone })
        {
            units.RegisterEntity(owner); units.SetTeam(owner, Team.Enemy);
            units.SetStat(owner, "VOj3zfre", 100); units.SetStat(owner, "nJj1wHLS", 100);
            board.RegisterEntity(owner); board.SetEntityPosition(owner, board.GetEntityPosition(local));
            intents.RegisterEntity(owner);
        }
        units.SetDisplayName(direct, "Enemy 1");
        units.SetDisplayName(zone, "Hazard 1");
        var taggedAction = new Data.ActionData();
        var tags = app.AssetLibrary.GetOrLoadGlobalGameData().GetDamageTypeActionTags();
        Check(tags.Count > 0, "No native damage tags");
        ((List<Data.ActionTagData>)taggedAction.GetActionTags()).Add(tags[0]);
        string damageType = GameText.Key(tags[0].NameKey);
        intents.SetDirectAttackIntent(direct, AIActionIntentType.AlwaysOn, ability.Guid, TeamAlignment.Opponent,
            TargetFilterMode.Closest, false, false, 100, 100, 0, 0, true, false);
        units.SetDirectTargetEntityHandle(direct, local);
        Data.AbilityData area = null;
        foreach (var data in app.AssetLibrary.GetDataList<Data.AbilityData>())
            if (data.GetTargetInfo().GetRangeMode() == RangeMode.EnemyRadialDistance) { area = data; break; }
        Check(area != null, "No zone ability fixture");
        // Unshown intent presentation must not turn actual zone damage into "other" damage.
        intents.SetIntent(zone, AIActionTimingType.OnNextTurn, AIActionIntentTargetOnHitBehavior.Fixed,
            AIActionIntentType.None, area.Guid, board.GetEntityPosition(local), false, false);
        var changes = new WorldStateChanges();
        var before = new HpEnergyShield { hp = 100, maxHp = 100, energyShield = 20 };
        var after = new HpEnergyShield { hp = 90, maxHp = 100, energyShield = 0 };
        Add(changes, direct, local, 30, before, after, ability, null, action: taggedAction);
        var next = new HpEnergyShield { hp = 85, maxHp = 100, energyShield = 0 };
        Add(changes, zone, local, 5, after, next, area, null);
        Add(changes, direct, local, 7, next, new HpEnergyShield { hp = 78, maxHp = 100 }, null, status);
        // A dodged hit and damage to somebody else must not enter the incoming total.
        Add(changes, direct, local, 99, next, next, ability, null, true);
        Add(changes, local, direct, 99, next, next, ability, null);
        var rows = (IEnumerable)type.GetMethod("Sources", Static).Invoke(null, new object[] { fixture, changes, local, app.AssetLibrary });
        var found = new Dictionary<string, object>();
        foreach (var row in rows) found[(string)row.GetType().GetField("Kind", Instance).GetValue(row)] = row;
        Check(found.Count == 3, "Expected direct, zone, status groups");
        Check(Read(found["direct"], "Damage") == 30 && Read(found["direct"], "HpLoss") == 10
            && Read(found["direct"], "ShieldLoss") == 20, "Direct shield/HP split");
        Check(Read(found["zone"], "Damage") == 5 && Read(found["other"], "Damage") == 7, "Zone or status attribution");
        var simulated = new WorldState(); fixture.CopyTo(simulated);
        simulated.GetUnitCombatDB().SetStat(local, "nJj1wHLS", 0);
        simulated.GetUnitCombatDB().SetStat(local, "A3xbQ1as", 0);
        string summary = (string)type.GetMethod("Format", Static).Invoke(null,
            new object[] { fixture, simulated, changes, local, app.AssetLibrary, false });
        Check(summary.Contains("Enemy 1 for 30 " + damageType) && summary.Contains("Area attacks: Hazard 1 for 5 damage")
            && summary.Contains("-20 shielding. -22 health") && summary.Contains("Lethal")
            && !summary.Contains("incoming."), "Summary totals/localization/lethality: " + summary);
        string details = (string)type.GetMethod("Format", Static).Invoke(null,
            new object[] { fixture, simulated, changes, local, app.AssetLibrary, true });
        Check(details.Contains("Direct attacks: Enemy 1 for 30 " + damageType)
            && details.Contains("Area attacks: Circle from Hazard 1 for 5 damage")
            && !details.Contains("shield") && !details.Contains("Currently targets"), "Details format: " + details);
        var shieldOnly = new WorldStateChanges();
        Add(shieldOnly, direct, local, 5, before, new HpEnergyShield { hp = 100, maxHp = 100, energyShield = 15 }, ability, null);
        string shieldText = (string)type.GetMethod("Format", Static).Invoke(null,
            new object[] { fixture, fixture, shieldOnly, local, app.AssetLibrary, false });
        Check(shieldText.Contains("-5 shielding") && !shieldText.Contains("health") && !shieldText.Contains("Area attacks"),
            "Zero health loss/empty group should be omitted: " + shieldText);
        var healthOnly = new WorldStateChanges();
        Add(healthOnly, direct, local, 6, after, new HpEnergyShield { hp = 84, maxHp = 100 }, ability, null);
        string healthText = (string)type.GetMethod("Format", Static).Invoke(null,
            new object[] { fixture, fixture, healthOnly, local, app.AssetLibrary, false });
        Check(healthText.Contains("-6 health") && !healthText.Contains("shield"), "Zero shield loss should be omitted: " + healthText);
        string empty = (string)type.GetMethod("Format", Static).Invoke(null,
            new object[] { fixture, fixture, new WorldStateChanges(), local, app.AssetLibrary, false });
        Check(empty.Contains("No incoming damage") && !empty.Contains("shield") && !empty.Contains("health"), "Empty forecast: " + empty);
        foreach (var binding in ModInput.GetGameBindings())
        {
            if (binding.Id == "WorldEndTurn") Check(binding.Key == Key.Space, "End turn is not Space");
            if (binding.Id == "IncomingSummary") Check(binding.Key == Key.I && !binding.Shift, "Summary key");
            if (binding.Id == "IncomingDetails") Check(binding.Key == Key.I && binding.Alt && !binding.Shift, "Details key");
        }
        var report = new StringBuilder("PASS: compact grouped/source output, native damage type labels, omitted zero losses/empty groups, direct/zone/status attribution, shield/HP split, dodge/other-target exclusion, lethality, Alt+I binding.\n");
        report.AppendLine(summary);
        report.AppendLine(details);
        report.AppendLine("LIVE INTENTS:");
        var live = app.WorldClient.GetPredictedWorldStateRo();
        var liveZone = live.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local);
        if (live.GetCombatZoneDBRo().TryGetCombatStateRo(liveZone, out var liveCombat))
            report.AppendLine("Native turn=" + liveCombat.GetTurnPhaseStateMachineRo().GetCurrentTurn()
                + " phase=" + liveCombat.GetTurnPhaseStateMachineRo().GetCurrentTurnPhase()
                + " ended=" + live.GetUnitCombatDBRo().GetHasEndedTurnState(local)
                + " hp=" + UnitCombatDBHelper.GetHpEnergyShieldStats(local, live.GetUnitCombatDBRo()));
        foreach (var owner in app.WorldClient.GetPredictedWorldStateRo().GetAIActionIntentDBRo().GetAIActionIntentEntityHandles())
        {
            report.AppendLine(owner + ": " + type.GetMethod("Individual", Static).Invoke(null, new object[] { owner.Handle }));
            var binding = assembly.GetType("InkboundAccess.Combat.BindingPreview");
            string scan = (string)binding.GetMethod("Append", Static).Invoke(null, new object[] { "Enemy", owner.Handle });
            Check(!scan.Contains("Direct attack") && !scan.Contains("Currently target"), "Scanner includes telegraph: " + scan);
        }
        return report.ToString();
    }
    static int Read(object row, string name) { return (int)row.GetType().GetField(name, Instance).GetValue(row); }
    static void Add(WorldStateChanges changes, EntityHandle source, EntityHandle target, int damage, HpEnergyShield before,
        HpEnergyShield after, Data.AbilityData ability, Data.StatusEffectData status, bool dodged = false, Data.ActionData action = null)
    {
        changes.Add(new WorldStateChangeDamageUnit(source, target, Team.Friendly, true, damage, before, after,
            false, dodged, false, action, ability, status, null, GameplayChangeContext.DamageResolution));
    }
    static void Check(bool value, string message) { if (!value) throw new Exception(message); }
}
