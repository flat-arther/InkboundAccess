using System;
using System.Collections;
using System.Reflection;
using System.Text;
using InkboundAccess;
using ShinyShoe;
using ShinyShoe.Ares;

public static class InkboundProbe
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    public static string Run()
    {
        var assembly = typeof(Plugin).Assembly;
        var nav = assembly.GetType("InkboundAccess.Exploration.NavigationCursor");
        var model = assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var app = (ClientApplicationState)model.GetField("Application", Static).GetValue(null);
        var world = app.WorldClient.GetPredictedWorldStateRo();
        var local = app.Network.LocalEntityHandleInWorld;
        var report = new StringBuilder();
        report.AppendLine("Combat=" + nav.GetProperty("InCombat", Static).GetValue(null, null)
            + " cursor=" + nav.GetProperty("Position", Static).GetValue(null, null)
            + " settled=" + nav.GetProperty("CursorSettled", Static).GetValue(null, null));
        report.AppendLine("Targeting=" + app.Targeting.IsTargeting + " pointer=" + app.Targeting.PointerPos
            + " valid=" + app.Targeting.TargetIsValid + " ability=" + app.Targeting.AbilityId);
        var preview = app.CombatPreviewState;
        report.AppendLine("Preview=" + preview.currentState + " enabled=" + preview.SimulationIsEnabled
            + " canSimulate=" + preview.CanSimulate + " dirty=" + preview.TriggerAbilitySimulationUpdate
            + " ready=" + assembly.GetType("InkboundAccess.Combat.BindingPreview").GetProperty("Ready", Static).GetValue(null, null));
        foreach (var change in preview.AbilitySimulatedWorldStateChanges.WorldStateChangesListRo)
            report.AppendLine("Sim: " + change);
        for (int slot = 0; slot < 5; slot++)
            report.AppendLine("Slot " + slot + ": " + world.GetAbilityDBRo().GetAbilityInUseAtLocationIndex(local, slot));
        var args = new object[] { null };
        foreach (object item in (IEnumerable)model.GetMethod("Collect", Static).Invoke(null, args))
        {
            var type = item.GetType();
            int id = (int)type.GetField("Id").GetValue(item);
            var handle = new EntityHandle(id);
            var units = world.GetUnitCombatDBRo();
            report.AppendLine(id + " " + type.GetField("Name").GetValue(item) + " " + type.GetField("Position").GetValue(item)
                + (units.GetHasEntity(handle) ? " " + UnitCombatDBHelper.GetHpEnergyShieldStats(handle, units) : "")
                + (preview.SimulatedAbilityWorldStateCopy.GetUnitCombatDBRo().GetHasEntity(handle)
                    ? " predicted=" + UnitCombatDBHelper.GetHpEnergyShieldStats(handle, preview.SimulatedAbilityWorldStateCopy.GetUnitCombatDBRo()) : ""));
        }
        return report.ToString();
    }
}
