# Chat

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/ChatScreen.cs` adapts native communication chat with shared widgets. It follows the
reference template's `UI/inGame/ChatPanel_CAI.lua`: the message field always edits, sends only
on explicit Enter, and clears after sending while leaving the panel open. Moving focus never sends.

| Control | Action |
| --- | --- |
| Backslash (`\`) in gameplay, Equipment or Party | Open chat using the current send channel (`OpenChat`) |
| Shift+Backslash | Open chat set to Party before the first focus announcement (`OpenPartyChat`) |
| Enter in Message | Commit/send through the native handler; clear the field and keep editing |
| Tab / Shift+Tab | Move between Message, Channel, History, Show messages and Close |
| Enter / Space on Channel | Open the Local/Party dropdown; arrows browse, Enter selects, Escape cancels |
| Up / Down in History or Show messages | Browse messages or filter checkboxes |
| Home / End, Page Up / Page Down in a list | Jump within the list |
| Enter / Space on an actionable message | Open the sender's native player actions |
| Enter / Space on a filter | Toggle the category |
| Escape, or activate Close | Close chat and restore previous focus |

Both opening actions are remappable through `InputBindings.json`. Openings land directly in
the Message field, whose label names the authoritative send channel, for example Message Party.
The send channel and history filters are independent. Local targets the current server instance;
Party targets the native party channel. Native localized channel slash shortcuts remain supported.
Connection availability and native locks are checked again at commit and send; unavailable sends
retain the draft and report the reason. Empty commits do nothing. Closing clears the native draft.

History contains the latest 200 communication entries for this game process, oldest first.
First entry into History starts at the latest message; subsequent visits retain selection.
Entries copy native formatted, profanity-filtered text and sender IDs, never native pooled UI rows
or callback Components. Player messages read `Lobby, FlatArther: hi` or `Party, FlatArther: hi`
in both history and incoming speech. The native sender wrappers are replaced using structured
message arguments; the censored body and player-authored brackets are preserved. This localized
chat template uses the requested comma/colon punctuation. List positions follow through the shared widgets.
Eligible player messages are buttons invoking the native chat player handler;
other entries are static text. Player actions reuse the existing adapter, including Block/Unblock.

The five filters are Local, Party, NPC conversation, Pings and System messages. All start enabled
and retain their state for this process. They govern both displayed history and automatic incoming
speech; hidden messages remain in bounded history for later review. All included incoming messages,
including the local player's native send echo, queue speech without interruption. No speech settings
or native tab customization are exposed. Combat, status, draft-pick and upgrade narration is excluded
at collection, leaving that to Events. Reward/unlock notices (vestiges/equipment, cosmetics and bundles,
Vault Dust rewards/refunds) are also excluded from history and chat speech by native message identity,
including nested localized messages. Ordinary system notices remain available. The native NPC channel distinguishes conversation from draft
upgrades, which share a filter enum bit. Native NPC text is included when its filter is enabled,
including dialogue also handled by the conversation UI.

New entries and filter changes reconcile only history rows, retaining the root, input draft, other
controls and surviving message widgets. Focus restoration is scoped and silent; updates never take
focus from filters or a covering player-actions popup. Native closure/destruction removes the panel.
Tick/shutdown run through `Core/Ticker.cs`; plugin startup order is unchanged.

## Verification

`scripts/test-chat.ps1` checks declared Harmony targets/parameters, localization and the installed
DLL, then runs `tests/UI/ChatChecks.cs` against that installed assembly without launching Unity.
The managed checks exercise category exclusion (including the NPC/upgrade alias), opening chords,
panel order, explicit-commit policy, draft retention on focus changes, actionable rows, bounded
history, filter reconciliation, surviving widgets, eviction fallback and modal focus protection.
Native screen timing, actual chat delivery, multiplayer actions and audible output still require
live gameplay verification. No diagnostic sends messages to other players.
