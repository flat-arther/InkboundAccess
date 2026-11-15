# Cinematics

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Skippable intro and boss cinematics show an accessible Cinematic panel. Press Enter or Escape to skip.
The panel closes when the cinematic ends and uses the game's normal skip callback.

The native skippable-flag setter and cinematic-playing event schedule screen updates.
The handler resolves independent services for these events; there is no per-frame input-system
UI observer or widget-predicate polling. Skip eligibility is checked live
before activation.
