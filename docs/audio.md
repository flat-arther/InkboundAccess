# Mod audio

`Plugin.Audio` owns an `AudioManager`, updated by `Ticker` and disposed at game exit. Its catalog is
`AudioSounds.All`: each definition has an ID, tag, file, localized name/description keys and optional dB gain.
Sounds load from `assets/audio/<Tag>/<File>`. Loading errors are logged per cue; the other cues stay usable.
The mod master volume starts at 100% and does not change game audio or screen reader volume.
The catalog is available to mod features; individual features wire gameplay events to their cues.
It contains 48 definitions and 48 distinct WAV files including four wall tones, fourteen hazard cues,
two cursor position cues,
two cursor object-boundary cues, three binding-range cues, twenty object/sonar cues including General/tracking.wav,
two paper-and-ink chat cues, and `ui/wrap-click.wav`, a user-supplied two-tone digital click (1.0 s mono 44.1 kHz 8-bit PCM)
played at -9 dB. `UIManager` plays it for every container navigation wrap
(menus, lists, tab strips, tables and type-to-find results); the scanner plays it when item,
category, subcategory or direct-review cycling wraps. The Ctrl+M audio glossary describes their actual
Inkbound uses. Unused imported cues and duplicate wall-tone aliases were removed. Deployment
also removes the retired files from old output/install directories. A saved sonar assignment
to a removed cue falls back to its category's default, as reflected in its dropdown.
When the cursor announces coordinates or you press K, `cursor/step.wav` plays at the cursor.
On blight pools, lava lines, toxic ground and creeping blight, `cursor/blight.wav` replaces the step
at the same step volume, even when the separate danger cue is muted.
On dangerous ground, `cursor/hazard.wav` starts 90 ms later at the same point, before the next
125 ms grid repeat. One danger layer plays at the original pitch.
Each additional layer adds two semitones up to two octaves,
using the same damage bands as stacked hazard transitions. Both cues use Loadstar's 3D
spatializer and the focused sonar distance curve. Direction leaves pitch unchanged.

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
Loadstar applies this curve to listener-relative sources. Each wall WAV has identical left
and right samples. Mixing them to mono preserves the signal before positioning.
Wall and outside hazard tones use the same shared curve without extra north/south compensation.
Object sonar uses the headphone processing below.

`PlayVoiceAt(voiceId, cueId, position, volume, options)` owns an independent emitter keyed by a
stable caller ID. It shares the catalog buffer and has its own playback ID, so same-cue sources can
coexist. `UpdateVoicePosition` follows refreshed world positions; `ReleaseVoice` frees the sound
and removes it from the cue's tag. Tag volume/enable/stop/pause and master volume cover these
voices too; ordinary per-ID Play/Stop/Pause still address the catalog's original sound instance.
`IsVoicePlaying` and `StopVoice` let features serialize independent emitters using actual playback
completion. `PlaybackOptions.Sonar` selects background or focus/tracking mixing, and
`PlaybackOptions.Combat` selects the shorter combat reference distances. Active pulses
follow changes to the listener and source without restarting. Unchanged offsets skip mixer writes.

All cues use Loadstar's default sample-rate conversion at buffer upload.

Loadstar receives sonar sources in the listener frame with east along +X and north along -Z.
The space disables distance attenuation because the manager already computes gameplay gain.
Set the spatializer on the source pre-chain after creating each source. The pinned build reads
the pan exponent there. A 1.5 m crossover and exponent 1 preserve linear close-range pan.
The level difference reaches 12 dB and the far ear lags by up to 0.66 ms. Head shadow
cuts up to 8 dB above 1.5 kHz and rear filtering cuts up to 10 dB above 3 kHz.
[Object sonar](sonar.md) pools independent voices per entity so tails can finish and releases
them on suspension, disappearance and world changes.

## Loadstar integration

The checked-in DLLs in `third_party/loadstar/` come from
[Loadstar e983a88](https://github.com/flat-arther/loadstar/tree/e983a8873e9e67fb3c844099cc51c4f227c7060f).
To rebuild them, install Rust with the x64 MSVC target, MSVC C++ tools, Git and the .NET SDK.
Run `script/build-loadstar.ps1`, which uses an ignored checkout in `third_party/loadstar-build/`.
It applies `continuous-loops.patch` and `device-recovery.patch` for the native build
and removes both afterward.
Infinite loops with no gap interpolate from the last sample to the first and keep
fractional playback position across wraps. The pinned version otherwise emits a
silent frame on every wrap. The audio checks render both hazard bed channels for
nine seconds at three pitches to catch discontinuities.

The default backend uses miniaudio. On Windows its WASAPI default-device callback
can stop playback when no endpoint is available and lose the restart request.
Loadstar now checks once a second whether the device requested any audio, even
when muted. A full interval without callbacks triggers a reopen of the system
default output on a worker thread. The mixer, buffers, loops and sample rate
survive. If opening fails, the worker mixes silently between retries so completed
cues can drain. Shutdown wakes and joins the worker. This covers loss after a
successful start. It cannot detect a working stream routed to the wrong output.

Use `script/build-loadstar.ps1 -TestRecovery` to simulate repeated loss on a muted
device and shutdown during an outage. For a hardware check, switch off a Bluetooth
headset, reconnect it as the default output, then verify both a sustained sound
and new glossary previews without reloading the mod.

Review dependency licenses when changing the pin. Fully deploy with the game closed after
replacing either DLL. Module-only builds compare both installed hashes.

| Feature | Current owner and remaining checks |
| --- | --- |
| All 49 cues and independent voices | Loadstar mixes one buffer per file on a single device. The manager retains scheduling, tags, listener offsets, gain and pitch. A fresh ID per play keeps stale completions from cancelling a replacement loop. |
| Speech and braille | Direct Prism remains active. Check real NVDA and JAWS output, OneCore selection, rate and volume, backend changes and key-down interruption before switching. |
| Scanner | The diagnostic exercises map-free distance ordering and removal. Verify signed IDs, overlapping categories, footprint distance, selection after removal, wrap and review behavior before replacing the live scanner. |
| Movement | Keep native surface, collision and combat eligibility checks. |

Master volume and debug mute control the device, including active loops. Closing the module
releases the device and its buffers. Pausing a managed cue cancels queued plays and stops
the current one. A subsequent play starts from the beginning.

## Audio backend checks

Run commands from the repository root on Windows x64 with an available output device:

```powershell
dotnet run --project tests/Audio/AudioChecks.csproj
```

The checks run muted by default. Append `-- --audible` only for an interactive playback check.
The in-memory renderer measures five pan positions, active-loop master gain, wall channel
placement, delay, head shadow, rear shelf and movement across the listener. The device checks
exercise the catalog, independent voices, rapid replacement, tag controls, queues, listener
loss, missing files and disposal. Only Unity value math is stubbed.

An in-game startup check is also required after changing interop: launch Inkbound through Steam,
confirm `[audio] 48 Loadstar cues` and absence of audio errors in BepInEx/LogOutput.log.
In a hidden, muted Debug test session, POST each expression separately to `/eval`.

```csharp
InkboundAccess.Diagnostics.LoadstarChecks.Run()
InkboundAccess.Diagnostics.LoadstarChecks.Speech()
```

The first checks ABI, tracker, catalog upload and stereo direction. The second waits for voice
enumeration and renders UTF-8 speech to memory. It reports braille capability without sending
text to a display. Close the test game and remove test markers after verification.
