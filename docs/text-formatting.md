# Game text and icons

Use native UI labels/descriptions from game controls, fields or verified native keys rather than
copying their English into the mod locale. GameText.UI, GameText.DialogOption and
GameText.CosmeticSlot cover static captions and shared actions; GameText.Label/Of preserve
current native text. Mod labels are for missing native text, accessibility-only controls and
instructions, or explicitly requested wording. See the [native UI text audit](native-ui-text.md).

Use the game's player-facing wording in screen text and localization: aspects, bindings and Will.
Native titles, descriptions and banners remain authoritative.

## Shared formatting

`GameText.WithKeywords` is the shared native helper readout formatter for aspects and
Collection. It appends stat definitions first, then keyword definitions, resolving
native name/description keys through the supplied localization context. Repeated native
identities are emitted once; null and fully empty definitions are omitted. Names and
descriptions use the localized `format.keyword` template and existing `Message` newline
composition. Callers supply the game's eligible helper list rather than inferring
keywords from the rendered description. Collection uses the native player HelperData
context for these supplementary definitions and the native icon-bearing action tag
name for its binding-type label.

Compose player-facing readout parts with newline separators (`\n`) through `Message.Join`.
The shared rich-text cleaner preserves line breaks, normalizes CRLF/CR to LF and collapses only
horizontal whitespace. Native sentence punctuation is preserved. This also applies to nested
messages and localized templates, including vestige threshold earned markers.

At the final output boundary, `ScreenReader.Say` calls `TextUtil.ForSpeech`. It runs the
shared text/icon filter, removes stray spaces before sentence-ending periods, then
replaces line breaks with `, `. If the preceding nonblank line
ends in punctuation, including Unicode punctuation, the separator is a single space instead.
Line-edge whitespace and blank lines are removed. For example, `HP 20\nShield 5` becomes
`HP 20, Shield 5`, while `Restore 4 HP.\nEarned` becomes `Restore 4 HP. Earned`.
Logging, debug speech records and Prism speech/braille receive this final text. Widget fields,
buffer entries and localized composition continue to preserve newlines until output.

`Localization/GameIcons.cs` formats text icons before `TextUtil.StripRichText` removes TMP markup.
The [native icon audit](text-icon-audit.md) supplies the evidence for the catalog and matching rules.
`assets/text-icons.json` contains references to native localization keys, not translations inferred
from code identifiers. It has 33 gameplay icon definitions, 31 semantic icon tokens, and the native
replacement-key references needed to resolve their labels.

The game localization provider is captured through `GameText.Localization`. Names and complete
phrases resolve in the active native locale; the cache is cleared when the provider or locale changes.
Core mod-owned fallback words use `icon.*` in the mod locale table. Standalone health uses Health in
English, while authored HP remains HP. Other native locales retain their own resource wording.

Icon tokens remain private speech markup until the complete phrase reaches the formatter. This
preserves distinctions such as Orb Chance versus Will Per Orb even though they share a sprite.
The private markup is never written into the game's visual UI.

The formatter suppresses an icon only beside a verified equivalent native label in the same phrase.
It preserves paragraph, line and other-icon boundaries, and checks complete word boundaries. Exact
inflected forms authored outside replacement tokens, including styled plural endings, are recorded
from the corpus. Japanese/Chinese labels can abut numbers or adjoining characters. A matching word
elsewhere in a sentence or heading does not suppress an icon on another row.

Standalone icons retain their verified meaning. Currency amounts use the native singular/plural
forms, including the invariant Japanese and Chinese forms. A shared bare sprite without source/stat
context reads Unlabeled icon and logs its unresolved identity once, rather than guessing the first
stat that happens to use it. Controller glyphs keep their previous behavior; their actual remapped
actions/device meanings require a dedicated input-context adapter.

## Typed fields and stat rows

World/scanner loot descriptions use `WorldModel.DescribeItem` and the native equipment localization
context for vestiges and consumables, rather than reading their description key without a context.
This resolves parameters such as `[action.Jo2d59nU.paramInt]` from native action data. Pickup and
totem descriptions likewise use their native tooltip contexts. Both object buffers consume the
shared formatted scanner description.

Draft binding descriptions label Will cost and positive cooldown explicitly, for example:

```text
1 Will, 5-turn cooldown, Restore 4 HP to yourself or an Ally.
```

The draft uses the binding card's data values. Binding replacement uses the native adjusted Will
cost calculation for current bindings. The resource noun follows native localization. Own structural
format templates currently use the mod's existing English fallback. No player controls changed.

`GameText.Prepared` resolves remaining parameters in a native card while preserving its prepared
stats, draft filtering and ascension wording. It no longer expands icons into spoken words before
surrounding wording is available. Supplemental keyword/set explanations remain deferred.

For a typed icon-only stat span, use `GameText.StatValue(preparedSpan, stat)` or the underlying
`GameIcons.FormatStat(span, nativeStatName)`. Pass one stat span, not a paragraph of different stats.
This preserves the distinction between a card row with a printed stat name and an icon-only tooltip
row. A future tooltip adapter must supply its actual stat. Do not restore a first-match global
sprite-to-stat registry.

Compose readouts with localized templates and existing `Message` operations. Never humanize sprite
or enum identifiers as player-facing names.

## Regeneration and verification

```powershell
.\scripts\audit-text-icons.ps1
.\scripts\build-text-icon-catalog.ps1
.\scripts\test-text-formatting.ps1
```

The audit exports the native corpus and lookup fixtures under ignored `.local-tools/icon-audit/results/`.
The catalog builder stores native key references and exact corpus inflections in `assets/text-icons.json`.
Review the preferred semantic meanings when regenerating after a game update.

The test runner compiles the production formatter against the installed .NET 10 reference pack,
without NuGet, network access, Unity or speech output. It checks 4,890 exact readouts, including 4,636
complete native phrases, and wording preservation on all 5,444 icon-bearing entries across five
languages. Five entries need their original shared-sprite tokens; their source-aware path is checked
separately. Typed stat fixtures distinguish shared sprite meanings. Currency forms, local boundaries,
Restoration, Pass, prices and score rows have dedicated cases.

`scripts/probes/VerifyUpgradeDraft.cs` additionally checks the full binding description through the
installed screen adapter's card readout, along with the existing panel/activation fixtures. It uses
isolated game-thread fixtures and intercepts speech/submits. See the development log for runtime
launch limitations and which checks ran.
