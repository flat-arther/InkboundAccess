# Live development and testing

Build and install with `deploy.ps1`, then launch an opt-in debug session:

The script enables the opt-in development server and asks Steam to launch Inkbound. Always launch
through Steam; directly starting the executable has failed Steam locale initialization in debug runs.
For live native-state queries without a saved probe, use the [HTTP development server](#live-development-server).

```powershell
.\script\debug-game.ps1 -Start
.\script\debug-game.ps1 -Command tree
.\script\debug-game.ps1 -Command key -Key DownArrow
.\script\debug-game.ps1 -Command key -Key Enter
.\script\debug-game.ps1 -Command wait -WaitForRoot settings
.\script\debug-game.ps1 -Command speech -Since 0
.\script\debug-game.ps1 -Command logs -Since 0
.\script\debug-game.ps1 -Command window -Visibility visible
.\script\debug-game.ps1 -Command window -Visibility hidden
.\script\debug-game.ps1 -Command probe -ProbeSource .\script\probes\InspectGame.cs
```

`state` reports the scene, focus path, root widgets and screen reader. `tree` also reports up to
2,000 widgets with labels, values, descriptions and state. `speech` returns the last 256 speech
requests with sequence numbers; pass the previous `lastSequence` as `-Since` to read new requests.
This records text sent to Prism, rather than confirming audible output.
`text -Text 'example'` sends text to the focused mod input handler. Keys use Unity Input System
names, support `-Shift`, `-Ctrl`, `-Alt`, `-Gui`, and `-HoldMilliseconds 0..2000` (including repeats).
Keys pass through the mod's held-key and event handling. Key responses wait for release and three
frames of UI settling; asynchronous screen transitions may take longer, so inspect `state` afterward.
Use `-WaitForRoot`, `-WaitForFocus`, or `-WaitForScene` with `state`, `key`, or `wait` to wait for exact
IDs/names under one `-TimeoutSeconds` deadline, for example `-Command key -Key Enter -WaitForRoot settings`.
These commands exercise the mod input path; desktop input still needs a
separate check. Use `-GameDir` to select another install or `-GameProcessId` if needed.

`logs` returns the last 256 warnings, errors and exceptions captured from BepInEx and Unity since bridge
startup, including Unity stack traces. Its `lastSequence`/`-Since` cursor is independent of the speech cursor.
Unity messages forwarded by BepInEx may appear twice with different sources. Keep using the full log files
for startup failures that occur before the bridge starts. Captured messages and stack traces are capped at
16,384 characters each. `state.windowFocused` reports Unity focus and `state.windowIsForeground` reports which window
owns the desktop foreground. Prefer the bridge for background work; use Computer Use for screenshots
or physical keyboard/mouse checks, bringing the game forward only when necessary.
Debug launches automatically hide the game's own Unity window once it becomes available, without minimizing
it. Use `-Command window -Visibility visible` for screenshots or foreground input, then `-Visibility hidden`
to return to background work. `state.windowVisibility` reports `pending`, `hidden`, or `visible`. The game
may briefly display the window before the mod starts hiding it. Normal launches retain normal visibility.

Probes are ordinary C# files exposing `public static string InkboundProbe.Run()`; use `-ProbeType`
for another class name. The script compiles against the active mod generation and installed game assemblies using
the .NET SDK and .NET Framework 4.7.2 targeting pack, then loads the DLL from bytes and runs it on
Unity's main thread. Return diagnostic text or call game APIs. Give each invocation a fresh assembly
identity (the script does this automatically). Loaded probe assemblies remain until game exit;
this is live diagnostic code, not hot replacement of the mod. Keep probes short and synchronous:
a blocked probe blocks the game, and a client timeout cannot stop code already executing.

`script/probes/VerifySpeechInterrupts.cs` checks queued readouts and focus announcements, one silence
per bound key-down, and no silence on repeats, key-up or unbound/disabled/unavailable actions. It also
checks release activation and bubbling through multiple scopes. It temporarily intercepts Prism output
and stop calls, sends no output to the screen reader, and restores its patches and UI manager afterward.
It verifies interruption requests, not audible output.

The bridge starts when `INKBOUND_ACCESS_DEBUG=1` is inherited at launch or the development-server
startup marker is present. `-Start` enables the persistent marker and background mode before
launching through Steam. Use `script/dev-game.ps1 -Disable` while closed to restore normal launches.
The mailbox requests and atomic responses live under
`BepInEx\config\InkboundAccess\debug\<pid>-<session>`. Treat write access there as permission to run
code inside the game. Marker-enabled sessions also have an authenticated loopback HTTP listener;
see [development server](debugging.md). `state` reports the game's background-update setting; keep the game active
if it pauses updates when unfocused. Close debug sessions when finished:

```powershell
Stop-Process -Name Inkbound
```

## Log files

Logs: `<game>\BepInEx\LogOutput.log` for the mod and `%USERPROFILE%\AppData\LocalLow\Shiny Shoe\Inkbound\Player.log`
  for Unity.
A `<game>\preloader_*.log` file means BepInEx crashed before loading plugins.

See [audio.md](audio.md) for audio backend checks.

## Live development server

Inkbound's opt-in loopback server supports live C# queries, input and mod reloads. Its persistent
host and module workflow follows NonVisualCalculus, adapted to the Unity Mono runtime.
Launch **through Steam**. The server is disabled by default.

With the game closed, enable it once, then launch Inkbound normally in Steam:

```powershell
.\script\dev-game.ps1 -Enable
# Launch Inkbound from the Steam library.
.\script\dev-game.ps1 -Command health
.\script\dev-game.ps1 -Command state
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

### Reload mod code without restarting Inkbound

Install the host with Inkbound closed and enable the dev server. You can build and reload
while exploring or during combat. You can also reload from Pause, in-game Settings, or the idle
title menu.

```powershell
.\deploy.ps1 -ModuleOnly
.\script\dev-game.ps1 -Command reload
.\script\dev-game.ps1 -Command module
```

The module-only build deploys the managed mod and assets directly into the game. Host and native
library changes require a full deployment with Inkbound closed. Reload replaces the mod on
Unity's thread and reattaches its accessible controls to the game's current screens. The run,
room, position and turn stay live. Focus follows the same control when it is available.
The server keeps its connection details and speech/log cursors. Mod session data such as
scanner selection and query values starts fresh.

If a scene is loading, a binding is being aimed, or a blocking dialog is open, finish or
cancel the current interaction before retrying. You can stay in the same run.

The module status reports the loaded generation, installed and loaded write times, and current
Harmony patch counts. A malformed build leaves the active generation running. If initialization
fails after the old generation stops, the host attempts to restore the previous build. Mono
retains old managed assemblies until the process exits.

### Query native state directly

`-Code` accepts a C# method body. It compiles locally against the **active mod generation**, the installed game and
BepInEx assemblies, uploads the DLL, then runs it synchronously on Unity's thread. Each query
uses a fresh assembly identity. No saved probe file or new endpoint is needed for a new question.

```powershell
.\script\dev-game.ps1 -Command eval -Code 'return Object("frame", Time.frameCount, "gameState", App?.GetGameFsmRo().GetGameState().ToString());'

.\script\dev-game.ps1 -Command eval -Code @'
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
when investigating inaccessible implementation details. Use `-Command reload` to activate a new build.

`script/probes/InspectHazardCoverage.cs` compares native hits with reconstructed audio footprints
at the current listening position. It also checks a nearby 13 by 13 grid in an independent world
copy, returning missed native hits without moving the real player or advancing the saved run:

```powershell
.\script\dev-game.ps1 -Command eval -Source script/probes/InspectHazardCoverage.cs
```

Queries can call native handlers and change state as well as inspect it. Keep them short and
synchronous; arbitrary code can block or crash the game. HTTP times out after 15 seconds and
cancels work that has not started. Executing C# cannot be interrupted. The client never retries
automatically: inspect state before retrying any mutation. Loaded assemblies remain until exit.

### Drive input and wait for game state

```powershell
.\script\dev-game.ps1 -Command input -Key DownArrow
.\script\dev-game.ps1 -Command input -Key Enter
.\script\dev-game.ps1 -Command wait -Code 'InkboundAccess.UI.UIManager.Instance.ActiveRoot?.Id == "settings"'
.\script\dev-game.ps1 -Command input -Key Escape
```

`input` uses Unity Input System key names and the mod's input dispatch. It returns a state snapshot
after the injected keys release and the UI settles. Add `-Shift`, `-Ctrl`, `-Alt`, `-Gui` or
`-HoldMilliseconds` when testing a chord or a held key. `type -Text 'example'` sends text to the
focused mod handler. Both work without operating the desktop. The wait evaluates a C# boolean
expression once per game frame for up to `-WaitMilliseconds` (default 5000, max 10000) and returns
whether it matched. Use `typeinfo -Name ClientApplicationState` to discover types and public members.

`focus` inspects the native uGUI selection, `nav` reports the mod's accessible focus, and
`gui` lists active Canvas descendants and their components. `screenshot` requests a game-frame
PNG under the debug session directory. Window visibility is controlled separately through
the file bridge. `windowFocused` reports Unity's focus flag and `windowIsForeground` reports
whether the game's window owns the Windows foreground.

### HTTP interface and lifecycle

| Method | Route | Result |
| --- | --- | --- |
| GET | `/health` | Protocol and frame, proving Unity dispatched the request |
| GET | `/state` | Scene, widget roots/focus, visibility and background-update state |
| GET | `/tree` | State plus accessible widget tree |
| GET | `/nav`, `/focus`, `/gui` | Accessible focus, native selection and active native UI |
| GET | `/typeinfo?name=TYPE` | Matching loaded types and public members for a unique match |
| GET | `/screenshot` | Captured PNG path |
| GET | `/module` | Active generation, build timestamps and Harmony patches |
| GET | `/speech?since=N` | Recorded speech since a sequence cursor |
| GET | `/logs?since=N` | Warnings/errors since a separate sequence cursor |
| POST | `/eval` | JSON with `assembly` (base64 DLL) and `generation`; returns the query result |
| POST | `/wait` | Same query payload, plus `timeout` in milliseconds |
| POST | `/input` | JSON with `key`, optional modifiers and `holdMilliseconds` |
| POST | `/type` | JSON with `text` |
| POST | `/reload` | Activates the installed module and returns its status |

Responses are `{"ok":true,"data":...}` or `{"ok":false,"error":"..."}`. Query errors retain
their diagnostic exception text. HTTP transport failures use non-success status codes.
The server processes requests sequentially; send one request at a time. Requests have at most
8 KiB of headers and 2 MiB of body; use Content-Length, not chunked encoding.

The server binds an OS-assigned port on `127.0.0.1` only. Each process has a fresh bearer token.
Connection details live in `BepInEx/config/InkboundAccess/debug/<pid>-<session>/http.json`, alongside
the existing `session.json`. `module.json` names the current generation?s compilation reference. Send `Authorization: Bearer <token>` on every route. Browser Origin
requests are refused and no CORS support is provided. Treat local access to the debug directory
as permission to run code in the game; do not share its token or expose the listener through a proxy.
The client validates session PID/start time and never prints the token.

`BepInEx/config/InkboundAccess/devserver.enabled` enables the server at mod startup;
`devserver.hidden` separately requests a hidden game window. Removing these files takes effect
at the next launch. The original `INKBOUND_ACCESS_DEBUG=1` mailbox opt-in still works.
`DebugBridge.Tick`, called by the host ticker, dispatches HTTP work in LateUpdate; socket threads never access Unity state. Shutdown closes sockets and cancels pending
requests without joining a worker that might be waiting for the game thread.

`script/test-devserver.ps1` checks the real socket transport without launching the game,
changing focus, synthesizing input or emitting speech. On 2026-10-29, a Steam-launched hidden
session verified HTTP/native queries across menus and world transitions, and completed a normal
Weaver encounter on turn 2 at 40/50 HP. Queries inspected native state while ordinary input/native
handlers drove movement and casts. The session verified incoming damage, real hazard confirmation,
and Events panel focus restoration. Speech was captured with audible output suppressed, so audible
pacing remains unverified. See the [development log](devlog.md) for findings and remaining issues.
