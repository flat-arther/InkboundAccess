# Native UI text policy and audit

Use the game's localized labels, descriptions and messages whenever they cover the control.
Do not copy its English into the mod locale or replace it with invented captions unless the user
explicitly requests different wording. This rule is also recorded in AGENTS.md.

Prefer `GameText.Label` and `GameText.Of` for actual controls/text fields. For captions serialized
beside an interactive component, use verified native keys: `GameText.UI` for UIStaticStringTable,
`GameText.DialogOption` for shared dialog actions, and `GameText.CosmeticSlot` for cosmetic slots.
These retain localized references rather than translated text, allowing native language changes.
`GameText.Key` returns empty for unresolved keys instead of announcing internal key names.

The source audit on 2026-11-09 covered screen adapters, label helpers and shared widget labels:

| Area | Corrections |
| --- | --- |
| Settings and connection window | All setting captions, Preferred Online Region and language-lock explanation use native text. Checkbox captions remain distinct from On/Off values. |
| HUD and main menu | Native icon tooltip titles/descriptions, Cosmetic Vault, DLC callout, name-entry action and public-name warning. |
| Name editing and code redemption | Native screen captions name fields whose titleLocEvent is empty; native button labels name their actions. Name help inserts the actual confirmation caption. |
| Appearance and aspect selection | Native preset/skin/hair/color headings and save/name buttons, Select an Aspect and Show in Logbook. Real native design names take precedence over artwork descriptions. |
| Cosmetics, emotes and store | Native screen/type/slot names, including special emote slots and Cosmetic Bundle; ownership filter, Owned/Free and confirmation captions. |
| Party, chat and Trinkets | Native matchmaking/invite controls, selector headings, party-size button labels, chat filters, Select Trinket, currency readout and Favorites. |
| Logbook | Native filter/reward captions, leaderboard headers/error and obfuscated-objective text. |
| Run configuration/results | Native selected/max-rank captions/readouts and result outcome/rank/challenge text without invented prefixes. |
| Notifications and dialogs | Native banner titles and toast content; native shared Close/Cancel/Confirm actions. Quest progress toasts retain the explicitly requested context prefix. |

Remaining mod text is intentional for accessibility-only structure/actions, review buffers,
preview/event summaries, custom navigation/sorting/retry guidance, unlabeled visual states and
choices, and explicitly requested wording. RGB/hex controls, swatch/design descriptions, build
branches, player-count/date selectors and the connection-mode grouping lack equivalent native
captions. Native item names and descriptions still take precedence wherever supplied.

Do not substitute an unrelated native string just because its English looks similar. Vestige
Mastery is a tooltip heading, not a Mastered state. Parameterized currency/party-count text also
cannot serve as a bare caption without the required context. Accessible composition templates
that combine native data remain distinct from native labels.

`scripts/test-native-ui-text.ps1` validates native caption keys/parameter requirements, serialized
cosmetic-slot mappings, settings coverage and the fields with absent titles. Screen-specific
checks validate Harmony targets and installed files. They do not launch Unity; live language
switching, native visuals and audible pacing remain to be verified in an authorized game session.
