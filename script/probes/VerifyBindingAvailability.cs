using System;
using System.Reflection;
using System.Text;
using FixedPointy;
using InkboundAccess;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.WorldHandle;

// Resource fixtures use copied worlds only; never spend Will or cast in the live run.
public static class InkboundProbe
{
    public static string Run()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var model = typeof(Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var app = (ClientApplicationState)model.GetField("Application", flags).GetValue(null);
        var player = app.Network.LocalEntityHandleInWorld;
        var fixture = new WorldState();
        app.WorldClient.GetPredictedWorldStateCopy(fixture);
        var abilities = fixture.GetAbilityDB();
        var units = fixture.GetUnitCombatDB();
        var resources = fixture.GetUnitResourceDB();
        units.SetGodModeEnabled(player, false);
        var method = typeof(Plugin).Assembly.GetType("InkboundAccess.Combat.BindingAvailability")
            .GetMethod("ResourceFailure", flags);
        Handle<AbilityInUse> ability = default(Handle<AbilityInUse>);
        int needed = 0;
        for (int slot = 0; slot < 8; slot++)
        {
            var candidate = abilities.GetAbilityInUseAtLocationIndex(player, slot);
            if (!candidate.IsValid || !AbilityDBHelper.TryGetAbilityInUse(player, candidate, abilities, app.AssetLibrary, out var data)) continue;
            foreach (var cost in UnitResourceDBHelper.GetAbilityAdjustedResourceCosts(data, player, units, abilities))
                if (cost.ResourceType == ResourceType.ManaPoints && cost.Amount > 0) { ability = candidate; needed = cost.Amount; break; }
            if (ability.IsValid) break;
        }
        Check(ability.IsValid, "Need a binding with positive Will cost for fixtures");
        Func<string> read = () => (string)method.Invoke(null, new object[] { fixture, player, ability, app.AssetLibrary });
        var report = new StringBuilder();
        resources.SetResourceCount(player, ResourceType.ManaPoints, 0);
        abilities.SetAbilityCooldownTurnCount(player, ability, 0);
        string result = read();
        Check(result == "Not enough Will. Need " + needed + ", have 0", result);
        report.AppendLine("PASS: " + result);
        resources.SetResourceCount(player, ResourceType.ManaPoints, needed - 1);
        Check(read() == "Not enough Will. Need " + needed + ", have " + (needed - 1), "Will shortage amount");
        resources.SetResourceCount(player, ResourceType.ManaPoints, needed);
        Check(read() == null, "Exact adjusted Will cost should be playable");
        report.AppendLine("PASS: insufficient and exact adjusted Will costs.");
        abilities.SetAbilityCooldownTurnCount(player, ability, 1);
        Check(read() == "On cooldown, 1 turn remaining", read());
        abilities.SetAbilityCooldownTurnCount(player, ability, 3);
        Check(read() == "On cooldown, 3 turns remaining", read());
        resources.SetResourceCount(player, ResourceType.ManaPoints, 0);
        Check(read() == "On cooldown, 3 turns remaining", "Cooldown must take precedence over missing Will");
        report.AppendLine("PASS: remaining cooldown, singular/plural, cooldown before Will.");
        units.SetGodModeEnabled(player, true);
        Check(read() == null, "Native god mode resource/cooldown bypass");
        report.AppendLine("PASS: native god mode bypass respected. Live world unchanged.");
        units.SetGodModeEnabled(player, false);
        abilities.SetAbilityCooldownTurnCount(player, ability, 0);
        int adjustment = abilities.GetManaCostAdjustment(player, ability);
        abilities.SetManaCostAdjustment(player, ability, adjustment + 2);
        resources.SetResourceCount(player, ResourceType.ManaPoints, needed);
        Check(read() == "Not enough Will. Need " + (needed + 2) + ", have " + needed, "Adjusted Will increase");
        abilities.SetManaCostAdjustment(player, ability, adjustment - needed);
        resources.SetResourceCount(player, ResourceType.ManaPoints, 0);
        Check(read() == null, "Discounted zero-cost binding should be playable");
        report.AppendLine("PASS: increased and discounted-to-zero native Will costs.");

        var preview = typeof(Plugin).Assembly.GetType("InkboundAccess.Combat.BindingPreview");
        var targetFailure = preview.GetMethod("TargetFailure", flags);
        var targeting = app.Targeting;
        var oldInfo = targeting.TargetInfo;
        var oldPointer = targeting.PointerPos;
        try
        {
            var radial = new ShinyShoe.Ares.SharedSOs.TargetInfo();
            radial.SetRangeMode(RangeMode.RadialDistance);
            radial.SetRange(new ShinyShoe.Ares.Range(2, 4));
            targeting.TargetInfo = radial;
            var origin = app.WorldClient.GetPredictedWorldStateRo().GetWorldBoardDBRo().GetEntityPosition(player);
            targeting.PointerPos = origin + new FixVec2(0, 5);
            Check((string)targetFailure.Invoke(null, null) == "Out of range", "Radial out-of-range reason");
            targeting.PointerPos = origin;
            Check((string)targetFailure.Invoke(null, null) == "Too close", "Radial minimum range reason");
            report.AppendLine("PASS: native radial maximum/minimum range failures.");
        }
        finally
        {
            targeting.TargetInfo = oldInfo;
            targeting.PointerPos = oldPointer;
        }
        return report.ToString();
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
