namespace InkboundAccess.Audio
{
    public static class AudioSounds
    {
        public static readonly SoundDefinition[] All =
        {
            // WotR set 1, including its perceived-loudness trims (N/S/E/W).
            new SoundDefinition("WallNorth", "walltones", "north.wav", "walltones.north", "walltones.north_desc", 0f),
            new SoundDefinition("WallSouth", "walltones", "south.wav", "walltones.south", "walltones.south_desc", 7.7f),
            new SoundDefinition("WallEast", "walltones", "east.wav", "walltones.east", "walltones.east_desc", 2.7f),
            new SoundDefinition("WallWest", "walltones", "west.wav", "walltones.west", "walltones.west_desc", 2.7f),
            new SoundDefinition("CompassNorth", "General", "compass_north.wav", "AudioCompassNorthName", "AudioCompassNorthDesc", 0f),
            new SoundDefinition("ControlGained", "General", "control_gained.wav", "AudioControlGainedName", "AudioControlGainedDesc", 0f),
            new SoundDefinition("ControlLost", "General", "control_lost.wav", "AudioControlLostName", "AudioControlLostDesc", 0f),
            new SoundDefinition("Up", "General", "up.wav", "AudioUpName", "AudioUpDesc", 0f),
            new SoundDefinition("Down", "General", "down.wav", "AudioDownName", "AudioDownDesc", 0f),
            new SoundDefinition("FogEnter", "General", "fog_enter.wav", "AudioFogEnterName", "AudioFogEnterDesc", 0f),
            new SoundDefinition("FogExit", "General", "fog_exit.wav", "AudioFogExitName", "AudioFogExitDesc", 0f),
            new SoundDefinition("ObjectEnter", "General", "object_enter.wav", "AudioObjectEnterName", "AudioObjectEnterDesc", 0f),
            new SoundDefinition("ObjectExit", "General", "object_exit.wav", "AudioObjectExitName", "AudioObjectExitDesc", 0f),
            new SoundDefinition("SurfaceEnter", "General", "surface_enter.wav", "AudioSurfaceEnterName", "AudioSurfaceEnterDesc", 0f),
            new SoundDefinition("SurfaceExit", "General", "surface_exit.wav", "AudioSurfaceExitName", "AudioSurfaceExitDesc", 0f),
            new SoundDefinition("Tracking", "General", "tracking.wav", "AudioTrackingName", "AudioTrackingDesc", 0f),
            new SoundDefinition("HazardZone", "interactables", "hazard-zone.wav", "AudioHazardZoneName", "AudioHazardZoneDesc", 0f),
            new SoundDefinition("TrapZone", "interactables", "trap-zone.wav", "AudioTrapZoneName", "AudioTrapZoneDesc", 0f),
            new SoundDefinition("Trap", "interactables", "trap.wav", "AudioTrapName", "AudioTrapDesc", 0f),
            new SoundDefinition("Door", "interactables", "door.wav", "AudioDoorName", "AudioDoorDesc", 0f),
            new SoundDefinition("DoorOpen", "interactables", "door_open.wav", "AudioDoorOpenName", "AudioDoorOpenDesc", 0f),
            new SoundDefinition("Mechanism", "interactables", "mechanism.wav", "AudioMechanismName", "AudioMechanismDesc", 0f),
            new SoundDefinition("Transition", "interactables", "transition.wav", "AudioTransitionName", "AudioTransitionDesc", 0f),
            new SoundDefinition("LootChest", "interactables", "loot-chest.wav", "AudioLootChestName", "AudioLootChestDesc", 0f),
            new SoundDefinition("LootCorpse", "interactables", "loot-corpse.wav", "AudioLootCorpseName", "AudioLootCorpseDesc", 0f),
            new SoundDefinition("LootEnvironment", "interactables", "loot-environment.wav", "AudioLootEnvironmentName", "AudioLootEnvironmentDesc", 0f),
            new SoundDefinition("LootGeneric", "interactables", "loot-generic.wav", "AudioLootGenericName", "AudioLootGenericDesc", 0f),
            new SoundDefinition("LootSingle", "interactables", "loot-single.wav", "AudioLootSingleName", "AudioLootSingleDesc", 0f),
            new SoundDefinition("LootStash", "interactables", "loot-stash.wav", "AudioLootStashName", "AudioLootStashDesc", 0f),
            new SoundDefinition("UnitsAlly", "interactables", "units-ally.wav", "AudioUnitsAllyName", "AudioUnitsAllyDesc", 0f),
            new SoundDefinition("UnitsEnemy", "interactables", "units-enemy.wav", "AudioUnitsEnemyName", "AudioUnitsEnemyDesc", 0f),
            new SoundDefinition("UnitsNeutral", "interactables", "units-neutral.wav", "AudioUnitsNeutralName", "AudioUnitsNeutralDesc", 0f),
            new SoundDefinition("Unknown", "interactables", "unknown.wav", "AudioUnknownName", "AudioUnknownDesc", 0f),
            new SoundDefinition("WallToneNorth", "walltones", "north.wav", "AudioWallToneNorthName", "AudioWallToneNorthDesc", 0f),
            new SoundDefinition("WallToneEast", "walltones", "east.wav", "AudioWallToneEastName", "AudioWallToneEastDesc", 2.7f),
            new SoundDefinition("WallToneSouth", "walltones", "south.wav", "AudioWallToneSouthName", "AudioWallToneSouthDesc", 7.7f),
            new SoundDefinition("WallToneWest", "walltones", "west.wav", "AudioWallToneWestName", "AudioWallToneWestDesc", 2.7f),
        };
    }
}
