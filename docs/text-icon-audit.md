# Text icon audit and proposed formatting rules

Audited on 2026-10-28 without controlling the running game. The follow-up implementation of the
rules and draft field labels is described in [text formatting](text-formatting.md).

## Coverage and reproducibility

`scripts/audit-text-icons.ps1` reads all nested native localization tables, joins IDs to their shared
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
.\scripts\audit-text-icons.ps1
```

Diagnostic artifacts are under ignored `.local-tools/icon-audit/results/`: `summary.json`,
`entries.csv`, `occurrences.csv`, `inventory.csv`, `native-labels.csv`, `stat-icon-meanings.csv`, and
`english.json` and `native-text.json`. The raw and expanded text, locale, native key, icon and surrounding text are retained
for every occurrence. Fresh bundle output and bundle hashes are preserved under `.local-tools/icon-audit/`.

## Confirmed cases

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

## Runtime-generated text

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

## Proposed rule order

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
