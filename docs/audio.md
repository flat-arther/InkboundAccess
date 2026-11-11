# Mod audio

`Plugin.Audio` owns an `AudioManager`, updated by `Ticker` and disposed at game exit. Its catalog is
`AudioSounds.All`: each definition has an ID, tag, file, localized name/description keys and optional dB gain.
Sounds load from `assets/audio/<Tag>/<File>`. Loading errors are logged per cue; the other cues stay usable.
The catalog is available to mod features; individual features wire gameplay events to their cues.
It contains 31 definitions and 31 distinct WAV files: four wall tones, fifteen hazard cues,
two cursor object-boundary cues and ten sonar cues. The F12 glossary describes their actual
Inkbound uses. Unused imported cues and duplicate wall-tone aliases were removed. Deployment
also removes the 14 retired files from old output/install directories. A saved sonar assignment
to a removed cue falls back to its category's default, as reflected in its dropdown.
See [hazard-audio.md](hazard-audio.md) for independent inside/outside modes, an inside bed and
the `hazard_enter`/`hazard_leave` cues renamed from Up/Down. Hazard tones have independent sound
instances. Outside tones use Grimdark's directional sizzle bank at its original pitch;
inside tones use a distinct generated hollow warble with matching compass pitch bands.
All fifteen hazard cues share the `hazard` tag under `assets/audio/hazard/`: `sizzle/` holds
the outside bank, `inside/` the warbles and `inside_low/` Grimdark's decorrelated bed pair.
`scripts/generate-hazard-audio.ps1` deterministically rebuilds the inside bank and triangle
exit pointer (mono 44.1 kHz PCM, RMS -20 dBFS). `team-threat.wav` is a generated
0.32-second mono 44.1 kHz PCM cue: two decaying harmonic notes at 880 and 587.33 Hz.

Use `Play(id, options)` for a cue and `PlayAt(id, worldPosition, options)` for positional playback.
Set `Listener` to a callback returning the current world position (or null while unavailable), or pass a fixed
`PlaybackOptions.Listener`. Position mixing matches Dos2Access: +X pans right, +Z raises pitch, and horizontal
distance reduces volume. Defaults are 12 meters for full pan and a one octave pitch change, with silence at
30 meters. An unavailable listener stops positional playback. `Loop` and `SkipIfPlaying` are optional.
`Queue` and `QueueAt` take delays in milliseconds; `Stop` and `Pause` also cancel queued plays for that ID.
`SetTagVolume`, `SetTagEnabled`, `StopTag`, `PauseTag` and `MasterVolume` control groups or the entire mixer.
The manager runs on the game thread; call it from mod features there.

`PlayVoiceAt(voiceId, cueId, position, volume, options)` owns an independent emitter keyed by a
stable caller ID. It reuses cached cue bytes and its own decoded sound, so same-cue sources can
coexist. `UpdateVoicePosition` follows refreshed world positions; `ReleaseVoice` frees the sound
and removes it from the cue's tag. Tag volume/enable/stop/pause and master volume cover these
voices too; ordinary per-ID Play/Stop/Pause still address the catalog's original sound instance.
The audio manager disposes remaining voices at shutdown. [Object sonar](sonar.md) uses these
emitters and releases them on suspension, disappearance and world changes.

`AudioPlayer` and disposable `AudioSound` expose the lower level backend: WAV, FLAC, MP3 and Ogg Vorbis
decoding, play/resume, pause, stop/rewind, volume, pitch, pan, looping, native 3D positioning, attenuation,
and listener position/direction/up/velocity. Sounds begin with native spatialization disabled. Device and
sound operations run synchronously on a private MTA worker. Disposing a player releases all its sounds
before the device; stale sound objects reject playback. The backend uses the system default output device,
independently of the game's FMOD volume settings.

See [native-audio.md](native-audio.md) for the bridge and [audio-testing.md](audio-testing.md) for verification.
