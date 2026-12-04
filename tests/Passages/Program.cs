using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;
using ShinyShoe.Ares.SharedSOs.WorldGen;

// Exercise the production hooks with copied native-change doubles, without game or speech output.
namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)] public class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string method) { } }
    public class HarmonyPrefix : Attribute { }
    public class HarmonyPostfix : Attribute { }
}
namespace ShinyShoe.Ares
{
    public struct EntityHandle { public bool IsValid; }
    public class WorldGenerationHelper { }
    public class WorldStateChange { }
    public class WorldStateChangeStageChunkUnlocked : WorldStateChange { }
    public class WorldStateChanges { public List<WorldStateChange> WorldStateChangesListRo = new(); }
}
namespace ShinyShoe.Ares.SharedSOs.WorldGen
{
    public enum ChunkType { Standard, Bridge }
    public class Chunk { public ChunkType chunkType; }
    public class ChunkStitch
    {
        public enum ChunkStitchDirection { South, North, West, East }
        public ChunkStitchDirection direction;
    }
}
namespace ShinyShoe.SharedDataLoader
{
    public class AssetLibrary
    {
        public Chunk Chunk = new();
        public bool TryGetData<T>(string guid, out T value, bool unused)
        { value = (T)(object)Chunk; return guid != "missing"; }
    }
}
namespace InkboundAccess
{
    public static class Plugin
    {
        public static class Log { public static void LogError(string message) => throw new Exception(message); }
    }
    public static class TextUtil { public static string StripRichText(string text) => text; }
}
namespace InkboundAccess.Localization
{
    public static class LocalizationManager { public static bool Has(string table, string key) => true; }
}
namespace InkboundAccess.Events
{
    public enum LogCategory { Exploration }
    public static class GameEventLog
    {
        public static readonly List<string> Entries = new();
        public static void Notification(string text, LogCategory category) => Entries.Add(text);
    }
}

static class Program
{
    static int checks;
    static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); checks++; }

    static void Main()
    {
        var locale = Directory.GetFiles("assets/locale/en-US", "*.json")
            .SelectMany(path => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Message.LocalizationResolver = (table, key) => locale[key];
        var patch = typeof(PassageEvents).GetNestedType("UnlockPatch", BindingFlags.NonPublic);
        var prefix = patch.GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
        var postfix = patch.GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static);
        var library = new AssetLibrary();

        WorldStateChangeStageChunkUnlocked Unlock(ChunkStitch stitch, bool incoming = true,
            ChunkType type = ChunkType.Standard, bool succeeds = true, string guid = "room")
        {
            library.Chunk.chunkType = type;
            var changes = new WorldStateChanges();
            // A previous unlock in the same batch must never acquire a later opening's direction.
            var previous = new WorldStateChangeStageChunkUnlocked();
            changes.WorldStateChangesListRo.Add(previous);
            var args = new object[] { changes, 0 };
            prefix.Invoke(null, args);
            var opened = new WorldStateChangeStageChunkUnlocked();
            if (succeeds) changes.WorldStateChangesListRo.Add(opened);
            postfix.Invoke(null, new object[] { guid, new EntityHandle { IsValid = incoming }, stitch,
                library, changes, args[1] });
            int count = GameEventLog.Entries.Count;
            PassageEvents.Read(previous);
            Check(GameEventLog.Entries.Count == count, "Earlier batch changes remain silent");
            return opened;
        }

        foreach (var direction in new[] { ChunkStitch.ChunkStitchDirection.North, ChunkStitch.ChunkStitchDirection.East })
        {
            var stitch = new ChunkStitch { direction = direction };
            var opened = Unlock(stitch);
            int count = GameEventLog.Entries.Count;
            Check(count == (direction == ChunkStitch.ChunkStitchDirection.North ? 0 : 1), "Capture is silent until presentation");
            // Direction belongs to this opening even if the mutable authoring object changes.
            stitch.direction = ChunkStitch.ChunkStitchDirection.West;
            PassageEvents.Read(opened);
            Check(GameEventLog.Entries[count] == "Passage opened " + direction.ToString().ToLowerInvariant() + ".", "Actual copied connection direction is localized");
            PassageEvents.Read(opened);
            Check(GameEventLog.Entries.Count == count + 1, "Repeated presentation cannot duplicate the entry");
        }

        int before = GameEventLog.Entries.Count;
        PassageEvents.Read(new WorldStateChangeStageChunkUnlocked());
        foreach (var direction in new[] { ChunkStitch.ChunkStitchDirection.South, ChunkStitch.ChunkStitchDirection.West })
            PassageEvents.Read(Unlock(new ChunkStitch { direction = direction }));
        var north = new ChunkStitch { direction = ChunkStitch.ChunkStitchDirection.North };
        PassageEvents.Read(Unlock(north, incoming: false));
        PassageEvents.Read(Unlock(null));
        PassageEvents.Read(Unlock(north, type: ChunkType.Bridge));
        PassageEvents.Read(Unlock(north, succeeds: false));
        PassageEvents.Read(Unlock(north, guid: "missing"));
        Check(GameEventLog.Entries.Count == before, "Initial rooms, bridges, snapshots, failed unlocks and unsupported directions are silent");
        Console.WriteLine("PASS: " + checks + " passage-opening checks");
    }
}
