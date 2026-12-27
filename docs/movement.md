# Movement, navigation cursor, and interaction

Environment location and temporary effects are tracked separately at the character position,
even when the inspection cursor is elsewhere. Only one environment location is current: its room
or passage name speaks when it changes, with combat area as a fallback when no room is named.
Temporary area attacks, pools, shrinking danger, hostile/helpful auras and spawn markers each have
independent membership. Simultaneous departures form one Off group, followed by one On group for
simultaneous arrivals, in stable source order. Each prefix shares a line with the first entry:
Off Rhinkling 1 Line, or On Rhinkling 1 Line 4 damage. Additional entries use newline separators;
the source and shape stay together. Off omits damage; helpful auras use their native
effect names. Remaining inside and damage/text changes alone stay silent. A disappearing source
also reports Off. There is no top zone, repeated underlying aura or clear-ground transition.
Initial map/player setup establishes membership silently. Hazard audio settings do not affect
these announcements. Ordinary cursor-follow movement does not duplicate the zone readout;
independent cursor inspection and explicit K/Z reads retain their existing descriptions.

Space (`BindingReadPreview`) reads details of every temporary zone covering the character when
no binding is being aimed: source, native shape/dimensions and direct compass bearing for directional
shapes (for example east 90 degrees or northeast 45 degrees) first, then affected targets grouped
by identical estimated results, followed by the native effect description once. This shares the
hazard buffer layout without cursor estimates. Allies and enemies are included when native
coverage and action eligibility apply. Targets without positive estimated damage read Affected;
future activations are not inferred. Harmful zones precede helpful ones.
Bearings increase clockwise from north 0 degrees; circles, rings and auras omit them. Spawn
markers have footprint details but no affected-unit claim. No coverage says No active zones.
This explicit read does not move the cursor or consume automatic transitions. While aiming,
the same action retains the binding preview. Rebind it through Ctrl+M > Settings > Controls.

The prologue's first fight explains Movement and its anchor right after the introduction to
combat. It doesn't restrict movement or require a movement exercise. See [Tutorials](tutorials.md).

Player names under the cursor append typing, sending feedback or disconnected
when the native world flags apply, matching scanner name readouts. K repeats the
current suffix; idle players have none. See [World scanner](scanner.md).

Enter confirms an interaction or cast on initial key-down; Escape cancels aiming on initial
key-down. Holding either key does not repeat the action. WASD and cursor arrows still use
key-down and key-up for movement and cursor holds.

WASD moves the character continuously in fixed world compass directions: W north (+Z), S south, A west, and D east (+X).
Camera angle does not change these directions; they match the scanner, wall tones, and navigation cursor.
WASD keeps these compass directions while aiming. Diagonals remain normalized.
These are input directions: the game's collision and navmesh resolution can slide the character along
an angled boundary, producing sideways movement when pressing into it. A nearby wall tone does not
necessarily mean that all movement from that key will stop.
Arrows move the inspection cursor in compass directions in and out of combat.
Primary cursor movement (arrows by default) glides at 6 metres per second outside combat and
4 metres per second in combat. Secondary cursor movement (Shift+arrows) steps 0.1 metres at a time.
P toggles primary movement between continuous and stepped. Shift+P toggles secondary movement independently. Both choices persist under Ctrl+M > Settings > Navigation.
Each set has separate exploration and combat speeds when continuous. Both secondary speeds
default to 1 metre per second. An existing secondary speed carries over to both settings.
Stepped movement has a step size and repeat rate for each set. Primary steps default to 0.5 metres.
Held steps repeat after half a second, at 8 steps per second by default. Continuous movement
starts immediately and diagonals travel at the same speed as straight movement.
Cursor movement stops at walls and floor edges, even when there is valid floor beyond the boundary. Connected room passages remain traversable.
Short steps can land between the floor meshes of an unlocked room and its open passage.
The cursor checks both facing edges along the passage axis and spans gaps up to one meter.
The same check applies in both directions. Locked passages and unrelated gaps remain blocked.
Units and pickups do not block inspection. Cursor hover and the sounds for entering and leaving use
each combat pickup's full interaction radius. When objects overlap, the nearest center wins
unless you jumped to a pickup with the scanner. That pickup takes priority until you move the cursor.
Home and `/` place the cursor directly on the scanner
target, and unit tracking follows its native position without wall clipping. C returns directly to the character.
Ctrl+M > Settings > Navigation > Navigation cursor follows scanner is off by default. When enabled,
scanner browsing and quick review also place the cursor like Home, including unit aim tracking.

Ctrl+Left/Right rotates the cursor anticlockwise/clockwise by 30 degrees at the same distance
from the center. Ctrl+Shift+Left/Right rotates by 5 degrees. Hold to repeat every 0.2 seconds
after half a second. Move the cursor away from the center before rotating it.
The center is the character, or the native casting totem while aiming a totem binding. Changing
origin preserves the cursor's world position. Explicit arrow adjustments can move outside the
active binding's range by default. Ctrl+M > Settings > Navigation > Binding range lock, saved as
`Navigation.BindingRangeLock`, is off by default; enabling it clamps cursor movement to
the active range, including minimum placement distance where applicable. While aiming,
crossing the binding's area edge plays InBinding/OutOfBinding, and the next position readout says
"Past reach", "Within reach", "Outside aura" or similar once; see [targeting.md](targeting.md).
This check always uses the actual casting point.
Scanner placement, walking and
binding changes preserve the intended point even outside casting range; native validation still
decides whether Enter can cast. Abilities that
ignore range remain unrestricted. Scanner Home or `/` placement does not move the character.
Releasing an arrow stops its repeated steps immediately. The cursor keeps its
world position after deliberate placement. An unused cursor follows the character silently until
arrows, Home or `/` place it, or aiming begins. A placed cursor stays fixed as the character walks
or crosses rooms; there is no distance leash. C returns it to the character without a spoken confirmation and resumes
following, including while aiming. Entering or leaving combat returns it to the character and
resumes following, clearing held movement, pending targeting and automatic travel.
Native teleports and area/player changes reset it to character
follow. Reloading a map also resets it, even when the stage ID is unchanged.
These automatic relocations do not read coordinates. K remains an explicit read.

While aiming, Home or `/` on a unit attaches aim to its stable entity ID. The current native unit
position is resolved every frame, so walking or unit movement retains that target, including outside
casting range. Arrows release tracking and use the usual adjustment readout.
If the unit dies, disappears or becomes hidden, tracking ends with a short announcement and aim stays
at its last position; no replacement is selected. Canceling or completing targeting also releases the
unit and retains the point. Starting another binding preserves deliberate placement. Camera follow
and movement settings are independent of placement and target tracking.
Cursor directions use the scanner's fixed world compass: Up is north (+Z), Right is east (+X).
Arrow repeats leave position speech for release. After the last arrow is released, the cursor
reads the final position once if it moved, even when the rounded text is identical.
Direction/distance announces separately first. While
aiming, the remaining inspection waits for the matching enabled preview, then reads grouped binding
results, changed hazards and any hovered object not given a result in that readout. Entering a unit
that was already affected, with an unchanged result, reads its name and current health. Invalid aim and disabled prediction do not wait.
Home and / repeat position and binding results
or the compact object description, including on an unchanged destination; unchanged room and ground
information stays silent. Ordinary enemy inspection reads name, current/max HP, shield and compact
displayed intent. Direct intent says `Attacking Alex: 12 damage`, followed on a new line by
`applies 2 Poison` when applicable. Damage and applications are separate, while status lists use
commas/and. Area intent says its shape, adding `affecting you` and effects only when it affects the character. Repeated status
applications aggregate, with localized commas/and. No displayed intent adds no filler line.
Automatic aiming omits enemy intent. Intent changes under an idle inspection cursor read the changed
intent without repeating unchanged health. Enemy attack-area entry identifies the cursor explicitly.
K repeats cursor position/direction and the object name, marker and current HP/shield, plus compact
intent outside aiming. It does not expand information. Z reads hazards or the zone at the cursor; Space repeats binding results.
Regular movement and polling announce changes only.

K and automatic cursor distance/direction readouts use the character as origin outside aiming.
Ctrl+M > Settings > Navigation > Use casting point for cursor distance is on by default
(`Navigation.UseCastingOriginForCursorDistance`): while aiming, these readouts use the current
native casting point, including the Shardglobe. Turning it off measures from the character instead.
A missing casting point falls back to the character. This preference controls readouts. Rotation and range checks continue to use the native casting origin. Scanner object distances,
directions, ordering and "here" checks always use the cursor.

When not aiming, cursor distance/direction readouts (including K) append "Not enough movement"
if the cursor is outside the native combat movement radius around the saved movement origin.
The check uses that origin even after the character walks; returning toward it can remain in
range despite a long distance from the character. No warning is added while aiming or outside
active combat. It checks movement range, not route length, obstacles or danger zones.

Exploration hover reads current HP/shield. Grouped aim outcomes read damage and signed status
changes without HP; Space repeats that short preview. Shift+Space adds predicted remaining HP/shield for surviving targets. K retains
current hovered-object HP/shield while aiming.
Object identity, health and preview have independent change tracking. A stationary placed cursor
also notices updates. Leaving an object says Empty once; K on empty ground says Empty.

The existing ObjectEnter and ObjectExit cues follow native hover identity during movement, polled
every 150 ms. Empty to object plays enter; object to empty plays exit; switching objects plays exit
followed by enter after 60 ms. Moving within one object or changing HP/preview makes no transition
sound. Menus and app focus loss suspend automatic feedback and clear a pending enter cue.

Automatic interaction speech names only the object Enter will activate, without interrupting speech.
It announces changes to that target or label. Speech and Enter share the fresh resolver. Shift+C
selects character or cursor camera follow. See [targeting](targeting.md) for grouped outcomes.

| Default key | Action ID | Action |
| --- | --- | --- |
| W / S / A / D | `MoveNorth` / `MoveSouth` / `MoveWest` / `MoveEast` | Move character north / south / west / east, including while aiming |
| Arrows | `CursorNorth` / `CursorSouth` / `CursorWest` / `CursorEast` | Move in compass directions, continuous by default |
| Shift+arrows | `CursorNorthFine` / `CursorSouthFine` / `CursorWestFine` / `CursorEastFine` | Move in compass directions, stepped by default |
| Ctrl+Left/Right | `CursorRotateLeft` / `CursorRotateRight` | Rotate by 30 degrees |
| Ctrl+Shift+Left/Right | `CursorRotateLeftFine` / `CursorRotateRightFine` | Rotate by 5 degrees |
| P / Shift+P | `CursorToggle` / `CursorToggleFine` | Switch primary or secondary cursor movement between continuous and stepped movement |
| Home | `ScannerMoveToTarget`, Binding 1 | Place cursor on the scanner object or zone boundary without moving the character |
| / | `ScannerMoveToTarget`, Binding 2 | Alternate scanner jump; while aiming, Home or / attaches aim to a selected unit |
| Backspace | `CursorMove` | Follow a route to the cursor/object without interacting, in or out of combat |
| Enter | `WorldConfirm` | Interact near the character anywhere; while aiming, move into range on confirmation or cast when in reach |
| Shift+Enter | `CastFromHere` | Try casting without moving |
| Escape | `WorldCancel` | Cancel aiming and any assisted movement; otherwise bubble to the Game View panel to open Pause |
| C | `CursorReset` | Return cursor to the character and resume following |
| K | `CursorReadPosition` | Read cursor position/direction and hovered object name, marker and current HP/shield |
| Z | `CursorReadZones` | Combat: nearest reachable clear ground from the cursor, then hazards covering it. Otherwise: zone at cursor |
| Shift+Z | `CursorReadZonesDetailed` | Combat: nearest reachable point with one fewer hazard, then the detailed zone breakdown. Otherwise: zone at cursor |
| Space | `BindingReadPreview` | Aiming: repeat selected binding results and cast failure, if any. Otherwise, in combat: nearest reachable clear ground, then the hazards covering the character; outside combat: zone at character |
| Shift+Space | `BindingReadDetailedPreview` | Aiming: repeat detailed binding results, including predicted remaining HP/shield. Otherwise, in combat: nearest reachable point with one fewer hazard, then the detailed zone breakdown; outside combat: zone at character |
| Shift+C | `ListenerToggle` | Switch camera follow between character and cursor; the listener stays with the camera |
| 1–5 | `AimAbility1`–`AimAbility5` | Select an available ability to aim with the cursor |
| Ctrl+Space | `WorldEndTurn` | Native End turn / Resume turn toggle, including the remaining-Will warning |
| Shift+X | `ReadZoneDescription` | Describe the zone at the cursor when the camera follows it, otherwise at the character |
| T | `ReadTurn` | Read turn number and players still taking their turns, or Enemies' turn |
| R | `ReadMovement` | Read remaining/max movement in meters; unlimited outside combat |
| E | `ReadWill` | Read current/max Will |
| G | `ReadCurrencies` | Read Kwillings and Glyphs |
| H | `ReadHealth` | Read current/max health and shield, including zero shield |
| Y | `ReadEffects` | Read active buff/debuff names with counts, such as 3 Heat |
| Shift+Y | `ReadEffectsDetailed` | Read active buffs/debuffs with counts, descriptions and native progress/helper text |
| Shift+R | `ReadMovementAnchor` | Read distance and direction from the character to the saved combat movement origin |
| Alt+R | `ReturnMovementAnchor` | Execute the native return-to-origin command during your active turn, preserving movement/modal locks |
| I | `IncomingSummary` | Read the current incoming-damage forecast |
| Shift+I | `IncomingDetails` | Read grouped per-source damage, with short area shapes |

Room and passage zones also participate in cursor zone announcements and Z outside combat. They use the native
current navigation room query, independent of object hover. Passage labels point toward the other
room from the player's side; see [World scanner](scanner.md).
Outside combat, room membership persists between cursor checks: staying in the same room is
silent, while entering another room or pressing Z reads its zone (Space reads the character's). Ending combat clears hazard
membership without clearing the current room or restarting the zone polling interval.

The movement anchor is the native `GetLastWorldPositionInCombat` position, refreshed
on each read. It appears under Combat and hazards / Movement anchor during active
combat, including when the player is already there. It is a scanner point with no
entity interaction or binding-target behavior. Shift+R/Alt+R report no anchor outside
active combat. Alt+R submits `WorldCommandRecenterCombatPosition` through the native
world client and does not edit position or refund committed movement itself.

Ctrl+M > Settings > Navigation > Camera follows cursor (`Navigation.FollowCursor`) is off by default.
When checked, the camera and positional audio follow the cursor. Otherwise they follow the character.
Shift+C toggles the same checkbox. Aiming never changes the follow target.
The camera switches targets while preserving the game's camera height, offset, and smoothing. The game's listener
remains attached to its camera. Mod positional audio instead uses the selected character or cursor world
coordinates, without the camera's offset or damping. Dialogue and cinematic cameras retain the game's normal transitions.
Returning the cursor with C does not change the selected follow mode. The setting persists across maps,
mod reloads and game restarts. The cursor starts at the character on each new map.
The `ListenerToggle` action ID is retained for existing key overrides. These controls are remappable in the same InputBindings.json file as
the scanner and only apply through Game View; accessible menus take precedence.

Automatic travel tries a clear straight line, then a route across the floor mesh. It checks
each step and looks ahead for obstructions. Travel sends ground destinations to the game's
point-and-click movement system. WASD still uses directional input. Travel respects
collisions and movement locks. In combat, the entire route must fit within the current movement radius and
arena boundary; a destination inside the radius can still be rejected if its route detours outside it. Travel
stops if the movement context or combat anchor changes, the turn ends, the target moves away/disappears, or
progress remains blocked after a brief retry window. WASD, cursor movement, Escape, focus loss, and opening an accessible menu cancel travel.
An object that moves requires a fresh Home/Backspace/Enter request. Ground obstacles are routed around when
their full character-width route is clear; this does not provide hazard avoidance.

Object travel reaches a close approach point outside the object's collision shape; entering
interaction range alone does not end travel. If the object's immediate perimeter is off the
walkable surface, travel also considers nearby floor within the native interaction range.
These approaches still require collision clearance and a valid route. Home or / followed by Backspace on a room or passage
travels inside that zone. Adjusting the cursor with arrows returns Backspace to point/object travel.
Unreachable destinations report failure instead of Arrived. Ground destinations allow only a small
navmesh adjustment. See the implementation notes below for tolerances and search limits.

Hazard speech and audio are advisory. Automatic travel can cross or end in an enemy attack
or hostile aura, even when the cursor was on clear ground or the danger changes during travel.

Enter is the only mod interaction key; F and the former `InteractHere` action are unbound. Enter never
moves the character to reach an object. Target preference is:

1. The scanner's reviewed object, if currently eligible and within native proximity interaction range.
2. The native nearest eligible object, ranked by separation distance, including collision radii where applicable.

The navigation cursor does not affect interaction priority. The native candidate collector owns eligibility,
object-specific distance overrides and proximity ranges; the mod does not increase them. Out-of-range
sibling voting choices included by native cycling do not gain scanner preference. Current player and
area identity guard scanner preferences. Enter resolves again on key-down and submits the native proximity
interaction event. Rejected attempts read the game's error when available, including unaffordable
augments. The Repository and Bindery send their overhead lines to [Chat](chat.md). A rejection
without a game message, or a dialogue-only interaction with no conversation or overhead text,
reads “Interaction unavailable.” Movement, targeting, cinematic, modal and
native controller locks remain in force. Pickup costs and other requirements remain native.
Backspace travel and scanner Home never queue an interaction. Use Enter after arriving.

During ability targeting, arrows and scanner Home place the aim. Beyond reach, Enter offers movement.
Enter again moves into range and keeps the binding aimed. Press Enter once in range to cast.
Shift+Enter attempts a cast from here. Escape cancels the offer or approach and aiming together.
See [assisted casting](targeting.md) for controls and warnings. Backspace travels toward the cursor without cancelling or confirming the aim. Like WASD, it respects movement
locks. Ability selection and confirmation check turn state, resources, cooldown, and action locks. The game
retains its own targeting shape, range, team filters, and cast validation. Cursor placement is separate from
the character's movement allowance, so the cursor can inspect or aim beyond where the character may walk.

The native gameplay camera supports panning/dragging by changing its framing offset; no normal
player-facing camera-rotation action was found in `CameraSystem` or `GameInputName`. Native debug
free-camera controls and scripted dialogue/cinematic rotation are separate. The mod's Shift+C
changes the follow point while preserving camera orientation; compass movement does not rotate.

See [targeting.md](targeting.md) for binding descriptions, live hit/kill feedback, and individual
damage previews. See [wall-tones.md](wall-tones.md) for movement clearance feedback.

The [Player review buffer](buffers.md) reports `Movement: 5 meters remaining`.
It uses native displacement from the saved movement origin and the current
movement radius, not accumulated path length. Walking back toward that origin restores uncommitted
movement; a normal binding play commits displacement and recenters the circle. The Player buffer
does not add a functional turn total or denominator. Neither object buffer
contains a movement-cost entry.

Settled combat cursor speech starts with newly entered telegraphs or ground zones, for example
"Inkling Cone 10 damage", before position/binding results and hovered objects. Moving within the
same zone stays silent unless its readout changes. Banded circles announce the band number and
estimated damage at the cursor. Walking into a deeper band says On with its estimated damage.
Walking back out says Off for the layer you left. Shift+Space and Shift+Z count each layer
separately when looking for one fewer hazard.
Overlapping sources track entry separately. Zone disappearance does not produce a named "out" announcement; returning to
clear ground inside the arena says "Clear ground". The shrinking
blight ring announces "Shrinking danger zone" and damage on entry. The inspection cursor can extend
outside the arena; it does not announce "Clear ground" there.

Damage is estimated against the player at the cursor, including native damage-type names.
Incoming spawn footprints announce their stable generic marker name as informational zones;
Shift+Z repeats them and their review buffers explain the intended location. They do not produce danger
tones or outgoing-target changes. See [Incoming enemy spawns](incoming-spawns.md).
Active, unlocked totem auras announce entry with their source and aura name. Friendly auras do not
block the clear-ground announcement; applicable hostile auras join danger coverage. Z lists the
covering hazards with current damage for attacks; Shift+Z gives every covering zone in detail. Stationary settled
inspection checks four times per second for changing threats during the player's turn; enemy-turn
transitions pause zone reads. Scanner entries remain unchanged.

## Automatic travel implementation

The investigation found that the old follower made one query on the starting mesh, aimed at
exact corners without recovery, and completed object travel as soon as click-interaction range
was met. It also allowed a 0.75m destination snap and 0.12m arrival tolerance. Click-interaction
range differed from Enter's native proximity range. These rules explained early stops and
identified likely passage failures; no particular reported passage was reproduced live.

A clear direct route needs no search. For detours, TravelMesh copies the enabled native
polygons on demand. It compares vertices, polygon sizes and directed portals before reusing a Loadstar context
because a tile can change without changing the mesh ID. Map teardown and module shutdown
release the cached context. World X and Y map to Loadstar X and Z, with native mesh elevation
in Y. Projection allows 0.02m horizontally and 0.5m vertically. Within a tile the importer
uses native neighbour indices. Across tiles in the same surface it matches opposite side
markers with overlapping edges, compares elevations at both ends of the overlap and
checks each direction with a native raycast. This includes sloping tile boundaries.

At an unlocked bridge the room and passage can have separate floor exports. Gaps of
up to 1m between samples require a matching room and bridge in the native generation
graph. The character sweep covers the whole crossing. A command landing in the seam
also checks the game's projected endpoint within 0.5m. If a straight route fails, the
planner tries the bridge axis with room anchors 1m beyond the bridge bounds and plans
the room legs independently. This handles one connecting bridge per detour. Offset
entrances or longer chains of disconnected surfaces can still require separate trips.

Loadstar finds a polygon corridor to the set of approach polygons. Funnel smoothing uses
the actual approach point. The mod checks each leg against native floor coverage and live
character-width sweeps, including the combat boundary checks on every waypoint. A rejected
leg triggers a second attempt through portal midpoints, skipping ahead up to eight crossings
when the whole segment passes the same checks. A failed approach leaves other points on
the same polygon available. Native raycasts cover single
meshes, with sampling across seams. Ground requests already within the floor tolerance
also consider the native floor point within 0.02m when a ray to the original endpoint fails.

Automatic travel has no grid search. If a live body blocks a route inside a polygon,
the adapter can try one or two adjacent corners of its bounds expanded by the player
radius plus 0.08m. Every leg must pass native floor and body checks. These local detours
do not guarantee a solution around clusters of bodies. When both the smoothed route
and the portal midpoint route fail, the planner also tries these bypasses on individual
floor-clear legs of the corridor. It publishes the route only after reaching the goal.

The Ranked run entrance regression starts at (64.19751, -25.534668) and uses the
installed Atheneum floor with a 1.25m radius obstacle at (29.946289, -25.072021).
The live planner reached an in-range approach at (-0.224609, -18.799805) in six
validated legs. This check planned the trip without moving the player.

Object requests try 24 approaches around the actual collision shape, allowing the character's
radius plus 0.08m of clearance. Noncolliding targets use their actual position. Interactable/loot
approaches must fit native proximity range. The scanner treats all combat pickups as circular
zones using each pickup's native interaction distance, including overrides. It reports the
nearest edge or “here” inside. Home or / places the cursor at the nearest edge. Backspace
walks to the cursor position. Entering pickup range does not end the route, and moving
within a zone works even when Enter can already activate the pickup. Enter uses native eligibility. Home or /
on a room or passage also retains its zone identity: Backspace chooses an interior point in that
native zone instead of stopping at the scanner's bounding-rectangle boundary. Arrows, C, native
teleports and area/player resets discard this zone intent. No controls were added or rebound.

Ground projection is limited to 0.1m; ordinary arrival tolerance is 0.035m. The follower validates the next fixed simulation step before issuing
each command. It looks up to 2m along the path and replans on obstruction or after 0.4s
without 0.005m of progress. Replans run synchronously at least 0.15s apart. A failed
replacement leaves the current path intact while its next step is safe. An unsafe step
withholds movement immediately. Persistent blockage or stalled progress ends travel after
a further 0.75s. Within one simulation step of a corner, the follower turns toward
the next waypoint if the whole outgoing leg is clear. Otherwise it aims to reach the
corner in one command. The mod supplies the waypoint as a world pointer position with
no directional input or entity selection. Native EvalMovement advances toward the goal
and takes the exact remaining step when it fits within one stride. The safety sweep
predicts that same step. Releasing the pointer leaves a native goal active, so cancellation
retargets an outstanding mod waypoint to the player's current position. A new player
click takes precedence. Backspace never issues a pickup activation.
Final object/zone approaches only finish
within the ordinary arrival tolerance when the current position also meets native interaction
range or zone ownership. Otherwise travel continues through the last centimeters rather than
immediately reporting a blocked route. Native input, collision resolution, movement circles,
arena fences, targeting and modal locks remain authoritative. Routes can cross hazards;
this is not safe-route planning.

Initial verification (2026-11-11): direct build/install succeeded without warnings/errors. The 42 installed travel
checks cover simulated narrow passages, native circle/polygon clearance, cardinal sweeps, object
approaches, bounded searches, alternate/unreachable goals and unchanged player state. They also
load the installed navigation engine and log-bridge tile asset into two independent test meshes,
verify seam routing and native movement projection, reject disabled meshes, and select zone
interiors beyond overlapping bounds. Pickup checks cover default and overridden activation
distances, rejecting the wider generic proximity allowance. The 16 existing hazard-navigation
checks passed. No game
launch or desktop input was used; real encounter layouts, live follower timing and networked
movement still need in-game verification after the user hands over control.

Verification on 2026-12-05: Debug module build/install passed with no warnings or errors;
66 installed travel checks and 28 hazard-navigation checks passed. Added pickup/zone boundary
regressions with approaches 2-3cm away, and a 104m synthetic route with a short wall detour.
The latter used 380 connection queries, below its 2,000-query regression limit, with every
result segment checked against the wall. Existing native mesh/seam, collision, cursor and
unreachable-goal checks also passed. No game session was launched or driven; the reported
specific short route and live long-route timing remain unverified.


Verification on 2026-12-26 used the Atheneum near (-22.52, -42.47). The triangle importer
needed the grid for two trips. One segment failed a body sweep and one failed a native
floor check. With 364 native polygons and 918 directed portals, all eight sampled detours
passed mesh validation. Two additional floor-edge requests used direct projected goals.
Both former grid trips and their returns announced arrival in a muted live session.
The installed tests use the Atheneum tiles, a simulated direct collision veto and real
floor checks. Live combat and other players' network conditions remain unverified.

Collision checks on 2026-12-26 used installed game physics in an isolated world. A 1m
diameter body failed the 0.98m doorway and cleared the 1.02m doorway in both directions.
Sweeps distinguished near misses from overlaps around all four box corners and rejected
4cm walls at three angles. With a second 1m body moved into a previously clear leg,
40 repeated 0.1m native movement predictions passed through it, reaching a minimum
center separation of 0.256m. The production step check stopped at 1.099m.
This diagnostic holds the obstacle in place after entry and omits the live game loop.

After removing grid recovery, a muted Atheneum return trip exposed an early turn
near (-26.714, -35.377). Validating the turn and preferring wider interior crossings
fixed the reproduced stop. Five subsequent trips arrived, including a deliberately
shortened route that forced one live replan. The longest observed interval between
progress updates was 0.117s. The forced trip's longest planning call took 5.1ms.
These timings describe the sampled routes only.

The final offline prologue audit used isolated copies of test saves. Combat rejected a
destination beyond the movement area. The installed prologue regression routes around
the floor hole between (13.31, -11.71) and (21, -10) in both directions. On the final
module, 17 live trips arrived, including diagonal bridge crossings and room detours.
Two off-bridge goals and a goal inside the hole were rejected without movement.
All 660 sampled position changes passed the follower's segment and endpoint checks.
The longest observed progress gap was 0.107s. These checks use predicted coordinates
and native collision shapes, so they cannot rule out visual clipping of character art.

The later corner-speed audit reproduced a 0.71s stop leaving the bridge diagonally
from (36.697, -2.890) toward (11, -5). A sample within 1mm of the mesh passed the
location check but failed a raycast to the raw coordinate. Intermediate seam samples
now use their projected floor coordinates. The original endpoints and body sweep remain
unchanged. Repeat this crossing from (48, -2.2) in both directions after steering changes.

After the fix, seven ground trips and one approach to Nib & Bin arrived without replans.
All 578 sampled simulation movements passed clearance checks. Across 6,212 sampled
frames after movement began and outside the last metre of the requested coordinate,
the player container never moved less than 1mm per frame. The longest frame was 24.1ms.
This measures the Unity transform in a hidden offline game. It does not measure individual
animation poses, display timing or network latency.
