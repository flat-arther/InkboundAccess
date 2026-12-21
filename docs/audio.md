# Mod audio

`Plugin.Audio` owns an `AudioManager`, updated by `Ticker` and disposed at game exit. Its catalog is
`AudioSounds.All`: each definition has an ID, tag, file, localized name/description keys and optional dB gain.
Sounds load from `assets/audio/<Tag>/<File>`. Loading errors are logged per cue; the other cues stay usable.
The mod master volume starts at 100% and does not change game audio or screen reader volume.
The catalog is available to mod features; individual features wire gameplay events to their cues.
It contains 46 definitions and 46 distinct WAV files: four wall tones, fourteen hazard cues,
two cursor object-boundary cues, three binding-range cues, twenty object/sonar cues including General/tracking.wav,
two paper-and-ink chat cues, and `ui/wrap-click.wav`, a user-supplied two-tone digital click (1.0 s mono 44.1 kHz 8-bit PCM)
played at -9 dB. `UIManager` plays it for every container navigation wrap
(menus, lists, tab strips, tables and type-to-find results); the scanner plays it when item,
category, subcategory or direct-review cycling wraps. The Ctrl+M audio glossary describes their actual
Inkbound uses. Unused imported cues and duplicate wall-tone aliases were removed. Deployment
also removes the retired files from old output/install directories. A saved sonar assignment
to a removed cue falls back to its category's default, as reflected in its dropdown.
See [hazard-audio.md](hazard-audio.md) for independent inside/outside modes, an inside bed and
the `hazard_enter`/`hazard_leave` cues renamed from Up/Down. Hazard tones have independent sound
instances. Outside tones use Grimdark's directional sizzle bank at its original pitch.

`ui/chat-local.wav` is a 0.40-second page flick with one bright ink drop; `ui/chat-party.wav` is a
0.46-second paper sweep with two warm descending drops. Both are original procedural cues,
rebuilt deterministically with `python script/generate-chat-audio.py`: mono 44.1 kHz 16-bit PCM,
RMS -25 dBFS, rounded attacks and faded tails. No third-party recordings are used.
The paper layer uses quiet, darker filtered noise with slow swells to keep it behind the ink drops.
Player chat, including your own native send echo and shared focus/buffer text, plays the matching channel cue.
NPC, system, ping and gameplay messages do not.
Both cues use the shared `ui` tag; deployment removes their former `chat/` copies.
Ctrl+M > Settings > Audio cues > Chat provides independent Local and Party volume sliders with previews;
zero mutes a cue. Chat speech/history preferences
are independent, and master mod audio volume still applies.
Inside guidance uses directional exit pulses.
All fourteen hazard cues, including the friendly aura chimes, share the `hazard` tag under `assets/audio/hazard/`: `sizzle/` holds
the outside bank and `inside_low/` Grimdark's decorrelated bed pair.
`script/generate-hazard-audio.ps1` deterministically rebuilds the triangle
exit pointer (mono 44.1 kHz PCM, RMS -20 dBFS). Stacked hazard transitions reuse the original
150 ms `hazard_enter.wav` and `hazard_leave.wav` files with runtime pitch following overlap count;
the queue waits for playback completion before starting another cue. `team-threat.wav` is a generated
0.32-second mono 44.1 kHz PCM cue: two decaying harmonic notes at 880 and 587.33 Hz.

Use `Play(id, options)` for a cue and `PlayAt(id, worldPosition, options)` for positional playback.
Set `Listener` to a callback returning the current world position (or null while unavailable), or pass a fixed
`PlaybackOptions.Listener`. Default mixing for cues such as the outside hazard pulse follows Dos2Access: +X pans right, +Z raises pitch, and horizontal
distance reduces volume. Defaults are 12 meters for full pan and a one octave pitch change, with silence at
30 meters. An unavailable listener stops positional playback. `Loop` and `SkipIfPlaying` are optional.
`Queue` and `QueueAt` take delays in milliseconds; `Stop` and `Pause` also cancel queued plays for that ID.
`SetTagVolume`, `SetTagEnabled`, `StopTag`, `PauseTag` and `MasterVolume` control groups or the entire mixer.
The manager runs on the game thread; call it from mod features there.

Ordinary cues use equal-power panning. For pan `p` in `[-1, 1]`, left gain is
`cos((p + 1) * pi / 4)` and right gain is `sin((p + 1) * pi / 4)`. Center therefore
uses approximately 0.707 per ear; fully sideways uses 1 in that ear and 0 in the other.
The bridge preserves source channels and implements this through miniaudio's balance stage
plus a common volume gain. Caller volume and pan remain independent and round-trip unchanged.
Wall and outside hazard tones use the same shared curve without extra north/south compensation.
Object sonar uses the headphone processing below.

`PlayVoiceAt(voiceId, cueId, position, volume, options)` owns an independent emitter keyed by a
stable caller ID. It reuses cached cue bytes and its own decoded sound, so same-cue sources can
coexist. `UpdateVoicePosition` follows refreshed world positions; `ReleaseVoice` frees the sound
and removes it from the cue's tag. Tag volume/enable/stop/pause and master volume cover these
voices too; ordinary per-ID Play/Stop/Pause still address the catalog's original sound instance.
`IsVoicePlaying` and `StopVoice` let features serialize independent emitters using actual playback
completion. `PlaybackOptions.Sonar` selects background or focus/tracking mixing, and
`PlaybackOptions.Combat` selects the shorter combat reference distances. Active pulses
follow changes to the listener and source without restarting. Unchanged offsets skip mixer writes.

The native bridge attaches a dedicated node from `src/Audio/Native/Sonar.h` for each playing
sonar voice. The node mixes the front pair to mono, applies a shared rear shelf, then
places the signal in stereo with power-normalized gains, a fractional delay and far-ear
treble reduction. Mono output keeps the rear filter. Only the packed pan and rear cut
cross from the worker to the render callback. The callback interpolates level and delay
over each buffer and owns the filter and delay history. Clearing a voice restores the
direct audio route and frees the node. Other playback keeps its normal pitch controls.
[Object sonar](sonar.md) pools independent voices per entity so tails can finish and releases
them on suspension, disappearance and world changes.

`AudioPlayer` and disposable `AudioSound` expose the lower level backend: WAV, FLAC, MP3 and Ogg Vorbis
decoding, play/resume, pause, stop/rewind, volume, pitch, pan, looping, native 3D positioning, attenuation,
and listener position/direction/up/velocity. Sounds begin with native spatialization disabled. Device and
sound operations run synchronously on a private MTA worker. Disposing a player releases all its sounds
before the device; stale sound objects reject playback. The backend uses the system default output device,
independently of the game's FMOD volume settings.

See [native audio bridge](#native-audio-bridge) and [audio backend checks](#audio-backend-checks) below.

## Audio backend checks

Run commands from the repository root on Windows x64 with an available output device:

```powershell
dotnet run --project tests/Audio/AudioChecks.csproj
```

The checks use the shipped native DLL and every catalog cue file, with master volume muted.
They cover decoding failures, property round trips, playback/resume/end/restart, native 3D controls,
concurrent calls, tag controls, queued playback/cancellation, positional pan/pitch/distance mixing,
listener loss, partial catalog failures and disposal with live sounds. Only Unity value math is stubbed.

For pan-curve changes, run the offline renderer from an x64 Visual Studio Developer PowerShell:

```powershell
cl /nologo /O2 /MT /TC /W3 tests/Audio/Panning.c /Fosrc/Audio/Native/obj/Panning.obj /Fesrc/Audio/Native/obj/Panning.exe
./src/Audio/Native/obj/Panning.exe
```

Run `script/build-miniaudio.ps1` first to create the object directory and rebuild the shipped DLL,
then deploy with `deploy.ps1`. The renderer includes the production bridge and checks actual
stereo output at five pan positions, two volumes and both property-setting orders, using mono and
unequal stereo sources. Sonar checks cover 375 Hz and 12 kHz at two rear filter strengths,
the left and right level difference, impulse delay, 6 kHz head shadow, changing sides
during playback and returning to ordinary panning. It uses an engine without an output device, so it cannot produce audible sound.

An in-game startup check is also required after changing interop: launch Inkbound through Steam,
confirm `[audio] miniaudio initialized` and absence of audio errors in BepInEx/LogOutput.log,
then close the test game. The standalone checks cannot establish Unity/Mono native DLL resolution.

## Native audio bridge

Ported from Dos2Access's `ositools/Miniaudio/` and `Extender/Client/Access/AudioPlayer`.
The same miniaudio 0.11.25 and stb_vorbis sources are vendored here. `src/Audio/Native/Bridge.c` provides an opaque C ABI;
managed callers never allocate or marshal miniaudio structures. The decoder owns a copy of encoded data
until sound destruction. Engine and decoder calls are serialized by the managed AudioPlayer worker.

The bridge stores caller volume and pan separately, translating them into equal-power channel gains
using miniaudio's default balance stage and a common gain. Newly loaded sounds start at center
with 0.707 gain per channel. Changing volume preserves pan and changing pan preserves caller volume;
the exported getters return the caller values. Source channel layouts remain unchanged.

Build with `script/build-miniaudio.ps1` from the repository root (MSVC x64 tools required).
The resulting DLL goes directly into `src/Audio/Native/`; deploy with `deploy.ps1`.
Keep the included binary synchronized with `src/Audio/Native/Bridge.c`. No network access is needed to rebuild.

Upstream source SHA-256 hashes, matching Dos2Access's setup-miniaudio.ps1:

| File | SHA-256 |
| --- | --- |
| third_party/miniaudio/miniaudio.h | e9e742f8c4d7cdd0fc81ba7f1c47b719d98d45e0138849aa0ec1e574d554a1ee |
| third_party/miniaudio/extras/stb_vorbis.c | c8daf8d9f0dad818a1cb6c9194eeb4503b63b8cbf8c744efc12942f3d679f686 |
| third_party/miniaudio/LICENSE | cf00884e3bae1ec7b49e96bc014079f5b4c803987586b894ac431779927c67b3 |

miniaudio and stb_vorbis are distributed under their public-domain license alternatives.
The complete license texts remain in `third_party/miniaudio/LICENSE` and `third_party/miniaudio/extras/stb_vorbis.c` and are also shipped
in the plugin's native/LICENSES directory.
