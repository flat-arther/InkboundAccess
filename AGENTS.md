# Working instructions

- Work on the `beta` branch. When the user requests wrapup, review and commit the completed work on `beta`. Merge into `main` only when the user explicitly requests it.
- Read [README.md](README.md) for the repository overview and [docs/architecture.md](docs/architecture.md) for source layout.
- Keep topic documentation in `docs/`, with one Markdown file per topic. Combine a topic's implementation, testing and audit documentation in that file rather than maintaining separate guides. Keep `README.md` as an overview and `AGENTS.md` as instructions only. Keep the player-facing changelog at root `changelog.md`.
- Update [docs/devlog.md](docs/devlog.md) when making development changes. Group all changes for a date under one `## YYYY-MM-DD` header, with `###` topic headings. Keep dates newest first. Record actual work and verification; do not invent past history.
- Keep developer tools in `tools/`, downloaded libraries and vendored sources in `third_party/`, and scripts in `script/`. Root `deploy.ps1` is the only script exception. Store documentation CSV evidence in `docs/data/`. Write text as UTF-8 and check changed documentation for garbled characters.
- Maintain a concise, player-facing [changelog](changelog.md), using past tense for the change verb (Added, Changed, Fixed, etc.) while describing current behavior in present tense. Order categories `Added`, `Changed`, then `Fixed`; omit empty categories and include removals under `Changed`. When the user asks to wrap up, add the completed player-visible changes to `Unreleased`; merge similar entries and replace older entries that conflict with the final behavior. Only edit `Unreleased` during development; released sections are immutable.
- Describe player-visible behavior in the changelog; omit referenced project names and implementation provenance.
- Increment the SemVer version only when the user requests merging and pushing to `main`, including `fullsend`. At that point, assign the appropriate version and date to the accumulated Unreleased changes, retain an empty `Unreleased` section, and keep the plugin and project versions in sync. Wrapup and other development work keep entries in `Unreleased` without changing versions.
- Document every added or rebound player control in its relevant topic under `docs/` in the same change.
- Preserve startup order in `src/Core/Plugin.cs`; use `src/Core/Ticker.cs` for per-frame work and shutdown.
- Use `Plugin.Audio` on the game thread; define cues in `AudioSounds` and place cue files in `assets/audio/`.
- Add game screens under `Screens/` using the shared widget system. Keep `GameViewScreen` as the bottom root.
- Prefer accessible interaction as soon as authoritative data is ready, without waiting for visual
  animations, videos or presentation timers when they are not required for the action. Preserve real
  loading, transaction, eligibility and modal locks. Retire unfinished intro callbacks safely before
  selection, reroll or closure so they cannot affect a closed or replacement UI; preserve required
  native completion bookkeeping exactly once. Keep visual animations where they can run independently.
- Refresh mounted UIs in place: retain the root and unaffected widgets, update only changed text,
  state or subtrees. Use `CaptureFocus`/`RestoreFocus` (or `ReplaceChildren`) when replacing
  controls within a mounted UI, not for ordinary screen closure or unchanged controls.
  Use stable focus keys, restore equivalent controls silently, and never steal focus from another
  root. An overt refresh (a result of the player's action, such as a reroll, filter or purchase)
  announces where focus lands when the focused control was replaced by a different one; this is the
  `ReplaceChildren`/`RestoreFocus` default. Pass `announce: false` only for background refreshes
  the player is not meant to notice. Do not unmount/remount a UI to refresh it; remove roots only
  for actual closure, destruction or replacement of the native visual. Reference the focus restoration in
  `D:\games\Accessibility-mod-template\Accessibility-Mod-Template\src\UI\uiManager\CAIUIScreenManager.lua`.
- The UI manager owns queue transitions and remembered focus paths. When a root closes or hides,
  let the manager select the next root, descend its remembered path and announce once. Do not
  capture an underlying screen's focus on opening or silently refocus it on closing. Tree collapse
  likewise changes visibility and lets the manager repair focus once; do not silently move focus
  and then focus the same control again for speech. Use `Refocus` only for an intentional reread.
- Drive UI content refresh and root lifecycle notifications from authoritative game state changes
  and native refresh events. Hidden and Enabled are live predicates read by focus/navigation and
  activation/input, not cached availability snapshots. Do not poll predicates or rebuild screens
  per frame to discover changes; retain real loading, modal and transaction locks.
- When building a UI, never disable its containers (panels, lists, trees, tab pages, dialogs); a
  disabled container blocks navigation into it. Disable the individual activatable controls instead,
  so navigation and reading stay available. Express loading, modal and transaction locks on those
  controls (lock a tab through `TabControl.GetTab`). A disabled control still disables its children,
  and a disabled tree row still expands for inspection.
- Prime the intended tab and build its page before mounting a UI. For direct links, prepare
  the target's ancestors and pass its focus key or widget to `UIManager.Add`; the first
  focus announcement must land on the requested control, without an intermediate tab stop.

## Build, run, verify

- Protect the user's desktop and screen reader: do not steal focus or send synthetic input to the real desktop
  during background testing. If the user is playing, wait for them to hand control over before launching,
  stopping or driving the game.
- Keep a running game open when the change can be hotloaded. For managed mod code and assets, check
  `.\script\dev-game.ps1 -Command health` for an active dev session. Build and install with
  `.\deploy.ps1 -ModuleOnly`, reload at a safe point with `.\script\dev-game.ps1 -Command reload`,
  and verify the loaded generation with `.\script\dev-game.ps1 -Command module`. See [the hotload workflow](docs/debugging.md).
  If the dev server is unavailable, a module-only deployment can prepare the update for the next launch.
  Ask for a restart only when the change requires one or when immediate live activation is needed and hotloading is unavailable.
- For host, native library or other changes that require a restart, use `.\deploy.ps1` with the game closed.
  It checks for BepInEx and honors `GamePath.user.props` by default, or accepts `-GameDir`, `-Configuration` and `-NoRestore`.
  A plain `dotnet build` from the repo root also performs a full deployment to `<game>\BepInEx\plugins\InkboundAccess\`
  and requires the game to be closed.
- Every build must install directly into the game. Do not override `PluginDir` to stage locally. If deployment
  is blocked, report the blocker; a staged build does not fulfill the build/install request.
- Override the game directory in `GamePath.user.props` when needed; it defaults to `C:\Program Files (x86)\Steam\steamapps\common\Inkbound`.
- Launch Inkbound through Steam, including development sessions; do not launch `Inkbound.exe` directly.
- For arbitrary live game-state queries use `script\dev-game.ps1 -Command eval -Code 'return ...;'`.
  Enable the server while closed with `-Enable`, then launch from Steam. See `docs/debugging.md`.
- Prefer live queries through `script\dev-game.ps1`; `-Start -Background` requests a Steam debug launch.
  The existing `script\debug-game.ps1` also provides `state`, `tree`, `key`, `text`, `speech`, `logs` and `probe`.
  Bring the window to the foreground only when screenshots or physical
  keyboard/mouse testing require it, using Computer Use. The bridge is opt-in and runs commands on Unity's thread.
  Debug launches automatically hide the game's own window. Keep it hidden for background work; do not minimize it.
  Use `-Command window -Visibility visible` for screenshots or foreground input, then `-Visibility hidden` afterward.
  Check `state.windowVisibility` and `state.windowFocused` when verifying background behavior.
- Wait for actual state changes rather than fixed sleeps: e.g. `-Command key -Key Enter -WaitForRoot settings`,
  or `-Command wait -WaitForFocus mainmenu:play`. Use `-Since` with `speech`/`logs` to collect new output.
- Check results in `<game>\BepInEx\LogOutput.log` (mod/BepInEx) and
  `%USERPROFILE%\AppData\LocalLow\Shiny Shoe\Inkbound\Player.log` (Unity, exceptions).
  A `<game>\preloader_*.log` file means BepInEx crashed before loading plugins.
- Stop Inkbound with `Stop-Process -Name Inkbound` when you finish a development session you launched for testing.
  Leave the user's existing session running unless they authorize stopping it.

## Writing mod code

- Find the game behaviour in `decompiled/` first, then patch with Harmony. `Plugin.Harmony.PatchAll` picks up
  `[HarmonyPatch]` classes in the assembly automatically.
- Access private game members directly through the publicized `Assembly-CSharp` reference; avoid unnecessary reflection.
- Access game objects, game APIs and UI on the game thread. Marshal background work back to that thread
  before accessing game state.
- Do not retain native pooled `Components` objects after a callback. Their fields are cleared on release.
  Capture the needed service/read-only references independently and refresh them from current local events.
- Speak with `ScreenReader.Say(text)`. It goes to speech plus braille. Keep messages short and put the
  important word first. Readouts never request interruption, including focus announcements and action feedback.
  Silence the screen reader once before new readouts only when the player's initial key-down triggers a bound
  action (including actions activated on release). Never silence on key repeat, key-up, unbound keys or
  background updates. Keep this policy in shared input dispatch, not individual speech calls.
- Every mod-authored spoken string goes through `Loc.T("key", new { arg })` with the key in
  `assets/locale/en-US/ui.json`. Preserve game-provided wording; no hard-coded English in speech.
- Use native localized labels, descriptions and wording whenever the game supplies suitable text.
  Do not invent or copy UI text into the mod locale when native text can cover it, unless the user
  explicitly requests different wording. Mod labels are appropriate for genuinely unlabeled
  controls and accessibility-only actions/instructions; check native controls and localization first.
- Use the game's player-facing terminology in all new localization, never internal code names (for example,
  aspects, bindings and Will, rather than classes, abilities and mana). Recheck this when redoing the aspect screen.
  Format text icons through the shared localized `GameIcons` catalog; extend that catalog for reuse across screens.
- Compose speech with localized templates and the existing `Message` operations. Do not introduce another
  joining helper or assemble sentences with ad hoc punctuation.
- When concatenating separate player-facing parts (distinct facts or readout lines), separate them with
  newlines (`\n`), not periods or commas. Do not split one sentence across lines: a localized template
  may phrase a single fact with commas, e.g. "Line 5 meters, 1.5 wide". Preserve punctuation already
  present in game-provided text.
- Game state and game events come from the game's own systems (`ScreenSystem`, GameFsm states, `Signal<T>`,
  ECS events), hooked with Harmony. `EventSource` is only for the mod's widget tree.
- Accessible UI is built as widgets added to `UIManager.Instance`; don't call `ScreenReader.Say` for anything the
  focus model can announce.
- Model each screen explicitly with controls in player-sensible order. Read labels, state and available actions
  from game objects and activate through game handlers. Do not derive functionality from OCR, rendered-text
  positions or fixed screen coordinates. Game state remains authoritative; the mod owns accessible focus and navigation.
- Keep stable entity IDs for long-lived selections and resolve them against current game state before use.
  Validate cached Unity objects after screen changes, despawns and scene transitions.
- Keep shared widget defaults intact. Do not override `Transparent` when creating screen widgets unless the
  user explicitly requests it; shared defaults such as transparent dialog button rows are intentional.
- Log through `Plugin.Log`, not `Debug.Log`.
- Patches must not throw into game code. Wrap risky postfix logic in try/catch and log.
- Attribute-based Harmony targets must be declared on the specified type. `nameof` also accepts inherited
  methods, but Harmony's declared-method lookup does not. Validate targets against the actual declaring type.

## Compatibility rules

- The game ships stripped `mscorlib`, `System`, `System.Core` and `Mono.Security`. BepInEx only runs because
  `doorstop_config.ini` points `dll_search_path_override` at `BepInEx\UnstrippedLibs`. Don't remove that.
- Unstripped `System`/`Mono.Security` need the UnityTLS selection patch in `Core/TlsCompatibility.cs` for
  managed HTTPS and WebSockets. Preserve it when updating the runtime libraries.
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
- Rebuild native audio changes with `script\build-miniaudio.ps1`, then deploy. Vendored miniaudio 0.11.25
  and stb_vorbis live in `third_party/miniaudio/`; the included x64 DLL uses a static CRT.

## Repository skills

- Use the repo-local skills under `.agents/skills/` when their workflow is requested: [fullsend](.agents/skills/fullsend/SKILL.md), [fullstop](.agents/skills/fullstop/SKILL.md), and [wrapup](.agents/skills/wrapup/SKILL.md).
