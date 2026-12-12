# Multiplayer pings

Pings use the game's native multiplayer events to notify the current party. They do not send
typed messages or depend on the chat send-channel dropdown. Native visual markers
still expire normally; accessible ping entries stay in the shared 200-message chat history.

| Control | Action ID | Action |
| --- | --- | --- |
| J | `PingCharacter` | Ping the character's current ground location |
| Shift+J | `PingCursor` | Ping the navigation cursor's object, or its ground location |
| Alt+J | `PingScanner` | Ping the current scanner selection |
| Ctrl+Enter on an item or its details | `PingEquipment` | Ping the containing binding, consumable or vestige when it has a valid native handle |
| Shift+P | `CursorModeToggle` | Switch grid/polar aiming without moving the cursor |

All these actions are remappable through the existing gameplay bindings. World pings are available
from gameplay and its HUD, with the active-root and world-input locks intact. Item pings follow
the shared item context in any screen, including replacements, rewards, results and item cards.
The native binding ping requires an actual binding owned by the local player; the inventory
ping requires a current consumable/vestige instance. Data-only catalogue entries, unowned
previews, remote-player bindings and copied Chat snapshots cannot manufacture those handles.
The ping action is absent from those views. It is also absent from new-binding drafts
and standalone augment drafts, while consumable and vestige draft choices retain it when
their native item handles are valid. No `Item cannot be pinged` announcement is produced.
Detail children, including augments and set details, ping their containing binding or vestige.
Standalone augments/sets and trinkets have no native item-ping representation; trinket controls,
including Ctrl+Enter Favorite, remain unchanged. Empty slots do not send pings.
The item must be current, visible and enabled in the active UI; native loading and modal locks
remain intact. No selection, purchase, equip, reroll or draft acceptance occurs when pinging.
The action ID remains `PingEquipment`, preserving
saved remappings. Missing scanner selection reports No target.
Scanner entries without a native object-ping type, such as zone boundaries, send their ground point.
As with the native control, pinging shareable loot can also share it with teammates.

Each world ping names its sender and the object at the point, or Ground location, followed by the
scanner's distance and compass direction. The saved point stays at the original ping location.
When reading history or its buffer, distance/direction refresh from the character or navigation
cursor according to the scanner-distance setting. After leaving that world context, the entry
keeps its receipt-time location readout. Location pings do not follow a moving target.

Focus a ping in chat History and use the usual Alt review controls. Object pings supply the same
object details as scanner review, plus location. Binding pings use the Equipment item buffers,
including adjusted Will, cooldowns, descriptions, artwork, ascended state and augment buffers.
Consumables and vestiges use the same item details, dynamic stats, keywords and vestige-set
breakdowns as Equipment. Chat messages read the sender and item name, including critical state
for native charged-binding pings, then any location and the complete description. Item/object details are copied when received, so later consumption,
destruction, upgrades or scene changes cannot replace the original subject or invalidate its buffer.

Descriptions are part of the message itself, so incoming announcements and the Chat buffer
read them without inspecting a separate tooltip. Bindings, consumables and vestiges use the
same description renderer as Equipment, including native effect text, adjusted values,
keywords and applicable set details. Consumable and vestige messages also include the rarity
normally read in Equipment's row label.
Loot consumables and vestiges use these same Equipment descriptions and review buffers when
pinged in the world. Other object pings expose their copied scanner details.
Native object/item pings retain their copied custom review buffers. Description expansion
affects accessible history and announcements; native multiplayer payloads remain unchanged.

Pings obey Ctrl+M > Settings > Announcements > Chat > Pings (Disabled, History only, History and speech).
The native local-input echo records immediately; its authoritative replay does not add another
entry. Remote delivery accepts party members. Native text-only ping entries are excluded from the
accessible history to avoid duplicating these richer entries; native visual chat remains unchanged.

`Screens/ChatPings.cs` observes the four native VisualEffectsSystem ping handlers and submits native
world input events. `ChatItemPings` resolves focused shared item contexts and validates live
local handles before native submission. It has no Party-chat fallback for unsupported subjects.
`ItemBufferSources` binds/unbinds the remappable action alongside the subject lifecycle.
Captures copy strings and buffer lines inside callbacks; they do not
retain pooled event/Components references. History refresh retains unaffected widgets and focus.
