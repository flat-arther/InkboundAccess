namespace InkboundAccess.Audio
{
    public static class AudioSounds
    {
        // Clockwise from the front, matching the glossary and history previews.
        internal static readonly string[] WallTones = { "WallNorth", "WallEast", "WallSouth", "WallWest" };
        internal static readonly string[] HazardTones = { "HazardNorth", "HazardEast", "HazardSouth", "HazardWest" };

        public static readonly SoundDefinition[] All =
        {
            // Clearance to Inkbound movement boundaries, with perceived-loudness trims.
            new SoundDefinition("WallNorth", "walltones", "north.wav", "walltones.north", "walltones.north_desc", 0f),
            new SoundDefinition("WallSouth", "walltones", "south.wav", "walltones.south", "walltones.south_desc", 7.7f),
            new SoundDefinition("WallEast", "walltones", "east.wav", "walltones.east", "walltones.east_desc", 2.7f),
            new SoundDefinition("WallWest", "walltones", "west.wav", "walltones.west", "walltones.west_desc", 2.7f),
            new SoundDefinition("HazardEnter", "hazard", "hazard_enter.wav", "AudioHazardEnterName", "AudioHazardEnterDesc", 0f),
            new SoundDefinition("HazardLeave", "hazard", "hazard_leave.wav", "AudioHazardLeaveName", "AudioHazardLeaveDesc", 0f),
            // Generated bell pairs for friendly aura coverage, unlike the hazard beeps.
            new SoundDefinition("AuraEnter", "hazard", "aura_enter.wav", "AudioAuraEnterName", "AudioAuraEnterDesc", 0f),
            new SoundDefinition("AuraLeave", "hazard", "aura_leave.wav", "AudioAuraLeaveName", "AudioAuraLeaveDesc", 0f),
            new SoundDefinition("TeamThreat", "hazard", "team-threat.wav", "threat.audio_name", "threat.audio_desc", 0f),
            // Outside danger: Grimdark's directional approach sizzles.
            new SoundDefinition("HazardNorth", "hazard", "sizzle/north.wav", "hazard_audio.north", "hazard_audio.north_desc", 0f),
            new SoundDefinition("HazardSouth", "hazard", "sizzle/south.wav", "hazard_audio.south", "hazard_audio.south_desc", 0f),
            new SoundDefinition("HazardEast", "hazard", "sizzle/east.wav", "hazard_audio.east", "hazard_audio.east_desc", 0f),
            new SoundDefinition("HazardWest", "hazard", "sizzle/west.wav", "hazard_audio.west", "hazard_audio.west_desc", 0f),
            new SoundDefinition("HazardBedLeft", "hazard", "inside_low/left.wav", "hazard_audio.bed_left", "hazard_audio.bed_desc", 0f),
            new SoundDefinition("HazardBedRight", "hazard", "inside_low/right.wav", "hazard_audio.bed_right", "hazard_audio.bed_desc", 0f),
            new SoundDefinition("HazardExitPointer", "hazard", "exit-pointer.wav", "hazard_audio.pointer", "hazard_audio.pointer_desc", 0f),
            new SoundDefinition("HazardExitCommitWarning", "hazard", "exit-commit-warning.wav", "hazard_audio.commit_warning", "hazard_audio.commit_warning_desc", 0f),
            new SoundDefinition("CursorStep", "cursor", "step.wav", "AudioCursorStepName", "AudioCursorStepDesc", 0f),
            new SoundDefinition("CursorBlight", "cursor", "blight.wav", "AudioCursorBlightName", "AudioCursorBlightDesc", 0f),
            new SoundDefinition("CursorHazard", "cursor", "hazard.wav", "AudioCursorHazardName", "AudioCursorHazardDesc", 0f),
            new SoundDefinition("ObjectEnter", "General", "object_enter.wav", "AudioObjectEnterName", "AudioObjectEnterDesc", 0f),
            new SoundDefinition("ObjectExit", "General", "object_exit.wav", "AudioObjectExitName", "AudioObjectExitDesc", 0f),
            new SoundDefinition("InBinding", "General", "InBinding.wav", "AudioInBindingName", "AudioInBindingDesc", 0f),
            new SoundDefinition("OutOfBinding", "General", "OutOfBinding.wav", "AudioOutOfBindingName", "AudioOutOfBindingDesc", 0f),
            new SoundDefinition("OutOfBindingRange", "General", "OutOfBindingRange.wav", "AudioOutOfBindingRangeName", "AudioOutOfBindingRangeDesc", 0f),
            new SoundDefinition("ObjectTracking", "General", "tracking.wav", "sonar.tracking_name", "sonar.tracking_desc", 0f),
            new SoundDefinition("HazardZone", "hazard", "hazard-zone.wav", "AudioHazardZoneName", "AudioHazardZoneDesc", 0f),
            new SoundDefinition("Mechanism", "interactables", "object.wav", "AudioMechanismName", "AudioMechanismDesc", -5f),
            new SoundDefinition("Transition", "interactables", "exit.wav", "AudioTransitionName", "AudioTransitionDesc", 0f),
            new SoundDefinition("Passage", "interactables", "bridge.wav", "AudioPassageName", "AudioPassageDesc", 0f),
            new SoundDefinition("LootVault", "interactables", "loot-vault.wav", "AudioLootVaultName", "AudioLootVaultDesc", 0f),
            new SoundDefinition("LootVestige", "interactables", "loot-vestige.wav", "AudioLootVestigeName", "AudioLootVestigeDesc", 0f),
            new SoundDefinition("LootBinding", "interactables", "loot-binding.wav", "AudioLootBindingName", "AudioLootBindingDesc", 0f),
            new SoundDefinition("LootGlyphs", "interactables", "loot-gliffs.wav", "AudioLootGlyphsName", "AudioLootGlyphsDesc", -2f),
            new SoundDefinition("LootKwillings", "interactables", "loot-quillings.wav", "AudioLootKwillingsName", "AudioLootKwillingsDesc", -6f),
            new SoundDefinition("LootPotionStand", "interactables", "loot-potion-stand.wav", "AudioLootPotionStandName", "AudioLootPotionStandDesc", -4f),
            new SoundDefinition("LootPotion", "interactables", "loot-potion.wav", "AudioLootPotionName", "AudioLootPotionDesc", -4f),
            new SoundDefinition("LootFishingSpot", "interactables", "loot-fishing-spot.wav", "AudioLootFishingSpotName", "AudioLootFishingSpotDesc", -7f),
            new SoundDefinition("LootFish", "interactables", "loot-fish.wav", "AudioLootFishName", "AudioLootFishDesc", -3f),
            new SoundDefinition("LootCombat", "interactables", "loot-combat.wav", "AudioLootCombatName", "AudioLootCombatDesc", 4.3f),
            new SoundDefinition("LootLoose", "interactables", "loot-generic.wav", "AudioLootLooseName", "AudioLootLooseDesc", 0f),
            new SoundDefinition("LootEnvironment", "interactables", "loot-breakable.wav", "AudioLootEnvironmentName", "AudioLootEnvironmentDesc", 0f),
            new SoundDefinition("LootSingle", "interactables", "loot-healing.wav", "AudioLootSingleName", "AudioLootSingleDesc", -4f),
            new SoundDefinition("UnitsAlly", "interactables", "units-ally.wav", "AudioUnitsAllyName", "AudioUnitsAllyDesc", 0f),
            new SoundDefinition("UnitsEnemy", "interactables", "units-enemy.wav", "AudioUnitsEnemyName", "AudioUnitsEnemyDesc", 0f),
            new SoundDefinition("UnitsNeutral", "interactables", "units-neutral.wav", "AudioUnitsNeutralName", "AudioUnitsNeutralDesc", 0f),
            // Generated digital click when menu or scanner navigation wraps past an end.
            new SoundDefinition("NavigationWrap", "ui", "wrap-click.wav", "AudioNavigationWrapName", "AudioNavigationWrapDesc", -9f),
            new SoundDefinition("ChatLocal", "ui", "chat-local.wav", "chat.audio.local_name", "chat.audio.local_desc"),
            new SoundDefinition("ChatParty", "ui", "chat-party.wav", "chat.audio.party_name", "chat.audio.party_desc"),
        };
    }
}
