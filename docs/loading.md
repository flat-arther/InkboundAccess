# Loading

`LoadingNotice` pushes one text widget saying Loading only for real game loads: a
full-screen native loading visual whose sequence carries the native
`LoadingScreen.Tags.GameStateTransition` tag (game-state changes such as main menu to hub
or entering a run, and room/area chunk loads). Screen scene loads (opening Logbook,
Cosmetics, Store) and spinner waits (purchases, name change, code redeem, Play
confirmation) are silent.

It is event-driven. A `LoadingScreen.UpdateTags` postfix, which runs only when the native
queue or waits change, records whether the sequence is a transition and mounts the widget if
the tag arrives while the visual is already showing. A `LoadingScreenVisual.FadeIn` postfix
mounts it otherwise. It mounts once per sequence: intermediate fade-out/fade-in pairs do not
repeat it. The sequence ends when the native tags reset. The widget is removed from the
`FadeOut` postfix, so focus returns without waiting for the fade, or when the visual is
destroyed. Ticker only handles shutdown. Native loading visuals and input locks are unchanged.

Loading uses layer 79, just under the startup legal notice (80) and above all game screens.
If it mounts while the notice shows, it queues beneath without taking focus. When the
notice closes, the UI manager lands on Loading and announces it if loading is still under way.
When Loading ends first, it leaves silently and the notice is not reread.

The launch copyright notice is separate: `Scenes/Start.unity` contains
`First Load Legal Information`, including the `Legalese` TMP text and the Shiny Shoe,
Steam and FMOD logos. `GameStartup` activates its `loadingScreenImage` before
activating `AppManager`. `StartupNotice` captures that native TMP text from
`GameStartup` and pushes it as one text widget. It preserves the game's wording and
line breaks, adds no controls, and removes the widget when the text is disabled or
its scene is destroyed. Error dialogs sit above it. Ticker owns observation and shutdown.
