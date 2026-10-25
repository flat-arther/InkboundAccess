# Keyboard input and remapping

The mod owns keyboard input: all keys are blocked from the game's native bindings.
Keyboard actions and text entry are handled by the mod; no changes to the game's key bindings are needed.

Game action keys can be remapped in `<game>\BepInEx\config\InkboundAccess\InputBindings.json`:
`{"GameActions": {"ActionId": {"Key": "F1", "Shift": true}, "OtherAction": false}}`. `false` unbinds an
action. Key names are Input System `Key` values.

See [scanner.md](scanner.md) and [movement.md](movement.md) for action IDs and default controls.
