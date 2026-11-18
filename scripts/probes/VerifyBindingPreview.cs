using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using FixedPointy;
using InkboundAccess;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;
using Data = ShinyShoe.Ares.SharedSOs;

// Run in gameplay. All HP/damage fixtures live in copied worlds; transient targeting fields are restored.
public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var model = assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var preview = assembly.GetType("InkboundAccess.Combat.BindingPreview");
        var app = (ClientApplicationState)model.GetField("Application", Static).GetValue(null);
        var world = app.WorldClient.GetPredictedWorldStateRo();
        var local = app.Network.LocalEntityHandleInWorld;
        GameText.Localization = app.GetLocalizationRo();
        var shape = preview.GetMethod("Shape", Static);
        var report = new StringBuilder();
        int catalogCount = 0;
        var modes = new HashSet<RangeMode>();
        foreach (var ability in app.AssetLibrary.GetDataList<Data.AbilityData>())
        {
            var info = ability.GetTargetInfo();
            string text = (string)shape.Invoke(null, new object[] { info });
            Check(!string.IsNullOrWhiteSpace(text) && !text.Contains("binding."), "Unresolved shape: " + ability.DebugName);
            modes.Add(info.GetRangeMode());
            catalogCount++;
        }
        Check(catalogCount > 0, "Ability catalog was empty");
        report.AppendLine("PASS: " + catalogCount + " native ability shapes localized; modes: " + string.Join(", ", modes));

        var circle = new Data.TargetInfo();
        circle.SetRangeMode(RangeMode.RadialDistance);
        circle.SetRange(new ShinyShoe.Ares.Range(0, 8));
        circle.SetWidth(4);
        string circleText = (string)shape.Invoke(null, new object[] { circle });
        Check(circleText.Contains("Radius 2"), "Circle diameter/radius interpretation: " + circleText);
        var cone = new Data.TargetInfo();
        cone.SetRangeMode(RangeMode.Cone);
        cone.SetRange(new ShinyShoe.Ares.Range(0, 6));
        cone.SetWidth(60);
        string coneText = (string)shape.Invoke(null, new object[] { cone });
        Check(coneText.Contains("60 degrees") && coneText.Contains("6 meters"), "Cone dimensions: " + coneText);
        report.AppendLine("PASS: circle diameter becomes radius; cone width becomes degrees.");

        var fixture = new WorldState();
        app.WorldClient.GetPredictedWorldStateCopy(fixture);
        var fixtureUnits = fixture.GetUnitCombatDB();
        var victim = new EntityHandle(900001);
        fixtureUnits.RegisterEntity(victim);
        fixtureUnits.SetTeam(victim, Team.Enemy);
        fixtureUnits.SetStat(victim, "VOj3zfre", 100);
        fixtureUnits.SetStat(victim, "nJj1wHLS", 80);
        fixtureUnits.SetStat(victim, "A3xbQ1as", 20);
        var prediction = new CombatPreviewSystem.State();
        fixture.CopyTo(prediction.simulatedAbilityWorldStateCopy);
        var simulated = prediction.simulatedAbilityWorldStateCopy.GetUnitCombatDB();
        simulated.SetStat(victim, "nJj1wHLS", 50);
        simulated.SetStat(victim, "A3xbQ1as", 0);
        var before = UnitCombatDBHelper.GetHpEnergyShieldStats(victim, fixtureUnits);
        var after = UnitCombatDBHelper.GetHpEnergyShieldStats(victim, simulated);
        prediction.abilitySimulatedWorldStateChanges.Add(new WorldStateChangeDamageUnit(local, victim, Team.Enemy, true,
            50, before, after, false, false, false, null, null, null, null, GameplayChangeContext.DamageResolution));
        var targeting = app.Targeting;
        bool wasTargeting = targeting.IsTargeting;
        bool wasValid = targeting.TargetIsValid;
        var oldHandle = targeting.AbilityHandle;
        string oldId = targeting.AbilityId;
        var oldEntity = targeting.EntityHandle;
        var oldInfo = targeting.TargetInfo;
        var oldPointer = targeting.PointerPos;
        try
        {
            targeting.IsTargeting = true;
            targeting.TargetIsValid = true;
            targeting.EntityHandle = local;
            targeting.AbilityHandle = new Handle<AbilityInUse>(900001);
            targeting.AbilityId = "preview-fixture";
            targeting.TargetInfo = circle;
            targeting.PointerPos = world.GetWorldBoardDBRo().GetEntityPosition(local);
            var comps = new CombatPreviewSystem.Components
            {
                targetingSystemRo = targeting, predictedWorldStateRo = fixture, combatPrediction = prediction,
            };
            var capture = preview.GetMethod("Capture", Static);
            var individual = preview.GetMethod("Individual", Static);
            Func<string> read = () => (string)individual.Invoke(null, new object[] { victim.Handle });
            capture.Invoke(null, new object[] { comps });
            string result = read();
            Check(result != null && result.Contains("50 damage") && result.Contains("50 HP remaining") && !result.Contains("lethal"),
                "Shield plus HP preview: " + result);
            report.AppendLine("PASS: shield damage plus HP damage; surviving HP; individual formatter.");
            targeting.PointerPos += new FixVec2(1, 0);
            Check(read() == null, "Old aim leaked a damage preview");
            prediction.TriggerAbilitySimulationUpdate = false;
            preview.GetMethod("RefreshAim", Static).Invoke(null, new object[] { comps });
            Check(prediction.TriggerAbilitySimulationUpdate, "Aim changes with unchanged targets did not request simulation");
            report.AppendLine("PASS: changed aim rejects stale damage.");
            capture.Invoke(null, new object[] { comps });
            targeting.PointerPos += new FixVec2(Fix.Epsilon, 0);
            Check(read() == null, "Sub-millimeter aim change accepted a stale preview");
            report.AppendLine("PASS: exact fixed-point aim matching and refresh with unchanged targets.");
            simulated.SetStat(victim, "nJj1wHLS", 0);
            capture.Invoke(null, new object[] { comps });
            Check(read().Contains("lethal") && !read().Contains("HP remaining"), "Lethal preview omitted kill or repeated zero HP");
            simulated.SetIsDespawned(victim, true);
            capture.Invoke(null, new object[] { comps });
            result = read();
            Check(result.Contains("despawns") && !result.Contains("lethal"), "Despawn misclassified as kill: " + result);
            report.AppendLine("PASS: lethal preview and despawn classification.");
            targeting.TargetIsValid = false;
            Check(read() == null, "Invalid aim leaked a damage preview");
            preview.GetMethod("NativeDirty", Static).Invoke(null, null);
            targeting.TargetIsValid = true;
            Check(read() == null, "Invalidated simulation leaked a damage preview");
            report.AppendLine("PASS: invalid aim and native invalidation reject old results.");
            targeting.TargetInfo = cone;
            CheckAimPosition(assembly, preview, new FixVec2(0, 1), checkPolar: true);
            report.AppendLine("PASS: grid cone reads cursor position; polar cone reads distance and angle.");
            var scaled = new Data.TargetInfo();
            scaled.SetRangeMode(RangeMode.ScaledRadialDistance);
            scaled.SetRange(new ShinyShoe.Ares.Range(0, 8));
            scaled.SetWidth(4);
            targeting.TargetInfo = scaled;
            CheckAimPosition(assembly, preview, new FixVec2(0, 100), checkPolar: false);
            report.AppendLine("PASS: grid readout uses the actual cursor distance for scaled areas.");
            targeting.IsTargeting = false;
            result = (string)preview.GetMethod("Append", Static).Invoke(null, new object[] { "Unit", local.Handle });
            Check(result.Contains(" HP") && !result.Contains("damage"), "Normal object readout did not use current HP: " + result);
            targeting.IsTargeting = true;
            targeting.TargetInfo = circle;
            targeting.PointerPos = world.GetWorldBoardDBRo().GetEntityPosition(local);
            capture.Invoke(null, new object[] { comps });
            result = (string)preview.GetMethod("Append", Static).Invoke(null, new object[] { "Unit", victim.Handle });
            Check(result.Contains("50 damage") && result.Contains("0 HP left") && !result.Contains(" of "),
                "Targeting object readout did not use damage and leftover HP: " + result);
            simulated.SetIsDespawned(victim, false);
            simulated.SetStat(victim, "nJj1wHLS", before.hp);
            simulated.SetStat(victim, "A3xbQ1as", before.energyShield);
            prediction.abilitySimulatedWorldStateChanges.Clear();
            prediction.abilitySimulatedWorldStateChanges.Add(new WorldStateChangeDamageUnit(local, victim, Team.Enemy, true,
                0, before, before, false, false, false, null, null, null, null, GameplayChangeContext.DamageResolution));
            capture.Invoke(null, new object[] { comps });
            result = read();
            Check(result.Contains("0 damage") && result.Contains("80 HP left"), "Zero-damage preview was dropped: " + result);
            report.AppendLine("PASS: normal HP versus targeting damage/leftover readouts, including zero damage.");
        }
        finally
        {
            targeting.IsTargeting = wasTargeting;
            targeting.TargetIsValid = wasValid;
            targeting.AbilityHandle = oldHandle;
            targeting.AbilityId = oldId;
            targeting.EntityHandle = oldEntity;
            targeting.TargetInfo = oldInfo;
            targeting.PointerPos = oldPointer;
            preview.GetMethod("Invalidate", Static).Invoke(null, null);
        }
        return report.ToString();
    }

    static void CheckAimPosition(Assembly assembly, Type preview, FixVec2 delta, bool checkPolar)
    {
        var nav = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var polar = (ConfigEntry<bool>)nav.GetField("_polar", Static).GetValue(null);
        var position = nav.GetProperty("Position", Static);
        var setPosition = position.GetSetMethod(true);
        var oldPosition = position.GetValue(null);
        bool wasPolar = polar.Value, save = polar.ConfigFile.SaveOnConfigSet;
        var describe = assembly.GetType("InkboundAccess.Exploration.PositionReadout")
            .GetMethod("Describe", Static, null, new[] { typeof(FixVec2), typeof(bool) }, null);
        var read = preview.GetMethod("PositionText", Static);
        try
        {
            polar.ConfigFile.SaveOnConfigSet = false;
            var origin = (FixVec2)nav.GetProperty("DistanceOrigin", Static).GetValue(null);
            setPosition.Invoke(null, new object[] { origin + delta });
            polar.Value = false;
            string result = (string)read.Invoke(null, null);
            Check(result == (string)describe.Invoke(null, new object[] { delta, true }), "Grid aim did not read only the cursor position: " + result);
            if (!checkPolar) return;
            polar.Value = true;
            result = (string)read.Invoke(null, null);
            Check(result.Contains("1.0 meters") && result.EndsWith(" 0 degrees"), "Polar cone omitted distance or angle: " + result);
        }
        finally
        {
            setPosition.Invoke(null, new[] { oldPosition });
            polar.Value = wasPolar;
            polar.ConfigFile.SaveOnConfigSet = save;
        }
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
