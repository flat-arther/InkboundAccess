# Mod audio

`Plugin.Audio` owns an `AudioManager`, updated by `Ticker` and disposed at game exit. Its catalog is
`AudioSounds.All`: each definition has an ID, tag, file, localized name/description keys and optional dB gain.
Sounds load from `assets/audio/<Tag>/<File>`. Loading errors are logged per cue; the other cues stay usable.
The catalog is available to mod features; individual features wire gameplay events to their cues.
It contains 38 definitions and 38 distinct WAV files: four wall tones, fourteen hazard cues,
two cursor object-boundary cues, three binding-range cues, twelve object/sonar cues, including General/tracking.wav, and
two paper-and-ink chat cues, and `ui/wrap-click.wav`, a user-supplied two-tone digital click (1.0 s mono 44.1 kHz 8-bit PCM)
played at -9 dB. `UIManager` plays it for every container navigation wrap
(menus, lists, tab strips, tables and type-to-find results); the scanner plays it when item,
category, subcategory or direct-review cycling wraps. The F12 glossary describes their actual
Inkbound uses. Unused imported cues and duplicate wall-tone aliases were removed. Deployment
also removes the retired files from old output/install directories. A saved sonar assignment
to a removed cue falls back to its category's default, as reflected in its dropdown.
See [hazard-audio.md](hazard-audio.md) for independent inside/outside modes, an inside bed and
the `hazard_enter`/`hazard_leave` cues renamed from Up/Down. Hazard tones have independent sound
instances. Outside tones use Grimdark's directional sizzle bank at its original pitch.

`ui/chat-local.wav` is a 0.40-second page flick with one bright ink drop; `ui/chat-party.wav` is a
0.46-second paper sweep with two warm descending drops. Both are original procedural cues,
rebuilt deterministically with `python scripts/generate-chat-audio.py`: mono 44.1 kHz 16-bit PCM,
RMS -25 dBFS, rounded attacks and faded tails. No third-party recordings are used.
The paper layer uses quiet, darker filtered noise with slow swells to keep it behind the ink drops.
Player chat, including your own native send echo and shared focus/buffer text, plays the matching channel cue.
NPC, system, ping and gameplay messages do not.
Both cues use the shared `ui` tag; deployment removes their former `chat/` copies.
F12 > Audio cues > Chat provides independent Local and Party volume sliders with previews;
zero mutes a cue. Chat speech/history preferences
are independent, and master mod audio volume still applies.
Inside guidance uses directional exit pulses.
All fourteen hazard cues, including the friendly aura chimes, share the `hazard` tag under `assets/audio/hazard/`: `sizzle/` holds
the outside bank and `inside_low/` Grimdark's decorrelated bed pair.
`scripts/generate-hazard-audio.ps1` deterministically rebuilds the triangle
exit pointer (mono 44.1 kHz PCM, RMS -20 dBFS). Stacked hazard transitions reuse the original
150 ms `hazard_enter.wav` and `hazard_leave.wav` files with runtime pitch following overlap count;
the queue waits for playback completion before starting another cue. `team-threat.wav` is a generated
0.32-second mono 44.1 kHz PCM cue: two decaying harmonic notes at 880 and 587.33 Hz.

Use `Play(id, options)` for a cue and `PlayAt(id, worldPosition, options)` for positional playback.
Set `Listener` to a callback returning the current world position (or null while unavailable), or pass a fixed
`PlaybackOptions.Listener`. Position mixing matches Dos2Access: +X pans right, +Z raises pitch, and horizontal
distance reduces volume. Defaults are 12 meters for full pan and a one octave pitch change, with silence at
30 meters. An unavailable listener stops positional playback. `Loop` and `SkipIfPlaying` are optional.
`Queue` and `QueueAt` take delays in milliseconds; `Stop` and `Pause` also cancel queued plays for that ID.
`SetTagVolume`, `SetTagEnabled`, `StopTag`, `PauseTag` and `MasterVolume` control groups or the entire mixer.
The manager runs on the game thread; call it from mod features there.

All cues use Grimdark's equal-power pan curve: for pan `p` in `[-1, 1]`, left gain is
`cos((p + 1) * pi / 4)` and right gain is `sin((p + 1) * pi / 4)`. Center therefore
uses approximately 0.707 per ear; fully sideways uses 1 in that ear and 0 in the other.
The bridge preserves source channels and implements this through miniaudio's balance stage
plus a common volume gain. Caller volume and pan remain independent and round-trip unchanged.
Wall and outside hazard tones use the same shared curve without extra north/south compensation.
Position-to-pan rules remain as above; this curve does not limit maximum stereo separation.

`PlayVoiceAt(voiceId, cueId, position, volume, options)` owns an independent emitter keyed by a
stable caller ID. It reuses cached cue bytes and its own decoded sound, so same-cue sources can
coexist. `UpdateVoicePosition` follows refreshed world positions; `ReleaseVoice` frees the sound
and removes it from the cue's tag. Tag volume/enable/stop/pause and master volume cover these
voices too; ordinary per-ID Play/Stop/Pause still address the catalog's original sound instance.
`IsVoicePlaying` and `StopVoice` let features serialize independent emitters using actual playback
completion. `PlaybackOptions.CompassPitchBands` selects a rear-only compass cue:
four semitones lower more than 0.1 m south/behind, base pitch ahead or aligned.
`PlaybackOptions.Pitch` multiplies positional pitch, allowing stable sonar identity offsets in either mode.
`SnapshotPosition` retains the initial positional mix for the whole pulse; source/listener updates
affect later plays. Object sonar uses both options and reuses a pool of independent voices per
entity so repeated pulses can finish their tails. Hazard audio retains its separate pitch rules.
The audio manager disposes remaining voices at shutdown. [Object sonar](sonar.md) uses these
emitters and releases them on suspension, disappearance and world changes.

`AudioPlayer` and disposable `AudioSound` expose the lower level backend: WAV, FLAC, MP3 and Ogg Vorbis
decoding, play/resume, pause, stop/rewind, volume, pitch, pan, looping, native 3D positioning, attenuation,
and listener position/direction/up/velocity. Sounds begin with native spatialization disabled. Device and
sound operations run synchronously on a private MTA worker. Disposing a player releases all its sounds
before the device; stale sound objects reject playback. The backend uses the system default output device,
independently of the game's FMOD volume settings.

See [native-audio.md](native-audio.md) for the bridge and [audio-testing.md](audio-testing.md) for verification.
