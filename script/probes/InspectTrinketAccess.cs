using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.Screens;
using ShinyShoe;
using ShinyShoe.Ares;
using UnityEngine;
using Data = ShinyShoe.Ares.SharedSOs;

// Read-only: native access flags and current-world objects, including scanner exclusions.
public static class InkboundQuery
{
    public static object Run()
    {
        var app = DevContext.App;
        if (app == null || app.GetGameFsmRo().GetGameState() != GameState.World) return "World not ready";
        var world = app.GetWorldClientRo().GetPredictedWorldStateRo();
        var player = app.GetNetworkRo().LocalEntityHandleInWorld;
        var assets = app.GetAssetLibrary();
        var viewers = app.GetAppViewersDBRo();
        var model = typeof(GameText).Assembly.GetType("InkboundAccess.Exploration.WorldModel", true);
        var statics = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var scanned = (IEnumerable)model.GetMethod("Collect", statics).Invoke(null, new object[] { null, false });
        var scanner = new Dictionary<int, object>();
        foreach (var item in scanned)
        {
            var type = item.GetType();
            int id = (int)type.GetField("Id").GetValue(item);
            scanner[id] = DevContext.Object("id", id, "name", type.GetField("Name").GetValue(item),
                "nodes", ((IEnumerable<string>)type.GetField("Nodes").GetValue(item)).ToArray());
        }
        var flags = new List<object>();
        foreach (string id in new[] { "CltFjRk1", "5jQWDjUo", "0nnhu08n", "BIkemkub", "42HL0R6B" })
        {
            if (!assets.TryGetData<Data.PlayerRecordVariableData>(id, out var data)) continue;
            object value = null;
            if (data.Lifetime != PlayerRecordVariableLifetime.Queried && data.Lifetime != PlayerRecordVariableLifetime.QuestObjectiveOnly)
            {
                var native = world.GetPlayerRecordDBRo().GetPlayerRecordValue(player, data);
                value = data.DataType == PlayerRecordVariableDataType.Bool ? (object)native.GetBool() : native.GetInt();
            }
            flags.Add(DevContext.Object("id", id, "lifetime", data.Lifetime.ToString(), "value", value));
        }
        var objects = new List<object>();
        foreach (var entity in world.GetWorldBoardDBRo().GetEntityInWorlds())
        {
            if (world.GetEntityDBRo().GetEntityType(entity, false) != EntityType.Interactable) continue;
            if (!InteractableHelper.TryGetInteractableData(entity, world.GetInteractableDBRo(), assets, out var data)) continue;
            bool hasViewer = viewers.TryGetViewer<IDataViewerEntityGeneral>(entity, out var viewer);
            var controller = viewer as WorldInteractableController;
            bool cabinet = data.Guid == "kMNDKqNV" || data.Guid == "vds9pqj4" || data.Guid == "vgRBLgEs";
            bool visible = hasViewer && (bool)model.GetMethod("IsVisible", statics).Invoke(null, new object[] { viewer });
            if (!cabinet && !visible) continue;
            objects.Add(DevContext.Object("entity", entity.Handle, "dataId", data.Guid, "name", GameText.Key(data.NameKey),
                "hasViewer", hasViewer, "nativeVisible", hasViewer && viewer.GetEntityVisible(), "scannerVisible", visible,
                "scanned", scanner.ContainsKey(entity.Handle), "canInteract", controller != null && controller.CanInteract,
                "state", controller == null ? null : typeof(WorldInteractableController).GetField("currentState", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller)?.ToString(),
                "renderers", controller == null || !cabinet ? null : controller.GetComponentsInChildren<Renderer>(true).Select(r =>
                    DevContext.Object("name", r.name, "enabled", r.enabled, "active", r.gameObject.activeInHierarchy)).ToArray()));
        }
        var quests = new List<object>();
        foreach (string id in new[] { "1ecNmdm4", "VQfmKa4N" })
        {
            if (!assets.TryGetData<Data.QuestData>(id, out var quest)) continue;
            quests.Add(DevContext.Object("quest", id, "objectives", quest.Objectives.SelectMany(o => o.SubObjectives).Select(o =>
                DevContext.Object("subobjective", o.Id, "record", o.PlayerRecord?.Guid,
                    "progress", world.GetQuestDBRo().FindQuestSubObjectiveProgress(player, id, o.Id))).ToArray()));
        }
        return DevContext.Object("flags", flags, "quests", quests, "objects", objects, "scanner", scanner.Values.ToArray());
    }
}
