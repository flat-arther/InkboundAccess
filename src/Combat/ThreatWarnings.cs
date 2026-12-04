using System.Collections.Generic;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe.Ares;
using UnityEngine;

namespace InkboundAccess.Combat
{
    // Global effects have no geometric exit. Announce new/changed native intents once, without
    // turning them into ground danger or repeating on every cursor movement.
    internal static class ThreatWarnings
    {
        private static readonly ZoneTransitions Changes = new ZoneTransitions();
        private static float _nextPoll;

        internal static void Tick()
        {
            if (!WorldModel.Available || !NavigationCursor.InCombat) { Changes.Reset(); _nextPoll = 0; return; }
            if (!NavigationCursor.Active || !NavigationCursor.InitializedForWorld || !NavigationCursor.CursorSettled
                || BindingPreview.CursorReadPending || WorldModel.Application.Targeting.CinematicIsPlaying) return;
            var world = NavigationCursor.World;
            var local = NavigationCursor.Player;
            if (WorldEngineHelper.GetTurnPhase(world, local) != TurnPhase.PlayerTurn
                || world.GetUnitCombatDBRo().GetHasEndedTurnState(local)
                || !TurnStatus.PlayerTurnReady(world, local)) return;
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + .25f;
            var combat = world.GetUnitCombatDBRo().GetCombatZoneEntityHandle(local);
            if (!world.GetCombatZoneDBRo().TryGetCombatStateRo(combat, out var state)) return;
            string context = world.GetWorldGenerationDBRo().GetStageGuid() + ":" + local.Handle + ":" + combat.Handle
                + ":" + state.GetTurnPhaseStateMachineRo().GetCurrentTurn();
            GameText.Localization = WorldModel.Application.GetLocalizationRo();
            var warnings = new List<ZoneTransitions.Zone>();
            foreach (var threat in ThreatZones.Collect(world, local))
            {
                if (!threat.TeamWide || !TeamThreats.Affects(threat, local, world, out bool independent)) continue;
                var intent = world.GetAIActionIntentDBRo().GetAIActionIntentState(threat.Owner);
                if (!intent.TryGetRegularIntentState(out var regular, out var unused)
                    || regular.ActionTiming != AIActionTimingType.OnNextTurn) continue;
                warnings.Add(new ZoneTransitions.Zone { Id = threat.Owner.Handle + ":" + threat.Intent.Ability.Guid,
                    Speech = Loc.T("threat.team_warning", new { name = IncomingThreats.SourceName(threat.Owner, world),
                        timing = TeamThreats.Timing(threat, world), movement = TeamThreats.Movement(independent),
                        effect = GameText.Key(threat.Intent.Ability.NameKey),
                        targets = TeamThreats.TargetNames(threat, world),
                        damage = threat.Intent.Damage > 0 ? Loc.T("incoming.damage", new { damage = threat.Intent.Damage }) : null }) });
            }
            var lines = Changes.Read(context, false, warnings, false, null);
            if (lines.Count == 0) return;
            HazardAudioSystem.PlayTeamWarning();
            NavigationCursor.Announce(Message.Join("\n", lines.ConvertAll(line => Message.Raw(line)).ToArray()).Resolve());
        }
    }
}
