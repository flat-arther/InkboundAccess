using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using InkboundAccess.Exploration;
using ShinyShoe;
using ShinyShoe.EcsEventSystem;

namespace InkboundAccess.Screens
{
    /// <summary>Let native screen destruction finish before releasing its scene's Unity objects.</summary>
    [HarmonyPatch]
    internal static class ScreenSceneCleanup
    {
        // Store's child screens share its scene and must also leave the registry first.
        private static readonly Dictionary<string, ScreenName[]> Owners = new Dictionary<string, ScreenName[]>
        {
            ["LevelPassStore"] = new[] { ScreenName.LevelPassStore, ScreenName.Store, ScreenName.StoreBuyItem, ScreenName.LevelPassStoreDecoration },
            ["Logbook"] = new[] { ScreenName.Logbook },
            ["Cosmetics"] = new[] { ScreenName.Cosmetics },
            ["Trinkets"] = new[] { ScreenName.Trinkets },
            ["ClassSelect"] = new[] { ScreenName.ClassSelect },
            ["CharacterCustomization"] = new[] { ScreenName.CharacterCustomization },
            ["EndRun"] = new[] { ScreenName.EndRun },
            ["DailyChallengeDetails"] = new[] { ScreenName.DailyChallengeDetails },
            ["RunDetails"] = new[] { ScreenName.RunDetails },
        };
        private static readonly HashSet<string> Pending = new HashSet<string>();

        // Native world cleanup omits these independently loaded screens. A lobby disconnect
        // unloads their visuals but otherwise leaves the screens registered, so Resume reuses
        // empty screens instead of initializing and loading fresh ones.
        [HarmonyPrefix, HarmonyPatch(typeof(WorldScreen), "DeinitializeInternal")]
        private static void IncludeMissingWorldScreens()
        {
            try
            {
                if (!WorldScreen.OwnSceneWorldScreens.Contains(ScreenName.DailyChallengeDetails))
                    WorldScreen.OwnSceneWorldScreens.Add(ScreenName.DailyChallengeDetails);
                if (!WorldScreen.OwnSceneWorldScreens.Contains(ScreenName.RunDetails))
                    WorldScreen.OwnSceneWorldScreens.Add(ScreenName.RunDetails);
            }
            catch (Exception error) { Plugin.Log.LogError($"[ScreenSceneCleanup] {error}"); }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(WorldScreen), "HandleEventRequestCleanupOwnSceneWorldScreens")]
        private static void BeforeOwnSceneCleanup() => IncludeMissingWorldScreens();

        private static bool HasOwner(ScreenSystem.State screens, string scene) =>
            Owners.TryGetValue(scene, out var owners) && owners.Any(name => screens.FindScreen(name) != null);

        [HarmonyPrefix, HarmonyPatch(typeof(SceneSystem), "UnloadScene", new[] { typeof(SceneSystem.Components), typeof(string) })]
        private static bool Unload(SceneSystem.Components comps, string sceneName)
        {
            try
            {
                if (!HasOwner(comps.screens, sceneName)) return true;
                // Capture only the name, never the pooled Components or EventUnloadScene.
                Pending.Add(sceneName);
                return false;
            }
            catch (Exception error) { Plugin.Log.LogError($"[ScreenSceneCleanup] {error}"); return true; }
        }

        internal static void Tick()
        {
            if (Pending.Count == 0) return;
            var app = WorldModel.Application;
            if (app == null) { Pending.Clear(); return; }
            foreach (string scene in Pending.ToArray())
            {
                if (!app.Scenes.HasScene(scene)) { Pending.Remove(scene); continue; }
                if (HasOwner(app.Screens, scene)) continue;
                // Re-enter the native unload path once native screen event processing has finished.
                app.EventSystemState.AddEvent(EventUnloadScene.Create(scene));
                Pending.Remove(scene);
            }
        }

        internal static void Shutdown() => Pending.Clear();
    }
}
