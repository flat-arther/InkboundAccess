# Live development server

Inkbound has an opt-in HTTP server inside the mod, modeled on Grimdark's development loop.
Launch the game **through Steam**. The server does not need environment variables inherited
from a launcher, a special game executable, a runtime compiler, or an administrator URL reservation.
It is disabled by default. No player key bindings are added.

With the game closed, enable it once, then launch Inkbound normally in Steam:

```powershell
.\scripts\dev-game.ps1 -Enable
# Launch Inkbound from the Steam library.
.\scripts\dev-game.ps1 -Command health
.\scripts\dev-game.ps1 -Command state
```

`-Enable` preserves normal window visibility. For a background development session, use
`-Enable -Background`, or `-Start -Background` to also request a Steam launch. The mod hides
its own window once it starts; Steam or the game may show/activate a window before that point.
Only launch when the user has handed control over. No desktop keyboard/mouse input is synthesized.
The existing `debug-game.ps1 -Start` now also launches through Steam and requests background mode.
After closing the game, `dev-game.ps1 -Disable` disables the server and background mode for the next launch.
Startup settings cannot be changed by this client while the game is running.

Use `-Start -Background -Mute` (or `-Enable -Background -Mute` before a Steam launch) for a
silent test, including startup. The opt-in `devserver.muted` marker suppresses Prism output
and stop calls while retaining the speech log, mutes mod cue playback through its master volume,
and overrides the native global volume getter. It does not save changes to audio preferences.
`-Disable` removes the mute marker after the game closes. A subsequent enable/start without
`-Mute` also removes it. Tests can restore sound before shutdown by invoking the game-thread
`DebugTestMute.SetMuted(false)` diagnostic method; remove the marker too before the next launch.

## Query native state directly

`-Code` accepts a C# method body. It compiles locally against the **installed** mod, game and
BepInEx assemblies, uploads the DLL, then runs it synchronously on Unity's thread. Each query
uses a fresh assembly identity. No saved probe file or new endpoint is needed for a new question.

```powershell
.\scripts\dev-game.ps1 -Command eval -Code 'return Object("frame", Time.frameCount, "gameState", App?.GetGameFsmRo().GetGameState().ToString());'

.\scripts\dev-game.ps1 -Command eval -Code @'
if (App == null) return "Application not ready";
var world = App.GetWorldClientRo().GetPredictedWorldStateRo();
var ids = world.GetWorldBoardDBRo().GetEntityInWorlds();
return ids.Take(50).Select(id => id.ToString()).ToArray();
'@
```

Implicit imports: `System`, `System.Linq`, `System.Collections.Generic`, `UnityEngine`, `ShinyShoe`,
`InkboundAccess.Diagnostics`, and the static members of `DevContext`:

- `App`: the current native `ClientApplicationState`, obtained afresh on every access; may be null
  during startup. Check the native game state before accessing world services.
- `Object("key", value, ...)`: a dictionary for returning structured results.
- `Values`: a session dictionary for scalar IDs and copied diagnostic facts between queries.
  Do not store pooled `Components`, scene objects or native world/service references there.

Return null, strings, booleans, finite numbers, string-keyed dictionaries, or bounded enumerables
of these. Convert enums, vectors and fixed-point values explicitly. Anonymous objects and native
object graphs are not serialized automatically. Results are enumerated and serialized on the
game thread; maximum depth is 32, each collection is limited to 10,000 items, and output is limited
to approximately 2 MiB. Prefer small projections over dumping whole worlds.

Use `-Source path.cs` instead of `-Code` for a complete class exposing
`public static object InkboundQuery.Run()`. Both forms require the .NET SDK and .NET Framework
4.7.2 targeting pack on the client machine. Native public APIs compile directly; use reflection
when investigating inaccessible implementation details. This does not replace the running mod.

`scripts/probes/InspectHazardCoverage.cs` compares native hits with reconstructed audio footprints
at the current listening position. It also checks a nearby 13 by 13 grid in an independent world
copy, returning missed native hits without moving the real player or advancing the saved run:

```powershell
.\scripts\dev-game.ps1 -Command eval -Source scripts/probes/InspectHazardCoverage.cs
```

Queries can call native handlers and change state as well as inspect it. Keep them short and
synchronous; arbitrary code can block or crash the game. HTTP times out after 15 seconds and
cancels work that has not started. Executing C# cannot be interrupted. The client never retries
automatically: inspect state before retrying any mutation. Loaded assemblies remain until exit.

## HTTP interface and lifecycle

| Method | Route | Result |
| --- | --- | --- |
| GET | `/health` | Protocol and frame, proving Unity dispatched the request |
| GET | `/state` | Scene, widget roots/focus, visibility and background-update state |
| GET | `/tree` | State plus accessible widget tree |
| GET | `/speech?since=N` | Recorded speech since a sequence cursor |
| GET | `/logs?since=N` | Warnings/errors since a separate sequence cursor |
| POST | `/eval` | JSON body `{"assembly":"base64 DLL"}`; returns the query result |

Responses are `{"ok":true,"data":...}` or `{"ok":false,"error":"..."}`. Query errors retain
their diagnostic exception text. HTTP transport failures use non-success status codes.
The server processes requests sequentially; send one request at a time. Requests have at most
8 KiB of headers and 2 MiB of body; use Content-Length, not chunked encoding.

The server binds an OS-assigned port on `127.0.0.1` only. Each process has a fresh bearer token.
Connection details live in `BepInEx/config/InkboundAccess/debug/<pid>-<session>/http.json`, alongside
the existing `session.json`. Send `Authorization: Bearer <token>` on every route. Browser Origin
requests are refused and no CORS support is provided. Treat local access to the debug directory
as permission to run code in the game; do not share its token or expose the listener through a proxy.
The client validates session PID/start time and never prints the token.

`BepInEx/config/InkboundAccess/devserver.enabled` enables the server at mod startup;
`devserver.hidden` separately requests a hidden game window. Removing these files takes effect
at the next launch. The original `INKBOUND_ACCESS_DEBUG=1` mailbox opt-in still works.
Startup order is unchanged. `DebugBridge.Tick`, called by `Ticker`, dispatches HTTP work in
LateUpdate; socket threads never access Unity state. Shutdown closes sockets and cancels pending
requests without joining a worker that might be waiting for the game thread.

`scripts/test-devserver.ps1` checks the real socket transport without launching the game,
changing focus, synthesizing input or emitting speech. On 2026-10-29, a Steam-launched hidden
session verified HTTP/native queries across menus and world transitions, and completed a normal
Weaver encounter on turn 2 at 40/50 HP. Queries inspected native state while ordinary input/native
handlers drove movement and casts. The session verified incoming damage, real hazard confirmation,
and Events panel focus restoration. Speech was captured with audible output suppressed, so audible
pacing remains unverified. See the [development log](devlog.md) for findings and remaining issues.
