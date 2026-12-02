# Live development and testing

Build and install with `scripts\deploy.ps1`, then launch an opt-in debug session:

The script enables the opt-in development server and asks Steam to launch Inkbound. Always launch
through Steam; directly starting the executable has failed Steam locale initialization in debug runs.
For live native-state queries without a saved probe, use the [HTTP development server](dev-server.md).

```powershell
.\scripts\debug-game.ps1 -Start
.\scripts\debug-game.ps1 -Command tree
.\scripts\debug-game.ps1 -Command key -Key DownArrow
.\scripts\debug-game.ps1 -Command key -Key Enter
.\scripts\debug-game.ps1 -Command wait -WaitForRoot settings
.\scripts\debug-game.ps1 -Command speech -Since 0
.\scripts\debug-game.ps1 -Command logs -Since 0
.\scripts\debug-game.ps1 -Command window -Visibility visible
.\scripts\debug-game.ps1 -Command window -Visibility hidden
.\scripts\debug-game.ps1 -Command probe -ProbeSource .\scripts\probes\InspectGame.cs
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

`scripts/probes/VerifySpeechInterrupts.cs` checks queued readouts and focus announcements, one silence
per bound key-down, and no silence on repeats, key-up or unbound/disabled/unavailable actions. It also
checks release activation and bubbling through multiple scopes. It temporarily intercepts Prism output
and stop calls, sends no output to the screen reader, and restores its patches and UI manager afterward.
It verifies interruption requests, not audible output.

The bridge starts when `INKBOUND_ACCESS_DEBUG=1` is inherited at launch or the development-server
startup marker is present. `-Start` enables the persistent marker and background mode before
launching through Steam. Use `scripts/dev-game.ps1 -Disable` while closed to restore normal launches.
The mailbox requests and atomic responses live under
`BepInEx\config\InkboundAccess\debug\<pid>-<session>`. Treat write access there as permission to run
code inside the game. Marker-enabled sessions also have an authenticated loopback HTTP listener;
see [development server](dev-server.md). `state` reports the game's background-update setting; keep the game active
if it pauses updates when unfocused. Close debug sessions when finished:

```powershell
Stop-Process -Name Inkbound
```

## Log files

Logs: `<game>\BepInEx\LogOutput.log` for the mod and `%USERPROFILE%\AppData\LocalLow\Shiny Shoe\Inkbound\Player.log`
  for Unity.
A `<game>\preloader_*.log` file means BepInEx crashed before loading plugins.

See [audio-testing.md](audio-testing.md) for audio backend checks.
