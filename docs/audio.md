# Mod audio

`Plugin.Audio` owns an `AudioManager`, updated by `Ticker` and disposed at game exit. Its catalog is
`AudioSounds.All`: each definition has an ID, tag, file, localized name/description keys and optional dB gain.
Sounds load from `assets/audio/<Tag>/<File>`. Loading errors are logged per cue; the other cues stay usable.
The catalog is available to mod features; gameplay events do not automatically play these sounds.

Use `Play(id, options)` for a cue and `PlayAt(id, worldPosition, options)` for positional playback.
Set `Listener` to a callback returning the current world position (or null while unavailable), or pass a fixed
`PlaybackOptions.Listener`. Position mixing matches Dos2Access: +X pans right, +Z raises pitch, and horizontal
distance reduces volume. Defaults are 12 meters for full pan and a one octave pitch change, with silence at
30 meters. An unavailable listener stops positional playback. `Loop` and `SkipIfPlaying` are optional.
`Queue` and `QueueAt` take delays in milliseconds; `Stop` and `Pause` also cancel queued plays for that ID.
`SetTagVolume`, `SetTagEnabled`, `StopTag`, `PauseTag` and `MasterVolume` control groups or the entire mixer.
The manager runs on the game thread; call it from mod features there.

`AudioPlayer` and disposable `AudioSound` expose the lower level backend: WAV, FLAC, MP3 and Ogg Vorbis
decoding, play/resume, pause, stop/rewind, volume, pitch, pan, looping, native 3D positioning, attenuation,
and listener position/direction/up/velocity. Sounds begin with native spatialization disabled. Device and
sound operations run synchronously on a private MTA worker. Disposing a player releases all its sounds
before the device; stale sound objects reject playback. The backend uses the system default output device,
independently of the game's FMOD volume settings.

See [native-audio.md](native-audio.md) for the bridge and [audio-testing.md](audio-testing.md) for verification.
