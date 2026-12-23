using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FixedPointy;
using ShinyShoe;
using ShinyShoe.Ares;
using InkboundAccess.Diagnostics;
using static InkboundAccess.Diagnostics.DevContext;
using Data = ShinyShoe.Ares.SharedSOs;

// Read-only snapshot of scanner entrance names and their native localization sources.
public static class InkboundQuery
{
    public static object Run()
    {
        var world = App.GetWorldClientRo().GetPredictedWorldStateRo();
        var lib = App.AssetLibrary;
        var local = App.GetNetworkRo().LocalEntityHandleInWorld;
        var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var model = typeof(InkboundAccess.Plugin).Assembly.GetType("InkboundAccess.Exploration.WorldModel");
        var args = new object[] { null, false, false };
        var items = ((IEnumerable)model.GetMethod("Collect", flags).Invoke(null, args)).Cast<object>().ToArray();
        var entries = new List<object>();
        foreach (var item in items)
        {
            var t = item.GetType();
            int id = (int)t.GetField("Id").GetValue(item);
            var h = new EntityHandle(id);
            if (!InteractableHelper.TryGetInteractableData(h, world.GetInteractableDBRo(), lib, out var data)) continue;
            var pos = world.GetWorldBoardDBRo().GetEntityPosition(h);
            string nativeKey = (string)typeof(OverheadScreen).GetMethod("GetInteractableHoverTextKey", flags)
                .Invoke(null, new object[] { h, data, world, App.GetLocalizationRo(), lib });
            bool pending = world.GetWorldGenerationDBRo().TryGetPendingChunkChoiceForInteractable(h, out var choice);
            Data.WorldGen.Chunk chunk = null;
            if (pending) lib.TryGetData(choice.GetChunkGuid(), out chunk, false);
            entries.Add(Object("id", id, "asset", data.name, "guid", data.Guid,
                "name", t.GetField("Name").GetValue(item), "description", t.GetField("Description").GetValue(item),
                "baseKey", data.NameKey, "nativeKey", nativeKey,
                "baseText", App.GetLocalizationRo().LocalizeSafe(data.NameKey),
                "nativeText", App.GetLocalizationRo().LocalizeSafe(nativeKey),
                "tag", data.GameplayTagForChunkSelection, "pending", pending,
                "chunk", chunk?.name, "overrideKey", chunk?.interactableNameLeadingToChunkOverride,
                "overrideText", chunk == null ? null : App.GetLocalizationRo().LocalizeSafe(chunk.interactableNameLeadingToChunkOverride),
                "stage", data.StageToTransitionTo?.name, "stageKey", data.StageToTransitionTo?.NameKey,
                "bossName", data.VillainData == null ? null : App.GetLocalizationRo().LocalizeSafe(data.VillainData.NameKey),
                "bossDescription", data.VillainData == null ? null : App.GetLocalizationRo().LocalizeSafe(data.VillainData.DescriptionKey),
                "pendingBoss", data.VillainData != null && world.GetWorldGenerationDBRo().TryFindPendingVillain(data.VillainData.Guid, out var boss),
                "x", pos.X.ToFloat(), "z", pos.Y.ToFloat()));
        }
        var p = world.GetWorldBoardDBRo().GetEntityPosition(local);
        return Object("playerX", p.X.ToFloat(), "playerZ", p.Y.ToFloat(), "objects", entries);
    }
}
