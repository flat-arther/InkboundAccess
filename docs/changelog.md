# Changelog

Player-facing changes to Inkbound Access are recorded here, following
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Fixed

- Wait until the game window is shown before announcing that Inkbound Access has loaded.

### Changed

- Unify scanner sounds and object sonar with shared playback, volume, range and pulse timing, plus category overrides for combat and exploration.
- Choose Disabled, Selected only or Always for each category, or inherit the shared mode. Adjust category volume and range independently; Delete restores their shared defaults. Enemies only appear in combat settings.

### Removed

- Retire the separate scanner-sound switches and Ctrl+F3/Ctrl+F4 sonar toggles; configure object sounds through F12.
