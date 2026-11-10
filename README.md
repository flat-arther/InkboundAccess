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
| `scripts/` | Setup, decompilation, build, deployment, and debugging tools |
| `tests/Audio/` | Standalone audio backend checks |
| `decompiled/` | Generated game source for reference |
| `.agents/skills/` | Repository workflows for committing, reviewing, and pushing changes |
| `docs/` | Topic documentation and development log |
| [AGENTS.md](AGENTS.md) | Instructions for working in this repository |

## Documentation

- [Changelog](docs/changelog.md)
- [Setup and deployment](docs/setup.md)
- [Repository layout and architecture](docs/architecture.md)
- [Live development and testing](docs/debugging.md)
- [Runtime compatibility](docs/compatibility.md)
- [Keyboard input and remapping](docs/input.md)
- [World scanner](docs/scanner.md)
- [Movement, navigation cursor, and interaction](docs/movement.md)
- [Wall tones](docs/wall-tones.md)
- [Conversations and quests](docs/conversations.md)
- [Settings](docs/settings.md)
- [Appearance](docs/appearance.md)
- [Cinematics](docs/cinematics.md)
- [Mod audio](docs/audio.md)
- [Native audio bridge](docs/native-audio.md)
- [Audio backend checks](docs/audio-testing.md)
- [Development log](docs/devlog.md)
