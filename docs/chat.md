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
| Tab / Shift+Tab | Move between Message, Channel, History and Message output |
| Enter / Space on Channel | Open the Local/Party dropdown; arrows browse, Enter selects, Escape cancels |
| Up / Down in History or Message output | Browse messages or category dropdowns |
| Home / End, Page Up / Page Down in a list | Jump within the list |
| Enter / Space on an actionable message | Open the sender's native player actions |
| Enter / Space on a category | Open its output dropdown; arrows browse, Enter selects, Escape cancels |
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
NPC messages read `NPCName: dialogue`, using the native localized sender name and dialogue
body without the native sender wrapper, in both history and incoming speech.
Eligible player messages are buttons invoking the native chat player handler;
other entries are static text. Player actions reuse the existing adapter, including Block/Unblock.

The six output categories are Local, Party, Voiced NPC conversation, Unvoiced NPC conversation,
Pings and System messages.
Pings include persistent world locations and focused-item review buffers; see [Multiplayer pings](pings.md)
for J, Shift+J, Alt+J and Equipment Ctrl+Enter controls and location behavior.
Each has Disabled, History only and History and speech choices, shared with F12 under
Announcements > Chat. Disabled hides matching messages and suppresses incoming speech;
History only keeps them for manual review; History and speech also announces new messages,
including the local player's native send echo, without interruption. Voiced NPC conversation
defaults to History only. Unvoiced NPC conversation and the other categories default to History
and speech. The previous NPC conversation preference carries over to Voiced NPC conversation.
Changes apply immediately and persist under `Chat announcements` in
`BepInEx/config/inkbound.access.cfg`; Reset settings restores these defaults.
Hidden messages remain in bounded history for later review. Reenabling a category restores its
retained messages without replaying speech. The send channel is independent of output settings.
Native tab customization is not exposed. Combat, status, draft-pick and upgrade narration is excluded
at collection, leaving that to Events. Reward/unlock notices (vestiges/equipment, cosmetics and bundles,
Vault Dust rewards/refunds) are also excluded from history and chat speech by native message identity,
including nested localized messages. Party level-ups, friendship increases, mid-run modifier
activation and run-quest abandonment are routed to Events instead of accessible chat history or
chat speech. They follow Events output preferences independently of Chat preferences; native
visual chat is unchanged. Invitations, party changes, command feedback and server alerts remain
available in chat. The native NPC channel distinguishes conversation from draft
upgrades, which share a filter enum bit. Unvoiced overhead lines, such as the Repository and
Bindery responses, use Chat for their history and speech. When the conversation panel presents
an unvoiced line, its focus announcement reads the line once and Chat keeps the history entry.

New entries and filter changes reconcile only history rows, retaining the root, input draft, other
controls and surviving message widgets. Focus restoration is scoped and silent; updates never take
focus from filters or a covering player-actions popup. Native closure/destruction removes the panel.
Tick/shutdown run through `Core/Ticker.cs`; plugin startup order is unchanged.

## Verification

`scripts/test-chat.ps1` checks declared Harmony targets/parameters, localization and the installed
DLL, then runs `tests/UI/ChatChecks.cs` against that installed assembly without launching Unity.
The managed checks exercise category exclusion (including the NPC/upgrade alias), opening chords,
panel order, explicit-commit policy, draft retention on focus changes, actionable rows, bounded
history, output levels and persistence, shared F12 settings/reset registration, dropdown synchronization,
filter reconciliation, surviving widgets, eviction fallback and modal focus protection. Notice
checks cover Events categories/participants, nested identities, native wording, local level-up
echo suppression and preservation of communication notices and player-authored text.
Native screen timing, actual chat delivery, multiplayer actions and audible output still require
live gameplay verification. No diagnostic sends messages to other players.
