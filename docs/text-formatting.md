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
The [native icon audit](text-formatting.md) supplies the evidence for the catalog and matching rules.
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
.\script\audit-text-icons.ps1
.\script\build-text-icon-catalog.ps1
.\script\test-text-formatting.ps1
```

The audit exports the native corpus and lookup fixtures under ignored `tools/local/icon-audit/results/`.
The catalog builder stores native key references and exact corpus inflections in `assets/text-icons.json`.
Review the preferred semantic meanings when regenerating after a game update.

The test runner compiles the production formatter against the installed .NET 10 reference pack,
without NuGet, network access, Unity or speech output. It checks 4,890 exact readouts, including 4,636
complete native phrases, and wording preservation on all 5,444 icon-bearing entries across five
languages. Five entries need their original shared-sprite tokens; their source-aware path is checked
separately. Typed stat fixtures distinguish shared sprite meanings. Currency forms, local boundaries,
Restoration, Pass, prices and score rows have dedicated cases.

`script/probes/VerifyUpgradeDraft.cs` additionally checks the full binding description through the
installed screen adapter's card readout, along with the existing panel/activation fixtures. It uses
isolated game-thread fixtures and intercepts speech/submits. See the development log for runtime
launch limitations and which checks ran.

## Text icon audit and proposed formatting rules

Audited on 2026-10-28 without controlling the running game. The follow-up implementation of the
rules and draft field labels is described in [text formatting](text-formatting.md).

### Coverage and reproducibility

`script/audit-text-icons.ps1` reads all nested native localization tables, joins IDs to their shared
keys, and follows 205 replacement-token definitions. It keeps dynamic values as placeholders rather
than guessing gameplay state. It validates parsed entry counts and rejects duplicate keys or unsupported
YAML block scalars. It also joins stat icon replacements to their actual stat definitions/name keys.

The audit covers 19 table collections and five languages: English, German, French, Japanese and
Simplified Chinese. There are 60,604 localized entries in total. English contains 12,120 entries;
each other language contains 12,121. English has 1,104 entries containing icons after replacement
expansion, with 1,455 icon occurrences and 85 distinct named sprites. Fifty sprite names are controller
glyphs and 35 are other text icons. Across the five languages there are 7,151 icon occurrences.
No indexed-only sprite forms were found in these localized entries.

A fresh extraction of the installed localization bundles produced the same expanded localization
entry CSV as the existing decompiled export, verified by SHA-256. This confirms the text inventory
against the installed game. The tables include unused/legacy entries; these counts do not imply every
entry is reachable during gameplay. Runtime-generated values require the code review below as well.

Run from the repository root:

```powershell
.\script\audit-text-icons.ps1
```

Diagnostic artifacts are under ignored `tools/local/icon-audit/results/`: `summary.json`,
`entries.csv`, `occurrences.csv`, `inventory.csv`, `native-labels.csv`, `stat-icon-meanings.csv`, and
`english.json` and `native-text.json`. The raw and expanded text, locale, native key, icon and surrounding text are retained
for every occurrence. Fresh bundle output and bundle hashes are preserved under `tools/local/icon-audit/`.

### Confirmed cases

| Native source | Pattern / finding | Required behavior |
| --- | --- | --- |
| Restoration: `AbilityData_description-MpluCBL0-0fdb63faf32f80946993626a7f592920` | `Restore [amount] [healthresource] to yourself or an Ally.` The resource token expands to the health sprite followed by **HP**. | Keep the authored HP; do not add Healing/Health before it. |
| `UI_UpgradeDraftScreen_PassHealth` | `[healicon] [health:n0]`, with no printed HP or Health label. | Supply Health for the icon and retain the amount. |
| `UI_HudRunInfoScreen_DailyDescription` | Score rows such as `10 [hpicon]: 200`, `1 [goldcurrencyicon]: 100`, and `100 [runcurrencyicon]: 100`. | Retain the unit on each row. A heading mentioning HP or currency does not make the row's icon redundant. |
| `UI_CardUI_Cost` | Currency sprite plus `[count:n0]`; no printed currency name. | Supply Kwillings, with the amount. |
| Quest: `QuestData_displayName-2eMw0yP1-10e5efbf9be6bcc48b63cf95b506c90f` | `Gain +100% [abilitypowericon]`; its sprite's player meaning is **Omni Damage**. | Keep the stat meaning, not just `Gain +100%`. |
| Native replacement tokens | Icon followed by HP, Shield, Max HP, Will, Kwillings, Crit Chance/Damage, binding type, or other full native wording. | Preserve the wording once; suppress a proven duplicate icon meaning locally. |
| Native stat meanings | `Stat_ErmongsEgg` is used for **Hatched** and **Shield Mastery**; `Stat_ManaPerOrb` is used for **Orb Chance** and **Will Per Orb**. | Use the associated stat/template context; the first stat sharing a sprite is not a universal name. |

For the English health sprite specifically, excluding the replacement-definition table itself,
there are 98 occurrences. Ninety-two have HP directly following. The other six are the Pass amount
and five daily-score HP rows. This establishes real cases for both suppressing and retaining its
spoken meaning. `[healicon]` and `[hpicon]` both resolve to the same `Stat_Heal` sprite; its internal
name does not distinguish those uses.

Several other sprite names are misleading. The native definitions pair `DamageType_Piercing` with
Omni Damage, `Stat_CritChance` with Crit Damage, and `Stat_CritDamage` with Crit Chance. A sprite named
`AbilityStat_DecreaseManaCost` appears in the Orb Cooldown Reduction replacement. Player-facing
wording must come from verified native meanings, not identifier humanization.

One sprite can also accompany multiple complete phrases: `Resource_Mana` appears beside Will,
Will Cost and Cost Discount. The full phrase must survive; replacing it with a single generic
resource name would remove meaning. `native-labels.csv` contains 39 distinct English icon/label
pairs as evidence, not automatically approved synonym rules.

### Runtime-generated text

`CardUI.Set` supplies separate `statIcon` and `statName` variables to `UI_CardUI_StatEntry`:

```text
[amountString] [statIcon][statName]
```

The stat's printed name identifies the value here, so its matching icon should not add another name.

`TooltipHelperArea.Set` uses the stat's `ReplacementStringKey` as the value of a variable misleadingly
called `statName`. The native `UI_TooltipScreen_Helper_Stats` template is:

```text
[amountString][statName]
```

That variable can contain only a sprite. Removing it can leave a bare number. This is a concrete
case where the same underlying stat needs different treatment in two UI contexts.

`UpgradeDraftScreenVisual.Set` constructs the reroll currency icon token from the currency type and
injects it into `[icon] [cost:n0]`. The currency meaning must be retained. A numeric value with no
sprite, such as the draft's Will cost or cooldown field, needs its semantic field label from the
screen adapter; an icon formatter cannot infer meaning from `1` or `5` alone.

### Proposed rule order

1. Preserve semantic provenance while resolving native replacement tokens and typed UI fields.
   Distinguish a complete resource/stat label from an icon-only amount or typed stat row.
2. For a complete native resource/stat phrase, keep its localized wording. Suppress an icon only
   when its meaning is already represented by that same phrase. Use reviewed template/meaning
   associations from this audit, including HP as the authored health wording.
3. For prepared TMP text where provenance has already been lost, compare against verified native
   labels for that sprite in the active locale. Check the same adjacent phrase with correct text
   boundaries; never suppress based on a word elsewhere in the sentence, another line, or a heading.
   Do not use unrestricted prefix matching which could confuse Crit Chance and Crit Damage.
4. If there is no equivalent local wording, supply the verified icon meaning. For the standalone
   health icon, use Health as requested. Preserve singular/plural currency wording through the
   native amount-aware labels. Leave existing HP wording intact when it is already printed.
5. When one sprite has multiple meanings, the typed stat or native replacement token decides.
   Keep such cases out of a global first-match sprite-to-stat registry. Unresolved meanings remain
   explicit development cases, rather than silently losing the icon or speaking its code name.
6. Handle controller glyphs through the actual input/action/device mappings. They are a separate
   family from resource/stat formatting and must respect remapping.

The audit supports a small formatter with explicit semantic cases and per-locale native label sets.
It does not support deleting all icons, or treating any following text as proof that an icon is
redundant. Existing authoring mistakes/legacy data and future game updates still need review.

Before deployment, use the extracted rows as regression cases: Restoration retains HP once;
Pass, price, score and icon-only quest rows retain their units; the two stat-row layouts preserve
their names; the shared/misnamed sprites use native wording; and all five locales keep their own
resource/stat phrases. Dynamic remapping and generated values also need typed fixture checks.
