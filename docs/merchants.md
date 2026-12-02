# The Carver

The ordinary merchant room definitions contain the Carver interaction
(`UCadn18t`) alongside separate item and upgrade shop sockets and other services.
Purchase offers use the shared [draft screen](upgrade-draft.md); full inventories
can use the [replacement screen](item-swap.md). Some costed services charge at
their world interaction before opening the selection. Kwillings and Glyphs are
separate balances, both read by G (`ReadCurrencies`) and available in the Player
review buffer. Single ground purchases, including healing items, are activated
directly through their nearby interaction.

The presence of additional native `MerchantData` definitions alone is not proof
that another merchant appears in ordinary runs.
