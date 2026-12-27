# Frame hitch investigation

## Hazard exit pointer cadence (2026-12-22)

Recorded 3,276 frames in a hidden muted Steam session in Proving Grounds, inside
an Inkling Slasher attack. Nearest mode, 200 ms period. Between two stationary
captures, held A for 155 ms and returned with Alt+R twelve times. Verified the
original position (49.09009, 21.79492) afterward. No casts or turn changes.

The installed scheduler submitted 274 pointers. The 271 within-run intervals
ranged from 181.70 to 205.75 ms. Seven intervals spanned 11 frames and the rest
12. The largest hazard tick was 1.790 ms, closest-clear search 0.309 ms, pointer
routine 0.044 ms and managed mixer start 0.008 ms. These are inclusive timings.
GC coincided with some longer frames. No large submission stall was observed.

Replaying the original 50 ms sample gate and 200 ms pointer deadline on the
recorded Unity clock produced 96 of 246 gaps over 225 ms. The longest movement
gap was 251.80 ms, with no collection and a longest frame of 19.967 ms. Testing
the same deadline every frame instead gave zero gaps over 225 ms. A scan can
land just before a pulse is due and defer it another three or four frames.
This isolates a source of irregular cadence. The replay assumes continuous
eligibility for an ordinary pointer, starts on the first captured frame and
does not run the old binary. Neither trace measures audible WASAPI output.

Run `python script/analyze-hazard-pointer.py` on the [frame data](data/hazard-pointer-2026-12-22.csv).
For fresh captures install `script/probes/ProfileHazardPointer.cs` once through
`script/invoke-http.ps1 -Source` in a muted session. Invoke the loaded
`HazardTrace` type's static Start, Report and finally Remove via eval reflection.
Report returns CSV for up to 60 seconds. Prefix rows with a trial name before
combining. All times are microseconds. us and play_us share the stopwatch origin,
unity_us and due_us share Unity time, gc is cumulative and zero play_us means no
pointer submission. The other columns are per-frame callback durations.

## VSync report: source audit and overhead reduction (2026-12-04)

The reported slight lag with VSync enabled could not be reproduced by the requester. This
pass reviewed current source and earlier captures; it did not measure current gameplay or
VSync frame pacing. No live dev server was available and no game was launched. There is no
mod reference to `vSyncCount` or `targetFrameRate`. That rules out a direct setting override,
not a contribution to CPU work, allocation pressure or missed frame deadlines.

A subsequent review-buffer change on the same date removed its periodic context reads and forced
context checks on review keys. Selection now follows scanner/cursor actions and UI focus events;
see [Review buffers](buffers.md). The buffer timing findings below describe the earlier code.

### Audit findings

- `Core/Ticker` dispatches gameplay work in Update and deferred UI work in LateUpdate.
  `Scanner.Tick` checks context/category state; full world collection happens on scanner
  gestures and through other consumers, including sonar and review buffers.
- Sonar collections are limited to 0.1-second intervals. Wall clearance, character hazard
  coverage and hazard guidance use the native simulation interval. Review-buffer context
  reads use 0.15 seconds, and team-wide threat warnings use 0.25 seconds. These limits prevent
  those collections scaling with render FPS, but several can still run in the same frame.
  Character coverage and the active hazard bed copy world data; dense encounters remain a
  profiling target. The bed's damage sampling is limited to 0.1-second intervals.
- Binding inspection reacts to cursor revisions and uses a 0.15-second fallback refresh;
  native simulation results have their own readiness checks. Incoming forecasts are requested
  on a new player turn or explicit read, rather than simulated on every ticker call. The mod
  preserves the native simulation throttle. Preview construction still runs on the game thread.
- Screen adapters receive coalesced native refresh/lifecycle notifications. Ordinary root
  content is not rebuilt every frame. Equipment's ticker only expires pending focus movement;
  content refresh follows the native hand's changed-data gate. UI completion callbacks must
  retain their next-frame ordering, modal holds and generation checks.
- Input repeats do no work without held keys. Active travel searches have node and elapsed-time
  budgets; a single native query is not preempted by that budget. Tutorial combat observations
  are limited to 0.1 seconds and explanation checks are conditional on unacknowledged topics.
- Prism availability detection reaches the ticker through an atomic dirty flag. Speech output
  itself calls Prism synchronously, so backend latency cannot be excluded by source inspection.
- Loadstar now queues mixer commands directly. Independent voices reuse catalog buffers,
  removing the previous worker waits and per-voice decoding from this path. The historical
  timings below predate the migration.
- The file/HTTP diagnostic bridge is opt-in. Its frame methods return immediately when disabled;
  an enabled bridge polls the mailbox at 0.1 seconds and executes requested queries on Unity's
  thread. Query compilation/setup/reporting must stay outside gameplay timing windows.

### Implemented reductions

- Combined positional pan, pitch and volume into one audio-worker operation, preserving the
  native setters and calculation order. Playback-state queries and voice lifetime are unchanged.
- Skipped audio due-list allocation when the queue is empty or all entries are still waiting.
  Due cues retain insertion order and are removed before playback, preserving callback safety.
- Skipped lifecycle snapshots when no updates, roots or controls are pending.
- Skipped completion-list snapshots on frames without UI completions. Pending focus speech
  still runs, including when there are no completions.
- Skipped Events-log aggregation when there are no immediate facts. Currency gains retain their
  independent release deadline and are still flushed once released.

These are reductions in demonstrable work, not measured FPS gains or a fix for the VSync report.
The earlier captures below already show both mod overhead and native save/GC contributors;
they used VSync disabled and cannot establish the cause of this report. A meaningful follow-up
requires matched affected-machine captures with VSync on/off, mod callback timing, frame intervals
and GC counts, keeping probe setup outside the recording. Rendering/presentation waits require
engine or system profiling; mod callback timings alone cannot explain them.

### Verification

- Initial module-only deployment stopped because the installed host hash differed. With the
  game already closed, full build/install succeeded with zero warnings/errors.
- Muted standalone native-audio checks passed, including combined mixer round trips, positional
  updates, listener loss and ordered due/future queues.
- Passed 273 installed UI refresh/focus checks, 131 native refresh/lifecycle target and
  installation checks, and 199 Events/turn checks. The Events fixture initially failed because
  it loaded only `ui.json`; it now loads the complete English locale like production.
- No live activation, audible pacing, current frame-time/GC benchmark or VSync comparison was
  performed. No screen-reader output, desktop input, saved preferences or frame settings changed.

## Mod-only isolation and scoped buffer reads (2026-11-23)

This change addresses mod buffer overhead. The larger native-game hitches are outside its scope.

Compared automatic buffer updates, sonar and hazard guidance separately, restoring normal
behavior between trials. All native input, movement, simulation, eligibility and saving stayed
active. Used the same two-round W/S/A/D route (1.4-second holds), native Alt+R returns and
warm-up in hidden, muted Steam sessions. No desktop input, casts or end-turn commands.

`ProfileModMovement.cs` attributes world collections, object-build calls, contextual formatting,
world copies, world construction and navigation/hazard reads to the active mod ticker callback.
Counters/storage are allocated before recording, and off-thread/native-only work is excluded
from this attribution. Its temporary bypasses skip just `review-buffers`, `sonar` or
`hazard-audio`; they change no preferences and expire after 120 seconds. The earlier broad
native investigation is separate from this experiment.

### Single-feature results

| Phase | GC collections | Frame p99 | Maximum |
| --- | ---: | ---: | ---: |
| Normal 1 | 7 | 21.485 ms | 23.915 ms |
| Automatic buffers bypassed | 7 | 21.104 ms | 31.939 ms |
| Normal 2 | 7 | 21.437 ms | 26.709 ms |
| Sonar bypassed | 7 | 21.392 ms | 26.538 ms |
| Normal 3 | 7 | 21.109 ms | 24.935 ms |
| Hazard guidance bypassed | 7 | 21.328 ms | 27.679 ms |
| Normal 4 | 7 | 20.823 ms | 24.737 ms |

Each work window lasted approximately 20 seconds. These individual bypasses did not show a
repeatable improvement in frame-time tails or GC frequency. That is not proof that the
features never contribute, or that a larger mod-side hitch has been identified. The initial
frame windows included the short work-report tail after each route; the same-build validation
below stops both recorders in one query, before serialization, to remove that margin.

There was nevertheless repeatable duplicate mod work. Normal automatic buffer updates
performed 236–239 full world collections per route, including bursts of **four in one frame**.
The context check resolved the navigation subject, then source discovery and line retrieval
resolved it again. These calls repeated contextual description formatting too. Sonar performed
roughly 194 collections per route; its contextual formatting consumed about half its measured
collection time. Hazard guidance consumed a similar total callback budget but did not perform
scanner collections. Only the demonstrated buffer duplication was changed in this iteration.

### Implemented change and same-build verification

Added a synchronous `GameBufferSources.BeginRead` scope. Navigation-subject discovery shares
copied scanner facts within that operation, including an absent subject; nested scopes share
their owner. Scope disposal clears the reference. Position, revision, frame and world/player
context changes invalidate it. No pooled Components or native world are retained, and no
snapshot survives into the next operation. Automatic context updates, focus-based selection
and explicit review gestures use the scope; speech remains outside it.

Three ordinary installed-build repeats reduced scan bursts from four to two and collected
206–208 times per route. Total buffer callback work was 251–264 ms, versus 287–305 ms before
the change. All three still recorded seven GC collections; frame p99 was 20.570–21.501 ms.
These are work reductions, not evidence that the larger hitches are fixed.

The final off/on/off comparison used one build and process. `BypassScopedBufferRead.cs`
temporarily makes `BeginRead` return its empty/default scope, restoring independent discovery;
it does not omit buffer functionality. It was removed afterward and fresh scoped reads were
reverified. Both recorders stopped together before report allocation:

| Scoped sharing | Buffer scans | Max scans in one buffer-update frame | Total buffer work | Mean automatic selection | GC | Frame p99 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Disabled, first | 240 | 4 | 293.908 ms | 3.259 ms | 6 | 20.775 ms |
| Enabled | 209 | 2 | 257.212 ms | 1.250 ms | 6 | 21.430 ms |
| Disabled, repeat | 234 | 4 | 285.244 ms | 3.315 ms | 7 | 21.758 ms |

Windows lasted 19.9–20.2 seconds. The repeated change in collection counts and operation
cost confirms the scoped-read saving; GC and frame-time results do not establish a fix for
the larger movement spikes. Counts of builds/formats are API calls, not measured allocated
bytes; the Mono allocation-byte counter is still unavailable. Parent/child timings overlap.

### Verification

- Direct build/install succeeded with zero warnings/errors; local/installed DLL hashes matched.
- Passed 117 buffer, 83 installed item-buffer, 207 installed UI refresh/focus and 123 live review
  checks. Added 13 live scoped-read checks covering shared reads, fresh next operations, nested
  ownership, exception cleanup, changed inspection position and cached absence. They issue no
  world commands/speech and restore their temporary inspection-position field before returning.
- Repeated the 13 scoped checks after removing the comparison bypass. Actual Alt+3, Alt+Down,
  Alt+Home and buffer cycling preserved gameplay focus. Final logs had only the duplicated
  FMOD listener warning. Native player turn remained 0, HP 50, shield 0, at the movement anchor.
- Removed trial patches, closed the game and disabled development/hidden/mute startup markers.
  No controls, preferences, versions or changelog entries changed; unrelated TODO edits remain.

See the [mod-only comparison evidence](performance-captures/2026-11-23-mod-only.json).
For repeats, load the mod and interval probes, warm the route, call their `Start` methods,
then stop `MovementIntervals.Snapshot()` before `ModMovementMetrics.Snapshot()` in one eval
query. `ModMovementMetrics.Start` accepts `normal`, `buffers`, `sonar` or `hazards`;
`Remove` unpatches the trial. Do not compare installation/serialization stalls as gameplay.

## Movement hitch investigation (2026-11-23)

Repeated walking in the saved Garden's Edge combat across two hidden, muted Steam
sessions. Compared unpatched interval recording, timed mod/native callbacks, selected
feedback bypass/restoration, first walking after loading, repeated walking and standing
still. Held W/S/A/D for 0.6 or 1.4 seconds and returned through native Alt+R after
each group. No desktop input, casts or end-turn commands were sent. Both sessions
finished at the movement anchor with 50 HP, zero shield and targeting canceled;
the final native turn was still player turn 0. Native state confirmed online mode.

### Findings

**Native save-file replacement is a confirmed contributor, independent of movement.**
The native `OfflineModeSystem` also maintains the player-save backup during online
play. Its coroutine serializes asynchronously, writes chunks, then performs file
finalization on the game thread. In a detailed walking capture, two
`OfflineModeSystem.State.MoveSaveFile` calls averaged 7.058 ms, reaching 7.239 ms.
One fell inside a 28.207 ms interval. Source inspection shows this path uses
`System.IO.File.Replace` or `File.Move`; the current player save is ordinarily replaced
with a backup of its predecessor. Do not disable this saving or bypass completion.

Character-save checking itself was much smaller: `SaveCharacterSheet` averaged
0.251 ms and hash initialization 0.246 ms in that capture. These are inclusive method
averages across the timing window, including its setup/report margins; timestamp
correlation is used for individual frame attribution.

**GC overlaps several larger CPU-heavy hitches.** A lightweight capture measured a
44.452 ms frame with one collection and 113.8 million main-thread cycles, versus a
21.4 million-cycle capture median. Another run recorded 32.052 ms with a collection
and 88.7 million cycles versus a 20.0 million-cycle median. A timed 28.277 ms interval
included 10.932 ms in native entity updates with a collection during that call.
Collection counters are process-wide: these observations locate pauses but do not
identify which earlier allocations caused them. The Mono byte-allocation counter
remains unavailable. No GC settings were changed.

**Not every long interval is explained.** An unpatched recording reproduced 48.904 ms
after releasing movement, with no collection. A nearby non-GC frame in another capture
reached 35.581 ms and 99.2 million thread cycles. These are not all first-use artifacts,
and the measured 6–7 ms save operation cannot by itself explain every 44–49 ms outlier.
Native frame pacing, other engine work and scheduling remain partly unattributed.
Windows Performance Recorder refused CPU tracing with `0xc5585011` (failed to enable
the system profiling policy), even outside the sandbox. No ETW recording remained
active. GPU/scheduling stacks and audible foreground pacing were not measured.

### Movement and feedback comparison

Measured movement-command processing was small: `WorldClient.Update` reached
0.183 ms, `WorldEngine.ProcessCommandFrame` 0.150 ms, and native movement-system
updates 0.113 ms in the first native trace. Combat forecasting remained separate,
averaging about 3.6 ms when an end-turn prediction actually ran. Scanner collection
averaged about 1.1 ms and ordinary review-buffer updates could reach about 6 ms.
Do not sum inclusive child and parent timings.

A temporary, muted-only prefix skipped startup-window polling, character/cursor
feedback, forecast/warning readouts, review buffers, sonar and hazard/wall guidance.
Native input, movement, simulation, UI lifecycle and saving continued normally.
The prefix was removed after each comparison; no preferences were changed.

| Session/phase | Seconds | Gen-0 collections | Frame p99 | Maximum |
| --- | ---: | ---: | ---: | ---: |
| First, normal | 20.11 | 6 | 20.775 ms | 25.132 ms |
| First, feedback bypassed | 19.82 | 4 | 20.634 ms | 24.009 ms |
| First, normal restored | 20.10 | 6 | 21.447 ms | 48.904 ms |
| Fresh session, first walking | 20.23 | 7 | 23.444 ms | 44.452 ms |
| Fresh session, feedback bypassed | 39.53 | 9 | 20.550 ms | 26.673 ms |
| Fresh session, feedback restored | 39.24 | 12 | 21.063 ms | 24.719 ms |

The bypass reduced collection frequency by roughly one quarter to one third, while
20–27 ms frame-time variation persisted. The repeated comparison supports an allocation-pressure
contribution from the skipped group, not a single offending feature or a production
fix. Hidden-window startup polling is a diagnostic artifact within that group.
All captures averaged approximately 16.7 ms per frame; native target frame rate was
60 with VSync disabled. Thread-cycle counts are relative work measurements, not
converted CPU milliseconds; `GetThreadTimes` values were quantized in 15.625 ms steps.

Standing still for 19.983 seconds recorded 1,198 frames, five collections, zero held
movement frames, 20.116 ms p99 and 26.388 ms maximum. A stationary 24.043 ms interval
contained 5.737 ms in native save-file replacement, with no collection. The stationary
26.388 ms maximum overlapped a collection. Therefore these costs do not require
movement input, even though they can be perceived while walking.

### Measurement and follow-up

Added five standalone diagnostic probes; no production behavior changed:

- `ProfileMovementIntervals.cs`: a separate component with fixed frame storage,
  positions, held-key masks, GC counts and Windows thread-cycle/time readings. No
  movement methods are patched. Stops after 120 seconds or loss of world context.
- `ProfileMovementWork.cs`: bounded, inclusive mod/native timings with call timestamps;
  counters/storage are allocated before recording. Skips background-thread callbacks.
- `ProfileNativeMovement.cs`: adds declared native application/system/save methods to
  the work probe. It requires the work probe to have been loaded first.
- `CorrelateMovementWork.cs`: assigns recorded calls to actual interval boundaries
  using Stopwatch timestamps. A component Update and the ticker's LateUpdate do not
  share the same interval boundary, so joining only by frame number is insufficient.
- `BypassMovementFeedback.cs`: toggles the temporary muted-only feedback comparison.
  Always restore it in `finally` when automating a comparison; patches also disappear
  when the game exits.

Install work/native probes before starting the interval recorder; call their public
`Start` methods for repeats and `Snapshot` methods to stop/report. Each source exposes
`InkboundQuery.Run` for `invoke-http.ps1 -Command eval -Source ...`. Stop the interval
capture first, then the work capture, then run correlation before restarting either.
The bounded call ring can fill during long detailed captures; prefer 20-second work
windows and inspect `slowCallCount`/`capacity` before interpreting missing calls.
The earlier native-only 39-second capture filled the ring; later 20-second group/save
captures remained below capacity.

Probe installation itself produced a 394.564 ms interval in a broad callback capture;
the independently started movement recorder excluded that installation and peaked at
22.252 ms. Setup/report allocation and late-installed Harmony/JIT overhead must be
kept separate from gameplay. Raw results retain those margins rather than disguising
them as movement costs. See the [movement evidence](performance-captures/2026-11-23-movement.json).

The concrete next optimization targets are allocation pressure in periodic feedback
and synchronous native save-file finalization, preserving authoritative data, atomic
replacement and native completion bookkeeping. Larger non-GC stalls still need
attribution before proposing a complete movement-hitch fix. Both sessions were closed,
development/hidden/mute markers disabled, and final logs contained only the FMOD listener
warning duplicated through two log sources. Installed production code was unchanged.

## Buffer optimization and gameplay verification (2026-11-23)

The follow-up exercised character movement, held grid-cursor movement, binding selection,
held cursor rotation, walking while aiming, scanner cycling/placement, fixed buffer shortcuts,
line review and buffer cycling. Commands went through the game-thread input bridge in hidden,
muted Steam sessions. No desktop input, casts or end-turn commands were sent. Native return
to the movement anchor followed walking; each final scenario ended at the anchor with 50 HP,
zero shield and targeting canceled. State queries confirmed targeting remained active while
the character moved north from `(39.109375, 14.249512)` to `(39.109375, 18.597656)`.

### Implemented buffer changes

`BufferCollection` now discovers sources and renders text on demand within one operation.
Automatic selection visits sources by priority; direct shortcuts visit their slot; line review
resolves the selected key; cycling visits adjacent sources until finding a nonempty candidate.
Only the needed candidates' lines and line keys are materialized and filtered. A requested key
still resolves to the first registered nonempty provider, even across slots/priorities, and a
failing or filtered-empty provider still permits fallback.

Built-in sources declare conservative key filters so a Player/Interface/Chat request can skip
scanner, cursor and hazard discovery entirely. Arbitrary-key item/ping providers remain
eligible during duplicate resolution. The filters classify key syntax, not current game
availability. Source metadata, availability and text snapshots live only inside the current
operation; the next gesture resolves current authoritative state again. No timed text cache,
retained world snapshot, focus policy or player controls were introduced.

### Measured effect

These inclusive operation timings come from the repeated baseline and final installed build.
Counts are small, and the scenes/command sequences are controlled rather than a representative
sample of all encounters. Parent/child totals overlap; instrumentation adds overhead.

| Operation/context | Baseline mean | Final mean | Calls, baseline/final |
| --- | ---: | ---: | ---: |
| Automatic selection during walking | 8.404 ms | 7.190 ms | 3 / 3 |
| Automatic selection during cursor movement | 9.675 ms | 3.735 ms | 2 / 2 |
| Automatic selection during aiming | 10.530 ms | 3.720 ms | 4 / 4 |
| Automatic selection during scanner/review sequence | 11.188 ms | 3.035 ms | 7 / 6 |
| Buffer line/cycle review | 10.545 ms | 2.927 ms | 7 / 7 |
| Fixed buffer shortcuts | 9.865 ms | 2.612 ms | 4 / 4 |

A warmed final walking repeat measured two automatic selections averaging 3.078 ms,
3.698 ms maximum, and review-buffer ticker work peaked at 5.812 ms. The final silent stats
focus comparison measured 0.494 ms and 0.334 ms normal-phase means, versus 0.069 ms with
automatic selection temporarily bypassed. The earlier 8.3 ms focus comparison used a
different scanner/cursor context, so it is not an exactly matched whole-session benchmark.

| Scenario | Baseline frame p99 / max | Final frame p99 / max |
| --- | ---: | ---: |
| Walking | 21.159 / 25.932 ms | 21.888 / 52.043 ms |
| Grid cursor movement | 23.291 / 26.222 ms | 18.764 / 23.646 ms |
| Binding selection and aiming | 19.641 / 25.232 ms | 20.010 / 32.773 ms |
| Scanner and buffer review | 22.054 / 26.422 ms | 18.408 / 23.146 ms |

All scenarios averaged approximately 16.7 ms per frame. The first final walking capture
included a 52.043 ms interval following 35.626 ms of measured mod work, including 19.210 ms
in review-buffer ticking and 15.560 ms in automatic selection. A warmed walking repeat
peaked at 23.601 ms. This suggests first-use/probe overhead warrants separate investigation;
the capture does not isolate its cause. It is **not evidence that all movement hitches are
fixed**. Likewise, the final aiming maximum increased despite cheaper buffer operations.

Walking while aiming was additionally verified on the final build: 16.686 ms mean frame
interval, 21.860 ms p99 and 24.009 ms maximum. Binding-preview ticker work reached 5.204 ms
in that sequence. A selection/aiming sequence reached 7.879 ms in that callback; the baseline
reached 13.672 ms. Native simulation, rendering/scheduling, first-use work and focused-item
metadata construction remain separate costs. Focused-item providers still eagerly prepare
some text while enumerating, and requested cursor/hazard details still require fresh world
queries. No full casts, enemy turns, dense effect sequences, GPU timings or audible/foreground
pacing were measured.

### Verification and repeatability

- Direct build/install succeeded with zero warnings/errors; installed and local Debug DLL
  SHA-256 hashes matched. No versions or released changelog sections changed.
- Passed 117 standalone buffer checks, 83 installed item-buffer checks, 207 installed UI
  refresh/focus checks and 123 live isolated review-buffer checks. Added checks cover selective
  discovery/rendering, live availability, duplicate ownership, empty/failing candidates, key
  filter failure fallback and forward/reverse wrapping. The live fixture's old aura setup and
  obsolete generic area-attack prefix expectation were updated to the existing shared behavior.
- Final-session logs contained only the FMOD listener warning captured through two log sources;
  no captured errors/exceptions. The game remained hidden and was closed afterward, then
  development/hidden/mute startup markers were disabled.

With a muted development session already resumed into combat:

```powershell
.\script\profile-gameplay.ps1 -OutputPath .\gameplay-capture.json
# Or repeat a subset without advancing the turn:
.\script\profile-gameplay.ps1 -OutputPath .\walking-capture.json -Phases movement,aimingMovement
```

The runner records native positions/HP/targeting, exact key sequences, inclusive method
timings, callback/frame distributions and slow intervals with the preceding frame's mod work.
It installs probes before timing, caps each frame capture at 20 seconds, and removes timing
patches after completion. Individual phases can stop sooner when their key sequence finishes.
Do not run other live queries concurrently. The snapshots inside walking-while-aiming are
diagnostic work within that capture. See the
[baseline/final captures](performance-captures/2026-11-23-gameplay.json) for complete evidence.

## Combat and UI findings (2026-11-23)

Resumed the saved Mosscloak encounter in Garden's Edge without casting a binding,
moving the character, or advancing the turn. The installed Debug DLL matched the
repository build by SHA-256. Steam launched the game hidden and muted; state reported
`windowVisibility: hidden`, `windowFocused: true`, and `runInBackground: true`.
No desktop input was sent. The window-focus flag is Unity's reported state, not proof
of foreground desktop focus. The game was closed afterward and development startup
markers, including hidden/muted mode, were disabled.

| Capture | Frames | Mean interval | p95 | p99 | Maximum |
| --- | ---: | ---: | ---: | ---: | ---: |
| Idle combat, 20 seconds | 1,199 | 16.687 ms | 17.680 ms | 18.341 ms | 25.258 ms |
| Settings, stats and Logbook interaction | 1,164 | 17.173 ms | 17.746 ms | 20.557 ms | 189.294 ms |
| Repeat with settings, stats, Logbook and store | 791 | 17.378 ms | 17.796 ms | 29.643 ms | 141.618 ms |
| Binding selection/aim/cancel, Logbook and store | 698 | 17.293 ms | 17.794 ms | 29.115 ms | 141.948 ms |

Interaction captures exercised the ordinary mod input path through the debug bridge.
Their `debug` callback includes synchronous input dispatch, rather than implying the
HTTP server itself caused the UI construction cost. Frame and method captures start
before the key sequences; their durations need not match exactly. Timing instrumentation
adds overhead, especially for frequently called methods. Inclusive parent/child times
overlap and must not be added together.

### Mod Settings reconstructs a large widget tree synchronously

Two profiled opens took 97.1 and 130.1 ms; a later open took 110.2 ms. A repeat after
removing the detailed timing patches measured **94.2, 99.0 and 104.8 ms**, building
1,288 widgets each time. The repeated delay is not only first-use JIT work.

`Widget.CheckChild` calls `OccupiedIds` for every addition. `OccupiedIds` walks the
entire current root and creates a dictionary, even while building a detached tree.
Repeated additions therefore repeatedly scan the growing tree. Across the two-open
capture, `CheckChild` consumed 152.3 ms inclusive, with 147.4 ms in `OccupiedIds`;
the controls builder alone averaged 49.4 ms per open. These totals also include other
panel construction during the capture, so they are not an exclusive per-settings-open
breakdown. Code and timings identify repeated tree validation as a substantial cost.

An eventual fix should retain duplicate-ID, cycle, ownership and destroyed-widget
validation while avoiding a whole-root scan for every detached child addition.

### Every focus change eagerly renders unrelated review buffers

`ReviewBuffers` subscribes to the before-focus-change event and calls
`BufferCollection.AutoSelect`. Its `Collect` enumerates every source, calls every
buffer's `GetLines` and line-key provider, and filters all text before choosing a
buffer. This also runs when navigating an ordinary settings or stats row.

In one capture, all 16 focus changes spent 154.7 ms in `CommitFocus`, including
154.4 ms in `AutoSelect` and 154.3 ms in `Collect`: approximately **9.6 ms per focus
change**, reaching 15.5 ms. Speech-text assembly averaged only 0.274 ms, and focus
sound dispatch averaged 0.002 ms in this muted session.

A controlled silent stats-focus comparison temporarily bypassed only `AutoSelect`:

| Ten alternating focus changes per phase | Mean | Maximum | Gen-0 collections |
| --- | ---: | ---: | ---: |
| Normal | 8.293 ms | 9.015 ms | 0 |
| Automatic buffer selection bypassed | 0.070 ms | 0.096 ms | 0 |
| Normal restored | 8.335 ms | 9.216 ms | 0 |

The bypass was removed in `finally`, and original focus was restored. It is diagnostic
only: automatic buffer selection must remain functional in a production fix.

A separate per-buffer read isolated the main contributors in this encounter. The
navigation buffer's source collection took 1.49 ms and its three text lines took
2.28 ms to construct. Hazard source enumeration took 0.81 ms once, followed by 1.43 ms
for each of two three-line hazard buffers. Player text took 0.43 ms and run text
0.17 ms. Text filtering was comparatively small. Source time is shared by buffers
returned from that source and must not be counted once per returned buffer.
The issue is repeated live world/hazard reconstruction during focus changes, rather
than the amount of text ultimately announced. An eventual fix should separate buffer
selection/availability from full text rendering while retaining current authoritative
content and stable review positions.

### Native Logbook initialization also blocks frames

Two detailed opens measured 90.9 and 91.7 ms in native `LogbookScreen.OnRegisterVisual`.
The latter included 89.3 ms in `LogbookScreenVisual.Initialize`, including 37.4 ms in
quest-area initialization. Native `InitializeInternal` separately took 33.9–37.6 ms.
This cost exists alongside the mod's focus and adapter work. Complete Logbook opening
latency ranged from 461 to 583 ms to accessible focus; that elapsed loading/setup time
is distinct from a single blocked frame. Store adapter ticks also reached 26.6 ms,
and lifecycle work reached 37.3–46.7 ms during panel changes.

Do not attribute all opening latency to presentation timers or bypass real loading.
Any follow-up should measure native setup separately and retain loading/transaction
locks and first-focus behavior.

### Combat and measurement limits

Idle combat's mod callbacks averaged 1.576 ms per frame, with 3.644 ms p95 and
7.932 ms maximum. Scanner collection averaged 1.055 ms and reached 4.002 ms;
the earlier quest-marker/continuous equipment-refresh problem did not recur.
Selecting a binding and adjusting aim produced a 13.1 ms binding-preview callback;
equipment refresh reached 9.5 ms in that sequence. No casts, enemy turns or dense
effect sequences were exercised, so these results do not establish their cost.

The focus comparison incurred no GC collections, supporting a direct CPU-work cause.
Idle capture recorded six Gen-0 collections; this Mono allocation counter remains
unavailable. GPU time, native work outside selected methods, audible screen-reader
backend latency and perceived foreground stutter were not measured. Some patched
helpers reported no calls despite their caller executing; Mono inlining can bypass
late-installed probes, so a zero count is not evidence that the behavior never ran.
The bridge recorded one FMOD missing-listener warning twice through separate log
sources, and no captured errors or exceptions.

### Repeat the UI investigation

Use `ProfileFrameWork.cs` for frame captures as described below. Install
`script/probes/ProfileCombatUi.cs` before the interaction sequence and invoke it
again afterward to report inclusive timings and remove its patches. It records for
up to 120 seconds and changes no focus or game actions itself. Its loaded
`CombatUiBreakdown.Install()` method can reinstall it for another capture.

`ProfileReviewBufferCosts.cs` reports source enumeration, line construction, line-key
and filtering times for each currently available buffer without changing selection.
`CompareFocusCosts.cs` requires the stats panel to be open; it alternates two stat
rows silently, compares normal/bypassed/restored automatic selection, then restores
the original focus and removes its temporary patch. Use a muted development session.
These synchronous diagnostic queries can themselves produce long frames; exclude
their execution from gameplay frame captures. All three probes compiled and ran
against the installed mod in this investigation. No production behavior was changed.
The [raw capture results](performance-captures/2026-11-23.json) retain frame/callback
distributions, inclusive method totals, buffer details and the controlled comparison.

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
.\script\invoke-http.ps1 -Command eval -Source script/probes/ProfileFrameWork.cs
# Leave the target scene active; the capture stops automatically after 20 seconds.
.\script\invoke-http.ps1 -Command eval -Source script/probes/ProfileFrameWork.cs

.\script\invoke-http.ps1 -Command eval -Source script/probes/ProfileWorldCollection.cs
# Leave the target scene active for up to 20 seconds.
.\script\invoke-http.ps1 -Command eval -Source script/probes/ProfileWorldCollection.cs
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
