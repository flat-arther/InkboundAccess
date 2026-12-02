# Aspect selection

Focused item details use [custom review buffers](item-buffers.md) through the
existing Alt review controls. Artwork is included there; F2 retains its stats action.

Native opening and closing fades are disabled; scene loading and data initialization still complete normally.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

The accessible panel contains an aspect tree, followed by the native **Show in Logbook**
button when offered. Escape closes when the native screen allows it. The tutorial's native notice is appended
to the tree label during the initial selection.

- Up/Down browse the visible tree rows. Browsing an aspect updates the native preview without equipping it.
- Right expands an aspect; Right again enters its children. Left collapses it or returns to its parent.
- Enter on an aspect equips it through the native selection handler. Enter on a locked aspect says
  "Aspect locked". Enter on a passive or binding does not equip its parent aspect.
- Tab/Shift+Tab move between the tree and Show in Logbook when available.
- Escape closes only when the native Close button is available. The initial mandatory selection cannot be cancelled.
- Home/End move within the current tree level; Ctrl+Home/End move to the first/last visible row of the tree.

Aspect labels contain the name, then **selected** for the equipped aspect or **locked** for a
locked aspect. The selected marker does not follow the browsed preview. A **quest** indicator
appears when the native unlock quest can be viewed in the Logbook; the tooltip explains the Tab action.
The tooltip begins with **Complexity: N**, then the native description and any unlock requirement.

Each aspect expands to its passive followed by its starting bindings. The passive includes native
keyword explanations. Binding labels contain the native name; the shared equipment tooltip
supplies the binding type once, Will cost, cooldown, base description, and keyword explanations.
Text parts use newlines and the shared localized icon formatter.
Keyword readout composition is shared with Collection through `GameText.WithKeywords`;
the aspect's native helper selection and localization contexts remain in use.

## Appearance and artwork

Each aspect row describes the default outfit and weapon shown in the character preview,
including on locked rows. The preview may show your character's personal customization.
The Interface review buffer contains the row's text followed by **Banner artwork** and
**Background artwork**. Use the existing Alt review controls to read those entries.

The December 2, 2026 audit covered all eight native aspect rows. Four angles of each model
were saved from the live preview using a fresh offline test character. The descriptions leave out
the test character's head and skin, the idle pose, and shared preview particles. Each draft was
checked a second time against the saved views. The eight banner crops match their positions and
colors in the live canvas, and the five background images are described from their visible area
between the side panels. Shared backgrounds use the same localized text.

Local evidence is in `.local-tools/appearance-captures/`. The `aspects.tsv` lists each aspect GUID,
banner address and background address. The `aspect-*.png` files show the rotatable preview,
`screen-*.png` show the native canvas, and `source-banner-*.png` show the matching atlas crops.

The adapter captures independent read services rather than retaining pooled native callback Components.
Aspect actions resolve the current entry and native button by the aspect's stable GUID.
