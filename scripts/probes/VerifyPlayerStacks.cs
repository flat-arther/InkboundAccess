using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using Data = ShinyShoe.Ares.SharedSOs;
using static InkboundAccess.Diagnostics.DevContext;

// Run in gameplay. Only the presentation collector is intercepted, synchronously;
// native world/status state is untouched and the patch is removed before returning.
public static class InkboundQuery
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly List<ClientUnitState.ClientUnitStatusEffectStateData> Effects = new List<ClientUnitState.ClientUnitStatusEffectStateData>();
    static EntityHandle Player;
    public static object Run()
    {
        Player = App.Network.LocalEntityHandleInWorld;
        var passive = App.AssetLibrary.GetDataList<Data.StatusEffectData>().First(data =>
            data.GetVisualizeInUILocation() == VisualizeInUILocation.ClassPassiveHudIcon
            && data.ClassPassiveStatusEffectNumeralReferenceGuid == "n2jH3cY7");
        var counter = App.AssetLibrary.GetDataList<Data.StatusEffectData>().First(data => data.Guid == passive.ClassPassiveStatusEffectNumeralReferenceGuid);
        var ordinary = App.AssetLibrary.GetDataList<Data.StatusEffectData>().First(data => data.IsStackable
            && data.HideNumeralWhenOneStackCount && data.GetVisualizeInUILocation() == VisualizeInUILocation.Default);
        var harmonyType = typeof(Plugin).GetField("Harmony", Flags).FieldType;
        var harmony = Activator.CreateInstance(harmonyType, new object[] { "InkboundAccess.Probe.PlayerStacks." + Guid.NewGuid() });
        var methodType = harmonyType.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch = harmonyType.GetMethods().First(m => m.Name == "Patch" && !m.IsStatic && m.GetParameters()[1].ParameterType == methodType);
        var args = new object[patch.GetParameters().Length];
        args[0] = typeof(ClientUnitState).GetMethod("TryGetUnitStatusEffects");
        args[1] = Activator.CreateInstance(methodType, new object[] { typeof(InkboundQuery).GetMethod("Collect") });
        patch.Invoke(harmony, args);
        var report = new List<string>();
        try
        {
            var read = typeof(Plugin).Assembly.GetType("InkboundAccess.Buffers.GameBufferSources").GetMethod("PlayerLines", Flags);
            Effects.Add(new ClientUnitState.ClientUnitStatusEffectStateData { statusEffectData = passive, stacks = 1, sourceEntHandle = Player });
            foreach (int count in new[] { 0, 1, 3, 5 })
            {
                Effects.RemoveAll(effect => effect.statusEffectData == counter);
                if (count > 0) Effects.Add(new ClientUnitState.ClientUnitStatusEffectStateData { statusEffectData = counter, stacks = count, sourceEntHandle = Player });
                var lines = (IReadOnlyList<string>)read.Invoke(null, null);
                string effect = lines.Last();
                if (!effect.StartsWith(Loc.T("buffers.effect_stacked", new { count, name = GameText.Key(passive.NameKey) }) + "\n"))
                    throw new InvalidOperationException("Passive counter " + count + " missing: " + effect);
                report.Add("PASS: Shuriken " + count + " stacks; hidden counter is not a separate entry");
            }
            Effects.Clear();
            Effects.Add(new ClientUnitState.ClientUnitStatusEffectStateData { statusEffectData = ordinary, stacks = 1, sourceEntHandle = Player });
            string single = ((IReadOnlyList<string>)read.Invoke(null, null)).Last();
            if (!single.StartsWith(Loc.T("buffers.effect_stacked", new { count = 1, name = GameText.Key(ordinary.NameKey) }) + "\n"))
                throw new InvalidOperationException("Single stack hidden: " + single);
            report.Add("PASS: ordinary stackable Player effect includes one stack despite visual numeral suppression");
            var shortLines = new List<string>();
            typeof(Plugin).Assembly.GetType("InkboundAccess.Buffers.GameBufferSources").GetMethod("AddStatuses", Flags)
                .Invoke(null, new object[] { Player, App.WorldClient.GetPredictedWorldStateRo(), shortLines, true, false });
            if (shortLines.Count != 1 || shortLines[0] != Loc.T("buffers.effect_stacked", new { count = 1, name = GameText.Key(ordinary.NameKey) }))
                throw new InvalidOperationException("Brief effect readout includes extra text");
            report.Add("PASS: brief effects contain only count and name, while detailed effects include descriptions");
            return report;
        }
        finally { harmonyType.GetMethod("UnpatchSelf").Invoke(harmony, null); Effects.Clear(); }
    }
    public static bool Collect(EntityHandle setUnitHandle, ref IReadOnlyList<ClientUnitState.ClientUnitStatusEffectStateData> statusEffects, ref bool __result)
    {
        if (setUnitHandle != Player) return true;
        statusEffects = Effects; __result = true; return false;
    }
}
