# Conversations and quests

Focused item details use [custom review buffers](item-buffers.md) through the
existing Alt review controls. Artwork is included there; F2 retains its stats action.

Actions run on initial key-down, including Enter/Space and Escape where bound. Holding an
activation or close key does not repeat the action; navigation retains held-key repeat.

Conversations use a list containing the current line and Advance. Lines include the speaker's name.
Voiced lines focus Advance; unvoiced lines focus the text for reading. Enter continues from either row.
Quest pages use a dialog, put the quest name in its title, and expose the body
and reward previews as static text rows. Use Up/Down to review them; Enter accepts or turns in the quest.
Escape does not dismiss a conversation.
