# The Atheneum

The Atheneum is the shared hub and lobby between runs. Its first-visit tutorial
introduces returning/preparing between runs, characters and notices for quests,
Logbook progression/rewards, aspects and their starting bindings/passive,
appearance/cosmetics, the progression-gated Cabinet of Trinkets, party invitations
and chat, and run configuration/departure. Screen-specific controls remain in the
corresponding first-use tutorials.

`Screens/RoomTutorials.cs` observes native
`WorldGenerationHelper.IsCurrentWorldHub` rather than a named destination or
scanner selection. The existing explanation system waits for gameplay focus,
completed loading, usable movement and native modal/cutscene locks. Hub arrival
prioritizes this introduction over unrelated pending concepts. Its title and the
location named in its first row use the native localized stage name.

Continue records the independent `atheneum` acknowledgement for the current
profile/player/character. No conversation, equipment change, party action or
departure is required. An interrupted introduction stays pending across reloads
and waits until a hub visit; it cannot appear in a run room. Existing profiles
receive it on their next eligible hub visit without resetting other tutorials.

The lesson refers to existing controls: Party/Menu in the game panel, V to scan
travel destinations, Backslash to open chat and Enter for the nearby interaction. Travel, chat and confirm text
use current player bindings. No controls are added or rebound.
