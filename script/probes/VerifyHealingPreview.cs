using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using FixedPointy;
using InkboundAccess;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using static InkboundAccess.Diagnostics.DevContext;
using Data = ShinyShoe.Ares.SharedSOs;

// All health, shield and action resolution changes stay in copied worlds.
public static class InkboundQuery
{
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public static object Run()
    {
        var preview = typeof(Plugin).Assembly.GetType("InkboundAccess.Combat.BindingPreview");
        var fixture = new WorldState();
        App.WorldClient.GetPredictedWorldStateCopy(fixture);
        var local = App.Network.LocalEntityHandleInWorld;
        var before = fixture.GetUnitCombatDB();
        int max = UnitCombatDBHelper.GetHpEnergyShieldStats(local, before).maxHp;
        before.SetStat(local, "nJj1wHLS", max - 10);
        before.SetStat(local, "A3xbQ1as", 0);
        var prediction = new CombatPreviewSystem.State();
        fixture.CopyTo(prediction.simulatedAbilityWorldStateCopy);
        var simulation = prediction.simulatedAbilityWorldStateCopy;
        var engine = new WorldEngine(OfflineType.None, App.AnalyticsIdentity, setIsCombatPreview: true);
        engine.BindNavigation(App.WorldClient.GetNavigation());
        engine.BindAssetLibrary(App.AssetLibrary);
        var records = new PlayerRecordUpdateParameters(engine, simulation, App.AssetLibrary, setShouldUpdateRecord: false);
        var info = new Data.TargetInfo();
        info.SetRangeMode(RangeMode.SelfImmediate);
        var targeting = new TargetingSystem.State { IsTargeting = true, TargetIsValid = true,
            EntityHandle = local, TargetInfo = info, AbilityId = "healing-preview-fixture",
            AbilityHandle = new Handle<AbilityInUse>(900002),
            PointerPos = fixture.GetWorldBoardDBRo().GetEntityPosition(local) };
        var comps = new CombatPreviewSystem.Components { targetingSystemRo = targeting,
            predictedWorldStateRo = fixture, combatPrediction = prediction, assetLibrary = App.AssetLibrary };
        try
        {
            DamageHelper.ApplyHeal(12, local, local, null, null, null, null, null, records,
                GameplayChangeContext.DamageResolution, engine, simulation, App.AssetLibrary,
                prediction.abilitySimulatedWorldStateChanges, out int overheal);
            DamageHelper.ApplyAddEnergyShield(8, local, local, "", records, GameplayChangeContext.DamageResolution,
                engine, simulation, App.AssetLibrary, prediction.abilitySimulatedWorldStateChanges);
            preview.GetMethod("Capture", Flags).Invoke(null, new object[] { comps });
            var simulation = preview.GetField("Simulation", Flags).GetValue(null);
            var outcomes = (IDictionary)simulation.GetType().GetField("Outcomes", Flags).GetValue(simulation);
            var result = outcomes[local.Handle];
            var type = result.GetType();
            int healed = (int)type.GetField("Healing").GetValue(result);
            int shield = (int)type.GetField("ShieldGain").GetValue(result);
            string text = (string)type.GetMethod("Describe", Flags).Invoke(result, new object[] { false });
            if (healed != 10 || shield != 8 || overheal != 2 || !text.Contains("heal 10") || !text.Contains("shield 8"))
                throw new Exception("Native capped healing/shield capture mismatch: " + text);
            before.SetStat(local, "nJj1wHLS", max);
            fixture.CopyTo(simulation);
            prediction.abilitySimulatedWorldStateChanges.Clear();
            DamageHelper.ApplyHeal(12, local, local, null, null, null, null, null, records,
                GameplayChangeContext.DamageResolution, engine, simulation, App.AssetLibrary,
                prediction.abilitySimulatedWorldStateChanges, out int fullOverheal);
            preview.GetMethod("Capture", Flags).Invoke(null, new object[] { comps });
            result = outcomes[local.Handle];
            string full = (string)result.GetType().GetMethod("Describe", Flags).Invoke(result, new object[] { false });
            if (full != "Full HP" || fullOverheal != 12) throw new Exception("Full-HP preview mismatch: " + full);
            prediction.abilitySimulatedWorldStateChanges.Clear();
            fixture.CopyTo(simulation);
            var threaded = App.AssetLibrary.GetDataList<Data.StatusEffectData>()
                .First(data => InkboundAccess.Screens.GameText.Key(data.NameKey) == "Threaded");
            prediction.abilitySimulatedWorldStateChanges.Add(new WorldStateChangeUnitRemoveStatusEffectStacks(
                local, local, Team.Friendly, true, new Handle<StatusEffect>(900003), threaded, 1, 0));
            preview.GetMethod("Capture", Flags).Invoke(null, new object[] { comps });
            result = outcomes[local.Handle];
            string removed = (string)result.GetType().GetMethod("Describe", Flags).Invoke(result, new object[] { false });
            if (removed != "Threaded removed") throw new Exception("Ordinary status removal was lost: " + removed);
            prediction.abilitySimulatedWorldStateChanges.Add(new WorldStateChangeCombatFinishedStartSequence());
            simulation.GetUnitCombatDB().SetStat(local, "A3xbQ1as", 99);
            prediction.abilitySimulatedWorldStateChanges.Add(new WorldStateChangeAddEnergyShieldToUnit(
                local, Team.Friendly, false, 99, UnitCombatDBHelper.GetHpEnergyShieldStats(local, simulation.GetUnitCombatDBRo()),
                GameplayChangeContext.DamageResolution));
            preview.GetMethod("Capture", Flags).Invoke(null, new object[] { comps });
            if (outcomes.Contains(local.Handle)) throw new Exception("Combat cleanup leaked into outgoing preview");
            return Object("passed", true, "nativeEffectiveHealing", healed, "nativeShieldGrant", shield,
                "overheal", overheal, "summary", text, "fullHpSummary", full,
                "ordinaryStatusRemoval", removed, "combatCleanupIgnored", true,
                "liveHpUnchanged", UnitCombatDBHelper.GetHpEnergyShieldStats(local,
                    App.WorldClient.GetPredictedWorldStateRo().GetUnitCombatDBRo()).hp);
        }
        finally { preview.GetMethod("NativeDirty", Flags).Invoke(null, null); }
    }
}
