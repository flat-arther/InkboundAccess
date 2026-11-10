# Working instructions

- Read [README.md](README.md) for the repository overview and [docs/architecture.md](docs/architecture.md) for source layout.
- Keep topic documentation in `docs/`, with one Markdown file per topic. Keep `README.md` as an overview and `AGENTS.md` as instructions only.
- Update [docs/devlog.md](docs/devlog.md) when making development changes. Record actual work and verification; do not invent past history.
- Maintain a concise, player-facing [changelog](docs/changelog.md) using Keep a Changelog categories and Semantic Versioning. When the user asks to wrap up, add the completed player-visible changes to `Unreleased`; merge similar entries and replace older entries that conflict with the final behavior. Only edit `Unreleased` during development; released sections are immutable. On release, assign the appropriate SemVer version and date, retaining an empty `Unreleased` section. Keep the plugin and project versions in sync.
- Preserve startup order in `src/Core/Plugin.cs`; use `src/Core/Ticker.cs` for per-frame work and shutdown.
- Use `Plugin.Audio` on the game thread; define cues in `AudioSounds` and place cue files in `assets/audio/`.
- Add game screens under `Screens/` using the shared widget system. Keep `GameViewScreen` as the bottom root.

## Build, run, verify

- Build and install directly with `.\scripts\deploy.ps1`; it checks that the game is closed and BepInEx is present.
  It honors `GamePath.user.props` by default, or accepts `-GameDir`, `-Configuration` and `-NoRestore`.
- Run `dotnet build` from the repo root when using the build command directly. It builds and copies the DLL, PDB and `prism.dll` to
  `<game>\BepInEx\plugins\InkboundAccess\`. Close the game first, or the copy fails on the locked DLL.
- Every build must install directly into the game. Do not override `PluginDir` to stage locally. If deployment
  is blocked, report the blocker; a staged build does not fulfill the build/install request.
- Override the game directory in `GamePath.user.props` when needed; it defaults to `C:\Program Files (x86)\Steam\steamapps\common\Inkbound`.
- Launch with `<game>\steamclient_loader.exe` (working dir = game dir), not `Inkbound.exe` directly.
- Prefer background testing through `scripts\debug-game.ps1 -Start`. Use its `state`, `tree`, `key`, `text`,
  `speech`, `logs` and `probe` commands. Bring the window to the foreground only when screenshots or physical
  keyboard/mouse testing require it, using Computer Use. The bridge is opt-in and runs commands on Unity's thread.
  Debug launches automatically hide the game's own window. Keep it hidden for background work; do not minimize it.
  Use `-Command window -Visibility visible` for screenshots or foreground input, then `-Visibility hidden` afterward.
  Check `state.windowVisibility` and `state.windowFocused` when verifying background behavior.
- Wait for actual state changes rather than fixed sleeps: e.g. `-Command key -Key Enter -WaitForRoot settings`,
  or `-Command wait -WaitForFocus mainmenu:play`. Use `-Since` with `speech`/`logs` to collect new output.
- Check results in `<game>\BepInEx\LogOutput.log` (mod/BepInEx) and
  `%USERPROFILE%\AppData\LocalLow\Shiny Shoe\Inkbound\Player.log` (Unity, exceptions).
  A `<game>\preloader_*.log` file means BepInEx crashed before loading plugins.
- Stop the game with `Stop-Process -Name Inkbound` when done.

## Writing mod code

- Find the game behaviour in `decompiled/` first, then patch with Harmony. `Plugin.Harmony.PatchAll` picks up
  `[HarmonyPatch]` classes in the assembly automatically.
- Access private game members directly through the publicized `Assembly-CSharp` reference; avoid unnecessary reflection.
- Speak with `ScreenReader.Say(text, interrupt)`. It goes to speech plus braille. Keep messages short, put the
  important word first, and use `interrupt: false` for messages that must not cut off the previous one.
- Every spoken string goes through `Loc.T("key", new { arg })` with the key in
  `assets/locale/en-US/ui.json`. No hard-coded English in speech.
- Game state and game events come from the game's own systems (`ScreenSystem`, GameFsm states, `Signal<T>`,
  ECS events), hooked with Harmony. `EventSource` is only for the mod's widget tree.
- Accessible UI is built as widgets added to `UIManager.Instance`; don't call `ScreenReader.Say` for anything the
  focus model can announce.
- Keep shared widget defaults intact. Do not override `Transparent` when creating screen widgets unless the
  user explicitly requests it; shared defaults such as transparent dialog button rows are intentional.
- Log through `Plugin.Log`, not `Debug.Log`.
- Patches must not throw into game code. Wrap risky postfix logic in try/catch and log.
- Attribute-based Harmony targets must be declared on the specified type. `nameof` also accepts inherited
  methods, but Harmony's declared-method lookup does not. Validate targets against the actual declaring type.

## Compatibility rules

- The game ships stripped `mscorlib`, `System`, `System.Core` and `Mono.Security`. BepInEx only runs because
  `doorstop_config.ini` points `dll_search_path_override` at `BepInEx\UnstrippedLibs`. Don't remove that.
- Unstripped `System`/`Mono.Security` can break HTTPS. The community InkboundModEnabler patches
  `MonoTlsProviderFactory.CreateDefaultProviderImpl` for this. Not needed so far; port it if online features fail.
  We do not use the InkboundModEnabler plugin itself.
- Prism text must be UTF-8; `Speech/Prism.cs` converts by hand because net472 can't marshal UTF-8 strings.
  Only the Prism functions the mod uses are bound; add more from Prism's `prism.h` as needed.
- Prism picks its backend once at startup. Call `ScreenReader.SelectBackend()` to re-pick, e.g. after a screen
  reader is started mid-game.
- Don't use the game's `Newtonsoft.Json`: against the unstripped BCL its `JObject` fails to load, and
  `JsonConvert` pulls in the stripped `System.Data`, which breaks the game's QuantumConsole. Use `Json.Parse`.
- `UnityEngine.InputSystem.InputBinding` clashes with ours; files that import both alias
  `using InputBinding = InkboundAccess.Input.InputBinding;`.
- Don't edit files in `decompiled/`; they're overwritten on regeneration.
- Rebuild native audio changes with `scripts\build-miniaudio.ps1`, then deploy. Vendored miniaudio 0.11.25
  and stb_vorbis live in `native/miniaudio/vendor/`; the included x64 DLL uses a static CRT.

## Repository skills

- Use the repo-local skills under `.agents/skills/` when their workflow is requested: [fullsend](.agents/skills/fullsend/SKILL.md), [fullstop](.agents/skills/fullstop/SKILL.md), and [wrapup](.agents/skills/wrapup/SKILL.md).
