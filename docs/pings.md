# Multiplayer pings

Pings use the game's native multiplayer events to notify the current party. They do not send a
typed message to general chat or depend on the chat send-channel dropdown. Native visual markers
still expire normally; accessible ping entries stay in the shared 200-message chat history.

| Control | Action ID | Action |
| --- | --- | --- |
| J | `PingCharacter` | Ping the character's current ground location |
| Shift+J | `PingCursor` | Ping the navigation cursor's object, or its ground location |
| Alt+J | `PingScanner` | Ping the current scanner selection |
| Ctrl+Enter in Equipment | `PingEquipment` | Ping the containing binding, consumable or vestige slot |
| Shift+P | `CursorModeToggle` | Switch grid/polar aiming without moving the cursor |

All these actions are remappable through the existing gameplay bindings. World pings are available
from gameplay and its HUD, with the active-root and world-input locks intact. Equipment pings
require Equipment focus. Augment and vestige-set children ping their containing binding or vestige;
empty slots and the read-only trinket do not send pings. Missing scanner selection reports No target.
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
breakdowns as Equipment. Chat itself reads the sender and item name, including critical state
for a charged binding. Item/object details are copied when received, so later consumption,
destruction, upgrades or scene changes cannot replace the original subject or invalidate its buffer.

Chat History ping rows also expose a tooltip description. Bindings, consumables and vestiges
use the same tooltip renderer as Equipment, including native effect text, adjusted values,
keywords and applicable set details. Consumable and vestige tooltips also include the rarity
normally read in Equipment's row label, since the ping's short label contains only sender/name.
Loot consumables and vestiges use these same Equipment descriptions and review buffers when
pinged in the world. Other object pings expose their copied scanner details.
Incoming announcements still read only the sender/name and any location; tooltip details remain
attached to the history row for inspection without extending the incoming announcement.

Pings obey F12 > Announcements > Chat > Pings (Disabled, History only, History and speech).
The native local-input echo records immediately; its authoritative replay does not add another
entry. Remote delivery accepts party members. Native text-only ping entries are excluded from the
accessible history to avoid duplicating these richer entries; native visual chat remains unchanged.

`Screens/ChatPings.cs` observes the four native VisualEffectsSystem ping handlers and submits native
input events for the shortcuts. Captures copy strings and buffer lines inside callbacks; they do not
retain pooled event/Components references. History refresh retains unaffected widgets and focus.
