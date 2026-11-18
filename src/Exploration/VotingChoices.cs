using System.Collections.Generic;
using System.Runtime.CompilerServices;
using InkboundAccess.Combat;
using InkboundAccess.Events;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using ShinyShoe;
using ShinyShoe.Ares;
using ShinyShoe.SharedDataLoader;

namespace InkboundAccess.Exploration
{
    internal static partial class VotingChoices
    {
        // Keep the copied name with the native event, even if the vote immediately removes the exit.
        private static readonly ConditionalWeakTable<WorldStateChangeChannelingStarted, string> Names
            = new ConditionalWeakTable<WorldStateChangeChannelingStarted, string>();

        internal static void RememberName(WorldStateChangeChannelingStarted vote, string name)
        {
            if (!string.IsNullOrWhiteSpace(name)) Names.GetValue(vote, _ => name);
        }

        internal static void Stopped(WorldStateChangeChannelingStopped vote, EntityHandle local)
        {
            if (vote.PlayerHandle == local && vote.Reason == PlayerVotingHelper.EndVoteReason.PlayerMoved)
                ScreenReader.Say(Loc.T("vote.canceled"));
        }

        private static bool IsPartyPlayer(EntityHandle player, EntityHandle local, UnitCombatDB.IReadonly units)
        {
            if (!units.GetHasEntity(player) || !units.GetHasEntity(local)
                || string.IsNullOrEmpty(units.GetPlayerId(player))) return false;
            if (player == local) return true;
            string party = units.GetPartyId(local);
            return !string.IsNullOrEmpty(party) && units.GetPartyId(player) == party;
        }

        internal static string Annotate(string name, EntityHandle choice, WorldState.IReadonly world,
            EntityHandle local, AssetLibrary library)
        {
            var units = world.GetUnitCombatDBRo();
            var votes = world.GetPlayerVotingDBRo();
            var players = new List<Message>();
            foreach (var player in units.GetUnits())
                if (IsPartyPlayer(player, local, units) && votes.GetHasEntity(player)
                    && votes.GetChannelingGenericInteractable(player) == choice)
                    players.Add(Message.Raw(UnitNames.Get(player, world, library)));
            return players.Count == 0 ? name : Loc.T("vote.chosen_by", new
            {
                name, players = Message.Join(", ", players.ToArray()),
            });
        }

        internal static void Read(WorldStateChangeChannelingStarted vote, WorldState.IReadonly world,
            EntityHandle local, AssetLibrary library, LocalizationSystem.State.IReadonly localization)
        {
            if (!IsPartyPlayer(vote.PlayerHandle, local, world.GetUnitCombatDBRo())) return;
            if (!Names.TryGetValue(vote, out string name))
                name = WorldModel.InteractableName(vote.InteractableHandle, vote.PlayerHandle, world, library, localization, vote);
            if (string.IsNullOrWhiteSpace(name)) name = Loc.T("scanner.unnamed");
            GameEventLog.Notification(Loc.T("log.vote_choice", new
            {
                player = UnitNames.Get(vote.PlayerHandle, world, library), name,
            }), LogCategory.Progression, vote.PlayerHandle == local ? LogPeople.Self : LogPeople.Allies);
        }
    }
}
