using System.Collections.Generic;
using InkboundAccess.Events;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Speech;
using ShinyShoe.Ares;

namespace InkboundAccess.Combat
{
    // Real presentation events only; keep copied identities, never pooled callbacks or worlds.
    internal static class TurnStatus
    {
        private static readonly TurnAnnouncementState Announcements = new TurnAnnouncementState();

        private static string Identity(WorldState.IReadonly world, EntityHandle local)
        {
            var zone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local);
            return world.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)
                ? world.GetWorldGenerationDBRo().GetStageGuid() + ":" + local.Handle + ":" + zone.Handle
                    + ":" + combat.GetTurnPhaseStateMachineRo().GetCurrentTurn() : null;
        }

        internal static bool PlayerTurnReady(WorldState.IReadonly world, EntityHandle local)
            => Announcements.PlayerTurnReady(Identity(world, local));

        internal static void Delivered(WorldStateChangeAdvanceTurnPhase change, WorldState.IReadonly world, EntityHandle local)
        {
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(local) || change.CombatZoneEntityHandle != units.GetCombatZoneEntityHandle(local)) return;
            Announcements.DeliverPlayerPhase(change.NewTurnPhase == TurnPhase.PlayerTurn ? Identity(world, local) : null);
        }

        internal static bool HazardReady(WorldState.IReadonly world, EntityHandle local)
        {
            var app = WorldModel.Application;
            return Announcements.HazardReady(Identity(world, local), !app.RunSim.IsMovementInputLocked
                && !app.Targeting.IsTargetingBeginLocked && !app.Targeting.IsTargetingFinalizeLocked);
        }

        internal static void Synchronize(WorldState.IReadonly world, EntityHandle local)
        {
            if (!world.GetUnitCombatDBRo().GetHasEntity(local))
            {
                Announcements.Seed(null, false, false, false); return;
            }
            var phase = WorldEngineHelper.GetTurnPhase(world, local);
            Announcements.Seed(Identity(world, local), phase == TurnPhase.PlayerTurn,
                phase?.IsEnemyTurn() == true, world.GetUnitCombatDBRo().GetHasEndedTurnState(local),
                starting: phase == TurnPhase.StartPlayerTurn);
        }

        internal static void Phase(WorldStateChangeAdvanceTurnPhase change, WorldState.IReadonly world, EntityHandle local)
        {
            var zone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local);
            if (!zone.IsValid || change.CombatZoneEntityHandle != zone) return;
            string identity = Identity(world, local);
            if (identity == null) return;
            bool announce = change.NewTurnPhase == TurnPhase.StartPlayerTurn
                ? Announcements.StartPlayer(identity)
                : change.NewTurnPhase == TurnPhase.PlayerTurn && Announcements.Player(identity);
            if (announce)
            {
                GameEventLog.Notification(Number(world, local), LogCategory.Turns);
            }
            else if (change.NewTurnPhase == TurnPhase.StartEnemyTurn && Announcements.Enemy(identity))
            {
                GameEventLog.Notification(Loc.T("turn.enemies"), LogCategory.Turns, LogPeople.Enemies);
            }
        }

        private static string Number(WorldState.IReadonly world, EntityHandle local)
        {
            var zone = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local);
            return world.GetCombatZoneDBRo().TryGetCombatStateRo(zone, out var combat)
                ? Loc.T("incoming.turn", new { turn = combat.GetTurnPhaseStateMachineRo().GetCurrentTurn() + 1 }) : null;
        }

        internal static bool CanResume(WorldState.IReadonly world, EntityHandle local)
        {
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(local) || units.GetIsDead(local) || !units.GetHasEndedTurnState(local)
                || WorldEngineHelper.GetTurnPhase(world, local) != TurnPhase.PlayerTurn) return false;
            var zone = units.GetCombatZoneEntityHandle(local);
            foreach (var owner in units.GetUnits())
                if (owner != local && units.GetTeam(owner) == Team.Friendly && units.GetCombatZoneEntityHandle(owner) == zone
                    && !units.GetIsDead(owner) && !units.IsPermanentlyDead(owner) && !units.GetHasEndedTurnState(owner)) return true;
            return false;
        }

        internal static void Completed(EntityHandle owner, bool resumed, WorldState.IReadonly world, EntityHandle local)
        {
            if (owner != local) return;
            string identity = Identity(world, local);
            if (!Announcements.Completed(identity, !resumed)) return;
            bool hint = !resumed && world.GetWorldGenerationDBRo().GetMaxPlayerCount() > 1 && CanResume(world, local);
            ScreenReader.Say(Loc.T(resumed ? "turn.resumed" : hint ? "turn.ended_resume" : "turn.ended"));
        }

        internal static void Read()
        {
            var world = WorldModel.Application.WorldClient.GetWorldStateRo();
            var local = NavigationCursor.Player;
            var units = world.GetUnitCombatDBRo();
            var zone = units.GetCombatZoneEntityHandle(local);
            if (!zone.IsValid) { NavigationCursor.Announce(Loc.T("incoming.not_combat")); return; }
            var parts = new List<Message> { Message.Raw(Number(world, local)) };
            var phase = WorldEngineHelper.GetTurnPhase(world, local);
            if (phase?.IsEnemyTurn() == true) parts.Add(Message.Raw(Loc.T("turn.enemies")));
            else if (phase == TurnPhase.PlayerTurn)
            {
                int count = 0;
                foreach (var member in WorldModel.Application.GetPartyRo().Members)
                {
                    var owner = units.GetEntityHandleByPlayerIdCharacterId(member.playerId, member.characterId);
                    if (!units.GetHasEntity(owner) || units.GetCombatZoneEntityHandle(owner) != zone
                        || units.GetIsDead(owner) || units.IsPermanentlyDead(owner) || units.GetHasEndedTurnState(owner)) continue;
                    parts.Add(Message.Raw(TextUtil.StripRichText(member.characterDisplayName)));
                    count++;
                }
                if (count == 0) parts.Add(Message.Raw(Loc.T("turn.no_players")));
            }
            else parts.Add(Message.Raw(Loc.T("turn.changing")));
            NavigationCursor.Announce(Message.Join("\n", parts.ToArray()).Resolve());
        }
    }
}
