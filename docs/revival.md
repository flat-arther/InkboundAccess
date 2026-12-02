# Co-op revival and shared lives

Player deaths consume the native shared life pool. If a life remains before the
death, the game creates a revival orb at the fallen player's position and spends
one life. A death with no remaining life creates no orb. Activating an existing
orb spends no additional life.

The orb's native revival ability has a 1.5-metre range and resolves during the enemy
phase. A surviving player stands in range and ends their turn through the usual
end-turn action. Assisted revival multiplies the fallen player's native revival
health percentage by the configured multiplier (two in the installed data), capped
at full health. If no friendly players are alive at the next player-turn start,
remaining orbs activate automatically with the normal revival health percentage.

If every player is dead without an orb, the native battle-loss condition ends the
run. A surviving player's combat victory instead returns fallen teammates at 1 HP
before subsequent healing effects. These rules come from `RespawnOrbHelper`,
`WorldEngineHelper`, `CombatEngineHelper` and the decoded orb ability/AI definitions.

## Lives readout

The Run details review buffer and Party tree share a `lives` entry reading
`Shared lives remaining: {count}` from `UnitCombatDB.GetLifePoints()`. It appears
during runs, includes zero, and is read again from native state rather than
deducting lives locally. The hub omits it. Party updates retain the same row and
focus as the value changes. See [Review buffers](buffers.md) and [Party HUD](party-hud.md).
