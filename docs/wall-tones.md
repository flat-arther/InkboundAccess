# Wall tones

Separate [hazard tones](hazard-audio.md) use Grimdark's directional sizzles outside
marked danger and a distinct hollow warble inside. Outside levels describe approaching danger;
inside levels describe clearance to reachable clear ground. Ordinary wall tone levels
describe nearby movement obstructions. Ctrl+Shift+B controls hazard audio independently.

Wall tones use WotR's tone set 1 to indicate movement clearance in four compass directions when the
camera follows the character. Each direction predicts held-key movement using the game's collision
solver, player body, movement speed, 20 Hz simulation timestep, and navmesh projection. The tone grows
louder as the predicted distance before an obstruction decreases. The predicted walk can slide around curves
and nearby corners within a corridor extending 1.5 meters either side of the starting direction and widening
by 20 degrees on each side. A direction counts as obstructed when the walk stops, stops making forward
progress, or drifts outside that corridor. Distance measures forward progress, not the length of the detour.
Lookahead uses the current collision scene without committing movement or spending resources. It does not
predict future motion of other characters or report turn locks, hazards, or the combat movement allowance.
When the camera follows the navigation cursor, tones instead trace geometric navmesh boundaries
around that cursor. All four directions use the cursor's floor checks, including the connection
between an unlocked room and its passage. The tone follows the walls beside the opening and
continues through the opening to the next obstruction. This lets the cursor inspect edges
independently of the character's movement.
Regular cursor arrow movement stops at navigation walls and floor edges, including when wall tones
are disabled. Scanner placement and unit tracking still reach their targets directly.
North and south are centered; east is heard on the right and west on the left. Tones become louder as a
boundary approaches, using the original squared distance curve and loudness balance. The center is the
character when the camera follows the character, or the navigation cursor when it follows the cursor.
The same choice applies outside combat. Menus, focus loss, and cinematics silence the tones.
Ctrl+M > Settings > Audio cues > Wall tones offers Off, While moving (default) and Always.
While moving requires a held movement key (WASD by default), or a held cursor key (arrows
by default) when the camera follows the cursor. Rebound keys work the same way.
In While moving mode, all wall tones stop immediately when you release the last applicable key.
Ctrl+Shift+X cycles from Off to While moving to Always and back to Off, announcing each mode.
Wall tones start at 40% volume with a range of 6.072 meters (about 20 feet).
Change WallToneMode, Range (meters), and Volume (0 to 1) in the
`[Wall tones]` section of `BepInEx/config/inkbound.access.cfg`. Obstacles and floor edges use the same tone set.
Changing the feedback does not change movement: the game's normal wall sliding remains active.
