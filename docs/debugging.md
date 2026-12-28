# Live development and testing

Debug builds start an in-process HTTP development server automatically whenever Inkbound starts.
Launch normally through Steam. No enable script, startup opt-in or special launch is needed:
when the player hands control over, use the server already running in that session.
Release hosts do not start the server. `INKBOUND_NO_DEV=1` disables it for a process;
`INKBOUND_DEV_PORT` changes the default port, 8771. Environment variables must reach the game process,
which Steam launches separately from a terminal.

```powershell
Invoke-RestMethod http://127.0.0.1:8771/health
Invoke-RestMethod http://127.0.0.1:8771/state
Invoke-RestMethod -Method Post http://127.0.0.1:8771/eval -ContentType 'text/plain; charset=utf-8' -Body 'Time.frameCount'
```

The server binds only `127.0.0.1`, uses a fixed port and needs no bearer token, following the
NonVisualCalculus workflow. Do not run both servers on the same port: configure one differently.
Requests with a browser Origin are refused. The listener never exposes game access to other machines.
HTTP responses are `{"ok":true,"data":...}` or `{"ok":false,"error":"..."}`.
Use one request at a time. A timeout does not mean a mutation failed; inspect state before retrying.

## Take over an existing session

Normal launches keep their window visible and their sound settings intact. Inkbound already runs updates in the background; the dev host preserves that setting
(and enables it when Unity exposes its setter), so queries and logical input work without focusing the game.
Protect the player's desktop and screen reader: wait for a handoff before driving their game.
No endpoint sends operating-system keyboard or mouse input. Check `state.windowFocused`,
`state.windowIsForeground` and `state.windowVisibility` when verifying background work.

```powershell
Invoke-RestMethod -Method Post http://127.0.0.1:8771/input -ContentType 'application/json' -Body '{"key":"DownArrow"}'
Invoke-RestMethod -Method Post http://127.0.0.1:8771/window -ContentType 'application/json' -Body '{"visibility":"hidden"}'
Invoke-RestMethod -Method Post http://127.0.0.1:8771/window -ContentType 'application/json' -Body '{"visibility":"visible"}'
```

`input` accepts Unity Input System key names, optional `shift`, `ctrl`, `alt`, `gui` booleans and
`holdMilliseconds` (0..2000). It uses the mod's normal input dispatch, waits for release and three
settling frames, then returns state. `type` accepts `{"text":"example"}` for the focused mod input.
Window visibility changes affect only the game's window and do not activate it. Hide rather than
minimize the window for background testing. Showing it does not take foreground focus.

For a new background session only, `script/debug-game.ps1 -Start` requests a Steam launch and writes
`BepInEx/config/InkboundAccess/devserver.hidden`. Remove that visibility marker after the test so later
normal launches remain visible. `INKBOUND_DEV_HIDDEN=1` also requests hiding. These options control
visibility only; the server does not require them. Legacy `devserver.enabled` and `INKBOUND_ACCESS_DEBUG`
no longer control startup. The optional `devserver.muted` diagnostic marker retains speech logs while
suppressing speech, mod cues and native volume; remove it after a silent test. Never enable it in a
player's session without an agreed test handoff.

## Reload without restarting

Install host and native changes once with the game closed using `./deploy.ps1`.
The feature module includes the pinned NodeUI sources and keyboard profile.
After updating the pin, install and reload in the existing session.

```powershell
.\deploy.ps1 -ModuleOnly
Invoke-RestMethod -Method Post http://127.0.0.1:8771/reload
Invoke-RestMethod http://127.0.0.1:8771/module
```

Reload replaces the module on Unity's thread and reattaches accessible controls to the current
screens. Run, room, position and turn remain live; focus follows the equivalent control where available.
Finish scene loading, binding targeting or blocking dialogs before retrying a rejected reload.
Host/native changes still require a restart. Failed initialization attempts recovery of the previous
module. Module status reports the generation, installed/loaded timestamps and Harmony patch counts.
Mono retains older assemblies until exit. REPL state resets after a module generation changes.

Module-only builds rebuild the host compatibility probe with the installed host's informational
version and Git revision in SourceLink. This keeps unrelated repository commits from changing
the host DLL hash through version/PDB metadata. Full deployments use the current build's provenance.
The exact DLL hash comparison still rejects actual host source, configuration or dependency changes;
module-only deployment never replaces the installed host. Run
`script/test-host-compatibility.ps1` to check real direct-to-game deployments across a simulated
commit change and confirm that a host assembly identity change is rejected. It restores the normal
installed module afterward and does not reload or drive the running game.

## Query native state

`POST /eval` accepts plain C# source, compiled inside the host by Roslyn and executed on Unity's thread.
Variables and using directives persist between successful submissions. The exact active module image
is referenced so queries see its current statics rather than loading a second module from disk.
Imports include System, LINQ, collections, UnityEngine, ShinyShoe, InkboundAccess.Diagnostics and the
static members of DevContext. `App` resolves the current native application; `Object("key", value, ...)`
returns structured data. `Values` is a diagnostic dictionary for copied scalar facts. Do not retain
pooled Components, scene objects or native service references across queries.

```powershell
Invoke-RestMethod -Method Post http://127.0.0.1:8771/eval -ContentType 'text/plain; charset=utf-8' -Body 'return Object("frame", Time.frameCount, "state", App?.GetGameFsmRo().GetGameState().ToString());'
Invoke-RestMethod -Method Post http://127.0.0.1:8771/wait -ContentType 'text/plain; charset=utf-8' -Body 'NodeUI.UIManager.Instance.ActiveRoot?.Id == "settings"'
```

`wait` compiles one boolean delegate in the REPL session and evaluates it once per frame. It accepts
`?timeout=MS` (default 5000, max 10000) and returns `matched` plus elapsed time. Use actual state changes
instead of fixed sleeps. Queries can mutate native state: keep them short and synchronous.
Executing C# cannot be interrupted, even if the HTTP client times out. Async game operations should be
started synchronously and observed with `/wait`; do not block Unity waiting for its next frame.

Return strings, booleans, finite numbers, string-keyed dictionaries or bounded enumerables of these.
Convert enums/vectors/fixed-point values explicitly. Results are serialized on the game thread, with
maximum depth 32, 10,000 items per collection and approximately 2 MiB of output. Compilation/runtime
errors return diagnostic text without throwing into game code.

`script/invoke-http.ps1` is an optional adapter used by repository capture and check tools, with no
startup, enable or launch behavior. `-Code` sends source directly to the server. Its `-Source file.cs`
compatibility path compiles an `InkboundQuery.Run()` probe locally against the active module snapshot
and uploads its DLL with the generation number; only that saved-probe path requires the .NET SDK and
.NET Framework 4.7.2 targeting pack. Existing `script/probes/` remain usable this way. The file mailbox
and `script/debug-game.ps1` remain available for specialized probe and input checks.

## HTTP routes

| Method | Route | Result or request body |
| --- | --- | --- |
| GET | `/health` | Protocol and frame, dispatched by Unity |
| GET | `/state`, `/tree` | State and optional accessible widget tree |
| GET | `/nav`, `/focus`, `/gui` | Accessible focus, native selection, native UI |
| GET | `/module` | Generation, timestamps, Harmony patches |
| GET | `/typeinfo?name=TYPE` | Loaded type matches and public members |
| GET | `/speech?since=N`, `/logs?since=N` | Speech or warning/error log with independent cursors |
| GET | `/screenshot` | Captured game-frame PNG path |
| POST | `/eval` | Plain C# or JSON `code`; compatibility: base64 `assembly` and `generation` |
| POST | `/wait?timeout=MS` | C# boolean expression; JSON also accepts `timeout` |
| POST | `/input` | JSON key, modifiers, holdMilliseconds |
| POST | `/type` | JSON text |
| POST | `/window` | JSON visibility: hidden or visible |
| POST | `/reload` | Reload installed module |

Requests have at most 8 KiB of headers and 2 MiB of body; use Content-Length, not chunked encoding.
The host ticker dispatches requests in LateUpdate; socket threads never access Unity state.
Shutdown closes sockets and cancels pending requests without waiting on Unity-thread jobs.
Session metadata and module compilation snapshots remain under
`BepInEx/config/InkboundAccess/debug/<pid>-<session>/`. HTTP metadata reports the fixed listener URL.
Speech records text sent to Prism, not proof of audible output. Logs capture the last 256 warnings,
errors and exceptions; speech has a separate 256-entry ring. Use cursors to collect new output.

## Module logging

The [Logging level setting](mod-settings.md#logging-level) controls the module's private BepInEx
source. It forwards filtered messages to the host and writes UTF-8 files under
`BepInEx/logs/InkboundAccess/`. Debug and Trace both use BepInEx Debug severity, so the dedicated
file includes details that the default BepInEx disk filter omits. Host and Unity logging keep their
own filters. The HTTP warning and error history remains separate from verbose output.

Warnings and errors flush immediately. Other messages flush about once per second and on module
shutdown. Identical warnings and errors are suppressed within five-second windows, tracking up to
256 distinct messages per window. UI, screen lifecycle and event processing report ticks lasting
at least 50 ms at Debug or Trace. If the file becomes unavailable, BepInEx reports the failure
and continues receiving messages.

Run `script/test-mod-settings.ps1` against the installed module to check the dropdown, cumulative
thresholds, suppression, speech privacy and file rollover. For a live check, switch levels in
Mod Settings, return to the title menu and verify that idle frames do not keep adding messages.

## Verification and logs

`script/test-devserver.ps1` checks socket transport, game-thread dispatch, authentication compatibility,
Origin rejection, deferred waits, expiry and shutdown without launching or controlling the desktop.
`script/probes/VerifySpeechInterrupts.cs` verifies interruption requests using isolated fixtures and
suppressed Prism output; audible pacing requires a separate listening check.

Full logs: `<game>/BepInEx/LogOutput.log` and
`%USERPROFILE%/AppData/LocalLow/Shiny Shoe/Inkbound/Player.log`.
A `<game>/preloader_*.log` indicates a BepInEx startup crash. See [audio](audio.md) for backend checks.
Stop only a development session you launched for testing with `Stop-Process -Name Inkbound`.
Leave the player's existing session running unless they authorize stopping it.

The Debug host restores Roslyn 4.8.0 and its NuGet dependencies. Compatibility binaries in
`third_party/roslyn/` come from .NET SDK 10.0.404's net461 runtime support: netstandard and
six framework facades, plus the IncrementalHash implementation. ValueTuple 4.5.0 and
RuntimeInformation 4.3.0 provide types stripped from this Unity runtime. Their implementation
assemblies are loaded before Roslyn initialization because Mono caches failed facade forwards.
They remain beside the plugin and do not replace the game's BCL or TLS compatibility patch.
