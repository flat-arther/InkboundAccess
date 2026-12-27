# Tutorials

## What tutorials explain

Tutorials explain only the concepts the game explains, when it explains them, and the mod
controls needed to play. They also cover visual-only information that players need for
decisions: direct and area attacks, and ground hazards.

- Use the game's text only when it makes sense without seeing the screen or using a mouse. Some
  game text ends with a mouse instruction in its own paragraph, which is left out in every language.
- Always start a screen or tab tutorial with a brief explanation of what the player can do there.
  Introduce the screen before referring to its controls or options.
- Cover what something is, how to use it, what to expect and any common mistake. Most tutorials
  add three to five short rows and 60 to 120 words. Simple ones can be shorter. Objectives are
  normally one line. Hazard audio describes each enabled sound, so it can be longer.
- Keep explanations practical. Leave out how things are measured, calculated or implemented.
- Call each place reached with Tab or Shift+Tab a stop, not a section.
- Teach walking first, using the target's updated position. Automatic travel is only an alternative.
- Item and screen tutorials cover only input bindings players wouldn't guess. Ctrl+H lists the rest.
- Rebindable keys come from current bindings. Only fixed keys, such as Tab, Alt+arrows,
  Ctrl+L, Ctrl+H, Shift+F1 and Ctrl+M, are written directly.
- Read the current code before changing a tutorial. Older tutorials, docs and locale keys may
  describe controls that have changed.

## Update available

At launch, Inkbound Access checks GitHub for a newer stable release in the background.
If one is available, a dialog appears once per launch above Welcome and other main menu
dialogs. A result received during gameplay waits for the next main menu visit.
The message lists both versions and explains how to update. Choose **View changes on
GitHub** to open the release notes in your browser without closing the dialog.
Choose **Continue** or press Escape to dismiss it. To update, close the game and
run the [installer](installer.md) again. An unavailable connection causes no prompt.

## Welcome dialog

Alt+C presses Continue in the welcome, guided tutorial and explanation dialogs, including
from a sound preview. Native game tutorials use Alt+O for OK. Individual sound previews
and static text have no Quick Nav shortcuts.

**Welcome to Inkbound Access** opens when the main menu first receives focus. Its four rows cover
Tab stops, lists and trees, activation, and how to find commands, tutorials, and Mod Settings.
Read the rows with Up and Down. Choose **Continue** or press Escape to dismiss it.
The dismissal is saved once for the installation, across all characters.

The welcome is the first entry under Tutorials in Ctrl+M > Help. **Tabs** and **Tables** are
available in Help under **Screens and items**.

## Thanks

Thanks sits one layer above the main menu and one below Welcome. If the credits are ready
when Welcome closes, focus goes straight to Special thanks. Existing players who already
dismissed Welcome also get Thanks once. Up and Down move between Special thanks, the
optional Patreon supporter row, the reopening instructions and the buttons.
Left and Right move between Visit Patreon,
Visit Discord and Continue. Enter on a text row chooses Continue. Enter on a link opens
the browser and leaves Thanks open. Continue or Escape saves `ThanksAcknowledged` for
the installation. Open Ctrl+M > View credits to read the credits again.

The mod reads [credits.json](https://github.com/flat-arther/ModCredits/blob/main/credits.json)
directly into memory during startup if Thanks is still due. Ready credits take focus
before the menu is announced. A late response can still appear beneath Welcome, but
once the player is using the menu it waits for the next visit.
The dialog uses `games.inkbound.specialThanks` in order and omits the
supporter row when `patreon` is empty. A failed automatic read leaves the menu available
and retries on the next visit. A manual request reports failure in place.

## Guided prologue

Each lesson is a dialog followed by an objective, except where noted. Continue closes the dialog.
Objectives start with "Tutorial objective". They are added to Events and spoken according to the
Progression/Self output settings. O (`ReadTrackedQuests`) repeats the current one before any
tracked quests, whatever those settings are. "Prologue complete" has no header.

1. **Moving:** the game view, Equipment, Party and Menu, then walking, including diagonally, and wall tones. No
   movement is required.
2. **Scanning:** scanning characters, categories and subcategories, the target's position and the
   cursor. Selecting or reaching Nib & Bin completes it.
3. **Reaching and talking:** walking to the target and interacting, with automatic travel as an
   alternative. Finishing the opening conversation completes it.
4. **Exits:** scanning, walking to and using exits, after appearance is confirmed. Starting a
   fight completes it.
5. **Combat Tutorial:** the game's introduction to turns, and the keys that read threats and the
   turn. Continue leads straight to the next lesson.
6. **Movement:** how much is left, the movement anchor and what commits movement. There is no
   exercise. Continue leads straight to the next lesson.
7. **Finding an enemy:** scanning an enemy completes it.
8. **Using Bindings:** Shift+1 through Shift+5 for descriptions, effects, Will costs and cooldowns. Selecting a binding and starting to aim
   completes it.
9. **Aiming:** moving the aim, previewing, invalid targets, warnings, using and canceling. A
   confirmed binding use completes it, even if it happens during an earlier lesson.
10. **Spending Will:** running out of Will completes it. Ending the turn also moves on.
11. **Ending Your Turn:** checking threats, direct and area attacks, and the remaining Will warning.
12. **Enemy Turn:** shown on the next player turn, with health, shield and status effects. Continue
    leads to waiting for an orb.
13. **Orbs of Power:** shown once an orb is available. Collecting it is optional. Collecting
    an orb, using a binding or starting a new turn moves on.
14. **Well Done!:** the objective is to defeat the remaining enemies.

After that, only objectives guide the player: talk to Nib & Bin, start the Guardian fight, defeat
the Guardian, talk to Nib & Bin again and take the portal to the Atheneum. Arriving completes
the prologue. The second Nib & Bin objective waits for the victory banners to finish, then
another three seconds.

**End turn** is the only blocked action. It is blocked on the first fight's first turn until a
binding is used. Trying it anyway reads how to use a binding. Winning, ending a turn and starting
the Guardian fight always move past unfinished lessons, so none of them can trap the player.

## Tutorials shown when relevant

Help > Binding shape hints lists the aiming hints separately from tutorials. Each time you start aiming,
one line explains the relevant shape after the binding description. Moving the cursor
does not repeat it. These lines open no dialogs and have no saved progress.
Ctrl+M > Settings > Navigation > Binding shape hints turns the explanations on or off
without affecting Help or other tutorials. The default is on.

Each popup appears once. The focused item and screen tutorials appear when the player focuses something
they apply to, never while editing text or with a dropdown open. The others wait until the game
view has focus and the character can act. During combat, they also wait for the player's turn. During
prologue exploration and the first fight, the gameplay queue offers only review buffers and aiming
modes. The Appearance tutorial can open during prologue customization. Both Logbook tab tutorials
can open from the post-run Logbook.

| ID | Shown when |
| --- | --- |
| `managingitems` | A consumable or vestige that can be dropped is focused in Equipment. Covers Shift+6 and Shift+7 for consumable descriptions. |
| `managingtrinkets` | A trinket that can be added to or removed from favorites is focused |
| `appearance` | Focus first enters Appearance |
| `trackingquests` | Focus reaches the active Quests and Milestones tab or its page in the Logbook |
| `progression` | Focus reaches the active Progression tab or its page in the Logbook |
| `victoryboard` | Focus reaches the active Victory Board tab or its page in the Logbook |
| `pings` | With a teammate, the game view is ready or an item that can be pinged is focused |
| `reviewbuffers` | The player aims on the second turn or later of a fight, or at any time after the Enemy Turn lesson |
| `aimingmodes` | The player first rotates the cursor in combat |
| `areaattacks` | The Guardian fight starts |
| `hazardaudio` | Directly after Area attacks |
| `groundhazards` | The player first stands in any ground hazard on their turn, before acting or ending it |
| `crit` | A critical charge is ready |
| `vestiges` | The Vestige Draft opens and receives focus |
| `stats` | A drafted stat upgrade or a primary stat increase from equipment, once vestiges have been explained |
| `fish` | The player picks up their first fish |
| `multiplayer` | The player arrives in the Atheneum once the game's own condition is met and Party is available |

Ground hazards come before other waiting tutorials. The hazard must cover the character, not just
exist in the arena. `ThreatZones.IsGround` uses the game's ground hazard and Creeping Blight flags,
so this includes Blight Pools, lava and toxic ground. Taking damage from any of them shows the
tutorial if standing in one was missed. Reading the earlier Blight tutorial counts as reading this one.

Multiplayer also covers chat: opening it, sending messages, channels, History, Filters and reading messages
again. Pings explains that pings arrive as chat messages, what they say and how to read them again.

Tutorials that describe sounds have buttons that preview them, right after the text about them.
Their tooltip says "Activate to preview sound":

| Tutorial | Previews |
| --- | --- |
| Moving | Wall tones |
| Scanning | Character and tracking sounds |
| Exits | Exit and open passage sounds |
| Finding an enemy | Enemy sound |
| Collecting an orb | Orb sound |
| Hazard audio | Sizzles or the nearest edge pulse, thrum, pulses, pulses with a buzz, entering an area and leaving an area |

Wall tones, sizzles and both kinds of inside pulse have one button each. It plays north, south, east,
then west. Each direction gets 0.8 seconds for wall tones and sizzles, or 0.5 seconds for pulses. Other
previews stop after 1.5 seconds.

In tutorial dialogs, Up and Down reach these buttons like any other row. Enter or Space plays the
sound without pressing Continue. In Ctrl+M > Help, Tab from the topic text to Sound previews, use Up and
Down to choose a sound, and press Enter or Space to play it. Directional previews match the
direction and pitch used in play. Sonar previews play in the center at normal pitch. Previews follow their volume settings but are never
quieter than 20%, before the master volume. They play even if wall tones are off. A preview also stops
when another starts, when the popup or Help closes or is covered, or when the game loses focus. Nothing
plays automatically.

Sonar previews use the chosen sounds and volumes: In run settings for Scanning and Exits, and Inside
combat settings for enemies and orbs. Sounds that are off or silent have no button. The tracking sound
and its explanation appear when character loops, focus cues or automatic tracking are enabled. The open passage sound
appears only when exits use their default sound. Finding an enemy explains its repeating sound only
when enemies don't loop. See [Object sonar](sonar.md).
`TutorialRow` holds each row of text or sound, and `SoundPreview` plays the sounds.

Hazard audio describes only the sounds that are turned on. The sound inside an area is called a
thrum, to keep it distinct from the sizzles outside. If hazard audio is off, the dialog
gives the key that turns it on. See [Hazard audio](hazard-audio.md).

Screens have no general introductions, only the tutorials above. Text that matters every time belongs on the screen
itself. For example, see the immediate activation warning in [Item swaps](item-swap.md).

## Reading tutorials again

Ctrl+M > Help opens [Help](help.md). The Tutorials branch lists every tutorial from the start. Focus one and
press Enter or Tab to read its text. The welcome and any contextual tutorial still appear
automatically at their usual times if you read them in Help.

## Implementation

- `Tutorials/LessonProgress.cs`: lesson order, completion rules and current-format saves. It doesn't
  use game objects.
- `Tutorials/TutorialCatalog.cs`: the other tutorials' current IDs, priority and Help groups.
- `Screens/TutorialText.cs`: titles, text and objectives, all with current bindings. It also has the
  fallbacks for native titles and names.
- `Screens/ModTutorialScreen.cs`: native events and state, guided lesson dialogs, objectives and
  the End turn block. Native tutorials remain suppressed.
- `Screens/TutorialExplanations.cs`: the once-only tutorials' queue, dialogs and acknowledgements.
  Each dialog has its own ID, so its title is spoken even when it opens directly after another.
- `Screens/CombatTutorials.cs`: checks for standing in a ground hazard and ready critical charges.
- `Screens/HelpScreen.cs`: lists every tutorial.
- `Screens/WelcomeScreen.cs`: shows the welcome when its main menu is active and saves dismissal.
- `Screens/TutorialDialogContent.cs`: one row per line of text or sound, refreshed in place.

A dialog does not open until its text has loaded. If another screen covers it, it stays open
underneath and cannot be acknowledged until it is active again. Opening and continuing do not move
the character or use an action. Waiting steps check whether they are already complete before
reading their objective.

## Saved progress

Progress is stored in `BepInEx/config/inkbound.access.cfg`. `WelcomeAcknowledged` is shared across
the installation. The following settings are separate for each player, character and test profile:

- `Prologue3.<profile>`: `8|Step|Acknowledged|Flags|Turn`
- `Explanations2.<profile>`: acknowledged IDs
- `Pending2.<profile>`: IDs waiting to be shown

Only the current progress format is supported. Unsupported or invalid records start the lessons
again. Acknowledgements and pending queues retain only current tutorial IDs; removed IDs are
ignored without mapping them to new tutorials.

## Verification

- `script/test-tutorials.ps1`: lesson rules, interruptions, saves, unsupported-record resets, priorities, text
  limits, placeholders, binding IDs and locale keys.
- `script/test-tutorial-isolation.ps1`: test profile isolation, native targets, the End turn
  block, dialog refresh and focus, and the pending queue.
- `script/test-hud.ps1`: Menu order and the installed files.

Use an [isolated tutorial profile](tutorials.md) for live checks, never a normal save.

## Testing the prologue with separate progress

The mod provides opt-in, named offline test profiles. They use separate player,
backup, run-save and native preferences directories. No normal player save is
renamed, deleted, reset or copied. Test progress stays in its own folder when you
return to normal play. The profile is fixed for the lifetime of the game process.

### Starting fresh

Close Inkbound, then run this from the repository:

```powershell
.\script\tutorial-profile.ps1 -Action New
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
.\script\tutorial-profile.ps1 -Action New -Name tutorial-first
```

Names contain letters, digits, underscores and hyphens only, up to 64 characters.
New refuses to overwrite an existing test profile. Use a new name to start fresh
again; existing attempts remain available.

### Returning to current progress

Close Inkbound, then run:

```powershell
.\script\tutorial-profile.ps1 -Action Normal
```

Launch through Steam again. This removes only the test-selection marker. The game
returns to its ordinary save paths and ordinary online/offline preference, using
your existing progress. It does not upload or merge the test character.

To resume an earlier test instead:

```powershell
.\script\tutorial-profile.ps1 -Action Use -Name tutorial-first
```

To inspect the selection without changing it:

```powershell
.\script\tutorial-profile.ps1 -Action Status
```

The script reads `GamePath.user.props` through MSBuild by default and also accepts
`-GameDir`. Changes are rejected while Inkbound is running. The script does not
launch, focus, stop or send input to the game.

### Isolation details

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
