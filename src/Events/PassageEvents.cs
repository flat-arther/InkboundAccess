using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using Data = ShinyShoe.Ares.SharedSOs;
using ChunkStitch = ShinyShoe.Ares.SharedSOs.WorldGen.ChunkStitch;

namespace InkboundAccess.Events
{
    // Unlock notices have no payload. Attach copied direction to the exact native change,
    // then report it only when that change reaches the real presentation stream.
    internal static class PassageEvents
    {
        private sealed class Passage
        {
            internal ChunkStitch.ChunkStitchDirection Direction;
        }

        private static readonly ConditionalWeakTable<WorldStateChangeStageChunkUnlocked, Passage> Openings
            = new ConditionalWeakTable<WorldStateChangeStageChunkUnlocked, Passage>();

        internal static void Read(WorldStateChangeStageChunkUnlocked change)
        {
            if (!Openings.TryGetValue(change, out var passage)) return;
            Openings.Remove(change);
            string direction = passage.Direction == ChunkStitch.ChunkStitchDirection.North
                ? "scanner.direction.north" : "scanner.direction.east";
            GameEventLog.Notification(Loc.T("log.passage_opened", new { direction = Loc.T(direction) }),
                LogCategory.Exploration);
        }

        [HarmonyPatch(typeof(WorldGenerationHelper), "UnlockChunk")]
        private static class UnlockPatch
        {
            [HarmonyPrefix]
            private static void Prefix(WorldStateChanges worldStateChanges, out int __state)
                => __state = worldStateChanges.WorldStateChangesListRo.Count;

            [HarmonyPostfix]
            private static void Postfix(string chunkGuid, EntityHandle incomingChunkHandle, ChunkStitch exitStitch,
                AssetLibrary assetLibrary, WorldStateChanges worldStateChanges, int __state)
            {
                try
                {
                    var incoming = incomingChunkHandle;
                    if (!incoming.IsValid || exitStitch == null
                        || (exitStitch.direction != ChunkStitch.ChunkStitchDirection.North
                            && exitStitch.direction != ChunkStitch.ChunkStitchDirection.East)
                        || !assetLibrary.TryGetData<Data.WorldGen.Chunk>(chunkGuid, out var chunk, false)
                        || chunk.chunkType != Data.WorldGen.ChunkType.Standard) return;
                    var changes = worldStateChanges.WorldStateChangesListRo;
                    for (int i = __state; i < changes.Count; i++)
                        if (changes[i] is WorldStateChangeStageChunkUnlocked opened)
                            Openings.Add(opened, new Passage { Direction = exitStitch.direction });
                }
                catch (Exception e) { Plugin.Log.LogError("[events:passage] " + e); }
            }
        }
    }
}
