# Movement, navigation cursor, and interaction

WASD moves the character continuously in fixed world compass directions: W north (+Z), S south, A west, and D east (+X).
Camera angle does not change these directions; they match the scanner, wall tones, and navigation cursor.
These are input directions: the game's collision and navmesh resolution can slide the character along
an angled boundary, producing sideways movement when pressing into it. A nearby wall tone does not
necessarily mean that all movement from that key will stop.
In combat, held arrows move a separate
cursor continuously at 4 meters per second, with 60 ms exponential smoothing and no keyboard-repeat delay.
Releasing all arrows stops immediately; diagonal movement has the same speed as cardinal movement.
After a long frame stall, motion advances by at most 100 ms to avoid an abrupt leap. Outside combat the cursor stays at the character;
arrow movement and Backspace travel are blocked. Cursor directions use the same fixed world compass as
the scanner: Up is north (+Z), Right is east (+X). Entering a visible object announces its name once; leaving
and re-entering announces it again. Detection sweeps the entire segment between frame positions against
object collision shapes and unit targeting circles, rather than only testing the final point. Combat areas and ground hazard zones are not included in cursor entry
announcements yet. When an available object enters the character's actual interaction range, its name is
announced by name only, without interrupting current speech. It is not repeated while it stays in range; leaving and
re-entering announces it again. This works for WASD and automatic travel, in and out of combat, and uses
the same availability and range checks as Enter. The camera follows either the character or cursor, selected with Shift+V.

| Default key | Action ID | Action |
| --- | --- | --- |
| W / S / A / D | `MoveNorth` / `MoveSouth` / `MoveWest` / `MoveEast` | Move character north / south / west / east in world compass directions |
| Arrows | `CursorNorth` / `CursorSouth` / `CursorWest` / `CursorEast` | Move cursor in world compass directions, in combat only |
| Backspace | `CursorMove` | Follow a route to the cursor without interacting, in combat only |
| Enter | `WorldConfirm` | Interact near the character anywhere; while aiming, confirm the cast |
| F | `InteractHere` | Interact with the nearest available object in range of the player, including in combat |
| Escape | `WorldCancel` | Cancel automatic travel or aiming |
| C | `CursorReset` | Return cursor to the character |
| K | `CursorReadPosition` | Read cursor object, direction, and distance from the character |
| Shift+V | `ListenerToggle` | Switch camera follow between character and cursor; the listener stays with the camera |
| 1–5 | `AimAbility1`–`AimAbility5` | Select an available ability to aim with the cursor |
| T | `WorldEndTurn` | End the player turn |

The camera starts by following the character. Shift+V switches its normal gameplay follow target to the cursor
or back to the character, preserving the game's camera height, offset, and smoothing. The game's listener
remains attached to its camera. Mod positional audio instead uses the selected character or cursor world
coordinates, without the camera's offset or damping. Dialogue and cinematic cameras retain the game's normal transitions.
Returning the cursor with C does not change the selected follow mode. Outside combat the camera follows the
character because the cursor stays there. The cursor and camera follow mode reset on area/player changes.
The `ListenerToggle` action ID is retained for existing key overrides. These controls are remappable in the same InputBindings.json file as
the scanner and only apply through Game View; accessible menus take precedence.

Automatic travel uses the game's navmesh route points and submits ordinary movement input. It respects
collisions and movement locks. In combat, the entire route must fit within the current movement radius and
arena boundary; a destination inside the radius can still be rejected if its route detours outside it. Travel
stops if the movement context or combat anchor changes, the turn ends, the target moves away/disappears, or
progress is blocked. WASD, cursor movement, Escape, focus loss, and opening an accessible menu cancel travel.
An object that moves requires a fresh Home/Backspace/Enter request. Ground obstacles are routed around when
the game's navmesh supplies a complete route; this does not provide hazard avoidance.

Enter and F never move the character to reach an object. They interact with the nearest available object
already in the character's interaction range, using the game's normal event after fresh visibility,
availability, and range checks. Interaction does not bypass pickup costs or other requirements. Backspace
travel and scanner Home never queue an interaction; use Enter after arriving.

During ability targeting, arrows and scanner Home place the aim, Enter confirms a valid cast, and Escape
cancels. Backspace travel is disabled until aiming is cancelled; WASD remains subject to the game's movement
locks. Ability selection and confirmation check turn state, resources, cooldown, and action locks. The game
retains its own targeting shape, range, team filters, and cast validation. Cursor placement is separate from
the character's movement allowance, so the cursor can inspect or aim beyond where the character may walk.

See [wall-tones.md](wall-tones.md) for movement clearance feedback.
