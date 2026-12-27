# Binding targeting and combat previews

When your aim is beyond a binding's maximum reach, **Enter** offers to move into range.
It reads the relative position and any estimated ground damage on cast. Ordinary attack areas and auras
are omitted. A warning sounds if no clear escape is found after committing movement.
The offer omits target names and reads the current keys for both actions, including rebindings.
A valid cast with no predicted targets explicitly says "No targets after moving".
**Enter again** walks there and leaves the binding aimed. Arrival never queues a cast.
**Press Enter while in range** to begin the normal cast process, including any damage warnings.
**Escape** cancels aiming and any pending or ongoing approach in one press. Changing aim, walking manually, or losing the target cancels the plan.

**Shift+Enter** tries to cast from your current position at any time, even before an offer.
The offer mentions Shift+Enter only if the current cast is valid and has an eligible target
from where you stand. A line or cone can still fire toward a distant cursor. If no approach is available,
use Shift+Enter to attempt the cast in place. Both controls retain native validation
and the separate damage and status confirmations described below.

The search checks direct approaches just inside reach, preferring clear routes and then clear
destinations. It checks proposed positions in a copy of the game world. It skips fixed totem
origins, ignored ranges and minimum-range gaps. Escape guidance checks direct paths from
the proposed casting point using current hazards and movement after normal commitment.
A binding that moves you, changes movement, or removes a threat can change the result.
The destination and warning are checked again before walking.

In co-op, a teammate resolving a binding does not block selecting or aiming your own binding.
Pressing Enter during that brief native execution lock says Cast pending until the current
action finishes. The confirmation waits for the lock to clear and a current damage preview;
any damage warning still requires another Enter. Changing aim or binding, canceling, changing
turn, or leaving gameplay cancels the pending confirmation. Execution never bypasses native locks.

When a completed native cast preview predicts damage to a party member from a hazard or another external
source, or a visible status addition from an opposing source, Enter first readies the cast and
announces the source, effect and damage or status stack count. Enter again
casts. Escape cancels and disarms confirmation; selecting another binding, changing aim or turn,
or changing predicted consequences requires a fresh confirmation. External reactive damage and
hostile status additions are attributed to their source in the preview, ahead of ordinary binding
outcomes. Equal consequences group party members; different sources or amounts stay distinct.
Source names and native effect labels have no appended possessive suffix. Actual effects caused
by the binding itself retain their damage/healing/shield/status results. Hidden status notifications retain the existing filter.
Safe casts within reach need one Enter. While the native preview is updating, Enter reports that it is updating
and does not cast. If the game disables simulation, harmful ground still requires two presses,
with an explicit warning that the damage estimate is unavailable.
Escape uses the native forced deactivation event used by targeting cancellation,
so the game clears targeting and deselects the active binding through its usual handlers.
Both routes clear the armed cast and any pending Enter request as soon as native targeting clears.

Charged bindings append **critical** immediately after their name when selected for aiming,
for example **Bonk, critical**.
Equipment's binding rows and their live item buffers expose the same native
per-binding state. Selecting or inspecting a charged binding does not consume it.

Select a binding with 1–5. Once the game accepts the selection, speech gives its name, a
shape description (naming the Shardglobe when the binding starts there), any extra behavior, a
required status effect, and any secondary shape. The broad team filter is not read: it does not mean friendly fire (Scavenger's Dash collects
allies but only affects enemies), and the cast preview names every affected unit. Single-unit
selection names allies or enemies directly instead.

`Combat/ZoneShapeText.cs` words each native range mode by how the game resolves it
(`TargetSelector.FindTargetPosition` / `FindAndAddTargets`). Own bindings read:

| Native mode | Example | Readout |
|---|---|---|
| Fixed line (always full range; cursor sets direction) | Throw | `Line from you toward cursor, 5 meters long, 1.5 wide` |
| Variable line (ends at the cursor, clamped to range) | Scavenger's Dash | `Line from you to cursor, up to 6 meters, 1.5 wide` |
| Line cast from a totem | Telekinesis | `Line from Shardglobe to cursor, up to 8 meters, 1.3 wide` |
| Charge (stops at first unit or arena edge) | Charger Ram | `Line from you toward cursor, up to 9 meters, 5 wide` / `Stops at first unit` |
| Projectile (first unit along the line) | | `Projectile from you toward cursor, 8 meters, 1 wide` / `Hits first unit` |
| Follow-on line/projectile as the first shape (continues past the cursor) | | `Line from cursor away from you, 7 meters long, 1 wide`; projectiles add `Hits first unit past cursor` |
| Placed circle | Leaping Strike | `Circle around cursor, radius 2 meters` / `Within 6.5 meters of you` |
| Cone | | `Cone from you toward cursor, 90 degrees, 4 meters` |
| Full-circle cone | | `Aura around you, 5 meters` |
| Caster-centered banded circle | Whirlwind | `Banded circle around you, 5 meters` |
| Totem aura | Psychic Pulse | `Aura around Shardglobe, 3 meters` |
| Ring (full circle with an inner gap) | | `Ring around you, 2 to 5 meters out` |
| Unit selection | | `Select enemy, within 5 meters of you`, `Select ally, any distance` |
| Units around the caster / every unit | | `Around you, 5 meters`, `Every enemy` |
| Bouncing projectile (chains to the nearest unit) | Zap | `Bouncing projectile from you toward cursor, 5 meters` / `Up to 2 bounces within 3 meters` |
| Spreading projectile (each step hits every unit in range) | | `Spreading projectile from you toward cursor, 5 meters` / `Spreads 2 times within 3 meters` |

Each time you start aiming, a short hint explains the shape. Help > Combat > Binding preview and shapes explains the same terms. Turn it off under Ctrl+M > Settings > Navigation > Binding shape hints.
`Toward cursor` sets direction, `to cursor` sets the endpoint within range and
`from cursor` starts the path at the cursor, away from you. A minimum range can leave
a gap even on a variable line. For example, `Line to cursor, up to 6 meters from you, 1.5 wide`
followed by `Starts 2 meters from you` covers at most 4 meters. Placement ranges describe
where you can put a circle's center. The exported game data has 63 nonempty
`castFromTotemType` references across two copies of the same Shardglobe definition
(`TjY8goFd`). The mod uses its localized name for the casting origin. Distance damage
bands read `Damage bands at 2 and 4 meters`, then `Stronger up close` or `Stronger farther away`,
following `DamageHelper.GetAppliedScaledDistanceSegments` (measured from the caster in fractions of
the targeting width). Enemy attacks and hazards use caster-neutral wording (`Aura 3 meters`,
`Ring 2 to 5 meters from center`, `Around caster, 5 meters`, `Within 5 meters of caster`,
`Line past target, 7 meters, 1 wide`, `Select unit`), and resolved telegraphs
read their actual drawn length followed by facing. Scanner descriptions use the same dimensions
without the shape word, because their label already names it (`Radius 5 meters`,
`8 meters, 2 wide`). Cursor zones keep their short names, including Banded circle.

Dynamic arc parameters are arena angles/percentages; dimensions are resolved through native world
geometry, rather than reading a percentage as meters. Without the required world context, those
dimensions explicitly read unavailable. Secondary shapes are positioned by the first shape
(`TargetingSystem.FindAndAddTargets`): at the first unit a projectile or selection hits, otherwise at
the first shape's end point. They begin with that position: "At impact" (projectiles), "Around
target" (unit selection), "At line end", "At cursor" (placed circles), "Around you" or "At Shardglobe";
follow-on lines and projectiles that continue in the same direction say "Past impact", "Past
target", "Past line end" or "Past cursor". Other modes say "Another area".
A secondary shape has no origin or placement range of its own, e.g. Infused Fist reads
`Past impact: Projectile 6.2 meters, 1.5 wide` / `Hits first unit`. Mutation replacements use
the active targeting data.

A totem-aura secondary (Telekinesis's circle) is not an effect of the cast: the engine never applies
it, and it only shows where the moved totem's aura will sit. It reads as the totem's aura
(`Shardglobe aura at line end: Circle radius 3 meters`), and units that are only inside it read
`in aura` in the target results instead of `affects`. Units on the line still read their damage or
shield.

K and automatic cursor distance/direction readouts use the current casting point by default,
including the Shardglobe. Ctrl+M > Settings > Navigation > Use casting point for cursor distance switches these
measurements to the character when turned off. Rotation controls and native cast validation still
use the actual casting point. Scanner distances and directions use the cursor by default. Turning off
Navigation > Use cursor for scanner distance switches them to the character.

Arrows move aim in compass directions. Shift+arrows use a separate movement setting.
Binding selection now belongs to the [Equipment HUD](equipment-hud.md): both 1–5 and its tree rows
submit the native binding button, preserving native selection sounds and selection state. Tree
activation silently returns focus to gameplay; augment-child activation bubbles to its binding.
Ctrl+Left/Right rotates aim around the native casting origin by 30 degrees, or 5 degrees
with Ctrl+Shift+Left/Right. P switches primary cursor movement between continuous and stepped.
Shift+P switches secondary cursor movement. Releasing the last arrow reads the resulting position.
Arrow adjustments can move beyond the binding's
range by default. Ctrl+M > Settings > Navigation > Binding range lock (`Navigation.BindingRangeLock`, off by
default) restricts manual cursor adjustments to the active binding's range, including
minimum placement distance where applicable; native unlimited targeting remains unrestricted.
Leaving the binding's area plays OutOfBinding and returning plays InBinding, measured from the
actual casting point (`Combat/BindingEdge.cs`). The next position readout states the change once:
lines, projectiles, cones, charges and units around the caster say "Past reach", "Too close to hit"
(inside a starting gap) or "Within reach"; caster-centered auras say "Outside aura"/"Inside aura"; totem auras say
"Outside Shardglobe aura"/"Inside Shardglobe aura". These describe the cursor, not cast failure: directional
bindings still cast toward the cursor. K repeats an outside state. Placed circles do fail outside
their range, so leaving it plays OutOfBindingRange instead (InBinding on return), measured from you
or the casting totem; the native validity readout says "Out of range" or "Too close". Unit
selection has no edge cue, because the cursor is the aim point.
Scanner placement and walking
preserve the intended point, even outside range; Enter still uses native cast validation.
After the character stops walking while aiming, changed cursor coordinates are announced once.
WASD remains compass-based. Totem bindings retain their native
casting origin. See [movement.md](movement.md) for step sizes, repeat timing and saved settings.

Home and `/` (`ScannerMoveToTarget` / `ScannerJumpToTarget`) attach aim to a scanner-selected
unit, resolving its current native position by stable ID as the character or unit moves. Scanner
browsing alone never changes aim; period and Shift+period retain their existing enemy review.
Regular arrow movement stops at navigation walls and floor edges. Home and `/` place aim directly
on the selected target; scanner placement and unit tracking bypass cursor wall blocking.
Arrows release the unit for ground aiming. A lost/dead/hidden unit leaves aim at its last position
with an announcement; no replacement is selected. Completing/canceling aiming releases tracking.
C returns aim to the character and follows it. Binding changes preserve deliberate aim placement.

In combat, Ctrl+Page Up/Down reaches **Targets** after Quest interactions. N reviews Single targets
and V reviews Groups. Before aiming, Single targets lists enemies and Groups stays empty.
While aiming, Single targets lists visible units the binding can affect at their position, including the
player for suitable bindings. Native selection and play-position validation enforce range, team,
status/source requirements, mutation geometry, bounce/spread, secondary areas and totem auras.
Units no unlocked action can reach are dropped here and from the aim preview: Psychic Pulse
selects everyone in range, but until its ally upgrades are taken only its enemy damage applies.
This is eligibility at each candidate's position, not the current aim's affected list and not a
damage prediction. Units reached only by a moved totem's aura (Telekinesis's circle) are listed
with `In aura` after their name, because the cast does nothing to them there. Page Up/Down
continue browsing. Home or `/` attaches aim to a unit or places it at the selected group's aim point.
See [scanner controls](scanner.md) for group selection.
Aiming reads signed X, Y coordinates in meters by default. In Navigation, set Relative
coordinates to Off for straight-line distance and compass direction. Shorten directions
controls abbreviations. Releasing all cursor arrows requests inspection immediately.
Position uses the native casting origin, including casting totems, by default.

Direction/distance queues as its own announcement first, independently of preview readiness.
Validity changes also announce immediately. While valid aim awaits an enabled native simulation,
the remaining inspection waits for the matching completed preview, then reads grouped binding
results, changed hazards and hovered-object details in that order. A hovered object given a result
in that same readout has no second name/current-health block. Results normally read changes only, so
moving the cursor onto a unit that was already affected, with the same result, reads its name and
current health. Naming a unit only as `out` does not skip its hover readout. Within changed binding results,
targets out precede targets in, followed by changed
outcomes for retained targets. Telegraphs, ground hazards and aura zones never join target membership;
zone disappearance produces no named in/out announcement. Home and / repeat position and results
even on an unchanged destination, while unchanged room/clear-ground text stays silent, and establish
the next polling baseline. K repeats
position/direction and the hovered object's name, marker and current HP/shield. Space repeats binding
results with damage and status amounts; Shift+Space adds resulting HP/shield. Z reads the nearest reachable clear ground from the aim point
and the hazards covering it; Shift+Z the nearest step to one fewer hazard and the detailed breakdown.
Ordinary movement and polling announce changes only. Shift+K is unbound.
Binding selection describes geometry and starts a fresh result summary even without cursor
movement. A new cursor revision or binding discards the previous pending inspection. Invalid aim
and disabled prediction do not wait for a preview; disabled prediction reads unavailable results.
Completed outcomes follow without repeating position. Automatic incoming forecasts also yield to
the pending cursor inspection. Stationary inspection checks every 150 ms; stationary hazard estimation
retains its 250 ms limit. Menus and app focus loss suspend automatic feedback.

Completed previews announce retaliation first. The selected unit, initial bounce or spread
target, or skill shot hit comes next, followed by other direct enemies, indirect recipients such as linked enemies,
then yourself and allies. Immune bystanders come last. Within each group, targets are
ordered by distance from impact, with entity ID breaking ties. Identical outcomes in
the same group share one line. For example:

    You and Hamada: 4 retaliation damage from Razorshade Counter Stance
    Inkling 1: 12 damage and lethal
    Inkling 2: invulnerable

In/out transitions retain their ordering: departures, arrivals, then changed retained outcomes.
Retaliation consequences have separate identities and do not count as binding-target arrivals or departures.
Single enemies use the same in/out messages. Losing the last eligible target announces its departure
before the binding's native Requires target message. Returning to valid aim announces arrivals without
a redundant Valid target line. Immune coverage is informational: native selection runs in a copied
world with immunity removed for inspection only; cast eligibility and simulation stay unchanged.
Units invulnerable by definition, such as Unstable Inkbombs, are never targets and are omitted.

Names and outcomes use the Events log's localized list rules: “and” for two entries, commas and a final “and” for longer lists.
A colon separates subjects from outcomes:

    Inkling 1 and Inkling 2: 40 damage and lethal
    Inkling 3: 24 damage and +1 Marked
    Inkling 4 and Inkling 5: +2 Burn
    Alex: heal 12 and shield 8

Subsequent completed previews announce changes only:

    Inkling 2 in: +2 Burn and -1 Frostbite
    Inkling 3 and Inkling 4 in: 40 damage and lethal
    Inkling 5 out
    Inkling 2: 24 damage

Existing targets receive their complete new short outcome. There is no separate announcement for
effects absent from that replacement preview. Guaranteed status changes include signed stack amounts:
`+1 Threaded`, `+2 Burn`, `-1 Frostbite`. Both short and detailed previews give the net
guaranteed change per target and effect. Spending and replacing a Frostbite stack
leaves its damage in the preview without a stack announcement. An unchanged Thread Count
or Sentinel Drone alone adds no indirect recipient. Chance-based changes stay separate.
Enemy previews keep named effects such as Phase Shift and omit their stat adjustments.
Friendly stat adjustments, Will and Movement effects, cooldown changes and critical charges
also appear on the affected unit. For example, Stimulate can read **+10 Omni Damage this
turn**. A visible status covers its own stat adjustments. Mission Leader can read
**shield 2, +1 Sentinel Drone, +1 Resistant, and +20 Omni Damage this turn**.
Separate bonuses to the same stat remain audible. Each stat has its own place in
the target's list, including its duration when known. Basic bindings with no cooldown
do not announce readiness. Charge changes group matching bindings, as in **Zap and
Bonk gain critical charge**. Only explicit charge effects appear. Automatic rolls after
casting or coming off cooldown, casting costs and ordinary charge consumption stay silent.

Displacement and object positions use the configured position readout. Pickups, totems
and summons use native names. Summons omit positions and count repeated units of the
same type without reserving scanner numbers. A swap is one result. The preview uses resolved positions
and does not estimate a landing point for an action that supplied none. Eligible chance
effects can also include stat adjustments, Will, Movement, cooldowns, critical charges
and pickup creation. A possible pickup has no promised spawn position.

Target membership uses “in” and “out”. An empty group reads its departing names once; Space explicitly
reads “No targets”. A new binding resets the summary.

Damage sums non-dodged damage events per target; zero damage stays explicit. Status-only recipients use
native status names. Status additions/removals come from native simulation records, including indirect
recipients outside the selected area. Hidden/internal effects use the existing status visibility
filter. Guaranteed changes include signed amounts for single stacks too.
Chance-based status effects instead read their native trigger percentage, for example
`30% Marked chance`, whether the preview's random roll succeeds or fails. Removal chances
read `30% Marked removal chance`. Percentages describe each eligible trigger, rather than
claiming that a simulated roll guarantees the effect. Native proc eligibility, limits,
conditional action branches and status visibility still apply. Incoming and retaliation
status predictions use the same chance wording. Actual Events and current status inspection
continue to report what really happened and the stacks actually present.
Lethal retains damage and omits statuses from automatic summaries. Despawns remain distinct.
Dodge requires a simulated WasDodged event; immunity uses the native invulnerability flag, never
an inference from zero damage. Native primary/secondary selection, bounce, spread, mutations,
projectiles, totems and aura membership remain authoritative.

Invulnerable enemies read `invulnerable` in hover, buffers and binding previews, including
detailed inspection. Their HP, shields, statuses and attack details are omitted while they
remain invulnerable. This also applies to bosses; normal inspection resumes when the native
invulnerability flag clears.

Healing reports the native effective amount after HP caps. Shield grants remain separate from final
shield totals. Equal amounts group and unequal amounts remain distinct. A zero-gain healing attempt
at full HP reports Full HP. Mixed damage, healing, shielding and statuses retain separate results.
Disabled native simulation reports Preview unavailable for selected recipients.

Automatic aim outcomes include damage and signed status changes without predicted remaining HP/shield.
Space repeats the complete short preview. Shift+Space adds surviving targets' remaining HP/shield
and groups identical complete results. For example:

    Inkling 1 and Inkling 2: 24 damage, 16 HP remaining, +1 Threaded, +2 Burn, and -1 Frostbite
    Inkling 3 and Inkling 4: 40 damage and lethal

Different remaining HP splits the Shift+Space groups but leaves short-preview damage grouping intact.
Other players' remaining HP uses whole percentages, for example `55% HP left`, including
retaliation details and hover inspection. Your own HP and enemy HP retain numeric readouts.
Percentages round to the nearest whole number; a living injured player stays between 1% and
99%, with 0% for no HP and 100% for full HP. Current and predicted percentages use their
corresponding maximum HP, and unknown maximum HP does not produce a percentage.
Lethal results omit zero remaining HP. Automatic aiming hover skips only objects given a result in the
same spoken readout. Any other newly hovered object, affected or not, reads its identity and current
health once; later health changes are read when the results do not name it.
K retains current hovered-object HP/shield. Automatic aiming hover omits
enemy intent. K repeats the object and never expands attack information; full enemy details remain
in review buffers. A pending Space or Shift+Space outcome request survives only
for the same aim. Scanner browsing retains its independent readout when cursor following is off;
when following is on, it supplies the coordinated cursor readout and list index instead.

Home and / share automatic change tracking without “Aim following” announcements; arrows release
tracking without “Ground aim”. Object transition sounds play during movement while speech waits for
release. See [movement](movement.md) for sounds and controls.

| Key | Action ID | While targeting |
| --- | --- | --- |
| K | `CursorReadPosition` | Read aim position/direction and hovered object name, marker and current HP/shield |
| Space | `BindingReadPreview` | Repeat the complete short binding preview |
| Shift+Space | `BindingReadDetailedPreview` | Repeat detailed results with predicted remaining HP/shield |
| Z | `CursorReadZones` | Nearest reachable clear ground from the aim point, then hazards covering it |
| Shift+Z | `CursorReadZonesDetailed` | Nearest reachable point with one fewer hazard, then the detailed zone breakdown |
| Ctrl+Space | `WorldEndTurn` | End the player turn |
| Enter | `WorldConfirm` | Cast within reach or review and confirm movement beyond reach |
| Shift+Enter | `CastFromHere` | Attempt the cast from the current position |
| Escape | `WorldCancel` | Cancel targeting and any assisted movement |

Outside targeting, Space reads full details of the temporary zones covering the character;
see [Movement](movement.md). Directional zone bearings omit the word Facing and use clockwise
degrees from north, such as east 90 degrees or northeast 45 degrees.

## Native data and freshness

`src/Combat/BindingPreview.cs` copies the completed ability simulation from
`CombatPreviewSystem.UpdateTargetingSimulation`. Damage totals come from its
`WorldStateChangeDamageUnit` records; remaining HP and shields come from its simulated world.
Lethal requires a new transition to near-death, dead or zero HP; an unchanged immune enemy already
at its near-death threshold is not a predicted kill. Despawns remain distinct.
These are predictions for the selected binding, separate from the end-of-turn simulation.

Snapshots match the exact fixed-point aim, binding handle/data, targeting info, casting origin,
dynamic targeting index, player, and stage. Native preview invalidation clears the copy.
Aim changes request native simulation even when target membership stays the same. This refresh
does not restart the game's simulation debounce timer on every held-arrow frame.
The reader keeps inspecting for a simulation matching the settled aim. Pending outcomes remain
silent; current position, object identity and health remain available. Fresh results queue without
interrupting speech or replaying unchanged coordinates.

Shape descriptions account for Inkbound's range modes: radial and totem circles, cones, fixed and
variable lines, skillshots, unit selection, self/team/direct effects, scaled radial areas, bounce,
spread, dynamic rings/cones/lines/radial areas, target-limited lines, and secondary lines/skillshots.
Dimensions follow the game's per-mode interpretation: ordinary radial width is a diameter, cone
width is an angle, line width is thickness, and scaled/enemy radial width is a radius.

## Verification

Unavailable bindings announce their name and the current reason when selected or confirmed.
Cooldowns report remaining turns (not the binding's base cooldown). Will shortages report the
adjusted cost and current Will. Both values come from the native ability/resource databases;
cooldown takes precedence when both cooldown and Will block a cast. Native cost adjustments and
god mode are respected.

Other explanations cover ended/enemy turns, death, action locks, cinematics, blocking screens,
missing or unusable casting totems, minimum/maximum radial range, required targets/status effects,
and target locations outside walkable ground. Preview and confirmation share the same explanations.
An unclassified native rejection retains the generic invalid-target message.

`VerifyBindingAvailability.cs` checks cooldown and adjusted Will failures in copied worlds,
including exact costs, discounts, increases, and native god mode bypass. It also checks radial
range failures using temporary targeting fields restored before returning.

Build/install with `deploy.ps1`. In a debug session loaded into gameplay, run:

```powershell
.\script\debug-game.ps1 -Command probe -ProbeSource .\script\probes\VerifyBindingPreview.cs
.\script\debug-game.ps1 -Command probe -ProbeSource .\script\probes\VerifyBindingAvailability.cs
```

The probe checks native catalog shape localization and copied-world damage, shields, lethality,
despawns, exact aim matching, cursor distance for fixed shapes, and refresh requests when target membership is unchanged. It restores
temporary targeting fields and does not cast a binding or change saved combat state.

`VerifyCursorFeedback.cs` separately checks tiny movements, held-arrow silence, immediate release feedback, repeated
rounded positions, returning to a previous point, and scanner placement revisions.

Verification includes 729 native ability definitions and live combat bridge checks of line selection,
tiny cursor movements, K, scanner browsing, and Home placement. Mutations, bounce, spread, secondary
effects, and physical desktop keyboard behavior still need encounter testing.
Scanner direct review keys are documented in [scanner.md](scanner.md); B/Shift+B includes separate
enemy area-intent entries, with current native shape dimensions.

Enemy intent and attack details remain available in the scanner and review buffers.
Counter Stance's enemy-buffer description evaluates its damage against the inspecting player,
correcting the native placeholder's default of using the attached enemy as the recipient.
Other status damage placeholders and explicit native recipient contexts retain their meaning.

### Live cursor verification, 2026-11-07

A hidden, muted offline Weaver encounter verified Thread statuses, Constrict grouping and damage,
Stitch lethality, in/out transitions, stationary silence, repeated Home silence, K, and hazard
changes. Object cues reported playing with master volume zero. The encounter cleared on turn 6
at 29/50 HP. Follow-up fixes remove empty-fragment localization warnings, combat-cleanup targets
and duplicate K outcomes. Copied-world native checks in script/probes/VerifyHealingPreview.cs
verify effective healing, shield grants, Full HP and cleanup filtering without changing live stats.
Real ally targeting, boss immunity, dodge encounters and all mutations still need encounter coverage.

## Preview implementation

`BindingSimulation` owns copied native simulation outcomes, cast consequences and their
`BindingAim` identity. `BindingPreview` rejects results whose identity no longer matches the
current binding, turn, caster or coordinates. `BindingReadState` keeps pending cursor/scanner
requests and detailed-read flags separate from simulation capture. The coordinator retains the
existing settled-cursor and native-readiness gates, including held-arrow release and explicit rereads.
