# World description rules

Rules for describing objects and rooms in the game world. [World descriptions](world-descriptions.md)
covers the feature, capture process and coverage. Card and menu artwork follows
[Screen artwork](screen-artwork.md).

## Evidence

- Write only from saved captures of the running game. Use extracted files to find and list
  subjects, never as evidence of how something looks.
- Every claim needs a capture that clearly shows it. Use a close capture for small details.
- Recapture anything dark, hidden, cropped or too small. Check that the camera moved. If it still
  isn't clear, leave it out and record the gap.
- A blank capture, a highlight mesh or a default rig pose isn't evidence of an object's look.
- A model captured alone shows only what its prefab contains. Check materials, equipment, effects
  and phases set by game code in place before describing them.
- Make a second pass over every description against its saved images. Record the images and result.
- A direct scene load shows built-in scenery. Mark rooms unconfirmed until checked in normal play.

## Content

- Describe appearance, not meaning. Leave out purpose, ownership, lore and mechanics. Don't repeat
  the game's text or the object's name unless it is needed to make sense.
- Invent nothing and soften nothing. Describe gore plainly.
- Start with what identifies the subject. Give striking details and summarize the ordinary ones.
  Use concrete nouns, shapes, colors and materials that are clearly visible.
- Quote readable lettering exactly, without translating it. Don't guess what glyphs mean.
- Don't give compass directions or distances. Use relative placement only.
- Don't imply a way through without checking navigation data. Say when something striking is out
  of reach.

## Rooms

- Include only fixed scenery. Leave out characters, loot, interactables, socket contents, route
  choices, bridges, exits and anything else that can change.
- Leave out lighting, and colors it changes, unless each stage has its own version. The same room
  can appear under different lighting.
- Don't call the surface around rooms water unless that is confirmed. Check its object and material.
  Leave it out, or say "liquid" when the layout needs it.
- Don't give rooms new names. Rooms share text only when captures show that they match.
- Describe each disconnected part of a room separately. The Atheneum and narrative area share one.

## Objects and characters

- Give enemies and characters their own descriptions, based on their lasting look. Leave out the
  captured pose, animation, highlights, status effects and other temporary states.
- For lasting changes such as boss phases, choose a version from live game state. The fallback must
  be true of every version.
- Player appearance text uses current world customization and the hairstyle and face paint
  captures from [Appearance](appearance.md). Check headwear before describing hair and face paint.
- Objects sharing a model can share text. Use a data ID override when they look different.
- A dropped item's description covers what is on the ground, not its card artwork.

## Style

- Use complete sentences, present tense, third person and American spelling. Give each sentence one
  idea, and end it with a period.
- Avoid dashes, parentheses, semicolons, ellipses and slashes. Don't mention a viewer, camera or image.
- Use one to three sentences for objects, up to four for bosses, and two to five for rooms.
