# Frame hitch investigation

## Findings (2026-11-22)

Standing still in the Atheneum reproduced periodic hitches. The primary measured
cost is `QuestMarkers.Collect`, called inside every `WorldModel.Collect`. Sonar,
nearby-interaction checks and review-buffer cursor inspection each independently
rebuild the world scanner, so their periodic work can coincide in one frame.

A 20-second inclusive timing capture recorded 422 world collections (about 21 per
second). Each averaged 18.14 ms, of which quest-marker collection averaged 16.03 ms
(88%). That is approximately 338 ms per second spent on mod-triggered quest-marker
queries alone. Individual world collections reached 31.76 ms. Sonar collected 170
times and interaction resolution 126 times; the other 126 collections correspond
to the periodic review-buffer cursor inspection path.

`QuestMarkers.Collect` walks all world entities and asks the native quest helpers
about turn-in, acceptance and interaction objectives for eligible interactables.
Those helpers evaluate quest data and requirements. These are repeated eligibility
calculations, even while the character and quest state are unchanged. Contrary to
the initial suspicion, rich descriptions and renderer visibility were smaller
parts of the measured scanner cost.

The secondary measured cost is `EquipmentHud.Refresh`: 812 calls in 20 seconds,
averaging 3.98 ms each. `AbilityHandScreen.UpdateInternalWithVisual` calls native
`UpdateAbilities` every frame. The mod's `ScreenUpdates` postfix treats every call
as a content change and schedules a complete equipment refresh, including binding
descriptions, item descriptions and focus capture, even when nothing changed.

## Controlled comparison

The installed mod matched the local Debug DLL by SHA-256. Tests ran through Steam
in a hidden, muted development session, without desktop keyboard/mouse input.
The game reported `windowVisibility: hidden`, `windowFocused: true` and
`runInBackground: true`; gameplay adapters were active. The scene contained 103
world entities. No combat, movement or ability casts were needed to reproduce it.

| Measurement | Normal Atheneum | Quest-marker queries temporarily bypassed |
| --- | ---: | ---: |
| Capture duration | 20 s | 20 s |
| Frames | 787 | 1,189 |
| Mean frame interval | 25.41 ms | 16.82 ms |
| 95th-percentile frame interval | 63.97 ms | 18.81 ms |
| 99th-percentile frame interval | 70.94 ms | 24.57 ms |
| Maximum frame interval | 82.48 ms | 34.84 ms |
| Mean mod callback work per frame | 14.68 ms | 5.55 ms |
| 95th-percentile mod callback work | 55.40 ms | 8.80 ms |
| Sonar callback, 95th percentile | 19.16 ms | 2.19 ms |
| Navigation callback, 95th percentile | 18.65 ms | 2.07 ms |
| Review buffers, 95th percentile | 18.37 ms | 1.83 ms |
| Gen-0 collections during capture | 13 | 15 |

The bypass supplied an empty quest-marker dictionary only for this stationary
diagnostic comparison. It was removed afterward; it is not a proposed fix because
it omits quest accessibility. The residual HUD cost and remaining frame outliers
still need attention. GC did not disappear with the large hitch reduction, so
these results do not establish GC as the primary cause.

A repeat capture after restoring quest-marker collection reproduced the slowdown:
828 frames in 20 seconds, 24.16 ms mean interval, 61.98 ms p95 and 80.43 ms maximum.
This repeat also verified that the revised probe correctly marks allocation
measurements unavailable on this Mono runtime.

The main-menu reference capture covered 836 frames, averaging 16.67 ms per frame,
with a 17.50 ms maximum. Wall-tone work stayed below 1 ms in both Atheneum captures.
This does not assess wall tones or hazard guidance in a combat encounter.

## Implemented fixes (2026-11-22)

Quest markers now copy the native visibility event's kind, destination and localization keys
as the event is produced. A synchronous scope on the native producer preserves the original
source label for redirects and summon points; a finalizer retires that scope even if native
code throws. No pooled event, Components or native world reference is retained. Initial events
are accepted during world transitions, obsolete markers clear with world/player changes, and
collection prunes despawned IDs. Scanner selection resets do not discard received marker events.

The equipment HUD now follows native `UpdatePile`, which runs after `UpdateAbilities` detects
a real content change. Existing inventory, lock, swap, world and locale notifications remain.
Value-only updates preserve all widgets and avoid focus capture; slot/detail structure changes
use scoped focus restoration. Native eligibility and transaction locks remain authoritative.

| Measurement | Original | Fixed, clean 20-second capture |
| --- | ---: | ---: |
| Frames | 787 | 1,195 |
| Mean frame interval | 25.41 ms | 16.73 ms |
| 95th-percentile frame interval | 63.97 ms | 18.30 ms |
| 99th-percentile frame interval | 70.94 ms | 20.79 ms |
| Maximum frame interval | 82.48 ms | 45.63 ms |
| Mean mod callback work | 14.68 ms | 1.48 ms |
| 95th-percentile mod callback work | 55.40 ms | 4.53 ms |
| Maximum mod callback work | 72.49 ms | 8.58 ms |
| Gen-0 collections | 13 | 8 |

An additional inclusive capture measured world collection at 1.99 ms average and quest-marker
collection at 0.003 ms. It recorded **zero equipment refreshes in 20 idle seconds**. The first
frame capture overlapped installation of the second timing probe and included a 122 ms interval,
with 113 ms spent in the diagnostic dispatcher; the table uses the subsequent capture with no
probe installation during measurement. The remaining 45.63 ms outlier was not reproduced as
expensive mod callback work. These measurements do not establish that every native/render/GC
stall is eliminated, or measure movement, combat or foreground perceived smoothness.

Both probes compiled and executed against the installed build. The initial Atheneum marker
projection matched a fresh native refresh across 79 interactables (two active markers), before
and after an actual main-menu/world round trip. Fifteen event checks covered pooled lifetime,
clears, synthetic redirect destinations, despawns, foreign-player isolation and world-context
invalidation. A native hand invalidation repaired deliberately stale text with one refresh over
1,242 frames, zero focus captures and all 19 widgets retained. The isolated equipment fixture
also passed native activation, consumables, swaps/drop, moved-item focus, stable expansion,
stale-callback rejection and lifecycle checks, with commands/sounds intercepted. Its obsolete
timer and pre-trinket category assumptions were updated before running it.

Full quest acceptance/turn-in, actual summon/redirect transitions, locale switching and combat
content transitions were not exercised in this session. Event-pipeline checks for those marker
destinations used synthetic, unqueued events and restored the original projection afterward.

## Original implementation recommendations

1. Observe native `EventUpdateQuestAndDialogueVisibility` delivery instead of
   calling the three quest helpers in every scanner collection. It already supplies
   the target entity, quest readiness and dialogue/prompt flags, including native
   redirects and summoner handling. Retain copied marker facts keyed by stable
   entity IDs, discard obsolete entities and clear them on world/player changes.
   Do not retain pooled events or callback components. Verify initial population,
   objective changes, dialogue, redirects, summons and scene transitions.
2. Gate equipment content updates on actual inventory/binding/stat changes.
   Keep live availability predicates and update only changed rows. Avoid full
   description rendering and focus capture on unchanged native frame refreshes.
3. Reassess remaining full scanner work after those changes. Sonar needs identities,
   categories and positions; nearby interaction needs the resolved target; neither
   needs every object's full review description. Preserve fresh eligibility checks
   on activation rather than introducing a time-only cache of actionable state.

The initial investigation changed no production behavior; the follow-up above implements
the first two recommendations. Leaner scanner collection remains potential future work.

## Repeatable diagnostics

With the development server enabled and a Steam-launched game running:

```powershell
.\scripts\dev-game.ps1 -Command eval -Source scripts/probes/ProfileFrameWork.cs
# Leave the target scene active; the capture stops automatically after 20 seconds.
.\scripts\dev-game.ps1 -Command eval -Source scripts/probes/ProfileFrameWork.cs

.\scripts\dev-game.ps1 -Command eval -Source scripts/probes/ProfileWorldCollection.cs
# Leave the target scene active for up to 20 seconds.
.\scripts\dev-game.ps1 -Command eval -Source scripts/probes/ProfileWorldCollection.cs
```

`ProfileFrameWork` reports callback distributions, frame intervals, GC counts and
the slowest mod frames. A frame interval measures the time since the previous
Update; its current callback timings affect the *next* interval. The callbacks
cover `Ticker.Run` work, not all Harmony callbacks elsewhere in native game code,
rendering or GPU time. Maximum values can include scheduling and GC pauses.

Restart a frame capture by finding `FrameWorkMetrics` in the loaded assemblies
and invoking its public `Start` method through an eval query. Invoke `Remove` to
unpatch it. `ProfileWorldCollection` reports inclusive timings; parent and child
totals overlap. Its second invocation removes its instrumentation. Both probes
are opt-in and stop recording after 20 seconds; all runtime patches disappear
when the game exits. They do not change focus, send input or emit speech.

Mono exposes `GC.GetAllocatedBytesForCurrentThread` but returned zero even across
a deliberate 32 KiB allocation. The frame probe validates the counter before use
and reports allocation measurements as unavailable when it is a stub. Zero values
from the initial capture are not evidence of zero allocations. GC counts are
process-wide and do not attribute collections to the mod.

Hidden-window testing keeps `StartupAnnouncement` waiting for a visible window,
costing approximately 0.5 ms per frame enumerating windows. This is a diagnostic
session artifact; a normal visible session announces once and stops that work.
These tests do not measure perceived stutter in a visible foreground session or
audible cue quality.
