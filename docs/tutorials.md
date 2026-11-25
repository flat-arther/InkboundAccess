# Tutorials

## Explanation, then practice

The guided prologue teaches through topic-specific dialogs followed by meaningful
objectives. Each dialog has its own title, explains the concept and why it matters,
gives the controls needed next in separate readable text rows, then asks the player
to try something. Continue returns to play. Action objectives use confirmed game
results; explanation-only topics, including Orbs of Power and review buffers,
finish on acknowledgement without requiring an exercise.

The script is localized in `assets/locale/en-US/ui.json`. Gameplay chords resolve
from current bindings, and scanner group names come from the shared scanner labels.
There are no added or rebound controls.

## Prologue sequence

1. **Game view** (live screen name): introduces the gameplay section and persistent
   Equipment, Party and Menu HUD stops, including what each contains and how to
   use it. Tab/Shift+Tab changes focus; it does not open those sections. Shared
   list/tree navigation, return-to-gameplay and Events review precede walking.
   Compass movement is explained without a required movement exercise. Continue
   proceeds directly to the scanner explanation. The Find Nib and Bin objective
   enters Events only after Continue on that second dialog.
2. **Finding your way**: explains scanner selection as reviewing an object rather
   than moving or interacting. Defines categories as broad groups and subcategories
   as narrower groups, using All units/Characters as the exploration example.
   Ctrl+Page keys change category and Shift+Page keys change subcategory; empty
   groups are skipped. Page keys scan the current group; N/Shift+N scan characters
   directly and set that group. Arrow keys move the inspection cursor;
   C returns it to the character. Scanner distances use the character by default;
   Navigation settings can switch them to the cursor.
   Find Nib and Bin; reaching them directly also counts.
3. **Reaching your destination**: distinguish cursor placement from walking. Home
   places the cursor only when choosing automatic travel with Backspace. Manual
   approach keeps the cursor on the character with C and uses End to repeat the
   selected target's distance/direction while walking. K repeats the cursor
   readout; it is not detailed inspection. Enter talks to the nearby target.
   Complete when the actual opening conversation closes.
4. **Leaving an area**: waits until appearance is confirmed successfully. V/Shift+V scan
   travel destinations, including exits, open passages and Begin combat. Walk
   through passages; approach and press Enter on eligible interactable exits.
   To start a fight, find Begin combat in the same group, walk within interaction
   range and interact. Cursor placement is optional; End supports manual approach.
   Entering a combat area alone does not start combat. Its label comes from native
   localization, and actual combat state starts the next lesson.
5. **Your first fight**: explains turns, bindings as combat abilities, Will as their
   resource, health/shield, movement allowance and commitment. Bindings,
   consumables and item pickups commit movement. Specific item types are introduced
   later when the player encounters them.
   Trying a position is optional. After Continue, R reads movement and completes
   this step regardless of displacement or whether the character has stopped.
   **Returning to your movement anchor** follows: Shift+R describes the anchor,
   and Alt+R requests the native return. Complete only after an accepted return
   request and confirmation that the character is at the anchor. Already standing
   there counts after pressing Alt+R; walking away is not required.
6. **Inspecting an enemy**: period/Shift+period scan enemies directly. The category
   controls already taught during exploration can select All units/Enemies. Detailed
   inspection through review buffers comes on the second turn, after orb teaching.
   No visual-description exercise is included. Selecting
   an enemy by any supported scanner route completes the objective.
7. **Equipment** (live HUD section name): Tab focuses Equipment, Right expands
   Bindings and Enter selects an available binding. Escape returns to gameplay.
   Explains effects, Will costs, targeting and cooldowns. Number shortcuts also
   work; no compulsory Equipment inspection test is imposed.
8. **Checking your aim**: explains that a selected binding aims at the inspection
   cursor. Home moves that cursor onto the scanner-selected enemy; the player can
   instead move it manually. Briefly introduces polar distance/rotation and grid
   compass movement, with Shift+P switching between them and current bindings in
   the text. Space reads the result at the cursor and Escape cancels.
   Unit-attached cursor placement follows that unit while aiming;
   arrows instead choose a ground position which remains fixed when the character
   walks. Explains the current polar/grid controls without unexplained tracking
   terminology. A valid affected-enemy preview advances to the
   commitment explanation. Cancellation and re-aiming are not compulsory.
   Updating-preview output is not presented as an expected player-facing state;
   internal readiness checks still prevent an unavailable prediction from counting.
9. **Committing an action**: Will, cooldown and movement commitment; Enter casts,
   with native eligibility and the mod's harmful-consequence confirmation intact.
   Complete only on a real local binding-play event.
10. **Before you end your turn**: remaining resources, then explains direct attacks
    as attacks on the character that repositioning does not avoid. Briefly contrasts
    later area attacks, leaving their inspection/avoidance teaching for combat two.
    Introduces the combined summary of all enemy threats at the character (I/Alt+I),
    comparing that forecast with health
    and shield, then End turn. Enemy attack areas and ground-effect teaching wait
    for the second combat; the first encounter has no area attacks.
    Players choose their position and may accept damage. A cancelled remaining-Will
    warning does not complete the objective. Wait for actual enemy/player phases.
11. **Orbs of Power**: the second player turn introduces the explanation when an
    orb exists. Explains spawning at player-turn starts (starting on turn two in
    this fight) and the usual two-player-turn lifetime, including the spawn turn.
    Items/Orbs filtering, approach, interaction and movement commitment
    are taught together. M/Shift+M scan items directly, with Items/Orbs filtering
    as an alternative. Manual approach with End is explained before optional
    Home/Backspace travel. Interaction only requires range, not standing directly
    on top of an item. Continue finishes the explanation. Collecting is entirely
    optional and does not gate any lesson or encounter completion.
12. **Review buffers**: independently triggered when the player starts aiming on
    the second player turn or later. Explains buffers as read-only detailed
    inspection. Alt+Left/Right selects a buffer, Alt+Up/Down reads its entries and
    Alt+Home/End reaches its bounds. Covers the scanner-selected enemy, the object
    under the navigation cursor, Player, focused equipment and Events as the
    history of combat, progression, quests and other game events. It remains
    pending across turns, encounters and saves until acknowledged. No mandatory
    review-key exercise follows, and pickup is unrelated to its trigger.
13. **Combat rewards**: after the fight, explains the prologue's 15 HP restore,
    finding it through item scanning or Items/Healing, approaching and interacting
    to claim it, and checking health. Continue acknowledges the explanation without
    requiring a pickup. This dialog precedes pending concept explanations. Only
    then does an objective ask the player to talk to Nib & Bin again.

14. **Talk to Nib & Bin again**: an objective only, with character scanning,
    position readout and interaction controls. The native prologue quest's
    follow-up conversation record completes it after the dialogue closes,
    including after a reload. The opening conversation does not count.
15. **Travel onward and start the Guardian battle**: an objective only, covering
    exit scanning, passage traversal or interaction, then Begin combat. Actual
    second-encounter combat completes it; reaching the arena alone does not.
16. **Guardian fight**: free combat, without action gates or required exercises.
    Area attacks explains position-based attacks, direct attacks and the combined
    incoming forecast: leaving one area or moving away from an enemy does not
    necessarily remove every threat. X and the individual attack-area buffers
    describe areas at the inspection cursor. The same dialog explains hazard audio
    using the current outside/inside guidance modes: directional sizzles or pulses,
    inside exit pointers or hollow compass tones, and whether the continuous inside
    sound is enabled. Entry/leave cues refer to the union of marked danger. It
    explains character/cursor following, the silence/no-exit limitation, the
    existing Shift+C and Ctrl+F2 controls and F12 Audio glossary previews. These
    are explanation rows in the same dialog, without an extra exercise.
    The encounter has no creeping-blight
    configuration; Dangerous ground remains a separate native ground-damage trigger.
    Starting to aim a binding queues Binding targeting, explaining individual and
    shaped targeting, the announced shape/dimensions/eligible targets and Space
    for actual affected targets. Confirmed use of a binding with a cooldown queues
    Binding cooldowns: Equipment's Bindings tree reports remaining turns, as does
    trying the binding's shortcut while it is on cooldown. These explanations are
    independent, once-only acknowledgements, with no target-choice advice.
17. **Talk to Nib & Bin after the battle**: the native Guardian victory record,
    after combat has ended, assigns an objective to have the final conversation.
    Its automatic readout waits for queued victory/XP and level-up banners to
    finish, then pauses three seconds. Movement and interaction remain available.
    Its separate native quest record advances to the final travel objective after
    dialogue closure. Selection alone and the previous conversation do not count.
18. **Leave for the Atheneum**: an objective to scan travel destinations, approach
    the portal and interact. Actual arrival in the native hub completes the
    prologue and adds its completion event. No additional dialog or pickup test
    is required. Pending steps survive reload, and native progress credits actions
    already completed.

Continue from Orbs of Power hands off directly to finishing the first encounter.
Review buffers returns to the current activity and does not gate that progression.
Reward teaching follows encounter completion; there is no extra new-turn dialog.
The health restore stays optional. The second fight remains unrestricted after
explanations, and the prologue is complete only when the player reaches the hub.

These are the default bindings; dialog explanations display current bindings.
During the first encounter's movement/readout and anchor-return steps, casting,
consumables, item collection and End turn are temporarily gated. The explanation
states this restriction; an attempted action gives the current R or Alt+R reminder.
Selecting a binding, aiming, previews, scanning, movement and ordinary HUD navigation
remain available. Confirming anchor return releases casting and item actions.
End turn remains gated until the first confirmed local binding play. Selection,
aiming, a preview or a cancelled cast warning does not satisfy it. An early End turn
attempt gives a binding-use reminder, and the native successful-play event releases
it even before the next tutorial tick. Outside this first-encounter sequence, native
locks remain authoritative and valid actions ahead of lessons receive credit.

## Reviewing objectives

Continue adds a practice objective and the controls needed to carry it out to
Events. These are useful reminders rather than the full explanation or a bare task
title. Objectives speak through the
normal Progression/Self output settings and remain in chronological history, just
like other events. They are not pinned, reordered, replaced or specially retained.
Ordinary capacity pruning applies. Full dialog text and first-screen explanations
are not copied into Events.

Alt+Left/Right selects Events; Alt+Up/Down reviews entries and Alt+End reaches the
newest event. Ctrl+L opens the Events panel. Resume can announce the objective again
without reopening an acknowledged dialog. Finishing the first combat advances to
rewards even if its optional orb explanation has not appeared or been acknowledged.

## Wording and source checks

- Introduce concepts before requiring them. Do not move a combat-only explanation
  into exploration just because the control is already available.
- Quick review and ordinary scanner keys both select an object for review. N
  scans characters, V travel, period enemies and M items; their Shift forms scan
  in reverse. They also set the ordinary scanner's group. These are existing
  controls, not separate selection/activation steps.
- Outside aiming, K measures the cursor from the character; scanner object
  distances use the configured scanner origin (the character by default). While aiming, K uses the configured
  casting/character origin, including native totem origins where applicable.
  K repeats that readout. Detailed object inspection is through review buffers.
  End repeats the scanner target's current distance/direction from the configured
  scanner origin.
- `CursorAnchor`, `NavigationCursor.ScannerTarget` and `FollowPlayer` distinguish
  unit-attached aim from a ground point. Arrow input selects ground aiming;
  `PolarCursorMotion.Constrain` preserves that world point while walking.
- Do not imply that walking onto any hazard immediately deals damage. Ground
  effects have their own activation rules; combat inspection and native action/
  end-turn previews provide the relevant consequences. Exploration travel teaching
  does not make a generic hazard-damage claim.

## First-use explanations

Each first-use screen has one dialog titled with its live native accessible name
(or Equipment's HUD subtree name). Its first text row introduces the concept and
what it provides. The following rows explain the screen's contents, structure and
controls using direct, affirmative wording. Continue closes the tutorial and
restores the original control silently.

Acknowledgements are saved per screen context. Completing the combined dialog also
acknowledges its shared concept, preventing a later acquisition prompt from repeating
it. Existing completed screen tutorials stay complete. Saves containing only an old
concept acknowledgement receive the combined screen tutorial on their next visit.
Old pending screen-only concept prompts are absorbed by their screen's first use;
vestige acquisition retains its Equipment-oriented fallback.
| Screen/context | Concept in the first row | Following control rows |
| --- | --- | --- |
| Vestige choices | Passive vestige benefits, separate set counts/thresholds and earned bonuses | Choice tree, focused set counts/thresholds/bonuses, extended keyword buffers, offer activation and optional native actions |
| Augment choices | A modification to the named binding, distinct from learning or ascending | Choice list, affected binding/effect details, selection and optional actions |
| Ascension choices | An evolved version of an existing binding | Read-only current binding, selectable options, descriptions/buffers and actions |
| New binding choices | Combat bindings and limited binding slots | Offers, costs/effects, selection and the separate replacement flow |
| Stat/passive choices | Character-wide stat or passive upgrades | Upgrade list, descriptions, selection and native actions |
| Other item choices | Item offers and type-specific effects | Item tree, available details and native actions |
| Player Stats | Current stat values, units and effect-dependent capabilities | Read-only category tree, expanded stats and Escape to close |
| Logbook overview | Purpose and page organization | Brief tab navigation and Escape to close |
| Each Logbook tab | The selected page's concept | Its own controls, taught on first visit after the page is built |
| Cosmetic Vault | Cosmetic ownership, bundles and wearing versus purchasing | Catalogue, balance/prices, filters, bundle children and explicit confirmation |
| Run Details | Party rank/challenge rules and leadership | Dropdowns versus confirmed Details, Loading, selection and Escape to close; configuration does not start a run |
| Trinkets | One equipped trinket per current aspect, unlocking and Favorites | Equipped/Unequipped/Locked tree, keys, Favorites, item actions and Escape to close |
| Aspect selection | Aspect passive, starting bindings and unlock requirements | Aspect tree, passive/binding children, equipped/locked states and available buttons |
| Appearance | Cosmetic choices, layered face paint and preview versus confirmation | Preset, tabs, option trees, RGB/hex controls, layer actions and save/discard |
| Mod Settings | Presentation/input preferences and saved changes | Category tree, setting roles, rebinding, glossary, separate resets and Escape to close |
| Equipment HUD | Bindings, consumables, passive equipment and reading versus activation | Tree branches, item buffers, activation and focus movement among HUD sections |
| Vestige Extractor | Consumed vestige loses its own stats/effects and frees a slot; twice its set contributions persist for this run | Equipped vestige tree, focused set details, immediate extraction and available cancellation |
| Run results | Ended run's outcome, rank/challenge, accolades, final build and applicable daily score | Results tree, focused build details, Continue sequencing and available party/emote views |

The extractor lesson opens on the first ready extraction selection screen, before
the player submits a vestige. Its context uses the native
`DestroyVestigeGainDoubleSetsPermanently` modification type; replacement screens,
duplicators and other service variants leave its acknowledgement untouched.

Run results is taught on its first ready opening in native `GameState.EndRun`.
Profile initialization is independent of world eligibility; this screen's lesson
requires no living character or available movement. Other non-world roots remain
excluded. Acknowledgement restores the results focus without activating Continue.

Logbook has independent lessons for Quests, Progression (native Season), Milestones,
Collection, Victory Board, Leaderboard and Statistics (native Superlatives). The
brief overall introduction hands off to the currently selected built page. A tab
lesson uses that page's live native label as its title and opens on its first
selected visit. Existing overall-screen acknowledgement leaves new tab lessons
pending. Closing a tab lesson returns to the same page/control; a changed or hidden
page retires its unfinished lesson while preserving its pending state. Unbuilt,
hidden and disabled pages receive no lesson.

Focused vestige set rows already read their count, thresholds and bonuses, including
Earned markers. The item review buffer adds keyword explanations to these details.
Both draft and acquisition wording introduce focusing the set row before buffers.
Draft context comes from the native ready draft mode and actual offered item type,
not the common root ID, title text or the presence of a tree alone. Concepts appear
only once authoritative choices are ready, before a selection. Vestige acquisition
through either drafting or pickup remains a fallback; acknowledgement on the choice
screen removes any pending repeat. Player Stats is now taught on opening it, without
an additional stats-increased popup.

`Tutorials/FirstUseTutorials.cs` maps screen contexts to combined tutorials and their
shared concept knowledge. `Screens/TutorialExplanations.cs` adapts ready roots,
persists completion and handles pending gameplay concepts. Covering settings can
change bindings or wording; returning refreshes the text rows in place, retaining
the dialog, button row and focus. Screen closure/destruction retires an unfinished
dialog, and another modal retains focus.
## Room encounters

The first eligible Atheneum visit has a hub introduction covering its role between
runs, quests/progression, character preparation and gated facilities, party/chat,
and configuring/starting runs. Native hub-stage identity queues it; its heading
uses the native localized stage name. It takes priority over unrelated pending
concepts in the hub, persists independently and remains deferred during runs if
interrupted. It requires acknowledgement only. See [The Atheneum](atheneum.md).

Sea Breaches and the Carver have independent, explanation-only introductions on
first entering their rooms. These cover each concept plus approaching its
interaction and making choices or purchases. Observation matches the player's
current native navigation room to interactable chunk ownership; Sea Breaches use
native event data, and the Carver uses his authored interaction ID. Hub rooms,
adjacent generated rooms and scanner selection are excluded.

These lessons wait for ordinary gameplay focus and native interaction locks, then
take priority over unrelated pending concepts in the matching room. Leaving
retires an unfinished dialog without acknowledgement. Pending room lessons survive
reload but remain deferred outside matching rooms, allowing other concepts through.
Continue acknowledges the explanation without requiring a purchase or event choice.
See [Sea Breaches](sea-breach-events.md) and [The Carver](merchants.md).

## Combat concepts after the opening lessons

These are explanations with acknowledgement only. No pickup, movement, target,
cast or review-key exercise is required. They are observed from current native
local combat state during the player's active turn, from the Guardian encounter
onward; non-prologue combat also enables them. Pending topics survive turns,
encounters and saves and do not repeat after acknowledgement. Concept dialogs
wait for usable gameplay focus, a living player, movement availability and the
player's active turn, including co-op ended-turn state.

| Topic | First encounter that queues it | What it explains |
| --- | --- | --- |
| Creeping Blight | A living, active combat-blight controller exists in the local arena, even before it covers the character | Inward spread, changing boundaries, binding-use and enemy-phase damage rather than damage on entry, ground-hazard audio, Combat and hazards scanning and effect/forecast inspection |
| Blight pools and other ground effects | A non-combat-blight ground effect covers the character, using shared native center-distance pool ranges or area footprints, including pools without area telegraphs | Binding use or the enemy phase can trigger damage; entering does not itself mean damage; effect-specific rules, X/C and harmful-cast confirmation |
| Incoming reinforcements | A revealed pending reinforcement marker exists in the local arena | B/Shift+Page subcategory inspection, I/Alt+I counts, ordinary wave timing and the difference from damaging areas or summons; initial waves are excluded |
| Critical charges | A confirmed native local charge-gain event; an existing ready charge also catches resume | Per-binding stored charge, consumption on use, Critical Chance/Damage and the live ready-state readouts |
| Shield | The player's native Shield is positive | Absorption versus healing, ordinary expiry at the next player-turn start, and current/forecast readouts |
| Status effects | A visible non-aspect-passive effect is on the player or the visible scanner-selected unit | Effect descriptions, stacks versus duration and effect-specific activation/expiry; hidden implementation statuses do not count |
| Auras | An applicable active aura covers the character | Active source-centered effects, changing coverage, effect rules and hostile versus helpful audio; refers to the already-taught effect buffers |
| Team-wide effects | A current team-wide intent is applicable to the character | Party targeting versus ground geometry, movement-independent versus filtered targeting, the centered warning and inspection |
| Using consumables | A consumable is equipped in a native paperdoll slot | Equipment/number-row activation, consuming items or charges, per-item restrictions and movement commitment |
| Co-op revival | The local player's first usable combat turn with at least one other player in the same arena, including fallen teammates | Shared lives spent on death, orb proximity/end-turn revival, automatic all-down recovery, 1-HP post-combat return and Run details life counts |

The co-op introduction is prioritized before other pending gameplay concepts while
the player can act in a cooperative combat. It counts authoritative player entities
in the same arena rather than lobby roster size, allied summons or historical
maximum party size. Interrupted pending lessons wait for another co-op combat;
solo play and hub visits cannot present it. No death or revival is required for
acknowledgement. Run details reads the current native shared life pool in both
the review buffer and Party tree, including zero, with a stable entry identity.

A native ground-damage event remains a fallback if a short-lived effect escaped
observation. It selects the distinct Creeping Blight or ground-pool topic. Older
pending `blight` explanations migrate to `groundeffects` without duplicates.
Fish teaching includes general consumable controls and acknowledges that topic,
so the two explanations do not repeat those controls. Critical charges use the
existing native gain event, plus a current-state resume check; previews and other
players' charge rolls do not create lessons.

`Screens/CombatTutorials.cs` observes native state every 100 ms without retaining
pooled components, moving entities, evaluating actions or exposing unrevealed wave
definitions. It reuses `ThreatZones`, `IncomingSpawns`, `AuraZones`, `TeamThreats`
and the buffer status-visibility filter. Native states remain authoritative.
## Runtime and persistence

- `Screens/ModTutorialScreen.cs` adapts native world, dialogue, preview, binding-play,
  orb availability, aiming and turn state. `Tutorials/LessonProgress.cs` owns scalar
  progression. The pickup-observation hook and pickup requirement are removed.
- Native `TutorialSystem.TryTransitionBecauseOfTrigger` remains suppressed before
  state machines start; native seen flags are untouched. Native encounter rules,
  loading, modal, movement, eligibility and transaction restrictions remain intact.
- Dialogs require gameplay focus, app focus, usable movement, no cutscene or native
  blocking screen, and a player turn during combat. They never take focus from
  another root. Closing restores focus silently to the owning root. Mounted text
  refreshes in place after covering settings close.
- Progress is keyed by test profile (or normal context), player and character.
  `Prologue3` stores a versioned named lesson, practice state, copied completion
  flags, position and turn identity. The record format is version 7; existing
  version-3/4/5/6 records migrate in place. Earlier first-fight Complete records resume
  at the follow-up conversation; the native quest record and actual Guardian combat
  credit progress already made. Version-6 Complete records resume at the Guardian
  fight; the native victory/final-conversation records and actual hub arrival
  advance through any remaining steps. `Prologue2` numeric steps migrate explicitly.
  Old acknowledged pickup exercises resume independent play without waiting for
  collection. Old acknowledged buffer lessons retain their acknowledgement in
  the independent explanation store. Old records are retained.
- Old acknowledged opening walk exercises proceed to scanning without requiring
  movement. Old combat-movement records receive the revised explanation before
  the new readout/return requirements. An accepted anchor-return request persists;
  the actual position is rechecked against the native anchor after reload.
- `ModInput.GameActionPerformed` observes the initial movement-readout action.
  `MovementAnchor.ReturnRequested` is raised only after native eligibility passes
  and the recenter command is queued. The ticker owns observer shutdown. No input
  or speech-silencing policy is duplicated in individual tutorial handlers.
- The commit gate is scoped to the native first prologue encounter and an active
  local player turn. It runs before native submission from cast confirmation,
  consumable activation, item interaction and End turn. It does not change the
  native loading, movement, modal, pending-request or transaction locks.
- Stable entity IDs are resolved against current state; pooled native Components
  are not retained. Enemy-turn identity distinguishes a new turn from co-op resumption.
  The End turn handoff also compares the native current turn with the stored turn:
  a new player turn advances to orb teaching even if the entire enemy phase passed
  between tutorial ticks. Same-turn resumption does not count. Changed native
  phase/turn/lesson state is recorded in the plugin log for diagnosis.
- Guardian aiming queues targeting explanation from the native activation event,
  with Tick catching already-active aim after resume. A confirmed local binding
  play queues cooldown explanation only for a binding whose native cooldown is
  nonzero, during the Guardian fight or later. Repeated events cannot duplicate
  pending or acknowledged explanations; each pending topic survives reload.
- Story progression reconciles before concept dialogs so victory and hub-arrival
  objectives enter ordinary Events promptly. Final dialogue completion uses the
  native quest's separate record and waits for dialogue closure. Combat ending
  without the native victory record does not count as defeating the Guardian.
- Native binding activation queues the review-buffer explanation from the second
  turn onward. Tick also catches already-active aim after resume. Review eligibility
  persists after the core sequence completes, including later encounters' first
  turns. The existing explanation queue saves pending and acknowledged state.
  A queued review explanation may open at the next available gameplay focus even
  if aiming has since stopped. It does not take focus from a modal or other root.
- Successful local `EventOnCharacterCustomizationSet` confirmation unlocks the
  pending exits explanation. Dialogue closure, aspect selection and intermediate
  gameplay focus do not unlock it. The confirmation flag survives lesson changes
  and reloads; native screen/modal locks still govern when the dialog can appear.
- `TutorialExplanations` independently persists acknowledged screen/concept keys
  and pending concepts. Existing explanation acknowledgements remain valid.

## Verification

Run `scripts/test-tutorials.ps1` for scalar progression, migration, persistence,
localization and title checks. `scripts/test-events.ps1` checks chronological
objectives, ordinary history capacity and event aggregation. The installed widget
checks in `scripts/test-ui-refresh.ps1` cover tutorial rows and preserving focus
and controls during in-place updates. Build and install
with `scripts/deploy.ps1` while the game is closed.

Live speech pacing, exit traversal, full combat progression and save/resume still
need a playthrough using the isolated profiles described in
[Tutorial testing](tutorial-testing.md). An earlier live test found automatic travel
could report no route in the starting room; the tutorial also explains manual walking.
This tutorial revision does not claim to fix that navigation issue.
