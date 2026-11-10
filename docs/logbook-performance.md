# Logbook opening performance

## Live measurements (2026-11-05)

Measured five openings in a Steam-launched hidden development session, then removed
the diagnostic Harmony patches and measured five more openings using the existing
production opening logs. Entered the Atheneum without advancing a run, claiming rewards
or changing tracking. Speech output was disabled during the measurements; desktop
keyboard/mouse input was not synthesized. This measures accessible focus readiness,
not audible speech latency. The game was closed afterward.

The extended `scripts/probes/InspectLogbookPerformance.cs` times native wrapper setup,
all seven tab initializers, native visual initialization, accessible construction and
presentation. Its timeline starts at native `ScreenSystem.OpenScreen`, records the
scene-load request and Unity `sceneLoaded`, then records registration and presentation
completion. This excludes any input-to-event delay before `OpenScreen`.

| Opening | Before scene request | Scene load/activation | Scene loaded to registration complete | Registration to presentation complete | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| First | 53.80 ms | 235.75 ms | 146.44 ms | 66.41 ms | 502.40 ms |
| Repeat 1 | 39.43 ms | 222.70 ms | 95.41 ms | 59.62 ms | 417.16 ms |
| Repeat 2 | 39.66 ms | 249.29 ms | 115.39 ms | 57.67 ms | 462.01 ms |
| Repeat 3 | 39.87 ms | 239.59 ms | 106.94 ms | 64.60 ms | 451.00 ms |
| Repeat 4 | 39.88 ms | 228.03 ms | 97.01 ms | 60.37 ms | 425.29 ms |

These timeline columns partition elapsed opening time. The method timings below are
nested within those intervals and must not be added to them or to their parent methods.

| Timed method | First opening | Repeated openings |
| --- | ---: | ---: |
| Native `LogbookScreen.InitializeInternal` (wrappers/data) | 44.80 ms | 32.65–33.10 ms |
| Native `LogbookScreenVisual.Initialize` (all tabs and initial values) | 91.55 ms | 63.06–81.30 ms |
| Accessible `LogbookScreen.Build` (root/tab structure) | 3.38 ms | 0.28–0.79 ms |
| Accessible `LogbookScreen.Present` (selected page, mount and focus) | 21.88 ms | 16.74–19.93 ms |

Across five openings, native tab initializer means were: Quests 24.17 ms, Collection
10.63 ms, Statistics 11.19 ms, Victory Board 6.16 ms, Leaderboard 3.20 ms, Milestones
1.38 ms and Progression 0.85 ms. These exclude additional wrapper application within
the parent visual initializer. Method totals include diagnostic overhead; some shared
text/widget methods also run outside Logbook opening, so their session totals should
not be attributed entirely to Logbook.

After removing the diagnostic patches, five opening-to-focus measurements were
493.5, 420.3, 444.2, 411.7 and 409.8 ms (435.9 ms mean). The instrumented mean was
451.6 ms. These are separate samples, not a paired overhead measurement. They confirm
the same approximate opening cost without the detailed method patches. Earlier user
session logs measured 594–681 ms; the hidden test environment does not reproduce that
exact range, so these results should not be treated as a measured improvement.

Scene loading/activation is the largest measured interval and occurs on every opening.
Source confirms normal closure unloads the Logbook scene; opening loads it again.
The scene interval includes Unity loading, object activation and native lifecycle work,
not just disk reads. Per-object activation costs have not been separated further.

The 58–66 ms after registration is **not all accessible UI construction**: actual
presentation took 17–22 ms, with the remaining roughly 40–45 ms outside that method
in event/frame handoffs and readiness scheduling. Removing fades does not remove these
handoffs, scene loading or native initialization.

No production behavior was changed for this investigation. The next performance target
is scene lifecycle/loading, followed by unnecessary hidden-tab initialization. Deferring
tabs alone cannot remove the larger scene interval. Reusing a loaded scene would need
fresh native callbacks/data, correct resource ownership and teardown verification.

The bridge reported the game window hidden with background updates enabled; Unity's
`windowFocused` flag remained true. There were no new gameplay exceptions in the bridge
log. One test-harness timeout occurred while initially waiting for an incorrect root ID
(`game` instead of `gameview`); subsequent waits used actual focus/root IDs. The existing
FMOD listener startup warning was also present. Raw snapshots are local ignored artifacts
under `tests/LogbookPerformance/bin/`.
