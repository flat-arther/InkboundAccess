# Loading

Native loading screens do not push an accessible Loading widget or announce Loading.
The widget was removed at the user's request because its announcements were too
frequent. Native loading visuals and input locks are unchanged.

The launch copyright notice is separate: `Scenes/Start.unity` contains
`First Load Legal Information`, including the `Legalese` TMP text and the Shiny Shoe,
Steam and FMOD logos. `GameStartup` activates its `loadingScreenImage` before
activating `AppManager`. `StartupNotice` captures that native TMP text from
`GameStartup` and pushes it as one text widget. It preserves the game's wording and
line breaks, adds no controls, and removes the widget when the text is disabled or
its scene is destroyed. Error dialogs sit above it. Ticker owns observation and shutdown.
