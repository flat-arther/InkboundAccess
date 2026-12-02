# Cinematics

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Skippable intro and boss cinematics show an accessible Cinematic panel. Press Enter or Escape to skip.
The panel closes when the cinematic ends and uses the game's normal skip callback.

## Credits

The credits video, from the main menu's Credits button or after the first final-act victory, shows
an accessible Credits panel. The credits text is read aloud as it plays: each line is spoken as it
reaches the centre of the screen, and lines side by side in columns are read together. Press Enter or
Escape once to skip; the native hold-to-skip (mouse or gamepad) still works. Skipping or reaching
the end returns to the main menu, which is announced when it opens.

The handler wraps the native playback-ended callback so the end of the video, the native skip and
the mod's skip finish the screen once. The panel follows the credits visual's registration,
visibility and destruction.

The credits are baked into the video, so their text lives in `assets/credits.json`: 184 cues, each
with its time in seconds from the start of playback and its lines separated by newlines. The text was
transcribed from `Credits.mp4` and checked against its frames. Still cards in the first 53 seconds are
timed from when they appear; the scrolling section moves at a constant 105.3 pixels per second at
1080p, so each row's time is when its centre crosses the middle of the screen. The game's stripped
video module has no playback-time getter, so the handler times cues from real time, re-anchored by a
postfix on `VideoPlayer.InvokeStartedCallback_Internal`. Cues are spoken without interrupting, so the
dense three-column Beta Testers rows (about 0.44 s apart) queue behind each other. Speech stops when
the credits are skipped or end.

## Event sources

The native skippable-flag setter and cinematic-playing event schedule screen updates.
The handler resolves independent services for these events; there is no per-frame input-system
UI observer or widget-predicate polling. Skip eligibility is checked live
before activation.
