# Turns and ending/resuming

Teammate binding resolution does not add a mod lock to End turn or Resume turn. These use the
native button's current availability. Incoming forecast requests remain pending while the game
temporarily disables simulation during action resolution, then compute from current state.
Turn, player, equipment and scanner inspection do not require that execution lock to clear.

| Key | Action ID | Readout or action |
| --- | --- | --- |
| T | `ReadTurn` | Current native turn number, then names of players still taking their turn in your arena; during the enemy phase, the number followed by Enemies' turn |
| Ctrl+Space | `WorldEndTurn` | Activate the native End turn / Resume turn toggle |
| I / Shift+I | `IncomingSummary` / `IncomingDetails` | Incoming forecast without repeating the turn number |

T is a current-state read, not a new Events entry. Ended, dead, permanently dead and other-arena
party members are omitted. Intermediate phase transitions read Turn changing; no active players
reads No players taking their turn. All controls use the normal gameplay scope and are remappable.

The native StartPlayerTurn setup phase adds Turn 5, Turn 6, etc. to Events under Turns/Self,
before resource refreshes and turn-start effects such as Smite. The later actionable PlayerTurn
phase enables hazard audio and the separate automatic forecast without repeating the turn number. Action readiness
still follows native availability. If a stream lacks the setup event, PlayerTurn supplies the
announcement as a fallback. Combat ending during setup does not enable a forecast.
The real enemy-phase
start adds Enemies' turn under Turns/Enemies. Entries use the existing filters and automatic-speech
preference. The player-turn entry is flushed before its separate automatic incoming forecast.
Repeated events are suppressed; registering/synchronizing a native screen seeds the current state
silently, including setup-phase reconnects, so reconnecting does not manufacture a turn start.
Other arenas and simulations do not
produce these notices.

Ctrl+Space and the HUD row both activate the same native button through GameButtons.Click.
Native tutorial, targeting, modal, visibility and pending-request locks remain in force. With the
End Turn Remaining Will Warning preference enabled and positive Will remaining, the native
Accept/Cancel dialog opens; Escape cancels. No completion announcement is made for cancellation.

Confirmed native end actions say Turn ended. In co-op, if another living friendly participant in
the same arena is still taking their turn and the native player phase remains open, the message
adds Press again to resume. Confirmed resumption says Turn resumed. These are action feedback,
separate from Events phase announcements. Duplicate confirmations are silent. A pending request or
an unavailable toggle gets concise feedback; native end/resume failure events report failure.

Resuming clears the ended flag without granting fresh resources or undoing actions. Once every
living participant finishes and the native player phase closes, that turn cannot be resumed.
The HUD row changes between End turn and Resume turn, with Taking turn, Turn ended, Request pending
or Unavailable as its state. It refreshes in place without taking focus.
