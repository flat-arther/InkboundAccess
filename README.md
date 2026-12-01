# Inkbound Access

A BepInEx 5 mod that makes Inkbound playable for blind players. Speech and braille go through
[Prism](https://github.com/ethindp/prism) (v0.18.3), supporting NVDA, JAWS and other screen readers,
with SAPI/OneCore fallback when none is running.

The mod targets Unity 2021.3.29 (Mono) and .NET Framework 4.7.2. It provides accessible menus,
keyboard controls, world scanning, navigation, and audio feedback.

## Repository

| Path | Contents |
| --- | --- |
| `src/` | BepInEx plugin source, project file, and native runtime libraries |
| `assets/` | Localization, audio cues, and scanner data |
| `native/miniaudio/` | Native audio bridge and vendored sources |
| `deploy.ps1` | Installs the required mod runtime, then builds and deploys the mod |
| `scripts/` | Setup, decompilation, build, deployment, and debugging tools |
| `tests/Audio/` | Standalone audio backend checks |
| `decompiled/` | Generated game source and extracted assets for reference |
| `.agents/skills/` | Repository workflows for committing, reviewing, and pushing changes |
| `docs/` | Topic documentation and development log |
| [AGENTS.md](AGENTS.md) | Instructions for working in this repository |

## Documentation

- [Changelog](docs/changelog.md)
- [Setup and deployment](docs/setup.md)
- [Repository layout and architecture](docs/architecture.md)
- [Help and input bindings](docs/help.md)
- [UI refresh and focus restoration](docs/ui-refresh.md)
- [Live development and testing](docs/debugging.md)
- [HTTP development server and live C# queries](docs/dev-server.md)
- [Frame hitch investigation and performance probes](docs/performance.md)
- [Runtime compatibility](docs/compatibility.md)
- [Keyboard input and remapping](docs/input.md)
- [Tutorial lessons and explanations](docs/tutorials.md)
- [The Atheneum hub](docs/atheneum.md)
- [Fresh tutorial test profiles](docs/tutorial-testing.md)
- [Review buffers](docs/buffers.md)
- [Item review buffers](docs/item-buffers.md)
- [Binding artwork descriptions](docs/binding-artwork.md)
- [Augment artwork descriptions and audit](docs/augment-artwork.md)
- [Vestige artwork descriptions](docs/vestige-artwork.md)
- [Consumable artwork descriptions and audit](docs/consumable-artwork.md)
- [Trinket artwork descriptions](docs/trinket-artwork.md)
- [Cosmetic artwork descriptions and audit](docs/cosmetic-artwork.md)
- [Events log](docs/events-log.md)
- [Chat](docs/chat.md)
- [Multiplayer pings](docs/pings.md)
- [Notifications and reward popups](docs/notifications.md)
- [Shared object names](docs/object-names.md)
- [World scanner](docs/scanner.md)
- [World descriptions](docs/world-descriptions.md)
- [World description rules](docs/world-description-rules.md)
- [Movement, navigation cursor, and interaction](docs/movement.md)
- [Binding targeting and combat previews](docs/targeting.md)
- [Turns, end turn and co-op resuming](docs/turns.md)
- [Telegraphs, hazards and incoming damage](docs/telegraphs-hazards.md)
- [Incoming enemy spawns](docs/incoming-spawns.md)
- [Co-op revival and shared lives](docs/revival.md)
- [Wall tones](docs/wall-tones.md)
- [Hazard pulses and directional tones](docs/hazard-audio.md)
- [Object sonar and target tracking](docs/sonar.md)
- [Conversations and quests](docs/conversations.md)
- [Sea Breach events](docs/sea-breach-events.md)
- [The Carver](docs/merchants.md)
- [Settings](docs/settings.md)
- [Mod settings and automatic speech output](docs/mod-settings.md)
- [UI announcements and navigation preferences](docs/ui-settings.md)
- [Typeahead search](docs/typeahead.md)
- [Pause menu and code redemption](docs/pause-menu.md)
- [Desync dialog](docs/desync-dialog.md)
- [Login queue](docs/login-queue.md)
- [Loading](docs/loading.md)
- [Feedback](docs/feedback.md)
- [Appearance](docs/appearance.md)
- [Aspect selection](docs/aspect-selection.md)
- [Trinkets](docs/trinkets.md)
- [Upgrade drafts and binding replacement](docs/upgrade-draft.md)
- [Vestige and consumable replacement](docs/item-swap.md)
- [Equipment HUD](docs/equipment-hud.md)
- [Party HUD, member actions and invitations](docs/party-hud.md)
- [HUD menu](docs/hud-menu.md)
- [Emotes](docs/emotes.md)
- [Cosmetics](docs/cosmetics.md)
- [Cosmetic Vault](docs/store.md)
- [Tracked quests and quest markers](docs/objectives.md)
- [Player stats](docs/player-stats.md)
- [Run results](docs/run-results.md)
- [Run-start summary](docs/run-start.md)
- [Run configuration](docs/run-config.md)
- [Daily Challenge Details](docs/daily-challenge.md)
- [Logbook](docs/logbook.md)
- [Game text and icon formatting](docs/text-formatting.md)
- [Native UI text policy and audit](docs/native-ui-text.md)
- [Cinematics](docs/cinematics.md)
- [Mod audio](docs/audio.md)
- [Native audio bridge](docs/native-audio.md)
- [Audio backend checks](docs/audio-testing.md)
- [Development log](docs/devlog.md)
- [TODO and proposed improvements](docs/todo.md)
