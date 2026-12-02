using System.Collections.Generic;
using InkboundAccess.Exploration;
using InkboundAccess.Localization;
using InkboundAccess.Screens;
using ShinyShoe.Ares;
using UnityEngine;

namespace InkboundAccess.Combat
{
    internal static class CharacterZones
    {
        private static readonly ZoneEntries Entries = new ZoneEntries();
        private static readonly ZoneLocation Location = new ZoneLocation();
        private static WorldState _world;
        private static float _nextSample;

        internal static void Reset() { Entries.Reset(); Location.Reset(); _world = null; _nextSample = 0; }

        internal static void Tick()
        {
            if (!WorldModel.Available || !NavigationCursor.InitializedForWorld) { Reset(); return; }
            if (!NavigationCursor.Active
                || WorldModel.Application.Targeting.CinematicIsPlaying || Time.unscaledTime < _nextSample) return;
            _nextSample = Time.unscaledTime + SimUpdateRate.UpdateRate;
            var app = WorldModel.Application;
            var world = NavigationCursor.World;
            var local = NavigationCursor.Player;
            var units = world.GetUnitCombatDBRo();
            if (!units.GetHasEntity(local) || units.GetIsDead(local) || units.GetIsDespawned(local)) return;
            GameText.Localization = app.GetLocalizationRo();
            var position = world.GetWorldBoardDBRo().GetEntityPosition(local);
            var zones = new List<ZoneTransitions.Zone>();
            var room = RoomZones.At(world, local, position);
            string locationId = room == null ? null : "room:" + room.Id;
            string locationName = room?.Name;
            var combat = units.GetCombatZoneEntityHandle(local);
            if (combat.IsValid && world.GetCombatZoneDBRo().TryGetCombatStateRo(combat, out _))
            {
                bool insideArena = (position - world.GetWorldBoardDBRo().GetEntityPosition(combat)).GetMagnitude()
                    <= world.GetCombatZoneDBRo().GetFenceRadius(combat);
                if (insideArena && room == null)
                { locationId = "arena:" + combat.Handle; locationName = Loc.T("scanner.combat_area"); }
                // Use the actual character position in a private copy, never the inspection cursor.
                if (_world == null) _world = new WorldState();
                app.WorldClient.GetPredictedWorldStateCopy(_world);
                zones.AddRange(CursorZones.Collect(_world, local, position, concise: true, trackBandLayers: true));
            }
            string context = world.GetWorldGenerationDBRo().GetStageGuid() + ":" + local.Handle;
            var entered = Entries.Read(context, zones);
            string environment = Location.Read(context, locationId, locationName);
            string readout = Message.Join("\n", Message.Raw(environment),
                Message.Raw(Entries.Exited.Count == 0 ? null : Loc.T("zones.off", new {
                    zones = Message.Join("\n", Entries.Exited.ConvertAll(zone => Message.Raw(zone.Name ?? zone.Speech)).ToArray()) })),
                Message.Raw(entered.Count == 0 ? null : Loc.T("zones.on", new {
                    zones = Message.Join("\n", entered.ConvertAll(zone => Message.Raw(zone.Speech)).ToArray()) }))).Resolve();
            if (!string.IsNullOrEmpty(readout)) NavigationCursor.Announce(readout);
        }
    }
}
