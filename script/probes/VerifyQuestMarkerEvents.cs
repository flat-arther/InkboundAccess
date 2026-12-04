using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using InkboundAccess.UI;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.EcsEventSystem;
using static InkboundAccess.Diagnostics.DevContext;

// Run in a loaded world. Compares initial event data with a fresh native marker
// refresh, then tests copied event lifetime and invalidation without quest actions.
// Synthetic events are never queued; the original marker projection is restored.
public static class InkboundQuery
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static int Checks;
    private static void Check(bool condition, string text)
    { if (!condition) throw new Exception(text); Checks++; }
    private static string Field(object marker, string name) => Convert.ToString(marker.GetType().GetField(name, Instance).GetValue(marker));
    private static Dictionary<int, string> Snapshot(IDictionary markers) => markers.Keys.Cast<int>()
        .ToDictionary(id => id, id => Field(markers[id], "Kind") + "|" + Field(markers[id], "NameKey") + "|" + Field(markers[id], "DescriptionKey"));
    public static object Run()
    {
        var app = App;
        if (app.GetGameFsmRo().GetGameState() != GameState.World) throw new Exception("Enter a world first.");
        var world = app.WorldClient.GetWorldStateRo();
        var player = app.GetNetworkRo().LocalEntityHandleInWorld;
        var adapter = typeof(DevContext).Assembly.GetType("InkboundAccess.Exploration.QuestMarkers");
        var markers = (IDictionary)adapter.GetMethod("Collect", Static).Invoke(null, new object[] { app, world });
        var initial = Snapshot(markers);
        var focus = UIManager.Instance.FocusedWidget;
        var root = UIManager.Instance.ActiveRoot;
        var candidates = world.GetWorldBoardDBRo().GetEntityInWorlds().Where(id =>
            world.GetInteractableDBRo().GetHasEntity(id) && app.GetAppViewersDBRo().TryGetViewer<IDataViewerInteractable>(id, out var ignored)).ToArray();
        Check(candidates.Length > 0, "No native interactables to verify.");
        foreach (var id in candidates)
            QuestClientHelper.UpdateQuestAndDialogueVisibility(player, id, app.GetDialogueSystemRo(), app.EventSystemState,
                app.GetAppViewersDBRo(), app.WorldClient.GetWorldEngineRo(), world, app.AssetLibrary);
        var refreshed = Snapshot(markers);
        Check(initial.Count > 0, "Initial native marker events were lost before scanner initialization.");
        Check(initial.Count == refreshed.Count && initial.All(e => refreshed.TryGetValue(e.Key, out var value) && value == e.Value),
            "Initial event projection differs from a fresh native marker refresh.");
        var saved = markers.Keys.Cast<int>().ToDictionary(id => id, id => markers[id]);
        var sourceType = adapter.GetNestedType("NativeSource", BindingFlags.NonPublic);
        var before = sourceType.GetMethod("Before", Static);
        var finished = sourceType.GetMethod("Finished", Static);
        var scope = new object[] { player, candidates[0], world, app.AssetLibrary, null };
        try
        {
            before.Invoke(null, scope);
            int id = candidates[0].Handle;
            foreach (var test in new[] { (false, false, false, "None"), (true, false, false, "SpecialDialogue"),
                (false, true, false, "Dialogue"), (false, false, true, "Interaction"), (true, true, true, "SpecialDialogue") })
            {
                var ev = EventUpdateQuestAndDialogueVisibility.Create(candidates[0], null, null, null, test.Item1, test.Item2, test.Item3);
                ev.ReleaseToPool();
                Check(test.Item4 == "None" ? !markers.Contains(id) : markers.Contains(id) && Field(markers[id], "Kind") == test.Item4,
                    "Marker priority/clear or pooled event lifetime failed: " + test.Item4);
            }
            // Native redirects can target decorations or summon points. The emitted
            // destination is authoritative, not the source's entity handle.
            var destination = world.GetWorldBoardDBRo().GetEntityInWorlds().First(e => e != candidates[0]);
            var redirected = EventUpdateQuestAndDialogueVisibility.Create(destination, null, null, null, false, true, false);
            redirected.ReleaseToPool();
            Check(markers.Contains(destination.Handle) && Field(markers[destination.Handle], "Kind") == "Dialogue", "Redirect destination lost.");
            var gone = new EntityHandle(int.MaxValue - 7);
            var removed = EventUpdateQuestAndDialogueVisibility.Create(gone, null, null, null, false, true, false);
            removed.ReleaseToPool();
            Check(markers.Contains(gone.Handle), "Synthetic removal marker was not received.");
            adapter.GetMethod("Collect", Static).Invoke(null, new object[] { app, world });
            Check(!markers.Contains(gone.Handle), "Despawned marker survived collection.");
            finished.Invoke(null, new[] { scope[4] });
            scope = new object[] { new EntityHandle(int.MaxValue - 8), candidates[0], world, app.AssetLibrary, null };
            before.Invoke(null, scope);
            var foreign = EventUpdateQuestAndDialogueVisibility.Create(destination, null, null, null, false, false, false);
            foreign.ReleaseToPool();
            Check(markers.Contains(destination.Handle), "Foreign player's events cleared local marker data.");
            finished.Invoke(null, new[] { scope[4] });
            adapter.GetMethod("EnsureContext", Static).Invoke(null, new object[] { "quest-marker-test-world", player.Handle });
            Check(markers.Count == 0, "World replacement retained old marker IDs.");
            adapter.GetMethod("EnsureContext", Static).Invoke(null, new object[] { world.GetWorldGenerationDBRo().GetStageGuid(), player.Handle });
        }
        finally
        {
            finished.Invoke(null, new[] { scope[4] });
            markers.Clear();
            foreach (var entry in saved) markers.Add(entry.Key, entry.Value);
            adapter.GetField("_stage", Static).SetValue(null, world.GetWorldGenerationDBRo().GetStageGuid());
            adapter.GetField("_player", Static).SetValue(null, player.Handle);
        }
        Check(adapter.GetField("_source", Static).GetValue(null) == null, "Native source escaped its synchronous callback.");
        Check(UIManager.Instance.FocusedWidget == focus && UIManager.Instance.ActiveRoot == root, "Marker updates changed focus or roots.");
        return Object("checks", Checks, "initialMarkers", initial.Count, "interactables", candidates.Length,
            "result", "PASS: native initial parity, pooled lifetime, clears, redirects, despawns, foreign player and world reset.");
    }
}
