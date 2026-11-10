# Player information in the Atheneum and party

Investigated the installed game's decompiled native UI and world presentation code
on 2026-11-09. These are source findings; no multiplayer session was launched.
"Lobby" below means the shared Atheneum world. An invitation/friend entry or a party
roster whose character has not loaded has less information than a world entity.

| Information | Other players in the Atheneum | Party members with a loaded world entity |
| --- | --- | --- |
| Character name | Native overhead identification | Party panel and details |
| Level and rank emblem | Native overhead identification enables these in the hub | Party panel reads level and difficulty tier |
| Aspect | The world client resolves aspect data for player animation/model presentation; no named aspect tooltip was found for hovering another player | Explicit aspect icon in the Party panel; aspect tooltip in Party Details; accessible Party description and Aspect branch |
| Appearance | Visible character model/cosmetics | Character portrait/model and nameplate in Party panel |
| Activity | Native overhead typing, feedback or disconnected icon; scanner/cursor player names append the corresponding status | Same scanner/cursor status for a loaded member; no new Party-tree activity field |
| Health/shield and Will | No public player hover inspector found; friendly units are explicitly excluded from ordinary world tooltips | Native Party panel reads health/shield and current/max Will |
| Kwillings and Glyphs | No public player hover inspector found | Explicit per-member Party panel currency readouts |
| Turn completion and leadership | Separate from public overhead identification | Explicit native Party indicators |
| Bindings, trinket, passive, vestiges and set bonuses | No general stranger-build inspector found in the reviewed paths | Native Party Details resolves these for each other party member; the mod's Party tree also exposes augments and consumables through current world data |
| Member whose world entity is unavailable | A chat/friend identity alone does not supply a build | Roster name/leader and account-level party fields remain, but native Party Details falls back to the character name |

For a loaded lobby character, the mod can resolve aspect through
`CharacterClassDBHelper.TryGetCharacterClassData`, the same API already used by
`LivePartyBuild.Aspect`. `UnitAnimationSystem.LookupCharacterClassAndUpdateViewer`
does this for player viewers without a party-membership check. This supports reading
a nearby player's aspect when their class data is present; it does not establish
that every roster/friend entry contains aspect or that the native game labels a
stranger's aspect in text. The mod exposes one shared aspect/level/rank entry first
in the Player buffer, Party descriptions and scanner/navigation review of loaded
player entities. The native best solo/party rank's localized tier label is reused.

Native source paths under `decompiled/Assembly-CSharp/ShinyShoe/`:

- `OverheadScreenVisual.UpdateVisibilitiesAndPolledAttributes` and
  `UnitIdentificationDisplay.Set`: friendly-unit character names, hub level/rank,
  and typing/feedback/suspension indicators. The rank display is enabled in the hub.
- `TooltipScreenVisual.ShowWorldUnitTooltips`: returns immediately for friendly
  units, so ordinary hover is not a public character sheet.
- `UnitAnimationSystem.LookupCharacterClassAndUpdateViewer` and
  `WorldPlayerUnitController`: aspect-dependent presentation for loaded players.
- `PartyScreen.UpdatePartyInformation` (the class/stat update block),
  `PartyMemberVisualData`, `PartyScreenVisual.SetPartyMemberData` and `CharacterPartyDisplayUI`:
  member aspect icon, portrait, leader, stats, currencies and turn indicator.
- `PartyDetailsScreen.HandleEventOpenPartyDetailsScreen` and
  `PartyDetailEntryUI.Set`: only iterate party members; resolve their current world
  entity and build, with a name-only fallback when entity/status data is absent.
- `Ares/Networking/PartyMember`: roster payload contains leader flag, IDs,
  character display name, ranked difficulty and daily participation fields;
  it contains no aspect, equipment or live combat stats.
- `PlayerInteractScreen` and `PlayerInteractScreenVisual`: Invite/Kick, Report,
  and context-dependent Block/Unblock; no general player-inspect action.

The distinction is between what the native UI displays and what replicated world
data lets the mod resolve. A missing public inspector should not be described as
missing data, and a loaded character's data should not be assumed to exist for an
unloaded party member or a friend-list entry.
