# Repository layout and architecture

| Path | What it holds |
| --- | --- |
| `src/` | Mod source and BepInEx host (net472) |
| `assets/locale/` | Mod strings per language (`en-US/ui.json`); the mod follows the game's language and falls back to English |
| `third_party/prism/` | `prism.dll` (x64, self-contained) and its licenses; deployed next to the plugin |
| `third_party/loadstar/` | Pinned x64 Loadstar library, .NET companion and licenses |
| `src/Audio/` | Tagged sound manager and Loadstar mixer |
| `assets/audio/` | Cue files grouped by sound tag, including independent hazard and wall tone banks |
| `tools/` | ILSpy tool manifest, AssetRipper and SharedDataDecoder; local captures in ignored `local/` |
| `script/` | Setup, extraction, build, diagnostics and test runners; historical helpers in ignored `local/` |
| `tests/` | Check source and project files |
| `docs/data/` | CSV inventories and audit evidence |
| `decompiled/` | Game source decompiled with ILSpy (not committed; regenerate it) |
| `decompiled/assets/` | Extracted Unity assets and decoded gameplay definitions (generated, not committed) |
| `script/decompile.ps1` | Regenerates `decompiled/` from the installed game |
| `script/install-bepinex.ps1` | Installs BepInEx and the unstripped core libs into the game |
| `deploy.ps1` | Installs missing runtime prerequisites, then builds and installs the mod |
| `script/build.ps1` | Internal build/install helper used by root deployment |

## Mod structure

- `src/Host/`: the BepInEx entry point, persistent Unity ticker, module loader and diagnostic session.
- `src/`: the reloadable mod (net472). `src/Core/Plugin.cs` owns mod startup, and
  `src/Core/Ticker.cs` owns mod updates and shutdown. Each loaded generation has its own Harmony
  methods and static state. The host keeps the debug session connected across module replacements.
  During a reload, `Diagnostics/ReloadState` reads the current game screen registry and uses
  each adapter's normal registration path to rebuild accessible controls around the live run.
  - `Speech/`: Prism bindings and the `ScreenReader` wrapper.
    Native availability callbacks set an atomic flag; the ticker handles output changes on the game
    thread. Backend-specific voice/rate/volume preferences are exposed in [Mod Settings](mod-settings.md).
  - `Audio/`: Loadstar playback and sonar, tagged cue catalog and positional sound manager.
    Use `Plugin.Audio` on the game thread; cue definitions and files live in `AudioSounds` and `assets/audio/`.
    `Exploration/HazardAudioSystem` owns independent inside/outside guidance and the inside bed.
    `HazardField.TryClosestClear` finds the default single exit using analytic ray crossings and bearing refinement.
    `Exploration/HazardReadout` reuses that union and search for Space/Shift+Space outside aiming and Z/Shift+Z at the cursor; `HazardField.Count`
    gives the overlap depth for the one-fewer-hazard step.
    `HazardExitSearch` keeps copied clear-area identities for the optional sweep and points directly at their entries, without
    obstacle checks; `HazardNavigation` scopes native navmesh
    queries and collision checks to one tick, including current arena and movement limits.
    `ScannerMovement` follows validated routes using native movement input; `TravelNavigation`
    scopes cross-mesh surface queries and object/zone approaches. `TravelMesh` imports copied
    native polygons and directed crossings for Loadstar corridor and funnel queries. It retries
    obstructed routes through portal midpoints. The follower checks each movement command,
    looks ahead for obstructions and replans on the mesh. `NavigationCollision` shares exact filtered
    character-width sweeps with hazard guidance. See [Movement](movement.md).
    `CursorNavigation` reuses continuous surface checks to clip inspection movement at walls
    and floor edges without treating units and pickups as cursor obstacles.
  - `Localization/`: `LocalizationManager` (follows the game's selected locale), `Loc.T` for the "ui" table,
    `Message` for deferred/composed strings.
    Unity initialization and selected-locale notifications reload the mod tables without a frame poll.
  - `Input/`: `ModInput` intercepts keyboard events from the Input System, swallows keys the mod claims, emits
    `InputEvent`s and handles repeats. Game actions (`RegisterGameAction`) are remappable through
    `BepInEx/config/InkboundAccess/InputBindings.json`.
  - `UI/NodeAdapter.cs` connects NodeUI to the game thread, localization, Prism, audio,
    preferences, review buffers, clipboard, key names and input. The independent NodeUI repository
    targets .NET Standard 2.0 and .NET 10. Inkbound builds the pinned project in
    `third_party/NodeUI/` as a separate .NET Standard DLL. The module uses only public APIs.
    Changes to NodeUI require a full deployment and game restart. The host adapter in `UI/Keyboard/` maps
    Unity key transitions to widget actions and supplies shortcut help and capture.
    To update from a committed checkout run `script/update-nodeui.ps1 -Repository ../NodeUI`.
    The pinned revision is recorded in `third_party/NodeUI/REVISION`. Edit the upstream repository
    first. Build and run its tests and Native AOT consumer before updating the pin.
    The updater copies the MIT license into `NodeUI.txt` for deployment under `native/LICENSES/`.
    The DLL uses the pinned revision for build metadata. Run `script/test-host-compatibility.ps1`
    after a full deployment to verify that module-only builds reject a changed host or NodeUI DLL
    and still work after unrelated Inkbound commits.
    Diagnostics include the effective focus key, checked, expanded, selected and busy states.
    The Interface review buffer and shared focus text include state alongside the display value.
    `UIManager` keeps a layered queue of root widgets, the focus path,
    input dispatch along it and focus announcements; mounted widgets validate IDs against its live registry,
    while detached roots maintain their own ID dictionaries. Lists and trees define navigation
    and spoken roles. Individual rows can expand inline or open a submenu independently of
    their checked and selected states.
    Mounted screens refresh in place with scoped focus restoration; see [UI refresh](ui-refresh.md).
    `Screens/ScreenLifecycle` coalesces native lifecycle and button-state notifications on the game
    thread. `Screens/ScreenUpdates` connects native data refresh endpoints to affected adapters.
    The equipment adapter follows `UpdatePile` inside the native hand's change gate, avoiding
    the per-frame `UpdateAbilities` wrapper. Quest markers copy native visibility-event facts
    and localization keys rather than recomputing quest eligibility in periodic world scans.
    Predicates remain live; unrelated content updates do not reconcile global root ownership.
    `UIPreferences` provides per-role announcement gates and Civ-style navigation preferences;
    `TypeaheadSearch` ports Civ's matching, ranking and candidate providers; `TypeToFind` owns
    persistent queries and their focus/action lifecycle for lists, trees, grids and tables.
    See [Typeahead search](typeahead.md). `BindGameAction`
    resolves both player binding slots dynamically so mounted scopes follow rebinding immediately.
    `Screens/ScreenSceneCleanup` holds named menu-scene unloads until native screen destruction
    finishes, then reissues the unload through the ticker; see the same document for teardown order.
  - `third_party/NodeUI/EventSource.cs` supports existing widget-level events with Before/After phases, `Prevent` and `StopPropagation`.
    `GameEventLog` separately captures the native ordered queue before presentation scheduling; `EventJournal` aggregates
    copied facts into bounded session history. `Screens/EventLogScreen` supplies the Ctrl+L panel and
    filters. The Events buffer and panel independently include or omit descriptions. See [Events log](events-log.md).
    `EventTypes` supplies the shared category catalog. `EventDelivery` combines category and
    participant output levels; `EventOutputControls` builds mod settings delivery dropdowns. The Events
    panel uses independent checkboxes backed by session-only `EventViewFilters`. Log-only delivery
    does not enter automatic speech.
    `ChatNotices` routes native party level-ups, friendship increases, modifier activation and
    run-quest abandonment from chat presentation into Events with native wording and filters.
  - `Buffers/`: live read-only review sources, selection and global Alt navigation, owned by each
    UI manager. Typed source slots keep Player/Scanner/Navigation cursor first and Run details/Chat/Events
    last, with fixed Alt number-row selection independent of availability. Other sources include
    Interface, focused items and individual hazards. Scanner/cursor actions and UI focus events select sources;
    see [review buffers](buffers.md).
    `ReviewBuffer` supplies current lines. `BufferCollection` tracks the active line index,
    resets ordinary buffers to the first entry on selection, and lets the first vertical gesture after
    automatic selection read that entry before advancing. Manual selection reads it immediately.
    Chat and Events retain per-key positions and stable line identities, starting at the newest entry.
  - `Screens/`: one class per game screen that builds widgets from game state. `GameViewScreen` is the
    bottom root during gameplay, detached outside the native World state and its transitions.
    `ModTutorialScreen` adapts native events/state into the pure `Tutorials/LessonProgress`
    controller, with topic-specific dialogs, exit/combat progression and spoken objectives
    in ordinary Events history. `TutorialDialogContent` supplies separately readable
    rows and preserves mounted text widgets and focus during updates.
    `TutorialExplanations` owns the once-only tutorials, their acknowledgements and pending queue.
    `Tutorials/TutorialCatalog` defines their current IDs and priority. `TutorialText` supplies
    all tutorial text with current bindings. `CombatTutorials` checks for standing in ground hazards and
    ready critical charges. `HelpScreen` is Ctrl+M > Help, and `InputHelpScreen` handles Ctrl+H and Shift+F1,
    using input bindings collected by `UI/InputHelp`. See [Help and input bindings](help.md).
    `Diagnostics/TutorialTestProfile` supplies opt-in offline save isolation for fresh testing.
    See [Tutorials](tutorials.md) and [Tutorial testing](tutorials.md).
    `ModMenuScreen` opens the Ctrl+M list with Settings, Help, Audio glossary, Key bindings, View credits, Discord and Visit Patreon.
    `ModSettingsScreen` builds the settings tree, reset action, audio previews and gameplay chord capture.
    `NotificationScreens` observes passive banners and timed rewards for the Events log and adapts
    rewards requiring confirmation using shared dialogs; see [Notifications](notifications.md).
    `EquipmentHud` adds the binding/consumable/vestige/trinket tree alongside the gameplay View and owns
    number-key equipment activation. See [equipment HUD](equipment-hud.md).
    `PartyHud` follows Equipment with live member summaries and teammate builds; `LivePartyBuild`
    resolves current slots/data for descriptions and `PartyMenus` adapts member actions and
    invitations/matchmaking. See [Party HUD](party-hud.md).
    `TrackedQuests` supplies the local Party member's quest branch and O readout from native quest
    information. `Exploration/QuestMarkers` adds current quest/dialogue markers and native redirects
    to scanner/cursor collection. See [Objectives](objectives.md).
    `Exploration/WorldDescriptions` resolves authored descriptions of objects and rooms from current
    game data. See [World descriptions](world-descriptions.md).
    Draft adapters use `DraftReadContext` to retain read-only services independently of the game's
    pooled callback components; the context is refreshed on local draft/replacement opening events.
    `ItemPresentation` shares native card descriptions and set branches across draft, replacement
    and equipment adapters, taking explicit read context. `DraftReplacement` owns live native
    eligibility for the selected binding replacement.
    `DraftPresentation` separates data readiness from intro playback and retires pending intro
    callbacks before actions, closing or replacement data, preserving native completion bookkeeping.
    `DraftInput` retains outro-only playback gates in native input handlers; `DraftSubmission`
    holds one draft action until native layer bookkeeping completes and cancels obsolete requests
    from the ticker.
    `EquipmentSwapScreen` handles vestige/consumable replacement and vestige modification services through native inventory buttons,
    sharing the draft tree's set breakdown. See [item replacement](item-swap.md).
    `EndRunScreen` presents collapsed run-results branches and native action buttons, with
    auxiliary party and explicit-card views. See [run results](run-results.md).
    `RunStartScreen` presents the native run introduction as a dialog of text rows closed with Escape,
    with once-only intro bookkeeping. See [run-start summary](run-start.md).
    `RunConfigScreen` adapts Inkwell Dive Rank with leader-only Rank/Challenge dropdowns
    and one shared live read-only Details list. See [run configuration](run-config.md).
    `DailyChallengeDetailsScreen` presents the daily player-count preview, a read-only Details
    tree of paired loadouts, modifiers and books, and native Leaderboard/Close actions.
    `AspectPresentation` shares passive and starter-binding text with aspect selection.
    See [daily challenges](daily-challenge.md).
    `HudMenu` follows Party with native menu buttons, Chat, Events and the always-present final
    End turn status/button. `EmoteScreen` shares a direct list between gameplay/results;
    `CosmeticsScreen` supplies category trees of native slot dropdowns; `StoreScreen` adapts the
    Level Pass store as one catalogue tree and filters, with native visual previews and explicit
    purchase confirmation. `StoreCatalog` shares managed eligibility/label/price rules. See [HUD menu](hud-menu.md),
    [Emotes](emotes.md), [Cosmetics](cosmetics.md) and [Store](store.md).
    `CosmeticArtwork` adds static image descriptions directly to cosmetic, emote and store
    tooltips, including wide nameplates. See [Cosmetic artwork](cosmetic-artwork.md).
    `AugmentArtwork` maps native sprite addresses to shared binding descriptions for
    augment item buffers, following each card's requested/assigned image or its parent
    binding's preview image. See [Augment artwork](augment-artwork.md).
    Consumable artwork uses the existing `ItemBufferSources` equipment renderer and
    localized item-ID keys. Its full definition and image audit is recorded in
    [Consumable artwork](consumable-artwork.md).
    `PauseScreen` presents the Resume-first action list and network/build text; `CodeRedeemScreen`
    adapts the native redemption field and dialog actions. Escape bubbles from gameplay to the
    Game View panel when not aiming. See [Pause](pause-menu.md).
    `LogbookScreen` and its partial files combine seven native pages into five accessible tabs
    with trees, tables and flat lists. Quests includes Milestones; Progression includes Records.
    Accessible focus drives native paging; leaderboard requests use guarded continuous results.
    `KeywordCatalog` prepares and caches native keyword identities/names on localization/resource
    readiness events, before the Logbook is visited; row construction remains unchanged.
    See [Logbook](logbook.md).
    `StatDetailsScreen` adapts native player stats into an expanded category tree,
    with live formatted values and native tooltip explanations. F2 opens it through
    the menu button. See [Player stats](player-stats.md).
    `DesyncDialogScreen` presents native waiting/error text and mode-dependent actions
    in one shared dialog. See [Desync dialog](desync-dialog.md).
    `LoginQueueScreen` presents native queue status and Leave Queue in a shared dialog,
    with silent in-place position updates. See [Login queue](login-queue.md).
    `FeedbackScreen` adapts the native report editor, replay choice and submission/cancel
    actions, including F8 and desync reporting. See [Feedback](feedback.md).
    `ChatScreen` supplies the communication panel, native Local/Party sending, copied history,
    sender actions and six session history checkboxes. Its `ChatSettings` partial owns saved
    history/speech levels exposed in Ctrl+M > Settings, Announcements > Chat. `ChatPartyEvents` records copied
    roster changes and authoritative current-world party connection changes as mod-only System entries.
    Events settings appear
    alongside them under Announcements > Events. See [Chat](chat.md).
    `TrinketsScreen` groups the native catalogue into an equipped leaf, Unequipped
    and Locked branches alongside Favorites; GUID-based focus follows state changes.
    It uses native action callbacks, confirmation and UI sounds. See [Trinkets](trinkets.md).
  - `Combat/`: binding availability and targeting, outgoing previews, incoming turn forecasts,
    and cursor telegraph/hazard/aura inspection. Navigation and scanner code call this shared combat layer.
    `CharacterZones` samples actual character coverage independently of cursor placement and audio,
    reusing `CursorZones.Collect` and `RoomZones.At`. The native damage segment determines which
    nested band layers are active for speech and stacked hazard sounds. The one-fewer-hazard
    search clips each layer to the attack's footprint. `ZoneEntries` tracks On/Off batches
    independently of the single `ZoneLocation` environment. `ZoneDetails` supplies explicit
    character coverage, geometry and affected-unit readouts on Shift+Space outside targeting;
    cursor inspection retains its separate content-sensitive `ZoneTransitions` state.
    `TurnStatus` consumes real phase/completion changes for turn readouts and confirmed feedback;
    `TurnAnnouncementState` keeps copied identities for duplicate suppression and silent sync.
    The incoming forecast waits for the matching real turn entry. See [turns](turns.md).
    `BindingSimulation` captures copied native outcomes and cast consequences; immutable
    `BindingAim` identities reject stale results and `BindingReadState` holds pending read requests.
    `BindingPreview` coordinates these with cursor feedback. PreviewOutcome holds copied native
    damage/healing/shield/status facts; PreviewReadout groups
    completed results and compares stable entity IDs for concise in/out and outcome updates.
    `UnitNames` and `IdentityNames` supply shared object identities across scanner, cursor, forecasts,
    buffers and Events; unit numbers reset at combat end, other objects free theirs once gone. See [object names](object-names.md).
    `ThreatZones` supplies shared ground-hazard/enemy-area eligibility and geometry to audio,
    cursor inspection, scanner boundary entries and review buffers. Cast confirmation separates
    native external damage consequences from the binding's outgoing hits.
    Team-wide intents have no geometric shape and use separate scanner entries and `ThreatWarnings`
    notices. `TeamThreats` checks native action status/unlock gates and qualifies movement claims
    for filtered selection. `AuraZones` supplies native active/team/unlock/lifetime checks to all
    aura consumers. `TriggeredEffects` reads visible opposing-source status additions from cast
    and turn simulation, keeping them with consequences rather than outgoing binding recipients.
    `IncomingSpawns` shares current reinforcement-marker eligibility, stable generic identities
    and informational footprints across scanner/cursor/buffers and the final incoming-readout total.
    `ZoneShapeText` owns shared shape names and concise dimensions across targeting, scanner,
    enemy attacks and hazard buffers; dynamic geometry resolves through the native arena model.
  - `Core/`: plugin startup, per-frame work, shared text helpers, and the JSON reader.
  - `Diagnostics/`: the automatic Debug loopback HTTP server and diagnostic file bridge. Socket requests
    dispatch through the host ticker on Unity's thread; live C# queries expose native state through
    `DevContext`. See [development server](debugging.md).
  - `Localization/GameIcons.cs`: reusable localized TMP icon formatting, run by `TextUtil` before rich-text
    stripping; `assets/text-icons.json` references audited native label keys and preserves token/stat context.
    See [text formatting](text-formatting.md).
  - `Core/Json.cs`: small JSON reader for mod data files.
- `assets/locale/<code>/<table>.json`: mod strings, deployed next to the DLL.
- `decompiled/`: ILSpy output of the game. Read-only reference, git-ignored, regenerate with `script\decompile.ps1`.
  Game code is in `decompiled/Assembly-CSharp/`, mostly the `ShinyShoe` namespace. UI, TMP, Input System and
  Localization are decompiled next to it.
  `source-inputs.json` records the installed assembly hashes and regeneration time for checking stale output.
  `assets/definitions/` contains decoded gameplay data; `assets/unity/ExportedProject/Assets/` contains
  reconstructed Unity scenes, prefabs, localization, textures and other supported assets.
- `script/`: setup, extraction, diagnostics and check runners. Root `deploy.ps1` builds and installs;
  `-ModuleOnly` supports a running host. See [setup](setup.md).

## Runtime

The game runs on Unity 2021.3.29 (Mono). `Assembly-CSharp` is referenced publicized, so private members compile.
  Most game code is under the `ShinyShoe` namespace.

## Developer tools and generated files

`script/decompile.ps1` restores ILSpy from `tools/.config/dotnet-tools.json` and runs it
with `tools/` as the working directory. To invoke ILSpy manually, change into `tools/` first.

`script/extract-assets.ps1` exports native shared data with `script/export-shared-data.ps1`,
decodes it using the source project in `tools/SharedDataDecoder/`, and runs AssetRipper from
`tools/AssetRipper/AssetRipper.GUI.Free.exe`. AssetRipper's downloaded application and archive
are local, ignored files; on another checkout, extract the application into that directory.
Extraction writes generated reference material under `decompiled/assets/`.

`tools/local/` preserves captures, audit results, save backups and scratch diagnostics. Historical
PowerShell/Python authoring helpers live in ignored `script/local/` with their original topic
subdirectories. Supported scripts live directly in `script/`; C# live probes live in `script/probes/`.
Generated outputs, tool downloads and build intermediates are ignored; tool source and manifests,
third-party runtime DLLs, vendored sources and their licenses are versioned.
