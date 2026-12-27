# Typeahead search

Type to find controls in lists, trees, grids and data tables, including already-built children
of collapsed tree branches. Search moves focus without activating controls. Positions count ranked matches while a query
is active. Narrowing to the current item reads it again, even when it is the only match. Clearing
the query restores ordinary positions. It has no settings
or timeout: the query stays active until cleared or until an interaction ends its search scope.

## Controls

- Start by typing a letter or a non-ASCII character. ASCII digits, spaces and punctuation cannot
  start a query; they can be added after it starts.
- Continue typing to narrow the query. Spaces can separate abbreviated word prefixes: `obj son`
  finds Object sonar.
- With a Windows input method, compose and choose a candidate as usual. Enter adds the
  committed text to the query. Escape cancels composition and keeps any existing query.
- Up/Down browse matches and wrap at either end. Grid/table vertical navigation also browses
  matches. Moving into a matched control's children retains its place in the result sequence.
- Repeating a single ASCII letter cycles its matches rather than extending the query. Repeated
  non-ASCII characters extend it normally.
- Backspace removes one Unicode character, including a supplementary character such as an emoji.
  Removing the last character restores ordinary navigation.
- Escape clears the query first. A subsequent Escape performs the focused control's usual
  cancel/close action. An actively edited text field keeps its text-editing Backspace behavior.

Activation, value/text changes, expansion/collapse, dropdown opening/closure and table sorting
clear the query. Moving focus outside its owning scope, detaching that scope or replacing its
root also clears it. Silent expansion needed to reveal a result does not clear the query.
In-place refreshes resolve the original focus anchor by stable focus key and retain the query.
Search does not remount interfaces, load unbuilt native data, enter closed dropdowns or select
inactive tab pages. Editors, binding capture and gameplay keep their input.

## Matching and order

Label matches precede all tooltip-only matches. Within each group, results sharing a deeper
ancestor with the focus where the query began come first. That anchor stays fixed while browsing
results. All matching branches remain reachable, including weaker matches farther from the anchor.

Within a shared depth, ordering follows source rank, the reference's six match tiers
(start whole word, start prefix, whole word, word prefix, substring, consecutive word-prefix
abbreviation), match position, text length and breadth-first traversal order. Matching uses the
reference's ASCII case folding and its Latin-1/Extended-A and Romanian accent table. Other scripts
are preserved. Positions and lengths use UTF-8 bytes to retain the Lua reference's tie ordering.
The reference's end-position word-boundary convention is preserved as well; for example, an
ordinary exact `Health`/`health` match is assigned its start-prefix tier.

Lists and trees search labels and tooltips. Grids search cells rather than structural tier/header
widgets. Data tables search each row label once, without headers or tooltips, and focus the match
in the current column.

## Implementation and reference

`third_party/NodeUI/TypeaheadSearch.cs` ports the widget matching, ranking, folding and candidate pipeline from
`CAIWidgetHelpers_Search.lua` in the Accessibility Mod Template. `third_party/NodeUI/TypeToFind.cs` owns the query,
anchor and scope lifecycle; `UIManager` and widget events connect focus and interaction changes.
This covers widget typeahead. Civ's separate Ctrl+F native indexed-search panel/history is not
part of widget typeahead.

Containers opt in with `TypeToFindEnabled`. `SearchDepth` is inclusive from immediate children:
lists use 2, trees use 3 and other containers default to 5. Default collection traverses
non-focusable groups but only returns focusable labelled controls, respecting local visibility.
`GetTypeToFindCandidates` and `TypeToFindCandidateProvider` allow specialized widgets to supply
their own candidates and text. Grid and DataTable implement their reference-specific providers.
Candidates are collected from current widgets for every operation rather than retained after refresh.

Run `script/test-typeahead.ps1` for matcher, Unicode, ranking, provider and lifecycle checks.
`script/probes/VerifyTypeahead.cs` verifies the installed UI on the game thread in a muted
development session without desktop input.
