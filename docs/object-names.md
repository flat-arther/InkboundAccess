# Object names

Enemies, characters, totems, loot, pickups, interactables and other scanner objects
receive a number after their native name only when another object shares that name.
The first object of a name keeps it plain; later ones are numbered from 2:
`Inkling Slasher`, `Inkling Slasher 2`, `Inkling Slasher 3`. An object with a unique
name has no number. Numbers are assigned when an object is first encountered by an
accessible readout, rather than from distance or scanner order.

The scanner, cursor inspection, binding target summaries, incoming forecasts, enemy
attack area labels, review buffers, vote announcements and Events share the same
entity-based identity. Moving, changing aim or temporarily leaving the scanner (outside
the combat area, hidden for combat) does not renumber anything. Revival orbs keep their
player's name. Your own scanner entry reads You.

## Units

Enemies and other units count up within an encounter. Dying or disappearing does not
free a number, so reinforcements never reuse a defeated enemy's number. Unit counters
and mappings clear at the native end of the combat victory sequence (after cleanup), on
defeat UI start, and on stage changes. Existing Events entries retain their copied names
when counters reset for the next encounter.

## Other objects

Objects keep their number while they exist, including across combat. A number frees up
once its object is gone: removed from the world, picked up, no longer offered to you, or
used up (the same rules that remove it from the scanner). A newly seen object takes the
lowest number not held by a present object of its name, so a name left alone reads plain
again. Object numbers clear on stage changes.

## Implementation

`Combat/UnitNames.cs` resolves native unit names and localization fallbacks and owns the
unit lifecycle resets. `Combat/IdentityNames.cs` formats both kinds and resets on stage
changes; `IdentityNumbers` counts units and `ReusableIdentityNumbers` frees object numbers,
storing only entity IDs and names. `Exploration/WorldModel.cs` numbers non-unit scanner
objects and vote names; `WorldModel.StillPresent` decides whether an object is gone,
checked only when another object of that name needs a number. Lifecycle resets observe
the real native presentation stream; targeting simulations do not reset identities.
No player controls are added or changed.
