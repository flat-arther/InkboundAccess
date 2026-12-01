# Testing the prologue with separate progress

The mod provides opt-in, named offline test profiles. They use separate player,
backup, run-save and native preferences directories. No normal player save is
renamed, deleted, reset or copied. Test progress stays in its own folder when you
return to normal play. The profile is fixed for the lifetime of the game process.

## Starting fresh

Close Inkbound, then run this from the repository:

```powershell
.\scripts\tutorial-profile.ps1 -Action New
```

This creates a uniquely named empty test directory and selects it for the next
launch. Launch **through Steam**. The accessible main menu says **Tutorial test
profile, offline**. Play loads the prologue with a fresh character built from the
game's native default aspect, inventory and player-data factories, using the fixture
name `InkboundAccessTest`. The game supplies its normal opening story and NPC.

The new offline player is seeded before the offline backend reads it: the native
offline client requires an existing player file and cannot reliably create one from
an empty directory alone. Seed creation never replaces an existing test save or backup.
On 2026-11-30, a hidden, muted session played the whole prologue, including a restart during the
first fight. Audible tutorial pacing still needs checking.

You can choose a memorable name instead:

```powershell
.\scripts\tutorial-profile.ps1 -Action New -Name tutorial-first
```

Names contain letters, digits, underscores and hyphens only, up to 64 characters.
New refuses to overwrite an existing test profile. Use a new name to start fresh
again; existing attempts remain available.

## Returning to current progress

Close Inkbound, then run:

```powershell
.\scripts\tutorial-profile.ps1 -Action Normal
```

Launch through Steam again. This removes only the test-selection marker. The game
returns to its ordinary save paths and ordinary online/offline preference, using
your existing progress. It does not upload or merge the test character.

To resume an earlier test instead:

```powershell
.\scripts\tutorial-profile.ps1 -Action Use -Name tutorial-first
```

To inspect the selection without changing it:

```powershell
.\scripts\tutorial-profile.ps1 -Action Status
```

The script reads `GamePath.user.props` through MSBuild by default and also accepts
`-GameDir`. Changes are rejected while Inkbound is running. The script does not
launch, focus, stop or send input to the game.

## Isolation details

The startup marker is `<game>/BepInEx/config/InkboundAccess/tutorial-profile.txt`.
Test data lives under `<game>/BepInEx/config/InkboundAccess/tutorial-profiles/<name>/`:

| Native data | Test directory |
| --- | --- |
| Latest player save | `latest-player-save/` |
| Player backups | `backup-player-save/` |
| Run saves and failed-save copies | `save-game/` |
| Native synced/local preferences | `preferences-synced/`, `preferences-local/` |

`Diagnostics/TutorialTestProfile.cs` redirects the native path providers and forces
the client offline. Online switching is disabled while the test profile is active;
the normal StartOffline preference is not overwritten. Offline freshness bookkeeping
has a profile-specific key. The game's normal log location is unchanged.

The mod's existing control bindings, speech and audio settings stay available; these
are shared mod preferences. Tutorial and explanation progress includes the selected
test-profile root in its identity, so testing does not complete lessons for the
normal character. No test save is ever offered to normal online synchronization:
returning to normal mode restores the original paths instead.

At startup, required isolation patches are checked. Incomplete isolation or an invalid
marker closes the game before play; seed creation failure disables Play. If that
happens, inspect BepInEx's log, close the game, and select Normal to return to normal
play. Source/standalone checks verify routing and patch targets. The live session above also
saved and resumed, and left every normal save, backup and preference file unchanged. The game's
logs and replay recordings still use their normal folders.
