# Chat

In the Chat panel, Alt+M jumps to the message field, Alt+H to History and Alt+F to Filters.
Alt+C opens Channel directly on the current choice. Enter selects a channel and Escape
cancels. Both return to the previous control and preserve unsent message text.

Message recall keeps the last 50 distinct committed inputs in memory across chat openings
and channels until the module unloads. Previous messages never appear in command suggestions.

While the panel is mounted, NodeUI handles keyboard editing. The native field is read-only
for keyboard input but still accepts programmatic draft updates and native channel changes.
Closing the panel restores its previous setting. To verify in Message Lobby, type `/`,
press F2 on a physical keyboard, release it and press Down. The second
command should be announced. Escape should leave just `/` with no trailing space.

Player messages play a soft paper-and-ink cue: Local uses a page flick and one bright drop;
Party uses a page turn and two warm descending drops. Your own messages also play the cue,
including Shift+F3/F4 shares. NPC, system, ping and gameplay entries do not. Ctrl+M > Settings > Audio cues >
Chat has separate volume sliders with previews; zero mutes that channel's cue. Sounds are
independent of chat history filters and speech output choices and follow master mod audio volume.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

`Screens/ChatScreen.cs` adapts native communication chat with shared widgets. It follows the
reference template's `UI/inGame/ChatPanel_CAI.lua`: the message field always edits, sends only
on explicit Enter, and clears after sending while leaving the panel open. Moving focus never sends.

| Control | Action |
| --- | --- |
| Backslash (`\`) in gameplay, Equipment or Party | Open chat using the current send channel (`OpenChat`) |
| Shift+Backslash | Open chat set to Party before the first focus announcement (`OpenPartyChat`) |
| Shift+F3 anywhere | Send the focused control's label, value and description to Party |
| Shift+F4 anywhere | Send the current review buffer entry to Party |
| / at the start of Message | Hear the number of matching localized commands and channel shortcuts. The count repeats when the matches change |
| F2 in Message | Focus a list of matches for the first word, or all commands in an empty field |
| Up / Down in suggestions | Browse matches without editing the draft |
| Home / End in suggestions | Jump to the first or last match |
| Enter in suggestions | Replace the command, preserving arguments. Press Enter again to send |
| Escape in suggestions | Dismiss the list and keep editing |
| Page Up / Page Down in Message | Recall older or newer inputs. Moving past the newest restores the draft |
| Enter in Message with suggestions closed | Send through the native handler and clear the field |
| Tab / Shift+Tab | Move between Message, Channel, History and Filters |
| Enter / Space on Channel | Open the Local/Party dropdown; arrows browse, Enter selects, Escape cancels |
| Up / Down in History or Filters | Browse messages or category checkboxes |
| Home / End, Page Up / Page Down in a list | Jump within the list |
| Enter / Space on an actionable message | Open the sender's native player actions |
| Enter / Space on a filter | Show or hide that category in History |
| Escape, or activate Close | Close chat and restore previous focus |

Both opening actions are remappable through `InputBindings.json`. Openings land directly in
the Message field, whose label names the authoritative send channel, for example Message Party.
The fixed sharing shortcuts send directly without opening Chat, changing the selected channel,
clearing a draft or moving focus. Shift+F3 omits role, state, position and extra review details.
Shift+F4 sends only the selected entry's text, without a buffer title, and keeps its review position.
Sharing requires an available native chat connection and a current party. It also works from
Logbook, Settings, Pause and other covering screens: native chat panel visibility and editor
locks do not gate these direct sends.
The field supports the shared [text editing shortcuts](input.md#text-fields).
The send channel and history filters are independent. Local targets the current server instance;
Party targets the native party channel. Native localized channel slash shortcuts remain supported.
Local remains available during runs: native `MessagingSystem.TryGetChannelFromChatMode`
uses `CurrentServerInstanceId` without a hub-only restriction. It targets the run's current
server instance, not the Atheneum instance left behind. The native history category is called
Lobby, so that label does not imply delivery to the hub during a run. The mod sends through
the same native handler. This was verified from game source; cross-instance delivery has
not been tested by sending multiplayer messages.
Connection availability and native locks are checked again at commit and send; unavailable sends
retain the draft and report the reason. Empty commits do nothing. Closing clears the native draft.

History contains the latest 200 communication entries for this game process, oldest first.
The Chat review buffer exposes the same filtered history without opening the panel; Alt+Minus
selects it, Alt+Up/Down browses, and Alt+End reaches the latest entry. It appears between
Run details and Events at the end of the buffer cycle and says `No messages` when empty.
The buffer starts at the newest message on first use, then remembers its reviewed entry
across buffer changes and UI focus changes. New messages do not move that position;
Alt+End jumps to the newest. Buffer position is independent of the panel's History selection.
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

The seven output categories are Local, Party, Voiced NPC conversation, Unvoiced NPC conversation,
Pings, Emotes and System messages. [Emotes](emotes.md) are local descriptions of player actions.
Other players' emotes enter History and speech only if the player is visible in the
game camera when the emote starts. Your own emotes still appear when the camera moves away.
Emotes never send a message or play the incoming chat cue.
Pings include persistent world locations and focused-item review buffers; see [Multiplayer pings](pings.md)
for J, Shift+J, Alt+J and the cross-screen Ctrl+Enter item control. Ping descriptions are part
of the message, so incoming speech and Chat buffer review include the item details.
The panel's Filters list has one checkbox per category. These session-only choices show or
hide retained history, survive closing/reopening Chat, and do not change automatic speech.
Each category also has saved Disabled, History only and History and speech choices in Ctrl+M > Settings under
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

### Party activity

System includes mod-only notices for your own party join/leave, other members joining/leaving,
and leader changes. Confirmed native `PartySystem.SetParty` updates supply copied roster
identities; unchanged refreshes produce no entries. Native join/leave chat echoes are excluded
from accessible history to prevent duplicates. Native visual chat is unchanged, and the mod
does not send these entries to other players.
Your own entries say `You joined Ink Readers.` and `You left Ink Readers.` when the
party has a name, or `You joined Sam's party.` / `You left Sam's party.` otherwise.
The fallback uses the party leader's character name (another known member if the leader
name is unavailable). Backend response names are copied before native roster handling;
the departing party's last known name is retained for the leave entry.

Native authoritative unit suspension/resumption supplies disconnected/reconnected notices for
party members in the current world. Clean unit removal says that the member left the current
world; a later return to that same server says they returned. These are deliberately distinct:
removal can mean logging out or travel, and does not prove an account logout. Server changes
reset connection tracking. Prediction, server simulations, strangers and your own unit are
excluded. No frame polling is used. The party roster has no online flag, so account-wide
login/logout while a member is in another world cannot be inferred reliably from it.

Other reviewed native notices already include invitations and responses, kicks, joining a
party run, run availability/termination, leader abandonment, command feedback and server alerts.
These remain in System rather than introducing more filter categories.

New entries and filter changes reconcile only history rows, retaining the root, input draft, other
controls and surviving message widgets. Focus restoration is scoped and silent; updates never take
focus from filters or a covering player-actions popup. Native closure/destruction removes the panel.
Tick/shutdown run through `Core/Ticker.cs`; plugin startup order is unchanged.

## Verification

`script/test-chat.ps1` checks declared Harmony targets/parameters, localization and the installed
DLL, then runs `tests/UI/ChatChecks.cs` against that installed assembly without launching Unity.
The managed checks exercise category exclusion (including the NPC/upgrade alias), opening chords,
panel order, explicit-commit policy, draft retention on focus changes, actionable rows, bounded
history, output levels and persistence, shared mod settings/reset registration, independent history checkboxes,
filter reconciliation, surviving widgets, eviction fallback and modal focus protection. Notice
checks cover Events categories/participants, nested identities, native wording, local level-up
echo suppression and preservation of communication notices and player-authored text.
Roster checks cover own joins/leaves, other member changes, repeated refreshes and a leader
change after native member objects are mutated in place.
Native screen timing, actual chat delivery, multiplayer actions and audible output still require
live gameplay verification. No diagnostic sends messages to other players.
