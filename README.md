# Inkbound Access

A BepInEx 5 mod that makes Inkbound playable for blind players. Speech and braille go through
[Prism](https://github.com/ethindp/prism) (v0.18.3), supporting NVDA, JAWS and other screen readers,
with SAPI/OneCore fallback when none is running.

The mod targets Unity 2021.3.29 (Mono) and .NET Framework 4.7.2. It provides accessible menus,
keyboard controls, world scanning, navigation, and audio feedback.

## Repository

| Path | Contents |
| --- | --- |
| `src/` | BepInEx plugin source, host and project files |
| `installer/` | Accessible Windows installer and its five translations |
| `assets/` | Localization, audio cues, and scanner data |
| `third_party/loadstar/` | Loadstar audio engine, C# bindings and licenses |
| `tools/` | Developer tools, .NET tool manifest and ignored local work products |
| `third_party/` | Downloaded runtime libraries, vendored sources and licenses |
| `deploy.ps1` | Installs the required mod runtime, then builds and deploys the mod |
| `script/` | Setup, build, debugging and test scripts |
| `tests/` | Automated checks and fixtures |
| `decompiled/` | Generated game source and extracted assets for reference |
| `.agents/skills/` | Repository workflows for committing, reviewing, and pushing changes |
| `docs/` | Topic documentation and development log |
| [AGENTS.md](AGENTS.md) | Instructions for working in this repository |

## Documentation

- [Documentation index](docs/index.md) (guides grouped by topic)
- [Setup and deployment](docs/setup.md)
- [Changelog](changelog.md)
- [Architecture](docs/architecture.md)
- [Installer and releases](docs/installer.md)
- [Planned work](docs/todo.md)
