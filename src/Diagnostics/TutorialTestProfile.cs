using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using HarmonyLib;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.Ares.Networking;

namespace InkboundAccess.Diagnostics
{
    // Opt-in and fixed for the entire process. Normal profiles are never copied, moved or deleted.
    [HarmonyPatch]
    internal static class TutorialTestProfile
    {
        internal static string Root { get; private set; }
        internal static bool Active => Root != null;
        internal static bool Ready { get; private set; }

        internal static void Initialize()
        {
            string marker = Path.Combine(Paths.ConfigPath, "InkboundAccess", "tutorial-profile.txt");
            if (!File.Exists(marker)) return;
            string name = File.ReadAllText(marker).Trim();
            if (!Regex.IsMatch(name, "^[a-zA-Z0-9_-]{1,64}$"))
            {
                Plugin.Log.LogError("[tutorial-test] Invalid profile name; closing the game without loading progress.");
                UnityEngine.Application.Quit(); return;
            }
            Root = Path.GetFullPath(Path.Combine(Paths.ConfigPath, "InkboundAccess", "tutorial-profiles", name));
            Directory.CreateDirectory(Root);
            Plugin.Log.LogInfo("[tutorial-test] Isolated offline profile: " + Root);
        }

        internal static void VerifyPatches()
        {
            if (!Active) { Ready = true; return; }
            var targets = new[] {
                AccessTools.Method(typeof(ClientConfig), nameof(ClientConfig.IsForceOffline)),
                AccessTools.Method(typeof(OfflineModeSystem.State), nameof(OfflineModeSystem.State.SetIsOffline)),
                AccessTools.Method(typeof(OfflineModeSystem), nameof(OfflineModeSystem.GetFullSaveDir)),
                AccessTools.Method(typeof(OfflineModeSystem), nameof(OfflineModeSystem.GetFullSaveBackupDir)),
                AccessTools.Method(typeof(SaveGameSystem), nameof(SaveGameSystem.GetFullSaveGameTopDir)),
                AccessTools.Method(typeof(StandaloneSaveDirectoryUtility), nameof(StandaloneSaveDirectoryUtility.GetRootDirectory)),
                AccessTools.Method(typeof(OfflineModeSystemHelper), nameof(OfflineModeSystemHelper.SetOfflineModeAndShutDown)),
                AccessTools.Method(typeof(OfflineModeSystem), "OnEnterState_InitTransitionOut"),
                AccessTools.Method(typeof(MockDataControllerClientOffline), "LoadPlayerSaveFile") };
            Ready = targets.All(method => method != null && Harmony.GetPatchInfo(method)?.Prefixes.Any(
                patch => patch.owner == Plugin.Guid && patch.PatchMethod.DeclaringType == typeof(TutorialTestProfile)) == true);
            if (!Ready)
            {
                Plugin.Log.LogError("[tutorial-test] Save isolation patches incomplete; closing before progress can load.");
                UnityEngine.Application.Quit();
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(OfflineModeSystem), "OnEnterState_InitTransitionOut")]
        private static void Seed(OfflineModeSystem.Components comps)
        {
            if (!Active || !Ready) return;
            try
            {
                string playerId = comps.playerAccount.PlayerId;
                if (string.IsNullOrEmpty(playerId)) return;
                comps.offline.SetPlayerId(playerId, comps.environmentConfig.GetEnvironmentType(), comps.clientConfig.IsMockBackend());
                string suffix = "_Tutorial_" + Path.GetFileName(Root);
                if (!comps.offline.onlineSaveCountPlayerPrefKey.EndsWith(suffix, StringComparison.Ordinal))
                    comps.offline.onlineSaveCountPlayerPrefKey += suffix;
                EnsureSeed(playerId, comps.offline, comps.assetLibrary);
            }
            catch (Exception error) { Ready = false; Plugin.Log.LogError("[tutorial-test] Fresh player failed: " + error); }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MockDataControllerClientOffline), "LoadPlayerSaveFile")]
        private static void SeedBeforeRead(MockDataControllerClientOffline __instance)
        {
            if (!Active || !Ready) return;
            try { EnsureSeed(__instance.playerId, __instance.offlineRo, __instance.assetLibrary); }
            catch (Exception error) { Ready = false; Plugin.Log.LogError("[tutorial-test] Fresh player failed: " + error); }
        }

        private static void EnsureSeed(string playerId, OfflineModeSystem.State.IReadonly offline, ShinyShoe.SharedDataLoader.AssetLibrary library)
        {
            if (string.IsNullOrEmpty(playerId)) return;
            string path = offline.GetPlayerSaveCompletedFilePath();
            if (!Path.GetFullPath(path).StartsWith(Root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Test save escaped its isolated directory.");
            if (File.Exists(path) || File.Exists(offline.GetPlayerSaveBackupFilePath())) return;
            var character = NetworkingWrapperHelper.GetDefaultCharacterSheet(library.GetOrLoadGlobalGameData().GetDefaultCharacterClassData(), library);
            character.playerId = playerId; character.characterId = Guid.NewGuid().ToString("N");
            character.characterIdentityJson = "{\"displayName\":\"InkboundAccessTest\"}";
            character.lastUpdatedUtc = character.lastPlayingUtc = DateTime.UtcNow.ToString("o");
            var save = new PlayerSaveFile(new PlayerSaveFileHeader(playerId, character.characterId, OfflineType.OfflineMode, 0, default, 0),
                NetworkingWrapperHelper.GetDefaultPlayerData(library), character, new OfflineProgressReport());
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (!OfflineModeSystemHelper.WritePlayerSaveToCompletedFile(save, offline)) throw new IOException("Could not write fresh test player.");
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ClientConfig), nameof(ClientConfig.IsForceOffline))]
        private static bool Offline(ref bool __result) { if (!Active) return true; __result = true; return false; }

        [HarmonyPrefix, HarmonyPatch(typeof(OfflineModeSystem.State), nameof(OfflineModeSystem.State.SetIsOffline))]
        private static void ForceOffline(ref OnlineStatus onlineStatus) { if (Active) onlineStatus = OnlineStatus.Offline; }

        [HarmonyPrefix, HarmonyPatch(typeof(OfflineModeSystemHelper), nameof(OfflineModeSystemHelper.SetOfflineModeAndShutDown))]
        private static bool NoModeSwitch() => !Active;

        [HarmonyPostfix, HarmonyPatch(typeof(OfflineModalScreenVisual), nameof(OfflineModalScreenVisual.Initialize))]
        private static void DisableOnline(OfflineModalScreenVisual __instance)
        { if (Active) __instance.onlineButton.SetState(GameUIButton.StateType.Disabled); }

        [HarmonyPrefix, HarmonyPatch(typeof(OfflineModeSystem), nameof(OfflineModeSystem.GetFullSaveDir))]
        private static bool PlayerSaves(ref string __result) => DirectoryPath("latest-player-save", ref __result);

        [HarmonyPrefix, HarmonyPatch(typeof(OfflineModeSystem), nameof(OfflineModeSystem.GetFullSaveBackupDir))]
        private static bool Backups(ref string __result) => DirectoryPath("backup-player-save", ref __result);

        [HarmonyPrefix, HarmonyPatch(typeof(SaveGameSystem), nameof(SaveGameSystem.GetFullSaveGameTopDir))]
        private static bool RunSaves(ref string __result) => DirectoryPath("save-game", ref __result);

        [HarmonyPrefix, HarmonyPatch(typeof(StandaloneSaveDirectoryUtility), nameof(StandaloneSaveDirectoryUtility.GetRootDirectory))]
        private static bool Preferences(ref string __result) => DirectoryPath("", ref __result);

        private static bool DirectoryPath(string child, ref string result)
        {
            if (!Active) return true;
            result = Path.Combine(Root, child);
            return false;
        }
    }
}
