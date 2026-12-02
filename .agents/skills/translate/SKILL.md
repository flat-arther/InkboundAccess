---
name: translate
description: Translate the mod's authored strings into one game-supported language, end to end - verify game locale support, harvest the game's own vocabulary from Unity Localization, decide register, draft assets/locale/<lang>/*.json, validate mechanically, verify composed lines against the live game, review, and commit. Use when asked to translate the mod or add/update a language.
argument-hint: <locale-code>
---

Produce a complete set of `assets/locale/<lang>/*.json` files for the target locale (e.g. `fr-FR`, `de-DE`, `ja-JP`, `zh-CN`).
The translation source is `assets/locale/en-US/*.json` (`ui.json`, `combat.json`, `world.json`, `settings.json`, `tutorials.json`, `appearance.json`, `artwork.json`).

Work through the phases in order. Each depends on the one before it.

## Phase 0 - Preconditions

- Launch Inkbound through Steam with the dev server enabled (or `.\scripts\dev-game.ps1 -Start -Background -Mute`).
- Verify the game actually ships the target locale (`LocalizationManager` follows `LocalizationSettings.SelectedLocale?.Identifier.Code`, so a locale the game lacks will never load):
  ```powershell
  .\scripts\dev-game.ps1 -Command eval -Code 'return UnityEngine.Localization.Settings.LocalizationSettings.AvailableLocales.Locales.Select(l => l.Identifier.Code + " (" + l.LocaleName + ")").ToArray();'
  ```
  Abort if the target locale is not in `AvailableLocales` (ignore `en-US (Pseudo-Locale(pseudo))`).

## Phase 1 - Harvest the game's vocabulary

Do not translate Inkbound-specific terms from memory. Query Unity Localization's string tables in the target locale alongside `en-US` via `scripts/dev-game.ps1 -Command eval`:

- `UIStaticStringTable`
- `DialogStaticStringTable`
- `CosmeticSlotStaticStringTable`
- `RegionDisplayNameStaticStringTable`
- `MessageStringTable`
- `SoMiscStringTable`
- `SoStatDataStringTable`
- `SoReplacementStringsDataStringTable`

Use `LocalizationSettings.StringDatabase.GetTable(tableName, locale)` to compare `en-US` and target values side by side. Harvest the official game terms for:
- Aspect, Binding, Will, Vestige, Trinket, Trinket Key, Augment, Kwill, Binder, Vault Dust, Cosmetic Vault, Logbook, Atheneum, Run, Daily Challenge, Health Pod, Orb, Glyph, Party, Reroll, Shield, Damage, Damage Resist, Cooldown, Turn.

These harvested terms are authoritative for the entire translation. Do not commit stale harvested dumps to the repo; harvest live from the game.

## Phase 2 - Register

Decide formality and register BEFORE drafting:
- Match the register of the game's own localization in the target language (e.g., French `vous`, German `du`, Japanese `です・ます`, Chinese `你`), as shown by the harvested `UIStaticStringTable` and `DialogStaticStringTable` strings.
- For diglossic languages where spoken TTS diverges from written style, confirm the variety with the user before drafting.

## Phase 3 - Draft `assets/locale/<lang>/*.json`

Translate all keys from each `assets/locale/en-US/<file>.json` into the matching `assets/locale/<lang>/<file>.json` in exact key order:
- **Screen-reader style:** terse, spoken-first phrasing, distinguishing word first, matching capitalization conventions of the English entry (respecting target-language orthography such as German noun capitalization).
- **Plain punctuation only:** NO em-dashes (`—`), en-dashes (`–`), or typographic/curly quotes (`“ ” ‘ ’`). Use plain ASCII quotes or hyphens.
- **Locale-appropriate joining:** do not blindly copy English spaces or commas around `{var}` slots into CJK or other scripts; use the target language's own punctuation/spacing.
- **Placeholders:** preserve every `{var}` placeholder verbatim (exact variable names, never drop or invent).
- **Gendered languages:** never inflect a standalone adjective/status key for a runtime-supplied noun if those nouns vary in grammatical gender; use invariant phrasing or a head noun.
- **Logical order:** write strings in logical character order (even for RTL scripts).

## Phase 4 - Validate mechanically

Run the structural validator:
```powershell
python scripts\validate-locale.py <lang>
```
This gates valid UTF-8 JSON, no duplicate keys within or across files, exact file and key parity with `en-US/*.json`, no empty values, exact `{var}` placeholder parity, and no forbidden typographic punctuation. Fix until it exits 0.

## Phase 5 - Verify against the live game

Deploy `assets/locale/<lang>/*.json` to `<GameDir>\BepInEx\plugins\InkboundAccess\assets\locale\<lang>\`, switch `LocalizationSettings.SelectedLocale` to `<lang>`, reload the mod (`.\scripts\dev-game.ps1 -Command reload`), and verify composed outputs via `eval`:
- `LocalizationManager.Language`
- `Loc.T("game_view")`, `Loc.T("position", ...)`
- Counted/pluralized keys (`tree.item_count_one` / `tree.item_count`, `binding.cooldown_one` / `binding.cooldown`, `trinkets.keys_one` / `trinkets.keys`)
- Dynamic native icon names (`GameIcons.WillName`)
- Joined/formatted templates (`store.tree_balance`, `format.*`)

Restore `LocalizationSettings.SelectedLocale` back to `en-US` when done.

## Phase 6 - Fresh-eyes review

Spawn ONE clean-context review subagent comparing `assets/locale/<lang>/*.json` against `assets/locale/en-US/*.json` and the harvested vocabulary. Instruct it to report ONLY factual mistranslations, terminology mismatches, register breaks, or dropped information (not stylistic preferences). Apply fixes, re-run `validate-locale.py`, and re-verify any touched composed lines.

## Phase 7 - Commit

Commit `assets/locale/<lang>/*.json` on its own commit (e.g., `Locale: add French (fr-FR) translation`).
