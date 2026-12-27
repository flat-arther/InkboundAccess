# World scanner

During combat, the scanner and navigation cursor only report objects whose world positions are
inside or on the current combat fence. Travel destinations, including exits and passages inside
the fence, are excluded from scanner results and sonar tracking until combat ends.

Scanner distances, compass directions, nearest-first ordering and "here" checks use the navigation cursor
as their origin by default, independently of camera follow. Ctrl+M > Settings > Navigation > Use cursor for scanner
distance switches the origin to the character when disabled. Zone boundary destinations use the selected
origin too. K reads the cursor's distance/direction from the character, or from the current
casting point while aiming when Ctrl+M > Settings > Navigation > Use casting point for cursor distance is enabled
(the default). For example, a binding cast from the Shardglobe measures the cursor from the globe.
Ctrl+K still reads the character's area coordinates.

While aiming a binding in combat, press V or Shift+V to cycle forward or backward through
groups the binding can target together. A target that the binding can only hit alone
appears as a group of one. The scanner reads the target
count, names, aim point relative to the caster and list position. Larger groups come first.
If one placement reaches everyone in a group plus another target, only the larger group
is listed. N and Shift+N still review individual targets, including members of larger groups.

Group review leaves the cursor in place even with cursor follow enabled. Home or Slash
checks that the same group is still available and places the cursor at its aim point.
This is a fixed position. Press Space to check the current preview and Enter to cast.
The search uses the binding's casting origin, including a totem when required. It tests
unit positions, directions for lines and cones, and overlapping areas for placed circles
against native targeting and cast validity. Aura-only highlights are excluded. A target
can still resist damage or effects.

End or apostrophe (`'`) reads the selected scanner item's distance and direction from the
configured origin. Shift+End or Shift+apostrophe reads it from the other origin: your character
when cursor distances are enabled, or the cursor when they are disabled. This does not change
the setting, selection or cursor position. Footprint coverage and zone boundary destinations
are recalculated from the readout's origin. Both actions can be rebound under Ctrl+M > Settings > Controls.

Ctrl+M > Settings > Navigation > Navigation cursor follows scanner is off by default. When enabled,
Page-key item, category and subcategory browsing and quick review keys place the navigation cursor
on the selected object or zone, using the same placement and inspection as Home. While aiming,
selected units receive aim tracking. Empty groups leave the navigation cursor in place.
The scanner readout uses its origin from before placement; character movement is unchanged.

Player names in scanner announcements and cursor hover/repeat readouts append
their current native activity: typing, sending feedback or disconnected. A single
status follows the name, before any quest marker, separated by a newline. Native
priority is disconnected, then typing, then feedback. Idle players have no suffix.
Visible suspended player characters remain reviewable to expose disconnected
status; hidden, unloaded and despawned characters retain their visibility rules.
Readouts resolve fresh world flags when reviewed; cursor name-change tracking
recognizes a changed activity without requiring the cursor to leave that player.

Review buffers for loaded player characters begin with the same single
aspect/level/rank entry as Player and Party descriptions, for example Mosscloak,
Level 14, Rank 10. Parts use newlines within the entry. The heading resolves the
current character class and native best solo/party rank on each review; missing
aspect data is omitted. This does not add level/rank to scanner cycling announcements.

Entries use the same [numbered identities](object-names.md) as cursor inspection,
targeting, forecasts and Events: objects sharing a name read `Name`, `Name 2`, `Name 3`.
Unit numbers remain stable until combat ends; other objects keep theirs until they are gone.

The **Cabinet of Trinkets** is mapped to Items / Services, but the hub object
starts hidden until its native purchase-unlock record is set. The mapping alone
does not make it appear. See [Trinkets](trinkets.md#cabinet-availability-and-unlock-quest)
for the **The Cabinet of Trinkets** quest and its Carver purchase prerequisite.

Unnamed run entrances and hub decorations have localized fallback labels in
`assets/scanner-names.json`, keyed by the game's stable data IDs. Ranked, standard and daily
entrances are distinguished explicitly. Decorations are identified as Counselor, Spooler and
Tinkerer, Stigmatist, blight, rot or ink void; their existing visibility rules still apply.
These labels are used only when the game's localized name is blank, and flow through the shared
world model to scanner, cursor and nearby interaction readouts. Existing game names are preserved.

Breakables with empty native names use the same stable-ID fallback map: book stacks, crates or
barrels, pottery, training dummies and training targets have specific labels. Other authored
breakable variants use "Breakable object" rather than guessing their appearance from internal
asset names. Two unnamed narrator-only Sea Breach characters use "Sea Breach character".

Daily Challenge selectors use the localized aspect name. When the game supplies a paired
trinket, the scanner also reads its name and effect from the same data as the overhead display.

Use the scanner to find the Sea Breach event interaction. Its choices appear in the event dialog
with their costs and consequences. The scanner, navigation cursor and object sonar skip the
world objects used exclusively by the dialog.

Totem entries resolve data through `TotemDB.TryGetTotemDataGuid`. The Clairvoyant's shardglobe
has an unlocalized development name in its totem definition; when that cannot be localized,
the shared naming helper reads the native default cosmetic's "Clairvoyant's Shardglobe" label.
Cursor, scanner, aura and binding-origin/failure readouts share this name. Raw development text
is not spoken, and a valid localized totem name takes precedence.
Totems are listed with their creator's side: your and teammates' totems under Units / Allies,
enemy totems under Units / Enemies. A totem's description gives the shared aura radius first
("Aura radius 3 meters"), then each active, unlocked aura's native name followed by the units it
currently affects (`AuraZones.Active`, `ZoneDetails.Affecting`), then the native totem text. The
scanner review buffer adds each aura's native name and description as keyword entries.

Entrances within runs match the native entrance panel's title and description, including pending-route
chunk title overrides and route-type labels. For example, Binding Empowerment retains its title and
the description explaining its free Binding Augment and optional purchase. Combat rewards appear
in the description only when the native node panel displays them, using the game's reward formatter
and repeat-count template. Rewards are not prepended to entrance names. Book entrances with blank
hover names use the destination stage's localized title and description, matching the native book panel.
Boss-choice entrances use their pending boss preview's localized name (such as Argolath, Cynder or
Shadow of Ruhnstone). Their ordinary hover names are intentionally empty. The description matches
the native preview: boss flavor text, or the challenge buff's name and formatted effect when present.
The shared world model supplies titles to scanner, cursor and nearby interaction readouts.
The native description appears in both the Scanner buffer for the scanner-selected object
and the Navigation cursor buffer for the object under the cursor. Review it with the existing
Alt buffer controls. Scanner browsing also reads it as part of the entry.

Used entrances are removed from object tracking. This includes all three initial boss choices
once the native vote clears their pending previews; unusable exits and rejected choices are
excluded even if their visual meshes remain.

Objects with pending party votes append their current voters to the name, for example
**The Proving Grounds, chosen by Player1, Player2, Player3**. This shared name appears in
scanner entries, navigation cursor and nearby interaction readouts, and the Scanner and
Navigation cursor buffers. Names come from the players' display names, including your own.
The suffix follows confirmed game state: moving to cancel, changing choices, completing the
vote or leaving the party removes the corresponding pending voters. Unrelated hub players
are excluded. Vote history remains in [Events](events-log.md).
When moving cancels your own pending choice, **Choice canceled.** speaks locally without
adding an Events entry. Teammates' cancellations and successful votes do not produce this feedback.

Environment includes **Rooms** zones, while Travel includes **Passages** zones. The current room and its directly connected,
unlocked neighbors use stable native chunk identities and enabled navigation bounds. An explicit
native chunk title is retained when supplied; otherwise rooms use `Room {number}` from the native
one-based run-wide layer. The hub uses its native stage name. Numbers survive revisits, stage
changes and pruning, and restart with the run. Internal asset names and expired reward previews
are never used as room names.

An unlocked connecting bridge is a passage zone. Its label reads `To {room name or number}`,
pointing forward from the source room and back from the destination. On the bridge the label
switches at its native midpoint. Descriptions retain the two connected room numbers.
The scanner includes connections adjacent to the player's room or passage. When the camera
follows the cursor, it also includes connections adjacent to the cursor's room or passage.
Usable entrance choices and stage exits appear when their room contains the player or the
camera-followed cursor. Changing the distance origin does not change visibility. Locked,
pruned and expired choices stay hidden. Enter still checks interaction range from the player.

Rooms and passages use nearest navigation-boundary points for scanner distance/direction and
Home. [Passage audio](sonar.md) uses the centered entrance in a room and loops at both ends
on the bridge. Here follows the same native room query as game audio. Moving the navigation cursor
between these zones announces the covering room/passage, and **X** repeats it alongside any
combat zones. They do not become hover objects or interaction targets. Passages use the Travel
sonar cue for selection and pulses; rooms remain silent.
The existing scanner category keys, Home and X are unchanged. The Run details buffer still
includes the current room number.

Selecting a supported object plays one [sonar beacon](sonar.md) by default. Semicolon
plays the tracking sound once even when loops are off. Shift+semicolon starts or stops tracking. Changing targets ends tracking
of the old selection. Automatic tracking on focus is optional per category. Ctrl+Shift+. toggles
enemy loops, Ctrl+Shift+, players, Ctrl+Shift+M all items and services reviewed with M, Ctrl+Shift+N characters, Ctrl+Shift+V exits and
Ctrl+Shift+C quest interactions. Each shortcut affects only the current gameplay profile.
Ctrl+M > Settings > Audio cues > Object sonar starts with a Global/Atheneum/In run/Inside combat
profile dropdown followed by that profile's settings. The former Ctrl+F3/Ctrl+F4 toggles remain retired.

The scanner adapts the category/subcategory review system from `D:\games\wotr-access` to Inkbound's live
world registries. Browsing reads the current area. Home or `/` places the cursor on the selected object in
exploration and combat without moving the character; Backspace then moves toward it without interacting.
Enter prefers the reviewed object when it is eligible and in native proximity range.
Otherwise native nearest-object selection applies. Automatic interaction speech names that same target.
F no longer interacts. While aiming, Home or `/`
attaches aim to a selected unit without moving the character. Aim follows its native position until
an arrow adjustment, targeting ends or the unit becomes unavailable. Ground/zone placement remains
fixed in the world. Nearby currency and health retain the game's automatic collection behavior.
Browsing reads the label (including any player activity and quest/dialogue marker),
distance/direction, description, then list position. For example, "Jabber", "8 meters NE",
"32 of 40 HP", "2 of 12". End or apostrophe refreshes just the
distance/direction field. When the scanner origin is inside an object's edge (or within 0.35 m of a point object) or inside/on a zone,
that field reads "here".

For units, the description includes current and maximum HP, any shield, and visible status
effects with stack counts, for example "3 Poison". Players also report their native aspect
counter, for example "3 Heat". Bosses report upcoming phase thresholds, for example
"Phase Shift at 50% HP". Outside aiming, enemies also include compact displayed intent: the direct
target's name and estimated damage/status applications, or the area shape, with effects only when
the area affects your character. Repeated status applications aggregate. Full native attack wording,
geometry and other details remain in review buffers. For objects, the description reads available details such
as exit rewards, book descriptions, the active interaction price for shop purchases and Binding
Empowerment, and temporary unavailability or turns remaining. Power Orbs read their remaining
turns before their effect. Prices follow the state shown by
the game above the object. Draft offer prices are available in the draft screen. Hazard and aura
descriptions list the visible units they currently affect, using actual unit positions even when
scanner distance is measured from the cursor. Entries without description text skip that field.
X describes how the selected object or player looks. See [World descriptions](world-descriptions.md).

K inspects the hovered object, including its current marker, in exploration and combat.
See [Tracked quests and quest markers](objectives.md).
Objects use the game's collision point contacts with the same targeting-radius/point fallback as object
inspection. Zone containment uses the current zone geometry; a ring's hole is outside the zone.
Home and / repeat the destination, even when it has not changed. The readout orders
direction/distance separately first, then binding results, changed hazards and object details.
These jumps read every affected unit's result, so a hovered unit named there has no separate health block.
Unchanged room and clear-ground information does not repeat on Home. With Navigation cursor follows
scanner enabled, browsing feeds the placement readout instead of also speaking a separate scanner
description: normal placement retains the scanner entry; aiming reads position/results and the list
index, with an object fallback when the results do not name the selected object. During a
pending enabled preview, the latter details wait for its matching result. These jumps update the change-tracking
baseline; regular movement and polling announce changes only. K repeats position/direction and the hovered object; Z repeats zones and Space repeats binding results.

| Default key | Action ID | Action |
| --- | --- | --- |
| Page Down / Page Up | `ScannerNextItem` / `ScannerPreviousItem` | Browse objects |
| Ctrl+Page Down / Ctrl+Page Up | `ScannerNextCategory` / `ScannerPreviousCategory` | Browse categories |
| Shift+Page Down / Shift+Page Up | `ScannerNextSubcategory` / `ScannerPreviousSubcategory` | Browse subcategories |
| Comma / Shift+Comma | `ScannerReviewNextPlayers` / `ScannerReviewPreviousPlayers` | Review allies: you, other players and allied totems |
| Period / Shift+Period | `ScannerReviewNextEnemies` / `ScannerReviewPreviousEnemies` | Review enemies |
| N / Shift+N | `ScannerReviewNextCharacters` / `ScannerReviewPreviousCharacters` | Review Single targets in combat or characters outside combat |
| M / Shift+M | `ScannerReviewNextItems` / `ScannerReviewPreviousItems` | Review items and services |
| V / Shift+V | `ScannerReviewNextTravel` / `ScannerReviewPreviousTravel` | Review Groups in combat or travel destinations outside combat |
| B / Shift+B | `ScannerReviewNextCombat` / `ScannerReviewPreviousCombat` | Review combat areas, hazards, blight, auras and telegraph zones |
| R | `ReadMovement` | Read remaining/max movement |
| Shift+R | `ReadMovementAnchor` | Read movement anchor distance and direction |
| Alt+R | `ReturnMovementAnchor` | Native return to movement anchor during your active turn |
| Home | `ScannerMoveToTarget`, Binding 1 | Place cursor on the selected object without moving the character |
| / | `ScannerMoveToTarget`, Binding 2 | Alternate scanner jump; like Home, attach aim to a selected unit while aiming |
| End | `ScannerTargetPosition` | Read the selected object's current direction and distance |
| X | `ScannerDescribeTarget` | Describe how the selected object looks |
| Ctrl+K | `ScannerPosition` | Read character position relative to the area's coordinate origin |

Rebind either slot immediately in Ctrl+M > Settings > Controls, or edit `BepInEx/config/InkboundAccess/InputBindings.json`
and restart. Existing `ScannerJumpToTarget` overrides migrate to Binding 2, preserving old Slash remaps.
For example: `{"GameActions":{"ScannerNextItem":{"Key":"F6"}}}`.
Bindings apply through Game View; menus with their own focus take precedence. Empty ordinary categories are skipped.
In combat, **Targets** appears after Quest interactions. Shift+Page Up/Down cycles through All,
Single targets and Groups. All lists single targets first, then groups. With no binding selected,
Single targets lists visible enemies and Groups remains available but empty. While aiming, Single targets lists visible units
the selected binding can affect when aimed at each unit's position, using native target selection and
cast-position validation. It includes self when eligible, and respects range, team/status requirements,
mutations, secondary areas and totem auras. Page Up/Down browse; Home or `/` aims at the selection.
Targets refreshes on scanner actions and disappears when combat ends. By default, scanner browsing does not
change aim. Period and Shift+period review all visible enemies. Enabling Navigation cursor follows
scanner also aims at these selections.
Each category includes its All entry. Lists sort nearest first and preserve the selected entity when distances
change. The first item key reads the nearest object; subsequent presses cycle, wrapping at either end.

Direct review keys select their category/subcategory and cycle its entries. When the current selection belongs
to that group, review continues from it; otherwise forward starts at the nearest entry and Shift starts at the
farthest. Both directions wrap. Every wrap of items, categories, subcategories or review groups plays the
wrap click. Page Up/Down, R, Home and End then use the reviewed selection.
Review keys use the same visibility filtering and selected distance origin as ordinary browsing.
Environment remains available through category browsing. Camera follow now uses Shift+C.

Distances are horizontal straight-line distances in meters, measured to the nearest edge of each object or
zone, not walking route lengths. Units use their native targeting radius, the body size the game's hit and
range checks use. Combat pickups use their individual interaction zones. Home places the cursor on
the nearest edge, and the scanner says “here” when its origin is inside or on that edge. Backspace
walks to the cursor, including positions inside the zone. Other objects use their solid collider outline or their position
when they have no solid collider. Nearest-first ordering uses the same edge distance.
"Around you" enemy abilities (native DirectUnit range mode) are the exception in-game: they reach unit centres. Directions use eight compass points: forward (+Z) is north,
right (+X) east, back south, and left west. Camera rotation does not change these directions. Sub-meter
distances are retained to one decimal place; positive distances below 0.1 m are spoken as less than 0.1 m.
With Ctrl+M > Settings > Navigation > Relative coordinates at its Always default, scanner positions use
signed X, Y coordinates such as “-4, 5.3” both in and outside grid aiming. Grid aiming only
limits coordinates to grid aiming. Coordinates are in meters, with up to one decimal place and zero
spoken for either axis as needed (for example, “0, 5”). If both axes round to zero, the position
reads “here”. Shorten directions is enabled by default. Turn it off to hear full compass names in
distance and direction readouts.

Inkbound movement is continuous, not a fixed distance per key press or animation step. `WorldEngineHelper.EvalMovement`
uses direction × speed × simulation interval × acceleration. The simulation runs at 20 Hz. Extracted default
speeds are about 10.3 m/s outside combat and 8.7 m/s in combat: roughly 0.515 m or 0.435 m per simulation tick
at full input, before fixed-point rounding, acceleration, movement limits, and collision. A keyboard tap can span
multiple ticks. The scanner reads actual world positions and does not convert meters into guessed steps.

Units contains Characters, Allies, and Enemies. Category navigation skips Units when you are the
only unit present. You can still review yourself directly with Comma or Shift+Comma.
Allies lists you by your display name, other players and
allied totems. You appear there and under Targets when eligible. Reviewing yourself plays no sonar sound. Characters are identified by their NPC dialogue definitions;
the broad NPC-interactable flag is also set on battle route markers and is not used for character classification.
The six exploration categories, in browsing order, are Units, Travel, Items and services, Combat and hazards,
Environment, and Quest interactions. The latter includes current native quest and dialogue destinations;
generic interaction prompts remain in their ordinary categories. Subcategories retain characters/allies/enemies; portals/route choices; rewards, healing,
pickups and services; combat areas/hazards/blight/auras; and destructibles/rooms/other objects. Classification
uses game flags and data fields plus `assets/scanner-interactables.json`, a small data-ID map for authored healing,
destructible, service and character objects confirmed in the extracted definitions. The Stylish Treasure grants a
cosmetic vault reward and is listed with Chests; narrative area exits (Leave) are portals.
The narrative area shares the hub world but is reached only by story teleports. World objects are listed only on the
player's side: the area's own objects, such as Leave, while inside it, and the rest of the hub otherwise. The nearer of
the game's narrative entrance and exit markers decides the side. Received pings can still name objects on the other
side. Environment's other
objects are only things the player cannot interact with: an object is interactable when its state machine has a
player input or collision transition from an interactable state. Any other interactable without a specific category
is a character when the game flags it as an NPC interactable (story NPCs, lore objects, Inkbound's Study), and
otherwise an Other service (quest strongboxes and documents, doors and controls, event choices). The hub summoners
Call the Tinkerer and Call the Spooler are mapped by data ID to Characters. Quest interactions additionally list
anything with a quest marker. Hidden/unloaded entities and
loot the game hides from the local player are excluded. Combat areas and attack telegraph zones use the
boundary point nearest the cursor for distance/direction and Home. Inside a zone, speech says "here"
while Home still selects the nearest edge; rings choose the closer inner or outer edge. Combat areas use the game's fence radius.

Combat and hazards also contains Movement anchor. This point follows the player's
native saved movement origin during active combat; it remains listed when the player
is already there. Shift+R reads its distance/direction directly without selecting a scanner
entry; Alt+R invokes the native return action during your active turn. Home or / on
the scanner entry places the cursor there. It has no native entity interaction,
binding-target eligibility or object-sonar pulse. The anchor disappears outside
active combat; it is distinct from the navigation cursor's follow/hold state.
For attack zones, "here" tests whether the character's targeting footprint at the cursor overlaps
the zone, using the same expanded geometry as hazard audio. Distance and Home
refer to the drawn boundary; hazard audio
uses the expanded hit footprint instead.
Telegraphs use current native centers, widths, ranges, directions and dynamic targeting parameters for circles,
rings, rectangular strips and cones. Totems keep their unit entries, with separate active aura
boundaries under Combat and hazards / Aura zones for auras that can affect you. Aura entries include the native effect and
friendly/hostile team relationship; their distance and Home destination use the nearest circle edge.
Ground hazard entries during the player turn use their
native nearest boundary, including controllers with hidden unit viewers; these replace the
corresponding center-point entries. Object sonar reuses ordinary entries; hazard audio separately
unions telegraph and ground-hazard geometry rather than treating each zone as an object pulse.

Enemy scanner entries omit attack telegraphs to keep browsing short. Active enemy area intents are separate
entries under Combat and hazards / Telegraph zones, including attacks that currently miss the player.
The label uses the same source and short shape name as cursor inspection, for example
"Figment 1 Aura". The readout then gives distance/direction, affected units, zone dimensions,
the ability's game description when available, and list position.
Home places the cursor at the zone's nearest edge; it does
not move the character. Placement retains the boundary point even outside casting range; the game
still validates casts. End refreshes
the nearest edge's position. Entries are rebuilt for every scanner action,
tracked separately from their source unit by combat zone, turn, owner and ability, and disappear when the
intent is removed or replaced (or its ordinary enemy source becomes hidden). Presentation None does
not exclude a regular area intent. Target-limited hand/Charger/Quillion charges use the native
first-unit/arena endpoint, rather than a maximum-range line. Unit, path and team selection modes
have no geometric area entry. Team-wide effects have their own Combat and hazards subcategory;
distance and Home refer to the source, and the scanner and review buffer describe timing and eligible targets without
claiming a safe boundary. Incoming spawns have a separate subcategory with one informational zone
per revealed reinforcement marker. Labels stay generic and stable; distance and Home use the pending
enemy's native footprint edge around its intended position. B/Shift+B includes team effects, auras
and incoming spawns. See [Incoming enemy spawns](incoming-spawns.md). These entries apply during
the player turn and do not enter the interaction or object-hover lists. I and Shift+I provide the aggregate forecast and source details;
see [telegraphs-hazards.md](telegraphs-hazards.md).

Interactable visibility also checks NPC hiding/dismissal states and the optional body object's active state.
When an interactable has child renderers, at least one must be enabled and active in the hierarchy. Tutorial
NPC copies and future battle markers can hide all visual children while keeping an active entity root,
without a body reference or NPC hiding flag; these copies are excluded. Objects without child renderers
retain their root visibility check. Visible objects remain listed when interaction is temporarily unavailable.

The shared world model also excludes spent interactions using the local player's native state:
completed Listen objects in HiddenState, claimed potion supplies, destroyed breakables, and completed
vaults, binding/augment/ascension drafts and vestige modification services. A retained mesh, debris or
collision does not keep a spent interaction in scanner, cursor, sonar or object buffers. Native HiddenState
is excluded even if visual children remain active. Other completion states are scoped to their authored
state-machine families: ActivatedState means a usable potion supply but a completed reward draft.
Any machine's non-interactable state that is entered through a transition and has no outgoing transition
is also spent, for example an opened Stylish Treasure, a used healing fountain or a finished shop. Final
states without an incoming transition (portal, run entrance and purchase states) are set directly by the
game and stay governed by their own rules. Quest-linked Listen objects stay interactable in QuestAvailable
until the native quest system moves them to HiddenState. Reusable NPCs, locked vaults, purchased but unfinished tuners, cancelled extractor screens and temporarily
disabled ascension tuners remain discoverable when visually present. State is resolved afresh for the
local player; another player's claimed reward does not consume it for this player. Existing route filtering
still removes rejected choices and retains adjacent opened passages. No controls change.

Begin Combat markers are excluded in their non-interactable OpenedState (accepted) and InactiveState
(unavailable); their authored state machine has no return transition from either state. Usable idle or
targeted markers remain discoverable. Combat area boundary entries disappear when the native turn phase
is FINAL, including resolved areas whose viewer root remains active. Unstarted and active areas remain.
These checks use current native state on every collection, so a marker or area restored by the game can
appear again; the mod does not permanently blacklist encounter entities.
