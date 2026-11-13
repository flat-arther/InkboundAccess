# The Carver

The ordinary merchant room definitions contain the Carver interaction
(`UCadn18t`) alongside separate item and upgrade shop sockets and other services.
Purchase offers use the shared [draft screen](upgrade-draft.md); full inventories
can use the [replacement screen](item-swap.md). Some costed services charge at
their world interaction before opening the selection. Kwillings and Glyphs are
separate balances, both read by G (`ReadCurrencies`) and available in the Player
review buffer. Single ground purchases, including healing items, are activated
directly through their nearby interaction.

## First-encounter tutorial

Entering an unlocked run room containing the authored Carver interaction queues
an introduction to the merchant, the currency readout, separate purchase
interactions, single ground purchases and priced draft offers. Shared draft
navigation stays in the draft tutorials; room lessons omit the familiar End readout.
It uses the native localized Carver name. No purchase is required for completion.

`Screens/RoomTutorials.cs` matches native chunk ownership to the room actually
containing the character. Hub interactions and generated adjacent rooms are
excluded. The lesson waits for usable gameplay focus and native modal/movement
locks, and is prioritized over unrelated pending concepts in the matching room.
If interrupted, it remains pending until another matching room; acknowledgement
persists independently of item/upgrade draft lessons. No shop transaction or
world interaction is invoked by observation or tutorial completion.

The presence of additional native `MerchantData` definitions alone is not proof
that another merchant appears in ordinary runs. This trigger identifies the
Carver encounter rather than all legacy merchant assets.
