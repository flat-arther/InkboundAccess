# Logbook

Focused item details use [custom review buffers](buffers.md) through the
existing Alt review controls. Artwork is included there; F2 retains its stats action.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

F1 opens the native Logbook from gameplay, including equipment focus. It uses the native HUD
button, preserving unlock/tutorial restrictions. The game action is `OpenLogbook` and honors
`InputBindings.json` at startup. F1 or Escape closes the Logbook through its native close handler;
In the post-run flow, closing returns to the hub.

The accessible tabs are **Quests and Milestones**, **Progression**, **Glossary**, **Victory Board**
and **Leaderboard**. Leaderboard is hidden offline. Milestones shares the Quests page; the Records
tree shares Progression. The seven native page identifiers remain unchanged internally.

Left/Right on the tab strip selects a tab. Tab enters its content; Shift+Tab returns to the strip.
Ctrl+Tab / Ctrl+Shift+Tab switch tabs from within a page. Quests, Season and Victory Board announce
the native "Needs attention" state, including when the selected tab's visual gleam is hidden.

Logbook's opening/closing fades and post-run reward animation sequence are disabled while
the mod is enabled. Native scene loading and data initialization still run normally; current
quest, season and collection values are presented directly without rewinding for animations.
Daily challenges retain their leaderboard request and destination. Before mounting, the Logbook
primes its party-size/date/friends controls from the native opening parameters so the initial
response agrees with the visible filters, including non-Solo Daily Challenge links. Mod-owned
requests set the native spinner while pending and retain stale-response guards.
Other modal screens and
native action locks still apply. Other menu fades are also disabled; their content animations remain enabled.
Opening timestamps appear under `[screen-opening]` in the mod log.

Vestige set rows in Glossary read their current counts, thresholds and bonuses; item buffers
add further keyword explanations. Tracking quests opens on first focus of the Quests and Milestones tab or its page. The first visit to each of
the Progression and Victory Board tabs explains how to read its progress and claim rewards,
including when the Logbook opens after a run. See [Tutorials](tutorials.md).

## Direct navigation

Use Ctrl with the number row to switch pages. Alt shortcuts apply within the active
page's content. They return to remembered rows and leave the review buffer keys free.

| Key | Tab | Quick Nav |
| --- | --- | --- |
| Ctrl+1 | Quests and Milestones | Alt+Q Quests, Alt+T Tracked quests, Alt+M Milestones, Alt+S Sort order |
| Ctrl+2 | Progression | Alt+P Progression, Alt+R Records |
| Ctrl+3 | Glossary | Alt+G Glossary tree, Alt+A Aspect, Alt+M Only Mastered |
| Ctrl+4 | Victory Board | Alt+R Rewards, Alt+O Objectives |
| Ctrl+5 | Leaderboard (online) | Alt+F Filters, Alt+R Results |

Alt+S and Alt+A open the choices directly. Select with Enter or cancel with Escape
to return to your previous row. Alt+M in Glossary focuses the checkbox for inspection.
Space toggles it. Alt+R on Victory Board focuses a reward without claiming it.

## Pages

- **Quests and Milestones:** quest tree, Tracked quests list, Milestones list, then its sort dropdown.
  The quest tree contains available native groups, sets, sections and quests. Distinct single-child levels
  remain explicit; identical consecutive headings share a row. Unnamed binding sections use the
  native binding name, such as Bonk or Leaping Strike. Native-hidden groups and empty resolved
  objective text are omitted. Only active native status fields supply group tooltips.
  The tree follows the native cards: group, quest set, section heading, quest, then the quest's steps.
  Each row speaks its level right after its name, before progress and state (`Speak to the
  Gatekeeper, objective, Complete`): `category` (a native group such as Orders of the
  Inkbound or Daily Quests), `quest set` (an entry of the native quest list, such as Unbound Villains or
  an aspect), `section` (a heading inside a quest set's page, such as Defeating the Menagerie or a
  binding name), `quest` (one quest card, which can be tracked) and `objective` (a step of a quest).
  Labels count progress after the level: categories, quest sets and sections read `3 of 5 quests
  complete` over the quests the native page lists (binding pages list only bindings with both an
  ascension and an augment quest), and `Complete` once all are done. A quest with one counted
  objective keeps the native `0/7`; checklists such as aspect quests and quests with step rows read
  `2 of 3 objectives complete, 1 hidden`. A complete quest reads only `Complete`. Objectives read `2 of 3`.
  Category tooltips keep only the daily reset countdown, not the native available-quest count.
  Quests are never nested inside quests; every card of a section is a sibling. A heading merges into
  its quest when it holds only that quest, or when one of its quests carries the heading's name (or
  hides its native title in favour of it); that quest takes the heading's description in its tooltip,
  and the section's other quests follow it at the same level. A sole quest with a different name keeps
  its own title, and the heading starts its tooltip. Quest labels read `name, current/required` where
  the game counts progress, including binding ascension/augment and core binding checklists (finished
  sub-objectives of all). Only Complete, Locked and Tracked are spoken; an incomplete quest has no
  state word. A quest with obscured objectives adds `N hidden`.
  A quest's children are only its steps. Quests the native card shows as one line (passive quests with
  a single objective) are leaves; quests with a native objective list have step children. The first step
  reads Complete once the quest has started and the turn-in step once the quest is complete, as on
  the native card. An objective counted by other quests (for example `Defeat every Villain once more`
  in The Menagerie) lists those still remaining in its tooltip once some are done. The link is the
  native one: the counted quest's completion records are the records the composite sub-objectives count,
  within the same native section.
  Rewards are on the quest row: its tooltip names every reward under `Rewards:`, including currency and
  XP, with each reward item's description after its name. Item rewards lead with the type the native
  tooltip title shows (`Vestige: Ink Tap`, `Head Slot: Scarlet Miner's Helm`, loot packs and plain
  items by their native type names); currency and XP have none. Each reward item (bindings, vestiges, consumables, trinkets, cosmetics and unlocks) adds its
  review buffers to the row, like the equipment HUD; cosmetics add their artwork description. Binding
  quests list the binding's own buffers first. Count-only daily quests are leaves, including composite
  daily counters.
  Obscured objectives read `Hidden objective` instead of punctuation that speech may skip. Enter toggles
  tracking on available trackable quest rows using the native handler and tracking-limit dialog.
  A **Tracked quests** list follows the tree (Tab), labelled `Tracked quests, 3 of 5` with the native
  tracking limit. Each entry reads the quest and its quest set. Enter jumps to the quest's row in the
  tree, expanding its path; Delete untracks it through the native tracking handler.
  Tracking or untracking (from the tree or the list) says `Tracked` or `Untracked` and the quest name
  once the game confirms it. The refresh stays quiet when focus is unchanged and keeps the tree's
  remembered row; untracking a list entry then announces the entry focus lands on.
  Left/Right collapses/expands; step children cannot activate their parent quest.
  Daily group tooltips read the native countdown without unsolicited timer announcements.
  Binding unlock quests remain separate even where the native visual combines them into one card.
  Direct links expand the ancestor path to their target quest.
  The **Milestones** list follows Tracked quests. Its label includes the shared native XP reward:
  **Milestones, each awards 7,000 XP**. Each read-only row contains its native name and progress
  (or Complete), with no repeated XP column or row description. The shared reward comes from
  current milestone data; if a future catalogue has differing rewards, each row reads its own XP.
  A **Sort order** dropdown follows the list, with **Default order**, **Progress descending** and
  **Progress ascending**. Progress uses the clamped native completion ratio rather than raw counts;
  equal ratios keep native order, and unknown progress sorts last in either direction. Default
  order restores the native sequence. Sorting reorders mounted rows in place, keeps dropdown focus
  and remembers the previously focused milestone. Native data refreshes retain the list, sort
  control, chosen order and surviving rows. A new Logbook starts in Default order.
  Tab/Shift+Tab moves between the list and sort control. Enter/Space opens the dropdown, arrows
  browse choices, Enter selects and Escape dismisses the options. Direct native milestone openings
  land in the list. Row focus selects the matching original native page even after sorting, while
  the accessible tab stays Quests and Milestones.
- **Progression** (native `Season` adapter): flat list of explicitly labeled level/XP, progression/cosmetic rewards, solo/group ranks and rewards, and
  Return Home when present. Enter/Space claims an available reward; focus then rereads the row, which
  now shows the next reward. Each reward's tooltip gives its description (vestiges and other items add
  their review buffers; cosmetics and bundles add their artwork description), followed by the native
  status text, such as `Next reward available at Rank 4`.
  Each rank and its reward share one row: for example, `Solo Rank 0`, `Reward: Solo Challenger`,
  `Locked`. The level/XP summary remains separate because it applies to both progression and cosmetic
  rewards. With all four reward tracks present, there are five focus stops (six with Return Home).
  A rank with no next reward remains visible as read-only text.
  Post-run values are shown immediately, without the native reward animation sequence.
  The **Records** category tree follows this list in the Tab sequence, with named numerical
  records as children and native category labels. Its focus selects the matching native Records
  visual/category while the accessible tab stays Progression. Shift+Tab returns to the progression
  list. Native reward eligibility, pending requests and modal locks still govern reward actions.
- **Glossary** (native `Collection` adapter): one unlabeled tree followed directly by the **Aspect**
  dropdown and **Only Mastered** checkbox. The tab supplies the Glossary name. The tree has four collapsed top-level branches: **Bindings**, **Vestiges**,
  **Consumables** and **Keywords**. Bindings are alphabetical; each binding expands into nonempty
  **Ascensions** and **Augments** branches containing their named entries. Ascensions are leaves
  with their own descriptions; they do not contain further upgrade branches. Binding rows read
  their type, Will cost, cooldown and effect in their tooltip; ascensions and augments read their own effects. Augment labels include rarity.
  Vestiges and consumables are grouped by native rarity, lowest first, with alphabetical items
  within each group. Vestiges retain their set children and mastered lore. Item details and artwork
  remain available through the shared review buffers. There are no description rows.
  **Keywords** is one alphabetical list of native status, stat and mechanic definitions reachable
  through the game's registered keyword replacements, with duplicate names merged. It excludes
  item-specific helpers and set-tier text that are not keyword definitions. Definitions resolve
  native localization parameters when read; unavailable or blank definitions are omitted.
  Aspect uses the game's All, No Aspect and individual aspect options. It filters bindings (with
  their ascensions and augments) and vestiges; consumables and keywords are unaffected. Only Mastered
  has the description **Hides unmastered vestiges.** It affects only the Vestiges branch. Both controls
  remain available while browsing any category. An empty filtered category keeps a **No entries** leaf.
  There are no type or rarity dropdowns and no intermediate results panel or search edit field.
  Tree navigation uses the shared arrows and type-to-find controls; Enter also expands/collapses.
  Tab moves from the tree to Aspect, then Only Mastered; Shift+Tab reverses that order.
  Enter/Space opens Aspect, Enter selects and Escape closes its options. Enter/Space toggles
  Only Mastered. Escape otherwise closes the Logbook. Filter changes retain the mounted tree,
  controls and unaffected branches, restoring expansion and remembered focus within changed branches.
  Equivalent focus restoration is silent; a filter that removes the focused row announces its replacement.
- **Victory Board:** a **Rewards** list in ascending native requirement order, followed by the
  objectives tree. Each reward reads its native name, **Claimed**, **Claimable** or **Locked**, then
  **27 of 36 required objectives**. Progress is capped at that reward's requirement, so a completed
  reward reads **18 of 18 required objectives** even when the overall count is higher. The reward's
  description and item review buffer retain its cosmetic description/artwork. There are no sortable
  reward columns. Enter/Space claims an eligible reward through the native handler; locked, claimed
  and transaction-blocked rows remain readable but cannot activate.
  The tree label is the summary: **27 of 108 completed objectives**, followed by any **[name] ready
  to claim** lines and **Next reward: [name], requires 36 completed objectives.** Once all listed
  rewards are claimed, it reads **All rewards claimed.** Totals and thresholds come from current
  native data. All completed objectives contribute to the same count; specific objectives are not
  assigned to individual rewards. The tree contains **Incomplete**, then **Complete** categories;
  objective rows remain read-only. Tab/Shift+Tab moves between the list and tree using their
  remembered focus paths. Native refreshes keep both mounted controls and unchanged reward/objective
  rows, preserving focus and expanded categories. An objective moving between categories keeps its
  stable focus key; the destination path is prepared when restoring the focused objective.
- **Reward reveals:** the timed reveal after claiming a reward no longer blocks the Logbook; it
  closes on its own and ignores input. A vestige shown by both the reveal and the unlock banner is
  announced once.
- **Leaderboard:** party-size/date/Steam-friends filters and one sortable Rank / Player names /
  Score / Time table, all directly under the tab page. Player names are the character display names
  of the party members in that ranked run, matching the native row. There is no separate status
  area. Loading and no-results text are part of the table tooltip, alongside the cached-sort scope.
  A failed request hides the table and shows a standalone **Retry** button whose tooltip is the
  native failure text. Enter/Space retries the requested page with the current filters. Retry is
  hidden while requesting/results are available, and a pending request cannot be submitted twice.
  The table, filters and Retry remain mounted; failure/loading transitions preserve cached table
  rows and success rebuilds only changed result data. If the failed table held focus, focus moves
  to Retry; retrying returns to the table's remembered row/column. Filters and other roots retain
  their focus during background failures. Cached results retain the local player's native highlight.
  Rank, score and duration sort numerically. The tab is hidden offline.

## Continuous navigation

There are no accessible pagination controls. Milestone and Glossary item focus selects the corresponding
native page. The leaderboard represents every result in the selected slice in one table; unloaded rows
announce `Loading page N`, using the native page size and a one-based page number.
Focusing them requests their native page, updates the continuous table,
and preserves the row/column focus. Cached pages are displayed without another network request.
Requests are guarded against screen closure and filter changes, including initial loading.
Leaderboard sorting applies to cached entries; unknown rows remain at the end in both
directions, and newly loaded entries join the selected order. The server API supplies
ranked pages and does not offer global alternate sort orders. The table tooltip explains
this scope. Sorting and row/column focus survive result refreshes, and filters stay mounted.

Tables use the shared navigation: arrows move by row/column, Home/End selects the first/last data row,
Shift+Home/End moves along the current row, and Ctrl+Home/End selects table corners. Trees use Up/Down,
Left/Right, Home/End within the current level and Ctrl+Home/End across the tree.
Enter or Space on a Leaderboard column header cycles descending, ascending and natural order. Ctrl+Left/Right moves between headers.
Victory reward activation remains disabled for locked, claimed and transaction-blocked entries.

## Implementation and verification

The Progression list has no label; the selected tab already supplies its name.

Progression reward names and currency amounts come from `SeasonRewardData`, matching
the native reward hover handler. Manual currency icons do not contain the currency
identity and can carry a placeholder zero; those icon values are not reward readouts.
Currency names receive the actual `count` variable in a separate native localized
string, as native unlock notifications do. This resolves singular/plural tokens
such as `Trinket Key`/`Trinket Keys` without modifying shared currency assets.
Progression and Victory Board rewards use widget `Enabled` predicates for claim
availability, including pending requests, so direct activation also respects locks.

On opening, the adapter waits for native data and interaction readiness, selects
the requested page and builds it before mounting the accessible root. The final reveal
fade and post-run reward sequence are disabled for Logbook.
The first tab announcement therefore reflects the requested native page. This
supersedes the earlier animation-time Close-only presentation described below.
Controls and bindings are unchanged.
Quest direct links also pass the prepared quest's focus key to `UIManager.Add`, making
the quest itself the initial focus target. Expanding its path alone does not choose
the mount target, because ordinary logbook entry intentionally focuses the tab strip.

Accessible tab order is mapped explicitly instead of treating native enum values as accessible
indices. Native Milestones maps to Quests and Milestones; native Records (`Superlatives`) maps to
Progression. Selecting native content within either combined page does not switch the accessible
page. Native direct openings for Milestones/Records target that content on the combined page;
quest links retain their exact prepared quest target. Each section refreshes in place independently,
retaining the shared root/page and the other section's controls. Scoped replacement preserves tree
expansion, remembered paths, focused milestone row and milestone sort selection.

The adapter lives in `src/Screens/Logbook*.cs`. Harmony hooks attach after native registration and
mark affected pages dirty on native updates. Native callbacks perform tracking, reward claims, closing
and remote requests; independent read services are captured instead of pooled screen Components.
Native wrapper/tab/result changes schedule synchronization through the game-thread dispatcher;
shutdown still runs through `Core/Ticker.cs`. Widget predicates are read live without state scans.

Glossary rows calculate and cache their tooltip on first read, independently of expansion.
Sets, lore and binding ascension/augment children load when expanded. The complete original native
catalogue supplies all categories together. Focusing an item prepares the matching native visual
mode and page by its stable data GUID; this presentation change does not rebuild the accessible tree.
Aspect and mastery are independent of the native mode-specific control availability. All matching item
names are present immediately for navigation. Quests initially builds group/set headings; expanding a set loads its native
categories, quests, objectives and rewards. Existing expansion and focus survive data
refreshes, and quest links still open the ancestor path. This uses the shared tree's
optional one-time `ChildrenProvider`; ordinary trees retain their existing behavior.
Equipment catalogue and reward descriptions use `UnitEntityLocalizationContext` for
the local player: the native equipment context requires an equipment entity, which
catalogue entries do not have. Native helpers still resolve equipment, action and
status-effect parameters. No controls were added or rebound.

`script/test-logbook.ps1` checks declared Harmony targets/injection signatures, localization, the native
tab mapping and the installed DLL hash without launching the game. It does not verify live focus,
speech, visual synchronization, reward responses or network pagination.

### Glossary preparation and ID validation (2026-12-04)

`KeywordCatalog` prepares the complete ordered keyword catalogue from the authoritative native
resource registry after both localized tables and the replacement-string lookup are ready. Native
localization initialization, resource readiness and completed language changes schedule preparation
through the existing game-thread lifecycle dispatcher; hotload restoration supplies those same
independent services when startup has already finished. No per-frame readiness scan is used.

The cache contains definition references and localized names, and is keyed by asset library,
replacement resource and language. It survives Logbook closure. Locale changes wait for the native
table-loading completion event, rebuild the cache, and refresh the mounted keyword rows in place;
shutdown clears the cache and shared keyword lookup. Definitions containing current player values
remain formatted in the row's existing read context, rather than stored as static catalogue text.
If the tab is reached before queued preparation runs, it completes preparation synchronously and
still builds the full existing catalogue. No additional branch construction is deferred: all
previously present binding, vestige, consumable and keyword names remain available to typeahead.

The shared widget implementation now uses its maintained ID registries instead of rescanning and
copying existing trees for every added row; see [Widget identity validation](ui-refresh.md#widget-identity-validation).
Incoming subtree, bulk-operation and replacement safeguards remain intact.

Verification in the existing hidden-from-focus session found the English 68-entry cache ready
before the Logbook opened and before any Glossary widgets existed. Every one of the 375 base
catalogue/keyword row names was immediately present in the typeahead candidate set; entering Burn
focused its definition. All 68 English descriptions remained readable. A real native locale change
to German produced 64 named definitions (native translations can merge names or omit descriptions),
retained the mounted root/tree, then restored the original 68 English names. Reopening the Logbook
reused the same prepared catalogue instance.

Uninstrumented first Glossary switches measured 35.53 ms after hotload and 20.22 ms in a subsequent
new Logbook instance. The earlier diagnostic build measured 117.01 ms with Harmony timing hooks,
including 39.99 ms in 463 occupied-ID scans; those instrumented timings are not a controlled
benchmark against the later measurements. The build/install passed without warnings/errors,
with 298 widget refresh/identity checks, 133 typeahead checks, 83 item-buffer checks and 73 static
Logbook/keyword patch-target, locale and installation checks passing.

### Performance investigation (2026-10-30)

A Steam-launched hidden session reproduced the Collection freeze. Timings include
diagnostic Harmony instrumentation and are observations from this save/session:

| Operation | Measured time |
| --- | --- |
| Native logbook initialization | 112 ms |
| Accessible Quests construction | 321 ms |
| Accessible Collection construction, two builds | 11.16 s / 11.37 s |
| Native tab switching | At most 8.03 ms |
| Returning to the already-built Collection | 9.92 ms |

Collection eagerly creates 963 tree nodes, including descriptions and vestige set
tiers beneath collapsed items. On the second build, `GameText.Format` accounted
for 10.97 seconds. Widget ID scans added about 280 ms to that build; they are a
secondary cost. Nested timings overlap and must not be summed.

The equipment description context is created with `EntityHandle.InvalidEntity`
for the equipment handle, which fails `EquipmentDataLocalizationContext.IsValid`.
Its parameter lookups return no value and take the native error path. The mod then
retries replacement resolution and emits unresolved-parameter warnings. A read-only
100-lookup comparison took 36.58 ms with the invalid handle versus 1.17 ms with a
valid handle, returning an empty string versus the expected `2`. The valid player
handle in this comparison was only a diagnostic validity check, not a proposed
equipment identity or production fix.

The Victory Board jump was reproduced through the mod's internal input path:
press Right from Milestones with Collection dirty, let the synchronous build
finish, run the repeat tick while the key is still held, then release. Focus first
landed on Collection, then moved to Victory Board on that tick (14.31 seconds for
the instrumented sequence). The repeat deadline is assigned before synchronous
dispatch, so the long build makes a repeat immediately due. A bridge tap that
releases before the repeat tick remains on Collection. This explains why returning
to the now-cached Collection works quickly.

Quests separately renders each native quest set while constructing all branches,
then restores the selected set. Its 321 ms build and native initialization explain
smaller opening hitches in this session; an 11-second initial-open freeze was not
observed. Production behavior has not been changed by this investigation.

Run `script/invoke-http.ps1 -Command eval -Source script/probes/InspectLogbookPerformance.cs`
before opening the logbook, then again to read cumulative method timings. The probe
only instruments methods; it does not navigate or send input. Instrumentation ends
when the game exits. The corrective work should resolve catalogue parameters with
a suitable context, defer collapsed detail construction, avoid rendering every quest
set on opening, and prevent stale repeats following blocking dispatch.

### Fix verification (2026-10-30)

After the fix, a fresh Collection page built in 24.62 ms (29.10 ms including the tab
focus change), and Quests built in 1.71 ms. Native initialization remained about
117 ms. Subsequent filter rebuilds measured 26.28 ms for 248 vestiges, 14.36 ms for
42 bindings, 4.92 ms for 17 consumables and 6.19 ms for 42 augment groups. These are
instrumented session measurements, not timing guarantees. Restoring expanded rows
also restores their details, so refresh costs increase with the number expanded.

`script/probes/VerifyLogbookPerformance.cs`, run through `invoke-http.ps1 -Command eval
-Source ...` with the logbook open, passed 735 checks covering every collection mode,
nonempty descriptions, deferred construction, expansion/focus restoration, factory
retry/caching, deferred quest sets, key release and repeat deadlines. It simulates a
slow handler by expiring the deadline during dispatch, without sleeping or desktop
input. Intentional repeats still advance tabs; an immediately following repeat tick
does not. A separate native-query check confirmed a quest link expanded all three
ancestors and exposed its objective. No unresolved-parameter warnings or additional
game exceptions appeared during the successful checks. Audits passed all 59 Harmony,
localization, tab mapping and installed-DLL checks; deployment had zero warnings/errors.
The test window stayed hidden with the focus flag true; physical input and audible
speech pacing were not tested. The session was closed without advancing the saved run.

### Full quest tree audit (2026-10-31)

A muted, hidden Steam session expanded and inspected the complete live Quests tree,
including labels, descriptions, generated speech and native quest identities. The
snapshot contained 457 nodes and all 43 quests in the nine populated native sets.
It exposed problems not covered by the earlier loading/focus assertions:

- 41 empty labels: 40 objective rows and one empty group. The objective generator
  accepts nonempty localization keys even when their resolved strings are empty.
  These rows announce only a position, such as `1 of 5`.
- 17 unnamed native sections are assigned the same generic `Objectives` heading.
  Binding quest sections actually group a binding's ascension and augment quests.
  Internal Right/Down navigation under Magma Miner reproduced three identical
  `Objectives` siblings, corresponding to Bonk, Leaping Strike and Smash.
- Seven empty groups are exposed despite their native group buttons being inactive.
  Their tooltip lookups read inactive prefab text, producing bogus `00:00:00`
  countdowns even for story/achievement groups.
- Daily Quests repeats the same name at two consecutive levels; Core Bindings also
  repeats its heading. These are redundant navigation levels to assess alongside
  the rule to preserve meaningful native hierarchy.

The 154 `???` objective rows in this save are native obfuscation, not missing mod
labels; retain those restrictions. A corrective change should use the binding's
native name for binding section headings, omit empty resolved text rows, respect
native group availability and only read applicable visible status fields. Named
story sections, native quest identities, tracking and obscured objectives must remain
intact. No production UI change was made during this audit.

`script/probes/InspectQuestTree.cs`, run with `invoke-http.ps1 -Command eval -Source`,
expands and returns the full widget tree and matching native quest data. It changes
browsing state only and does not activate tracking or rewards. The local snapshot is
`tools/local/diagnostics/quests-tree.json`. Game audio was muted through FMOD's master
bus, mod audio volume set to zero, and diagnostic speech output suppressed; FMOD mute
was rechecked after navigation. No saved-run progress was advanced. The game was
closed after inspection.

### Quest tree correction (2026-10-31)

`LogbookQuests.cs` now follows the native group's `IsLocked()` visibility rule,
and reads status only from active native group/status objects. Empty objective
readouts are omitted after localization, retaining the original IDs of subsequent
objective rows. Sections without authored titles use their associated binding's
localized name. Unnamed sections without a meaningful heading are presented directly
under their set. Identical group/set or set/section headings share a row when no
separate locked state or section description needs to be conveyed; distinct story
sections, lock explanations and native quest/reward actions remain intact.

The corrected snapshot contains 408 nodes, three available groups, all 43 quests,
17 named binding sections and the same 154 obscured objective rows. There are no
blank labels or empty groups. Daily Quests retains its live countdown and description;
Orders of the Inkbound and Aspects read their native available-quest counts.

`script/test-quest-tree.ps1` expands the entire live tree and passed 933 checks for
labels, availability, native quest coverage, binding headings and duplicate levels.
`script/probes/VerifyQuestLinks.cs` verified all 43 direct links, focus preservation
through refresh, and restoration of 120 expanded branches. The updated
`VerifyLogbookPerformance.cs` also passed its 735 loading/repeat checks; collection
filter builds in that run took 4.89–25.09 ms. Live internal arrow navigation confirmed
Bonk → Leaping Strike → Smash. No new warnings/errors appeared after the existing
FMOD-listener startup warning. Deployment and all 59 static installation audits passed.

Verification used a muted hidden Steam session with diagnostic speech suppressed.
Native identities, visibility and generated readouts were inspected without advancing
the saved run or toggling quest tracking. Physical desktop input and audible speech
were not tested. The game was closed and diagnostic startup mode disabled afterward.

### Collection tooltip structure (2026-10-31)

Collection now follows the equipment HUD/draft convention: details live in `Description`
(the shared tooltip), with related entries as children. Tooltips are computed on demand
and cached for that row's lifetime; native data/filter/language rebuilds produce fresh
rows. This avoids formatting the catalogue when selecting a tab and makes tooltips
available before expansion. Existing type filter semantics and controls are preserved.

The updated `VerifyLogbookPerformance.cs` passed 2,797 checks in a muted hidden Steam
session. Across all four types it verified parent tooltips before expansion, no description
rows, native ascension/augment child counts, child labels/tooltips, consumable leaves,
filter refresh/focus restoration and repeat behavior. Page builds took 3.71–23.32 ms.
A native query confirmed Bonk's tooltip contained Will/damage, with nine augment children
and effect tooltips. All 59 static installation audits passed; the final build/install had
zero warnings/errors. No new warnings/errors followed the existing FMOD startup warning.
The test game was closed without advancing the saved run; physical input and audible
speech pacing were not tested.

### Native Collection hierarchy and readout verification (2026-10-31)

The native Collection is a filtered, paged catalogue. Vestiges and consumables are
individual entries; hovering/selecting an entry opens its card. Vestige sets and
set thresholds are card/tooltip information rather than native tree categories.
Bindings are shown alongside ascensions; the Augments view groups augment entries
by binding. The mod's vestige ? set/lore, binding ? ascension, and binding ? augment
branches are an accessibility representation of those relationships, not a native
vestige-set grouping. Item names remain available immediately; details are tooltips.

Collection no longer has an intermediate results panel or an accessible Search edit
box. Filter controls stay mounted while the tree is replaced directly under the tab
page, preserving selected item/child IDs and expansion. No remaining controls were
rebound. At the time of this verification, startup presentation waited for native
animation readiness. The November 4 change described above supersedes that gate.

Final verification passed 1,166 full-tree checks, 2,805 Collection/loading/repeat checks,
all 43 quest links and 36 layout checks. The snapshot has 318 nodes, all 43 quests and
154 explicitly labeled Hidden objective rows. All four daily quests are leaves with
comma-separated progress and multiline reward tooltips. Quest refresh retained focus
and 73 expanded branches. Startup speech was Logbook, panel / tabs / Quests, tab, 1 of 6;
no disabled state was spoken. Progression labels read Level 2 / XP 56,000/70,000,
Solo Rank 0 and Group Rank 0, with separately named rank-reward buttons.

`VerifyLogbookLayout.cs` checks direct Collection placement/search removal, available-tab
mapping, offline visibility/skipping, Season labels and Close availability using restored
presentation flags. Its post-run check simulates the initial animation flag; a real
end-of-run sequence was not performed. All 66 installation audits passed, with no new
game warnings/errors after the existing FMOD startup warning. Test sessions were muted,
hidden and closed afterward without advancing the saved run. Audible screen-reader
behavior and physical input were not exercised. The final Level/XP wording was matched
to live native header text (the tab is named Progression, not the internal Season name)
and installed after the live session; the earlier layout run used the same values with
Season-prefixed labels.

### Combined rank rewards and remaining native parity gaps (2026-10-31)

Solo/group rank values now live on their reward buttons. Their requirement/effect tooltips
and native claim handlers are unchanged. Level/XP stays separate from the two level-based
reward buttons. The muted hidden session passed 42 layout checks, including five focus
stops and retained tooltips. Additional native-query checks verified both no-next-reward
cases remain visible as StaticText, and a data refresh preserves combined-row focus.
Final build/install had zero warnings/errors; all 66 static audits passed. No rewards
were claimed, saved-run progress was not advanced and no new warnings/errors appeared
after the existing FMOD startup warning. Audible speech/physical input were not tested.

Source comparison at that point identified these further parity gaps (the first two
were subsequently implemented below; the leaderboard jump was declined by the user):

- **Keyword/stat explanation tooltips:** native `CardUI.CreateHelperHoverEvent` exposes
  additional ability/status/item helper definitions and stat explanations. Collection
  currently reads the main description, costs, attributes and set details, without those
  supplementary definitions. The aspect screen already has keyword readout support that
  could be shared rather than introducing a separate format.
- **Binding-type icons:** native binding cards display an icon from their action tags;
  Collection's accessible binding tooltip currently reads Will/cooldown/effect text,
  without an equivalent label for that icon's meaning.
- **Leaderboard focus on the player's entry:** native `playerPageButton` sets
  `focusPlayerNextUpdate`, requesting the local player's page. The mod's continuous table
  does not expose an equivalent explicit jump action. This gap was identified from the
  native/mod source paths; online server behavior was not exercised in the offline test.

Search and decorative artwork/rarity colors were excluded from this parity comparison.

### Collection keyword/stat helpers and binding types (2026-10-31)

Collection tooltips now include the native card's supplementary helper text. Equipment
uses its primary stat definitions and `AdditionalHelperDatas`; bindings/ascensions use
`StatusEffectHelper.PopulateAdditionalHelperDatasFromAbilityData`, including its status
requirements; augment children use the status effect's `GetAdditionalHelperDatas`.
Helper parameters resolve in the same native player `HelperData` context as the game
popup. Binding type is the localized name of the first action tag with an icon, matching
the native card's selection rule. No labels are inferred from asset filenames.

The aspect screen's keyword formatter was moved to `GameText.WithKeywords` and extended
for native stat definitions. It uses localized templates, native parameter/text/icon
formatting, newline composition and identity-based deduplication. Collection tooltips
remain cached on first read; augment effect/helper text is likewise deferred to reading.
The tree structure and controls are unchanged. No leaderboard jump action was added.

`VerifyCollectionHelpers.cs` passed 2,298 checks covering 210 binding/ascension readouts,
378 augments, 42 stat explanations and 1,013 keyword explanations; 20 conditional helpers
remained hidden. The existing 2,805 Collection/loading/repeat and 42 layout checks also
passed in the muted hidden Steam session. Builds measured 3.13–34.58 ms across collection
types. The final build/install had zero warnings/errors and all 66 installation audits
passed. No new warnings/errors followed the existing FMOD startup warning. The saved run
was not advanced; no reward/item actions were activated. The session was closed afterward.
Physical input and audible speech pacing were not tested; the aspect selector itself
was not opened in the saved run.

## Opening performance

See [opening measurements](logbook.md) for the native scene-loading,
tab-initialization and accessible-focus timing breakdown measured on 2026-11-05.

## Logbook opening performance

### Live measurements (2026-11-05)

Measured five openings in a Steam-launched hidden development session, then removed
the diagnostic Harmony patches and measured five more openings using the existing
production opening logs. Entered the Atheneum without advancing a run, claiming rewards
or changing tracking. Speech output was disabled during the measurements; desktop
keyboard/mouse input was not synthesized. This measures accessible focus readiness,
not audible speech latency. The game was closed afterward.

The extended `script/probes/InspectLogbookPerformance.cs` times native wrapper setup,
all seven tab initializers, native visual initialization, accessible construction and
presentation. Its timeline starts at native `ScreenSystem.OpenScreen`, records the
scene-load request and Unity `sceneLoaded`, then records registration and presentation
completion. This excludes any input-to-event delay before `OpenScreen`.

| Opening | Before scene request | Scene load/activation | Scene loaded to registration complete | Registration to presentation complete | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| First | 53.80 ms | 235.75 ms | 146.44 ms | 66.41 ms | 502.40 ms |
| Repeat 1 | 39.43 ms | 222.70 ms | 95.41 ms | 59.62 ms | 417.16 ms |
| Repeat 2 | 39.66 ms | 249.29 ms | 115.39 ms | 57.67 ms | 462.01 ms |
| Repeat 3 | 39.87 ms | 239.59 ms | 106.94 ms | 64.60 ms | 451.00 ms |
| Repeat 4 | 39.88 ms | 228.03 ms | 97.01 ms | 60.37 ms | 425.29 ms |

These timeline columns partition elapsed opening time. The method timings below are
nested within those intervals and must not be added to them or to their parent methods.

| Timed method | First opening | Repeated openings |
| --- | ---: | ---: |
| Native `LogbookScreen.InitializeInternal` (wrappers/data) | 44.80 ms | 32.65–33.10 ms |
| Native `LogbookScreenVisual.Initialize` (all tabs and initial values) | 91.55 ms | 63.06–81.30 ms |
| Accessible `LogbookScreen.Build` (root/tab structure) | 3.38 ms | 0.28–0.79 ms |
| Accessible `LogbookScreen.Present` (selected page, mount and focus) | 21.88 ms | 16.74–19.93 ms |

Across five openings, native tab initializer means were: Quests 24.17 ms, Collection
10.63 ms, Statistics 11.19 ms, Victory Board 6.16 ms, Leaderboard 3.20 ms, Milestones
1.38 ms and Progression 0.85 ms. These exclude additional wrapper application within
the parent visual initializer. Method totals include diagnostic overhead; some shared
text/widget methods also run outside Logbook opening, so their session totals should
not be attributed entirely to Logbook.

After removing the diagnostic patches, five opening-to-focus measurements were
493.5, 420.3, 444.2, 411.7 and 409.8 ms (435.9 ms mean). The instrumented mean was
451.6 ms. These are separate samples, not a paired overhead measurement. They confirm
the same approximate opening cost without the detailed method patches. Earlier user
session logs measured 594–681 ms; the hidden test environment does not reproduce that
exact range, so these results should not be treated as a measured improvement.

Scene loading/activation is the largest measured interval and occurs on every opening.
Source confirms normal closure unloads the Logbook scene; opening loads it again.
The scene interval includes Unity loading, object activation and native lifecycle work,
not just disk reads. Per-object activation costs have not been separated further.

The 58–66 ms after registration is **not all accessible UI construction**: actual
presentation took 17–22 ms, with the remaining roughly 40–45 ms outside that method
in event/frame handoffs and readiness scheduling. Removing fades does not remove these
handoffs, scene loading or native initialization.

No production behavior was changed for this investigation. The next performance target
is scene lifecycle/loading, followed by unnecessary hidden-tab initialization. Deferring
tabs alone cannot remove the larger scene interval. Reusing a loaded scene would need
fresh native callbacks/data, correct resource ownership and teardown verification.

The bridge reported the game window hidden with background updates enabled; Unity's
`windowFocused` flag remained true. There were no new gameplay exceptions in the bridge
log. One test-harness timeout occurred while initially waiting for an incorrect root ID
(`game` instead of `gameview`); subsequent waits used actual focus/root IDs. The existing
FMOD listener startup warning was also present. Raw snapshots are local ignored artifacts
under `tests/LogbookPerformance/bin/`.
