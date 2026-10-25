# Repository layout and architecture

| Path | What it holds |
| --- | --- |
| `src/InkboundAccess/` | Mod source (net472 BepInEx plugin) |
| `src/InkboundAccess/assets/locale/` | Mod strings per language (`en-US/ui.json`); the mod follows the game's language and falls back to English |
| `src/InkboundAccess/native/` | `prism.dll` (x64, self-contained) and its licenses; deployed next to the plugin |
| `src/InkboundAccess/Audio/` | miniaudio backend and tagged sound manager ported from Dos2Access |
| `src/InkboundAccess/assets/audio/` | 33 cue files, grouped by sound tag |
| `native/miniaudio/` | Native C bridge and vendored miniaudio 0.11.25 with Ogg Vorbis support |
| `decompiled/` | Game source decompiled with ILSpy (not committed; regenerate it) |
| `scripts/decompile.ps1` | Regenerates `decompiled/` from the installed game |
| `scripts/install-bepinex.ps1` | Installs BepInEx and the unstripped core libs into the game |
| `scripts/deploy.ps1` | Builds and installs the mod directly into the game |

## Mod structure

- `src/InkboundAccess/`: the mod (net472). `Plugin.cs` is the entry point (startup order matters); `Ticker.cs`
  drives per-frame work and shutdown.
  - `Speech/`: Prism bindings and the `ScreenReader` wrapper.
  - `Audio/`: miniaudio worker/backend, disposable sounds, tagged cue catalog and positional sound manager.
    Use `Plugin.Audio` on the game thread; cue definitions and files live in `AudioSounds` and `assets/audio/`.
  - `Localization/`: `LocalizationManager` (follows the game's selected locale), `Loc.T` for the "ui" table,
    `Message` for deferred/composed strings.
  - `Input/`: `ModInput` intercepts keyboard events from the Input System, swallows keys the mod claims, emits
    `InputEvent`s and handles repeats. Game actions (`RegisterGameAction`) are remappable through
    `BepInEx/config/InkboundAccess/InputBindings.json`.
  - `UI/`: port of the Dos2Access UI manager. `UIManager` keeps a layered queue of root widgets, the focus path,
    input dispatch along it and focus announcements; `Widget` and `Widgets/` (lists, panels, dialogs, menus,
    dropdowns, trees, tabs, grids, tables, sliders).
  - `Events/EventSource.cs`: widget-level events with Before/After phases, `Prevent` and `StopPropagation`.
  - `Screens/`: one class per game screen that builds widgets from game state. `GameViewScreen` is the
    bottom root.
  - `Json.cs`: small JSON reader for mod data files.
- `src/InkboundAccess/assets/locale/<code>/<table>.json`: mod strings, deployed next to the DLL.
- `decompiled/`: ILSpy output of the game. Read-only reference, git-ignored, regenerate with `scripts\decompile.ps1`.
  Game code is in `decompiled/Assembly-CSharp/`, mostly the `ShinyShoe` namespace. UI, TMP, Input System and
  Localization are decompiled next to it.
- `scripts/`: `decompile.ps1`, `install-bepinex.ps1` and `deploy.ps1`, all take `-GameDir`.

## Runtime

The game runs on Unity 2021.3.29 (Mono). `Assembly-CSharp` is referenced publicized, so private members compile.
  Most game code is under the `ShinyShoe` namespace.
