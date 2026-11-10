# Enemy names

Enemies receive a number after their native name, including the first enemy of each
kind: `Jabber 1`, `Jabber 2`, `Crab 1`. Numbers are assigned when first encountered by
an accessible readout, rather than from distance or scanner order.

The scanner, cursor inspection, binding target summaries, incoming forecasts, enemy
attack area labels, review buffers and Events share the same entity-based identity.
Moving, changing aim, dying or disappearing does not renumber other enemies. Newly
encountered enemies of the same name receive the next unused number. Players,
friendly characters, revival orbs and ground hazards retain their existing names.

Counters and entity mappings clear at the native end of the combat victory sequence
(after cleanup), on defeat UI start, and on stage changes. Existing Events entries
retain their copied names when counters reset for the next encounter.

`Combat/UnitNames.cs` resolves native names and localization fallbacks for all unit
readouts. `EnemyIdentityNumbers` stores only entity IDs and per-name counters.
Lifecycle resets observe the real native presentation stream; targeting simulations
do not reset identities. No player controls are added or changed.
