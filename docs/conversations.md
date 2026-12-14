# Conversations and quests

Focused item details use [custom review buffers](buffers.md) through the
existing Alt review controls. Artwork is included there; F2 retains its stats action.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Conversations always use one vertical list: the current speaker and line, followed on quest pages
by the quest name, Rewards heading and individual reward previews, then the applicable action button.
The current quest body is the line at the top; it is not repeated as another description row.
Quest offers show Accept, completion pages show Turn In, and ordinary dialogue shows Advance.
Decorative line breaks within action captions are read as spaces, so Turn In has no inserted comma.

Use Up/Down to review every row, including the action. Enter bubbles from any text or reward row
to the list's binding and presses the current action button. A focused button handles Enter/Space
itself; one initial press activates once, and holding Enter does not advance additional pages.
While the game loads a conversation, only the list is available. Its rows appear in place when
the page arrives. Loading and native transaction or modal locks prevent activation. Voice playback
does not.
Escape does not dismiss a conversation.

When a conversation opens on a voiced line, focus announces Advance, including after loading.
Later voiced lines focus Advance silently. Unvoiced lines focus the text for reading. Quest pages focus
the quest name, leaving the speaker/line immediately above it for review without reading over the
actor. The quest-name row reads the Logbook section description, falling back to the quest set
and then the individual quest if the localized text is empty. Name and description remain
one reviewable row, separated by a newline. The intended row is prepared before the list mounts.
New pages select their intended row; refreshing the same page retains focus. A new unvoiced line is announced even if its text row
already has focus, and navigating to Advance manually still reads the button.
Updates underneath another modal prepare the new page's remembered focus without taking focus.
The same root and rows remain mounted across dialogue/quest transitions; closure lets the UI
manager restore the underlying screen's remembered focus and announce once.
