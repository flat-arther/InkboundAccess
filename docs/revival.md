# Co-op revival

If a teammate wins the fight, fallen players return at 1 HP before healing
effects apply. This happens independently of the life counter. The loss check
requires every friendly player in the arena to be dead without a pending orb.
See the combat victory and loss paths in `WorldEngineHelper` and the
`UnitCombatDB.IsPermanentlyDead` check.

## Revival orb audit

The installed build retains `RespawnOrbHelper` and the orb unit. The only
normal spawn call in `WorldEngineHelper` requires positive life points before
death. A death reduces the pool by one, with a minimum of zero.

`LoadCharacterHelper` initializes the pool from the sum of players' ExtraLives
stats (`AQUQofPh`). All nine character definitions set that stat to zero.
A search of the exported shared data for the stat ID and asset GUID found
only those definitions and the stat itself. The party-size table in
`GlobalGameData` has no caller in the installed assembly. The separate
`WorldCommandSetLifePoints` override is marked as a cheat when sent by a client.

All 17 initialization or override messages found in local game logs on
2026-12-22 reported zero. No ordinary source of extra lives was found.
External player data can supply stats, so these checks cannot exclude every
possible session. No live co-op death was observed in this audit.

Run details and the Party tree omit the counter. The guide explains recovery
after victory. Scanner support remains conditional on an actual orb entity
registered in the native respawn orb database.
