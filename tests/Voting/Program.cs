using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using ShinyShoe.Ares;

// API doubles isolate vote routing/annotation from Unity and all speech/desktop output.
namespace ShinyShoe.SharedDataLoader { public class AssetLibrary { } }
namespace ShinyShoe { public class LocalizationSystem { public class State { public interface IReadonly { } } } }
namespace ShinyShoe.Ares
{
    public record struct EntityHandle(int Handle);
    public class UnitCombatDB
    {
        public interface IReadonly
        {
            bool GetHasEntity(EntityHandle entity);
            string GetPlayerId(EntityHandle entity);
            string GetPartyId(EntityHandle entity);
            IEnumerable<EntityHandle> GetUnits();
        }
    }
    public class PlayerVotingDB
    {
        public interface IReadonly
        {
            bool GetHasEntity(EntityHandle entity);
            EntityHandle GetChannelingGenericInteractable(EntityHandle entity);
        }
    }
    public class WorldState
    {
        public interface IReadonly
        {
            UnitCombatDB.IReadonly GetUnitCombatDBRo();
            PlayerVotingDB.IReadonly GetPlayerVotingDBRo();
        }
    }
    public class WorldStateChangeChannelingStarted
    {
        public EntityHandle PlayerHandle, InteractableHandle;
    }
    public static class PlayerVotingHelper
    {
        public enum EndVoteReason { CompletedSuccessfully, PlayerMoved, PlayerPartyChanged }
    }
    public class WorldStateChangeChannelingStopped
    {
        public EntityHandle PlayerHandle;
        public PlayerVotingHelper.EndVoteReason Reason;
    }
}
namespace InkboundAccess.Speech
{
    internal static class ScreenReader
    {
        internal static readonly List<string> Spoken = new();
        internal static void Say(string text) => Spoken.Add(text);
    }
}
namespace InkboundAccess
{
    public static class TextUtil { public static string StripRichText(string text) => text?.Trim(); }
}
namespace InkboundAccess.Localization
{
    public static class LocalizationManager { public static bool Has(string table, string key) => true; }
}
namespace InkboundAccess.Combat
{
    internal static class UnitNames
    {
        internal static string Get(EntityHandle player, WorldState.IReadonly world,
            ShinyShoe.SharedDataLoader.AssetLibrary library) => "Player" + player.Handle;
    }
}
namespace InkboundAccess.Exploration
{
    internal static class WorldModel
    {
        internal static string Name = "The Proving Grounds";
        internal static string InteractableName(EntityHandle handle, EntityHandle player, WorldState.IReadonly world,
            ShinyShoe.SharedDataLoader.AssetLibrary library, ShinyShoe.LocalizationSystem.State.IReadonly localization,
            WorldStateChangeChannelingStarted vote) => Name;
    }
}
namespace InkboundAccess.Events
{
    internal enum LogCategory { Progression }
    internal enum LogPeople { Self, Allies }
    internal static class GameEventLog
    {
        internal static readonly List<(string Text, LogCategory Category, LogPeople People)> Entries = new();
        internal static void Notification(string text, LogCategory category, LogPeople people)
            => Entries.Add((text, category, people));
    }
}
internal sealed class World : WorldState.IReadonly, UnitCombatDB.IReadonly, PlayerVotingDB.IReadonly
{
    internal readonly Dictionary<EntityHandle, (string Id, string Party)> Players = new();
    internal readonly Dictionary<EntityHandle, EntityHandle> Votes = new();
    public UnitCombatDB.IReadonly GetUnitCombatDBRo() => this;
    public PlayerVotingDB.IReadonly GetPlayerVotingDBRo() => this;
    public bool GetHasEntity(EntityHandle entity) => Players.ContainsKey(entity);
    public string GetPlayerId(EntityHandle entity) => Players[entity].Id;
    public string GetPartyId(EntityHandle entity) => Players[entity].Party;
    public IEnumerable<EntityHandle> GetUnits() => Players.Keys;
    public EntityHandle GetChannelingGenericInteractable(EntityHandle entity) => Votes.GetValueOrDefault(entity);
}
internal static class Program
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }
    public static void Main()
    {
        using var locale = JsonDocument.Parse(File.ReadAllText("assets/locale/en-US/ui.json"));
        Message.LocalizationResolver = (table, key) => locale.RootElement.GetProperty(key).GetString();
        var world = new World();
        var local = new EntityHandle(1);
        var ally = new EntityHandle(2);
        var third = new EntityHandle(3);
        var outsider = new EntityHandle(4);
        var npc = new EntityHandle(5);
        var choice = new EntityHandle(100);
        var other = new EntityHandle(101);
        world.Players[local] = ("one", "party");
        world.Players[ally] = ("two", "party");
        world.Players[third] = ("three", "party");
        world.Players[outsider] = ("four", "other-party");
        world.Players[npc] = ("", "party");
        string Name(EntityHandle target) => VotingChoices.Annotate("The Proving Grounds", target, world, local, null);
        Check(Name(choice) == "The Proving Grounds", "Unchosen name is unchanged");
        world.Votes[local] = choice;
        world.Votes[ally] = choice;
        world.Votes[third] = choice;
        world.Votes[outsider] = choice;
        world.Votes[npc] = choice;
        Check(Name(choice) == "The Proving Grounds, chosen by Player1, Player2, Player3", "All current party voters, including self; exclude outsiders/NPCs");
        Check(Name(other) == "The Proving Grounds", "Votes apply only to the chosen object ID");
        world.Votes.Remove(ally);
        Check(Name(choice) == "The Proving Grounds, chosen by Player1, Player3", "Cancellation immediately removes voter");
        world.Votes[third] = other;
        Check(Name(choice) == "The Proving Grounds, chosen by Player1", "Changing choice removes old annotation");
        Check(Name(other) == "The Proving Grounds, chosen by Player3", "Changing choice annotates new target");
        world.Votes.Clear();
        Check(Name(choice) == "The Proving Grounds", "Completion/reset removes suffix");
        void Read(EntityHandle player) => VotingChoices.Read(new() { PlayerHandle = player, InteractableHandle = choice }, world, local, null, null);
        Read(local); Read(ally); Read(outsider); Read(npc); Read(new EntityHandle(99));
        Check(GameEventLog.Entries.Count == 2, "Only party player vote events are logged");
        Check(GameEventLog.Entries[0] == ("Player1 chose The Proving Grounds.", LogCategory.Progression, LogPeople.Self), "Self log uses actual display name and Progression/Self");
        Check(GameEventLog.Entries[1] == ("Player2 chose The Proving Grounds.", LogCategory.Progression, LogPeople.Allies), "Ally log uses object base name without chosen-by suffix");
        world.Players[local] = ("one", "");
        world.Players[ally] = ("two", "");
        world.Votes[ally] = choice;
        Check(Name(choice) == "The Proving Grounds", "Unpartied hub players do not share votes");
        Read(ally);
        Check(GameEventLog.Entries.Count == 2, "Unpartied hub votes do not enter history");
        world.Players.Remove(local);
        Check(Name(choice) == "The Proving Grounds", "Removed local entity is safe");
        Read(ally);
        Check(GameEventLog.Entries.Count == 2, "Scene teardown cannot create vote events");
        void Stop(EntityHandle player, PlayerVotingHelper.EndVoteReason reason)
            => VotingChoices.Stopped(new() { PlayerHandle = player, Reason = reason }, local);
        Stop(local, PlayerVotingHelper.EndVoteReason.PlayerMoved);
        Check(InkboundAccess.Speech.ScreenReader.Spoken.Count == 1
            && InkboundAccess.Speech.ScreenReader.Spoken[0] == "Choice canceled.", "Local movement cancellation speaks localized feedback");
        Stop(ally, PlayerVotingHelper.EndVoteReason.PlayerMoved);
        Stop(local, PlayerVotingHelper.EndVoteReason.CompletedSuccessfully);
        Stop(local, PlayerVotingHelper.EndVoteReason.PlayerPartyChanged);
        Check(InkboundAccess.Speech.ScreenReader.Spoken.Count == 1, "Other players, completion and party changes stay silent");
        Check(GameEventLog.Entries.Count == 2, "Cancellation feedback never adds an event entry");

        world.Players[local] = ("one", "party");
        world.Players[ally] = ("two", "party");
        var confirmedVote = new WorldStateChangeChannelingStarted { PlayerHandle = ally, InteractableHandle = choice };
        VotingChoices.RememberName(confirmedVote, WorldModel.Name);
        WorldModel.Name = null;
        Check(GameEventLog.Entries.Count == 2, "Capturing a name does not announce before presentation");
        VotingChoices.Read(confirmedVote, world, local, null, null);
        Check(GameEventLog.Entries[2] == ("Player2 chose The Proving Grounds.", LogCategory.Progression, LogPeople.Allies),
            "Confirmed vote keeps the exit name after removal");
        WorldModel.Name = "A different exit";
        Read(ally);
        Check(GameEventLog.Entries[3].Text == "Player2 chose A different exit.",
            "Another event with the same handles uses its own name");
        Console.WriteLine("PASS: " + checks + " voting checks");
    }
}
