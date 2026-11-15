# UI settings

F12 opens Mod Settings. Its UI category ports the applicable announcement and navigation preferences
from the Civ accessibility template. All controls use the existing shared widget system and take
effect immediately, including in already-mounted interfaces. All settings appear directly under UI;
there are no separate Announcements or Navigation subcategories. Only Roles expands to further
controls. Native game tutorials are unchanged.

## Announcements

Tooltips and Positions are global checkboxes. Only Roles expands to an Enabled checkbox followed
by one checkbox per control role: buttons, checkboxes, dropdowns, sliders, editable/read-only text,
trees/items, lists, menus/submenus, panels/dialogs, tabs/pages, grids, tables/cells and plain text.
All gates default on. Each role's switch controls whether that role name is announced. Labels, values and
state remain readable. Screen/widget-specific speech defaults still decide which metadata is
meaningful; preferences provide additional filtering. Review buffers retain the full content.

## Navigation

Shared navigation follows the Civ widget model. Tab/Shift+Tab move between panel controls;
lists, trees, grids and tables remain single Tab stops with their own arrow navigation.
Horizontal lists use Left/Right and let Up/Down reach their parent. Lists restore their remembered
selection on re-entry; panels and tab pages enter at the first/last control in the travel direction.
Tab strips use Left/Right, Tab enters the page, and Shift+Tab at the page start returns to its tab.

Dialogs traverse content followed by every visible action button with Tab/Shift+Tab or Up/Down.
Hidden buttons are skipped; disabled buttons remain readable. The action row does not wrap:
crossing its edge continues through the dialog. Left/Right move within the row, while Home/End
reach the first content control/last action. Transparent layout rows enter at the corresponding
first/last button and keep their shared announcement defaults.

- Focus tabs on first entry: off by default. A newly opened tabbed UI starts in its prepared page.
  Enabling it starts on the tab strip. Direct links still land on their requested control.
- Home and End stay at current tree level: on by default. Turning it off spans the visible tree.
  Ctrl+Home/End always span the visible tree, except when a focused value control consumes Home/End.
- Simplify tree navigation: off by default. When enabled, Right expands and enters in one step;
  Left returns to a parent and collapses it. Enter follows the same expansion behavior.
- Announce expanded tree child counts: on by default.
- Review section length: 75 characters by default, adjustable from 20 to 1000. Interface-buffer
  text is grouped into complete sentences up to that target, preserving authored paragraphs.
  A single longer sentence remains whole. Other review sources retain their existing structure.

[Typeahead search](typeahead.md) ports the template's complete widget search pipeline for lists,
trees, grids and data tables. It has fixed behavior with no settings or timeout. Arrows browse
matches, Backspace edits the query and Escape clears it before normal close/cancel handling.
Matching includes the reference's word-prefix abbreviations, accent folding, focus-relative ranking
and widget-specific candidate rules. See the topic for controls, ordering and scope lifecycle.
