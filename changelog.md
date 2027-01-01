# Changelog

Player-facing changes to Inkbound Access are recorded here, following
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Added descriptions of all 98 emote animations in all five languages. Cosmetics describes each animation. The emote wheel describes the icon and says whether the action plays once, repeats or holds a pose. Chat and the scanner describe what each player does by name.
- Added an Emotes category to Chat history, filters and announcement settings. It includes your emotes and those of players in view when the action starts.
- Added a description of the Scribbles Paw Prints design.
- Added chat command suggestions. Type / to hear the match count, press F2 to browse with Up and Down, then press Enter to insert a command without sending. Escape keeps your draft.
- Added chat history recall. Page Up and Page Down browse previous inputs. Moving past the newest restores your draft.
- Added Shift+Enter to insert a new line in multiline text fields.

### Changed

- Changed dropdowns to keep the current choice while closed. Open with Enter, Space or Alt+Down, then type to search or use the arrows to browse.

### Fixed

- Fixed inaccurate descriptions of several hats, outfits, weapons and the Thumbs Up icon.
- Fixed typeahead announcements so positions count only matching items. Narrowing the results to the focused item reads it again.

## [0.6.1] - 2026-12-27

### Changed

- Changed Help to explain aiming hints in the existing Binding preview and shapes article and removed the separate Binding shape hints category.

## [0.6.0] - 2026-12-27

### Added

- Added binding shape hints that explain how aiming works each time you select a binding. Review them in Help or turn them off under Settings > Navigation > Binding shape hints.
- Added Camera follows cursor under Settings > Navigation. Shift+C toggles the same checkbox, and your choice persists across maps and restarts.
- Added assisted positioning for bindings. Beyond reach, Enter announces a proposed move and warns about damage on cast or a lack of escape routes. Press Enter again to move while keeping your aim, then Enter to cast. Shift+Enter attempts the cast from where you stand.
- Added Targets to the combat scanner. N reviews single targets. While aiming a binding, V cycles through groups it can hit together, including isolated targets. Shift reverses either shortcut. Home or Slash aims at the selected unit or group.
- Added continuous cursor movement. P switches primary movement between gliding and stepping. Shift+P does the same for secondary movement. Settings > Navigation lets you adjust exploration speed, combat speed, step size and repeat rate for each.
- Added configurable logging under Settings > Logging level, with separate error, warning, info, debug and trace detail levels.
- Added a positional step sound when the cursor announces coordinates or you press K. Blight pools, lava lines, toxic ground and creeping blight have a distinct step sound. On dangerous ground, a second sound follows at its original pitch for one layer and rises with each additional layer. Adjust each volume under Settings > Audio cues > Cursor.

### Changed

- Changed binding descriptions to say where the effect starts, whether the cursor sets its direction, endpoint or center, and how far any starting gap extends.
- Changed Tracking quests to open when you first focus Quests and Milestones, and Vestiges to open when you first enter a Vestige Draft.
- Updated the Victory Board tutorial to explain the Rewards list followed by the Objectives tree.
- Changed Backspace to use the game's point-and-click movement along the route, including while aiming. You can finish a move in marked danger. Destinations beyond your movement range now say “Cannot reach.”
- Changed the scanner and cursor to recognize the full interaction area of combat pickups. Scanner jumps land at the nearest edge. Backspace takes you to the cursor even inside that area.
- Changed automatic travel to take corners more smoothly and look ahead for obstacles so it can reroute while you walk.
- Replaced polar aiming with direct rotation. Ctrl+Left/Right turns the cursor 30 degrees around you or the casting point. Hold Shift as well for 5 degrees. Arrows and WASD keep their compass directions while aiming.
- Changed wall tones and enabled object sonar loops to play while you hold a movement key. Cursor keys also count when the camera follows the cursor. When you release the last key, wall tones stop immediately and active sonar pulses finish. Use the Ctrl+Shift shortcuts or Audio cues settings to cycle through Off, While moving and Always.

### Fixed

- Fixed open passages blocking the cursor and sounding like walls. When the camera follows the cursor, you can also find exits and other objects in the cursor’s room.
- Fixed exits appearing in the scanner and playing tracking sounds during combat.
- Fixed automatic travel sometimes stopping at bridge entrances and floor edges or reporting no route when a path around an obstacle is available, including on the way to the Ranked run entrance.
- Fixed a missing audio dependency that could prevent the mod from starting on a clean install.

## [0.5.1] - 2026-12-23

### Changed

- Removed Ctrl+Insert from text fields. Ctrl+C still copies selected text.

## [0.5.0] - 2026-12-23

### Added

- Added a background update check at launch. When a newer version is available, the main menu shows both versions, a link to the release notes and instructions for updating.
- Added a Windows installer that finds Inkbound in your Steam libraries and lets you install, update, repair or uninstall the mod. Uninstall keeps your settings and custom key bindings unless you choose to remove them.
- Added a one-time Thanks dialog with mod credits and links to Patreon and Discord. Press Ctrl+M and choose View credits to open it again, or choose Visit Patreon to open the page directly.
- Added Quick Nav shortcuts across Game View, Chat, Events, Logbook, drafts, run results, mod settings and dialogs. Press Ctrl+H to find available shortcuts. Turn off shortcut announcements under Mod Settings > UI > Quick Nav shortcuts.
- Added Ctrl+1 through Ctrl+9 to select the first nine tabs directly and Ctrl+0 to select the tenth.
- Added History to the Audio glossary. Press Tab to review the last 10 distinct mod sounds, newest first. Up and Down wrap at either end. Previews and faint wall and hazard tones stay out of History.
- Added Reset to defaults at the end of each settings category and subcategory. You can reset one branch without changing the others.
- Added a fixed shortcut to stop current speech. Press either Ctrl key anywhere in the game.
- Added semicolon to play the tracking sound once at the selected object and Shift+semicolon to start or stop tracking. Both use the same dedicated sound. Automatic tracking is optional for each category.
- Added Ctrl+Shift shortcuts to toggle nearby sounds. Use period for enemies, comma for players, M for all loot and interactables browsed with M, N for characters, V for travel, C for quest objectives, B for hazards and X for wall tones.
- Added separate volume controls for tracking pulses and the tracked object's background loop in each sonar profile.

- Added combat stat gains, Will and Movement changes, binding readiness, critical charges, displacement, pickups and summons to binding previews and Events where applicable. Stat gains name their source when available. Movement descriptions include the exact distance in meters.
- Added distinct sonar sounds for Vestige drafts, individual Vestiges, Binding rewards, Glyph and Kwilling containers, Potion Supplies, potions, fishing spots, fish and combat pickups.

- Added Shift+1 through Shift+5 to read binding descriptions and Shift+6 and Shift+7 to read consumable descriptions without changing your selection or aim. Using Bindings and Managing Items explain these shortcuts.
- Added separate settings under Announcements > Events for reading descriptions in the Events panel and review buffer. Both are on by default. Automatic announcements still read only the event label.
- Added announcements when a link opens in the browser or Steam overlay, including both Discord buttons and the main menu DLC button.
- Added Shift+F2 to read the current focus path, Shift+F3 to send the focused control's label, value and description to Party chat, and Shift+F4 to send the current review buffer entry. Sharing works from menus, including Logbook, Settings and Pause, while chat is connected.
- Added distinct soft paper-and-ink sounds for Local and Party player messages, including your own, with separate volume sliders and previews in Ctrl+M > Settings > Audio cues > Chat. NPC, system, ping and gameplay messages do not play these sounds.
- Added French (`fr-FR`), German (`de-DE`), Japanese (`ja-JP`), and Simplified Chinese (`zh-CN`) translations for all mod-authored menus, readouts, tutorials, audio descriptions, and artwork/appearance descriptions, following the game's selected language.
- Added player reference articles to Help, including an Audio category with playable wall tone, sonar, and hazard examples.
- Added undo, redo, cut, and Windows clipboard shortcuts to editable text fields. Ctrl+Up and Ctrl+Down move by paragraph in multiline fields.
- Added Windows IME composition in editable fields and typeahead search. Committing a candidate applies the full text, and cancelling composition keeps any existing search.

### Changed

- Changed hazard audio to always include ground gunk and combat blight. Overall volume is now the first hazard slider.
- Increased the default review section length from 75 to 120 characters and shortened several audio settings descriptions.
- Expanded NPC descriptions to include visible skin tones, facial features, build and gender when the game makes it clear.
- Changed quest titles in conversations to include the Logbook section story when available.
- Changed sonar to choose each object's sound automatically and removed the sound selector. Rewards and loose items share the Loot settings. Combat pickups have separate settings.
- Changed nearby sonar loops to use one adjustable interval across profiles, initially 0.59 seconds. The mod aims to leave at least 80 milliseconds between sounds in the same category. Tracking still speeds up as you approach.
- Changed sonar positioning for headphones so loops and tracking follow moving objects and the listener. Sounds behind you are softer. Rebalanced individual cues and raised the pitch of Potion Supplies.
- Changed open passages to sound from the center of the entrance in your room. While crossing a bridge, you hear both ends.
- Changed N and Shift+N to browse valid targets while aiming.
- Changed scanner defaults to measure from the navigation cursor and use relative coordinates in all areas. Updated sonar, hazard, wall tone and Windows speech defaults. Existing preferences stay in place.

- Changed the default shortcut for detailed incoming damage from Alt+I to Shift+I. Press I for the summary.
- Changed Events to group damage, transfers, healing, status changes, pickup rewards and repeated stat gains. Summons share a list of names without coordinates.
- Changed binding previews to read the primary target before nearby targets in distance order and report net stack changes. Enemy stat modifiers and bonuses already explained by a status stay silent.
- Revised the English tutorials for navigation, combat, equipment, appearance and quest tracking. Scanner tips now explain how Shift reverses quick review, and Multiplayer shows how to scan party members with Comma.
- Changed the Audio glossary to group sounds by category. Each wall and hazard tone has its own direction. Focus a sound to hear it and press Enter or Space to replay it. Shared tips now appear on category headings.
- Removed repeated tips from speech output choices. The current output is announced only when Automatic is selected.
- Changed Player Stats and Key bindings to open directly as trees. Ctrl+H now uses the same Key bindings title as Ctrl+M.
- Changed how you open Help and Mod Settings. Ctrl+M replaces F11 and F12 with a menu that announces the mod name and version. It includes Settings, Help, Audio glossary, Key bindings and Discord. Key bindings lists commands for the original screen, just like Ctrl+H.
- Changed automatic travel to reduce search work on distant routes and use clear corridors sooner.
- Changed Daily Challenge Details to a review tree before Player count, with paired aspect/trinket loadouts, expandable passives and starter bindings, modifier details, and one Books entry containing the books and villain. General information and the XP/scoring notice share one entry.
- Changed Dive Rank to a Current configuration tree before the Rank and Challenge dropdowns, with grouped modifiers and a combined challenge/rank/reward summary. Dropdown tooltips explain maximum rank, challenge rewards and party-leader restrictions; non-leaders can read the disabled controls.
- Changed modifier tooltips and run introductions to include native modifier names when available.
- Changed Collection to Glossary, with one tree for bindings, their ascensions and augments, vestiges, consumables and status/mechanic keywords. Vestiges and consumables group by rarity; Aspect and Only Mastered filters follow the tree.
- Combined Quests and Milestones into one tab and moved Records into Progression. Milestones use a list with the shared XP reward in its label and a following sort dropdown for default order or progress in either direction.
- Changed Victory Board rewards to an ordered list with claim status, required objective progress and item descriptions. The following objectives tree summarizes completed objectives and the next reward.
- Changed leaderboard failures to hide the table and show Retry, with the failure text in its tooltip.
- Changed development builds so live assistance can connect during play without restarting the game or using a special launch.
- Changed Daily Challenge scores in run results to show the labeled total and any victory bonuses in the tooltip. Expand the branch to read one scoring rule at a time.
- Changed empty Accolades in run results to a leaf, with the no-records message in its tooltip.
- Changed settings and tutorial progress so only current formats are supported; obsolete formats fall back to current defaults.
- Changed the Party tree so Run details appears first, before party members. Removed the shared lives counter from both the Party tree and the Run details buffer. The co-op guide now explains how fallen teammates return after victory.
- Changed review buffers to reset to the first entry when selected, except Chat and Events, which keep your place. After automatic selection, the first Alt+Up or Alt+Down reads the first entry; manual selection reads it immediately.
- Changed background processing so menus, event logging and positional sounds require less work each frame.
- Changed Help so Enter or Tab opens the selected topic in a read-only text field that wraps between complete sentences. Sound previews have their own list, and reopening Help returns to the last topic visited during play.

### Fixed

- Fixed focus returning to the disabled Play button after you submit your first character name.
- Fixed the scanner and cursor repeating "invulnerable" when inspecting Unstable Inkbombs and other invulnerable enemies.
- Fixed a periodic click in looping hazard sounds and uneven pauses between exit pointer pulses.
- Fixed mod sounds staying silent after reconnecting a Bluetooth headset.
- Fixed the scanner stopping on an empty Units category when you're the only unit present. You can still review yourself under Allies.
- Fixed Play staying disabled after a lost connection. Accepting the connection error now retries sign-in before the main menu checks for a saved run.
- Fixed repeated Shielding announcements when the Weaver’s Thread Count refreshes without changing the bonus.
- Fixed a burst of sonar sounds when resuming play or returning to the game view. Toggling a category also leaves other loops and tracking on schedule.

- Fixed boss phase announcements that placed invulnerability before the triggering hit. Phase Shift now covers the matching invulnerability gain, and hits that do no damage stay silent.
- Fixed binding previews that reported an ordinary critical roll as a chance to gain critical charge.
- Fixed repeated titles in Select Trinket, Audio glossary and the Friends tab in Party Invites.
- Fixed extra speech when conversations open. Waiting stays silent. If the opening line is voiced, Advance is announced once and stays silent on later voiced lines.
- Fixed unnamed Daily Challenge selectors. The scanner reads the aspect and the paired trinket's name and effect.
- Fixed the missing vestige destruction dialog title. The title now names the vestige, and the Vestige Extractor lists gains on a separate row. Enter on that row confirms destruction. Focus returns directly to Game View when the extractor closes.
- Fixed Scanner and Navigation cursor buffers repeating the object name as an extra entry before its details.
- Fixed automatic travel reporting a blocked route when it stops just short of interaction range or a room boundary, and recognizing too little progress while approaching a waypoint.
- Fixed Dive Rank and Daily Challenge Details failing to reopen after an AFK or lobby disconnect and resume.
- Fixed duplicate modifiers in the Run details buffer and Party tree, and the repeated title row in the run introduction.
- Fixed repeated aspects disappearing from Daily Challenge previews.
- Fixed unlock dialogs to use the unlock heading as their title and the item name as a row with its description. Unlock announcements read the heading before the name, and vestige/cosmetic Events entries include item descriptions.
- Fixed notifications becoming silent after live updates.
- Fixed non-Solo Daily Challenge leaderboard links remaining on Loading.
- Fixed a delay the first time Glossary opens, while keeping the full existing catalogue available to typeahead.
- Fixed the run-results summary splitting the journey sentence before the area name.
- Fixed hazard sounds and team-wide warnings starting during turn preparation. They now wait until you can act.
- Fixed Alt+Up/Down switching from the selected enemy to an aura after loading combat. Review keys stay in the selected buffer; scanner and cursor actions select their own buffers immediately.
- Fixed I, Alt+I and automatic readouts moving focus or resetting the selected review buffer and line.
- Fixed word movement, selection, and deletion across line breaks and tabs, and aligned common punctuation stops with Windows. End speaks the character at the wrap boundary in Help, and copying preserves the original line breaks.
- Fixed copying with no selection so it leaves the clipboard alone. Paste announces the text that fits, and newlines in Feedback synchronize with the form immediately.

## [0.4.0] - 2026-12-02

### Added

- Added rising and falling chimes when your character, or the navigation cursor it follows, enters or leaves a friendly aura during your turn. They sound different from the hazard sounds, play once per totem, use the hazard entry and leave volume, and are listed in the F12 Audio glossary.
- Added a separate sound when the aiming cursor moves too far or too close for a placed circle to be cast, and the usual return sound when it comes back in range. The existing leave sound now only means the cursor is outside but the binding still casts toward it.
- Added "Loading" during real game loads, such as going from the main menu into the game, starting a run or changing areas. Opening screens and short waits after actions stay silent. At startup it follows the copyright notice, and is only read if the game is still loading when the notice closes.
- Added a Tracked quests list after the Logbook Quests tree, read as "Tracked quests, 3 of 5". Enter on a quest jumps to it in the tree, and Delete untracks it. Tracking or untracking a quest says "Tracked" or "Untracked" with its name, and the tree keeps its place.
- Added reward details to the Logbook Progression tab. Each reward's tooltip gives its description, such as a vestige's effect and sets, then the game's status text, such as "Next reward available at Rank 4". Item rewards add their review buffers, and cosmetics and bundles add their artwork description. After claiming, the row is read again with the next reward.
- Added a Progress column to the Victory Board rewards table with the game's count, such as "24/36", and a "Next to unlock" state for the reward the game highlights. Reward names describe their artwork in their tooltip and review buffer.
- Added spoken results for trinket actions: "Favorited", "Unfavorited", "Equipped", "Unequipped" or "Unlocked" once the change takes effect. Delete in the Trinkets Favorites list removes the focused trinket from favorites.
- Added a two-tone digital click when menu or scanner navigation wraps from one end of a list to the other, including scanner categories, subcategories and review keys. It is listed in the sound glossary.
- Added spoken confirmation in Mod Settings: "Mod settings reset to defaults" after Reset settings, "Keyboard bindings reset to defaults" after resetting Controls, and "Bound to" the resulting key combination, such as "Bound to Ctrl+R", after changing a binding or restoring its default. Unbinding says "Unbound".
- Added a confirmation step for consumables. Selecting one with 6, 7 or its Equipment row says its name and "Press Enter to use"; Enter uses it and Escape cancels. Selecting the other consumable switches to it, selecting a binding replaces it with that binding's aim, and selecting a consumable while aiming cancels the aim. A combat-only consumable outside combat is refused straight away with the game's warning.
- Added spoken feedback when dropping or moving an item while aiming: "Cancel aiming before dropping an item" or "Cancel aiming before moving a consumable".
- Added hazard step guidance to Space when not aiming in combat: it reads the distance and direction to the nearest clear ground your character can reach, then the hazards covering you with their damage, then the names of friendly auras. Shift+Space instead reads the nearest reachable spot with fewer hazards, counting each band of a banded circle as a layer, then the full zone details. Both say when no spot is in reach, and add "Out of reach after committing movement" when a spot is reachable now but not after a binding or pickup commits your movement.
- Added Z and Shift+Z for the same readouts measured from the cursor, still only to spots your character can reach this turn. Outside combat, Space reads the zone you are standing in and Z the zone at the cursor.
- Added a Credits screen for the credits video, opened from the main menu or after first finishing the final act. It says "Credits", reads each credits line aloud as it reaches the centre of the screen, and says how to skip: press Enter or Escape once, instead of holding, to return to the main menu.
- Added separate Outside guidance volume and Inside guidance volume settings for hazard audio, replacing Directional guidance volume. A changed level carries over to both.
- Added Ctrl+Shift+arrows while polar aiming: Left and Right turn by 1 degree, Up and Down change distance by 0.1 meters. All four can be remapped.
- Added Help on F11, and a Help button in Mod Settings after Audio glossary. It lists every tutorial by group, so you can read any of them at any time.
- Added Ctrl+H, which lists the input bindings you can use right now, from the focused control, its screen and everywhere. In the game view, they are grouped by what they do. Enter runs one, with its usual confirmations. Keys you normally hold get one quick tap. Unfinished typing, open dropdowns and searches are kept.
- Added Shift+F1, which reads the focused control's input bindings, then any special ones from its parents. In the game view, it reads all the gameplay input bindings you can use.
- Added a message at startup if one of your key bindings uses F11, Ctrl+H or Shift+F1, which now always open or read help.
- Added a one-time Welcome to Inkbound Access dialog at the main menu. It explains keyboard navigation and how to find help and settings. Continue or Escape dismisses it. F11 Help includes the welcome and the Tabs and Tables tutorials.
- Added one-time tutorials for Appearance, Logbook Progression and Victory Board. They introduce each screen or tab before explaining customization, progress, or reward claims.
- Added one-time tutorials for review buffers, managing items, trinkets, tracking quests and pings. They appear when you first need them. The multiplayer tutorial explains chat.
- Added sound preview buttons to the Moving, Scanning, Exits, Finding an enemy, orb and Hazard audio tutorials, right after the text about each sound. Wall tones, sizzles and pulses each have one button that plays north, south, east, then west. Sonar previews cover characters, tracking, exits, open passages, enemies and orbs, and use your chosen sounds. Scanning and Finding an enemy explain when sonar sounds play. Previews use your volume settings, but quiet sounds are raised to at least 20% before the master volume. Hazard and sonar sounds that are off have no button. The buttons are also in Help.
- Added a confirmation dialog when you select a vestige to destroy. Vestige Extractors read the permanent gain for each set and include the resulting total when you have points from other sources. The question's review buffers include the affected sets and their bonuses.
- Added visual descriptions of players, enemies, objects, rooms and passages. X describes the scanner target. Shift+X describes the zone at the cursor when the camera follows it, or at your character otherwise. Both keys can be remapped. The scanner and navigation cursor buffers include the same object descriptions. Player descriptions include visible customization, clothing, weapons and cosmetic effects.
- Added hairstyle and face paint descriptions in Appearance, plus each aspect's default look in Aspect Selection. The Interface review buffer also describes the aspect's banner and background.

### Changed

- Removed the separate Panels and lists tutorial. The welcome dialog covers list and panel navigation.
- Changed "Scaling circle" to "Banded circle." Each step into a deeper band adds a layer and announces On with the new band's estimated damage. Stepping outward removes a layer and announces Off. Stacked hazard sounds play the corresponding entry or exit sound, and detailed zone readouts include the current band number.

- Changed the tutorials to be shorter and more practical. They explain what the game explains, plus direct and area attacks, ground hazards and how to play with the mod, using your current key bindings. The prologue has 14 lessons, with walking taught first and automatic travel as an alternative. Only End turn is ever blocked, on the first turn of the first fight until you use a binding. Your tutorial progress carries over.
- Changed the separate screen, room and combat introductions to a smaller set of one-time tutorials. The ground hazards tutorial appears when you first stand in any ground hazard, such as Creeping Blight or lava, and hazard audio has its own tutorial based on your settings.
- Changed tutorial objectives to start with "Tutorial objective" in announcements and Events. O reads the current objective before your tracked quests.
- Changed the inside hazard sound's name to thrum in the Audio glossary and settings, so it isn't confused with the sizzles outside.
- Changed the Movement stat explanation in Player Stats and review buffers to explain that it is measured in tenths of a meter, so 10 is 1 meter. Player Stats also gives your current Movement in meters.
- Changed the zones-at-cursor key from X to Z.
- Changed Current Appearance to describe how the character looks in complete sentences, including applied colors and face paint.
- Changed the inside hazard thrum to rise at most one octave, reached at 50 damage, so heavy hits no longer become shrill and loud.
- Changed selecting the binding you are aiming again to say "Cancelled" when it cancels the aim.
- Changed binding shape readouts to give fixed sizes plainly and to describe lengths that follow the cursor as "Line, up to 5 meters" or "Line, from 2 to 5 meters". Shapes cast from a totem name it, such as "Line from Shardglobe, 6 meters, 1.5 wide"; placement and selection ranges say "within 6.5 meters of you"; a minimum range reads "Starts 2 meters out". Follow-up areas say where they sit, such as "At line end:", "Around target:" or "Past impact:", and "Past cursor" replaces "past aim".
- Changed Telekinesis and other bindings that move a totem to read where the totem's aura will end up, such as "Shardglobe aura at line end", instead of presenting the circle as part of the cast. Units only inside that aura read "in aura" in the aim preview and "In aura" in the scanner's Valid targets.
- Changed the scanner's Players group to Allies. It lists your own character by name, other players and your team's totems; enemy totems are listed under Enemies. Totem descriptions give the aura radius, then each active aura and who it is affecting; the review buffer adds what each aura does. Totem auras remain under Combat and hazards. Allied totems use the Allies sonar sound. Reviewing yourself plays no sonar sound.
- Changed binding previews to include changes to your aspect counter, such as "+1 Psionic Charge".
- Changed the Logbook Quests tree to follow the game's quest cards: quest set, heading, quest, then its steps. Quests are no longer nested inside other quests, and a heading that holds only one quest, or shares a quest's name, is merged into that quest's row. One-line quests have no child rows. An objective counted by other quests, such as The Menagerie's villains, names those remaining in its tooltip. Quests read how many objectives are hidden, and no longer say Incomplete. Rewards are always on the quest row: the tooltip names them all, with item rewards led by their type (for example "Vestige: Ink Tap" or "Head Slot: Scarlet Miner's Helm") and followed by their description, and each reward item adds its review buffers. Cosmetics include their artwork description. Progression rank rewards read "Reward:" before their name. Each Quests row now says what it is (category, quest set, section, quest or objective) before its state. Categories, quest sets and sections count completed quests, such as "Unbound Villains, quest set, 3 of 5 quests complete", and read Complete when finished. Aspect quests and quests with steps read, for example, "2 of 3 objectives complete, 1 hidden", and complete quests read only Complete.
- Changed duplicate names to number only later objects: the first reads plain, such as "Inkling Slasher", then "Inkling Slasher 2". Numbering now covers totems, loot, pickups and interactables as well as enemies. An object's number is freed once it is gone, so a name left alone reads plain again; enemies are not renumbered during a fight.
- Changed scanner categories so Environment's Other objects only lists things you cannot interact with. Story characters and dialogue objects, including Inkbound's Study, Call the Tinkerer and Call the Spooler, are listed under Characters; other usable objects such as quest strongboxes, documents and doors are listed under Other services. The Stylish Treasure is listed under Chests, Leave under Portals and the full heal in Garden's Edge under Healing. The Quest objects and mechanisms group is removed; Quest interactions still lists anything with a quest marker.
- Changed scanner distances, nearest-first order and sonar sounds to measure to the nearest edge of each enemy, character or object instead of its centre. Units use the body size the game uses for hits and binding ranges, so a unit 2 meters away is reached by a 2-meter circle or range. Objects use their solid outline; aiming and walking still target their centre.
- Changed the Victory Board objectives tree to read its progress, such as "Objectives, 24 of 108 complete", instead of the tab's tooltip.
- Changed the Trinkets screen so equipping a trinket keeps focus where you were in the Unequipped list, on the next trinket, instead of following it to the top of the tree.
- Changed trinket rows in the Trinkets tree to read "Favorite" for favorited trinkets, and the tree to read the balance as "3 Trinket Keys" instead of a bare number.
- Changed your tracked quests in the Party tree and the O readout to read each quest's name, its current objective, then its progress, such as "The Menagerie, Defeat every Villain once more, 2 of 3". Quests the game shows without a name read only their objective, once. "In progress" is no longer said; a status is read only for Blocked, Complete, Ready to turn in or Not started. The Party tree's Tracked quests reads its count, such as "Tracked quests, 2 of 5", and keeps the game's quest order after you track or untrack a quest.
- Changed locked trinkets to read their unlock cost before the description, in the tooltip and the review buffer, followed by "Not enough Trinket Keys" when you can't afford them. Enter on such a trinket now says only that.

- Changed Run results so the Party section lists every player, you first, also in solo play. Each player has the same tooltip and build details as the party tree in game: aspect, trinket, bindings and augments, consumables, vestiges and vestige sets, with review buffers. The Party tooltip lists each player with their aspect. The View party details button and the Your final build section are removed.
- Changed Run results accolades so each player is one line per accolade under their name, with nothing to expand, and Accolades reads its totals, such as "Personal bests: 2". The results tree no longer repeats the Run results title.
- Changed Cardinal directions in F12 > Navigation to Relative coordinates. The readout gives signed X, Y offsets in meters, so 4 meters west and 5.3 north reads "-4, 5.3". Grid aiming only is the default and includes scanner targets, hazard step guidance, movement anchors and location pings while grid aiming. Always also uses coordinates outside grid aiming.
- Changed aspect and trinket rows in the Equipment and party trees to read "Aspect:" and "Trinket:" before the name, and the aspect passive in status lists, such as the party tooltips and player buffer, to read "Passive:" first.
- Changed the default aiming mode from polar to grid. Saved settings are kept, so existing players stay in their current mode unless they switch or reset settings.
- Removed the "Incoming enemy spawns" event from speech, the Events panel and the Events buffer. The automatic turn summary, I and Alt+I still end with the number of incoming spawns.
- Changed the aiming mode toggle to say only "Polar aiming" or "Grid aiming", followed by the casting totem where one applies. The tutorial gives your current keys for smaller cursor adjustments.

### Fixed

- Fixed the Cosmetic Vault aspect filters. All aspects start checked. Unchecking an aspect hides cosmetics and bundles exclusive to it, and clearing every aspect leaves only universal entries that pass the other filters.
- Fixed moving the aiming cursor onto a unit already in your aim saying nothing when its result has not changed. It now reads the unit's name and current health. Results that already include the unit, such as after a scanner jump or Home, still have no extra name and health. Units the binding cannot affect are also read, and scanner following describes them.
- Fixed Reroll in drafts, such as the Store of Value, staying available after purchases leave you without enough quillings. Reroll, item availability and store prices stay up to date while the draft is open, on screen too.
- Fixed Abandon run or Leave party in the pause menu, and Invite or Kick in a player's menu, keeping their old name and availability when the party changes. If the focused button's name changes, it is read again. Each button only works while its name matches what it does, so selecting Invite no longer kicks a player who has already joined.
- Fixed hazard guidance inside a charge attack, such as a Rhinkling's, leading you backwards along the charge line until your movement ran out. Ground behind you on the line no longer counts as clear, so the exit pointer and Space only guide you to spots the charge will actually miss.
- Fixed the Run results summary reading the rank as a bare number; it reads "Rank: 2".
- Fixed missing Close buttons in dialogs: Redeem Code, Change Display Name, the run-start summary and the desync dialog have their Close button again. Escape still closes them.
- Fixed choosing a rank or challenge in Run Details reading the dropdown as disabled with the old value. The list now stays open until the party applies the change, then reads the dropdown once with the new rank or challenge.
- Fixed the timed reveal after claiming a reward blocking the screen beneath it. It now closes on its own while you keep navigating, and a vestige unlocked this way is announced once instead of twice.
- Fixed objects from the separate story area some quests teleport you to, such as Leave and the Revised Bindery, being listed in the Atheneum where you cannot reach them. While you are in the story area, only its own objects are listed. This also applies to the cursor and sonar.
- Fixed the opened Stylish Treasure, used healing fountains and other finished objects staying in the scanner after use.
- Fixed Smash and other projectile bindings saying nothing when selected. Enemy projectile warnings read their shape again.
- Fixed Psychic Pulse listing you and allies as affected before its ally upgrades are taken. Binding previews and Valid targets now only list units one of the binding's unlocked actions can reach.
- Fixed blight pools, Creeping Blight and other ground hazards being treated as targets. Binding previews no longer predict damage or effects on them, the Events log no longer reports them taking damage or gaining effects, and area "Affecting" lists no longer name them. Damage they deal is still reported. Moving the cursor into one reads like other hazards, such as "Cursor in Blight Pool 2's Circle" followed by the damage it deals. Blight pools are named by their actual shape instead of "Area".
- Fixed totem aura descriptions, including blight pools and Creeping Blight, missing words such as damage and the effect inflicted, for example Hex.
- Fixed Logbook quest steps such as "Speak to the Gatekeeper" and "Return to the Gatekeeper" never reading Complete. Hidden objectives read "Hidden objective" instead of "???", and quest rewards no longer show another item's description.
- Fixed rerolling a draft disabling the whole list. Focus moves to a Rerolling entry in the choices, the Reroll button reads Rerolling while waiting, and the first new choice is announced when the reroll finishes.
- Fixed screens that are loading or busy, such as Cosmetics, emotes, the logbook, party menus and the store, reading as disabled and blocking navigation. Only their actions are unavailable until ready.
- Fixed disabled tree rows, such as a vestige you cannot afford in the store or a draft, refusing to expand. Their sets can be read, though they stay unavailable.
- Fixed Manage on the emote wheel not opening Cosmetics.

## [0.3.0] - 2026-11-25

### Added

- Added Shift+End to read the scanner selection's distance and direction from the other origin: character when scanner distances use the cursor, cursor when they use the character. Apostrophe and Shift+apostrophe are alternate bindings for End and Shift+End.
- Added a separate tracking sound over looping object cues when you focus an object with the scanner.
- Added Quest objectives to Object sonar, using each marked object's usual sound and interval for quest and available-dialogue destinations.
- Added chat notices for party joins, departures, leader changes and current-world disconnects and returns. Your own join/leave entries name the party, falling back to the leader's name when the party is unnamed.
- Added a Chat review buffer with the same filtered history as the chat panel. Run details, Chat and Events stay last in the buffer cycle.
- Added Alt+1 for Player, Alt+2 for Scanner, Alt+3 for Navigation cursor, Alt+4–9 for the first six other active buffers, Alt+0 for Run details, Alt+Minus for Chat and Alt+Equals for Events. Unavailable shortcuts name the inactive buffer.
- Added a buzzer tail to hazard exit pointers when you can reach clear ground now, but committing movement would leave too little movement to escape. Both inside-danger guidance modes use this warning, with a preview in the F12 Audio glossary.
- Added Shift+Space to repeat detailed binding previews, including predicted remaining HP and shields.
- Added spoken Events entries when players pick up or drop potions and fish, with native item names and descriptions.
- Added Events entries stating when an enemy is immune or is no longer immune.
- Added Binding range lock under F12 > Navigation, off by default. When on, arrow adjustments while aiming stay within the binding's range.
- Added sounds and speech when the aiming cursor leaves or re-enters a binding's area. Lines, projectiles and cones say "Past reach", "Too close to hit" or "Within reach"; auras say "Outside aura" or "Inside aura". Directional bindings still cast toward the cursor, so these do not mean the cast will fail. K repeats an outside state. Placed areas and unit selection still say "Out of range" only when the cast is invalid.
- Added Cardinal directions under F12 > Navigation with Off, Grid aiming only (default), and Always. Offsets read north or south first, then east or west, in meters, such as "5.3 N, 4 W". Shorten directions is on by default and can be turned off for full direction names.
- Added party pings on J for the character location, Shift+J for the navigation cursor, Alt+J for the scanner selection and Ctrl+Enter for supported item views, including valid consumable and vestige draft choices. Chat messages and announcements include item descriptions, rarity and current distance/direction; copied item details remain available in review buffers. Unsupported catalogue and preview entries have no ping action.
- Added Events entries stating whether a newly opened passage leads north or east.
- Added party choice announcements to Events and current voter names to chosen objects in scanner, cursor and review buffers. Events report the exit's name even if it disappears immediately after the vote. Moving to cancel your own choice speaks "Choice canceled." locally without an Events entry.
- Added Events entries for local aspect stack gains and losses, including Heat and Psionic Charge.
- Added grouped Critical Charge announcements in Events. Your entry names the charged bindings. A teammate's entry names the player and gives the count when they gain multiple charges together.
- Added stacked hazard entry and leave sounds, with one queued cue per hazard and pitch following the overlap count. F12 includes stacking and entry/leave volume settings.
- Added grouped On/Off announcements for temporary zones covering the character, including overlapping hazards, friendly auras and incoming spawn zones. Room and passage changes announce separately.
- Added detailed current-zone readouts on Space when no binding is being aimed: geometry first, targets grouped by matching results, and the effect description once. Space retains the binding preview while aiming.
- Added Nearest clear point as the default inside-danger guidance, repeating toward one nearby clear point without grid snapping; Four-area sweep remains available.
- Added Navigation cursor follows scanner under Navigation, off by default; enabling it places the cursor on scanner selections and tracks selected units while aiming.
- Added a cursor position readout when you stop walking while aiming. Polar aim reads whichever coordinates changed, distance, bearing, or both. Grid aim uses your direction settings.
- Added stat gain and loss entries for your character in Events, such as "Gained 5 Max HP."
- Added separate Chat output settings for voiced and unvoiced NPC conversation. Voiced lines default to History only, and unvoiced lines default to History and speech, including replies from the Repository and Bindery.

### Changed

- Changed binding aiming readouts to one shape sentence, such as "Line 5 meters, 1.5 wide" for fixed lines that always reach full range, "Line to aim, up to 6 meters, 1.5 wide" for lines that stop where you aim, "Line up to 9 meters, 5 wide" then "Stops at first unit" for charges, and "Projectile 8 meters, 1 wide" then "Hits first unit". Caster-centered areas such as Whirlwind read "Aura around you, 5 meters". Unit selection names enemies or allies. The separate "Enemies only" or "Allies and enemies" line is gone; the cast preview names everyone affected.
- Changed hazard, enemy attack and scanner shape details to the same concise wording, such as "Cone 60 degrees, 6 meters" and "Ring 2 to 5 meters from center". Damage bands read on one line with whether damage is stronger up close or farther away.
- Changed review buffers to avoid preparing unrelated descriptions and repeat navigation scans within one update, reducing buffer selection and review overhead while keeping content live.
- Changed Mod Settings to give dropdown options their own explanations, with shorter setting and category tooltips.
- Changed Chat and Events review buffers to start at the newest entry and independently remember your place across buffer and focus changes. New entries do not move your position; Alt+End jumps to the newest.
- Changed Chat history filters to six show/hide checkboxes. F12 retains separate saved history and speech settings.
- Changed Enter interaction priority to prefer the eligible scanner selection within reach, then the nearest eligible object. The navigation cursor no longer changes the interaction target.
- Changed binding previews to read retaliation first, with affected party members, damage and source, followed by ordinary outcomes and then temporarily invulnerable enemies. Permanently untargetable objects such as Unstable Inkbombs are not listed. Space repeats the complete short preview.
- Changed chance-based status predictions to read percentages such as "30% Marked chance", including when the preview's random roll fails, rather than presenting a rolled result as guaranteed.
- Changed invulnerable enemy inspection and previews to read "invulnerable" without health, shielding, statuses or attack details, including bosses.
- Changed every other player's current and predicted HP to whole percentages such as "55% HP left" in Party, scanner, cursor, buffers and previews. Your HP and enemy HP retain numeric readouts.
- Changed enemy inspection to compact target/shape readouts, with damage and aggregated status applications on separate lines. Enemy attack buffers name each target once, group matching area results, retain area geometry, and omit routine direct range and enemy-turn reminders.
- Changed aiming readouts to omit duplicate hovered-target descriptions. Scanner following shares the placement readout, and Home skips unchanged room and clear-ground text. K repeats compact object information without expanding details.
- Changed hazard buffers and focused hazard buffers in Scanner and Navigation cursor to share geometry-first details and group targets with matching results. Cursor estimates appear only when applicable and different from your actual result.
- Changed grid cursor arrows to move 0.5 meters per tap, or 0.1 meters with Shift. Holding an arrow repeats silently, and releasing the last arrow reads the final position once after movement.
- Changed Kwillings and Glyphs reward bursts to share one Events entry per player, with combined amounts and final balances, even when co-op recipients alternate or quest notices appear between gains.
- Changed Events types to Combat, Turns, Actions, Effects, Resources, Currency, Items, Upgrades, Progression and Exploration, with the same labels in the panel and Mod Settings. Existing output preferences migrate to the new types.
- Changed exits and open passages to use distinct sonar sounds.
- Changed charged binding readouts in equipment, aiming and item review buffers to append "critical" immediately after the binding name, such as "Bonk, critical".
- Changed directional zone descriptions to read the compass direction and degrees directly, such as east 90 degrees.
- Changed mod audio panning to keep loudness more consistent between the center and sides.
- Changed object sonar settings to Global, Atheneum, run and combat profiles, with independent focus sounds, nearby loops and scanner-target tracking for each category. Existing preferences migrate, and context profiles can inherit Global values.
- Changed sonar category sounds to use stable per-object pitch differences and a lower pitch for objects behind you. Each pulse keeps its starting mix and finishes its tail even when another pulse begins.
- Changed nearby sonar loops to independent sound sources with per-category intervals, random starting phases and small timing variations. Objects can sound together without category queues or forced spacing.
- Changed tracking to cover the Atheneum independently of loop range. Per-profile Tracking response distance controls how quickly pulse frequency changes as you move, with immediate updates to the pending pulse.
- Changed sonar loop defaults to quest objectives in the Atheneum, ordinary objects except allies in runs, and no objects in combat. Services combines service and environment interactions under one settings group and sound name.
- Changed audio defaults to the tuned volumes and timings, including 40% sonar volume, faster character reminders and separate combat tracking preferences. Reset settings restores these defaults.
- Changed inside-danger pulses to point directly toward clear ground without obstacle or route checks. Removed inside four-tone guidance; saved four-tone selections use Nearest clear point, while saved pulse selections retain Four-area sweep.
- Changed the inside-danger bed to rise in pitch with estimated area damage, including overlapping attacks and scaling circles, while volume stays steady. Defaults use a 40% bed volume, 15-meter hazard range and 0.2-second near pulses; saved preferences still apply.
- Changed conversations to one vertical list with actions at the bottom. Quest pages focus the quest name and its Logbook description; Enter from any text or reward row continues or confirms.
- Changed item review buffers to start with the item's name and end with its artwork description.
- Changed vestige descriptions to introduce their set names with **Sets:**. Set details read **Earned set count** and **Set bonuses:**, and dedicated set buffers give each threshold its own entry.
- Changed symbol hotkeys to spoken names such as Backslash and Left bracket. Mod Settings lists each action's primary and secondary bindings together and uses those names throughout.
- Removed redundant Close buttons from screens; Escape follows the screen's closure rules.
- Moved the aspect tutorial restriction into the tree label and matched starter binding readouts to the equipment tree.
- Changed scanner distances and directions to use the character by default; Navigation > Use cursor for scanner distance switches distances, sorting and zone coverage to the cursor.
- Changed scanner browsing to read the label, distance and direction, description, then list position. Unit descriptions include HP, shield, status stacks, aspect counters and upcoming boss phase thresholds. Object descriptions include available rewards, book details and interaction prices. Power Orbs read remaining turns before their effect. Shift+X is reserved for future visual descriptions.
- Removed Sea Breach choice objects from the scanner, navigation cursor and object sonar. The scanner still finds the Sea Breach interaction, and its dialog presents the choices.
- Changed hazard scanner labels to match cursor shape names, with dimensions and affected units in the description. Creeping Blight uses its localized name, and all ring details read both radii, such as “Radius: 9 meters inner, 11 meters outer.” Incoming spawn descriptions are shorter.
- Changed the cursor's clear-area readout to "Clear ground" and removed the spoken confirmation when C returns it to the character.
- Changed the cursor to return to the character and resume following when combat begins or ends.
- Changed Follow cursor while aiming to off by default; saved preferences still apply.
- Removed the generic "Interacting with" announcement from Enter. Failed interactions read the game's error when available, including when you cannot afford an augment.
- Clarified that entering Creeping Blight, Blight Pools or lava puddles does not itself deal damage; binding use or the enemy phase can trigger it.
- Simplified the opening tutorial's Continue instruction.

### Fixed

- Fixed recurring gameplay hitches from repeated quest-marker checks and unnecessary equipment HUD refreshes.
- Fixed enemy direct-attack estimates in co-op to include party-size and rank/challenge scaling before rounding and damage reductions.
- Fixed Enter's cast warning to include harmful consequences to teammates, including when only a teammate is affected.
- Fixed immune enemies at 1 HP falsely reporting lethal and unrelated near-death enemies appearing in binding previews.
- Fixed single-enemy in/out announcements across invalid aim. Departures precede Requires target, and returning to valid aim omits the redundant Valid target announcement.
- Fixed Counter Stance's enemy-buffer damage description to calculate damage against the inspecting player.
- Fixed Events-panel filters to use visibility checkboxes independently of saved output settings, preserving history and focus when entries are hidden or restored.
- Fixed combat Events ordering and grouping across damage, on-hit effects, deaths and immunity changes. Matching independent outcomes group while dependent effects keep their order.
- Fixed recalculated aspect counters announcing temporary losses and regains; unchanged totals are silent and changed totals report the net stack change.
- Fixed matching status gains, losses and reapplications appearing one enemy at a time when separate reactions or unrelated hidden state updates intervene, including Stunned, Marked, Dazed and Dormant. Each enemy's dependent changes retain their order.
- Fixed hazard readouts omitting affected enemies, including eligible sparring dummies. Native team, status and unlock requirements determine which targets and damage actions apply.
- Fixed ground vestige and consumable buffers in the scanner and navigation cursor so they include the same rarity, bonuses, sets and keyword explanations as item buffers, omitting only artwork descriptions.
- Fixed co-op binding controls so you can select and aim while a teammate's binding resolves. Enter keeps the cast pending until resolution and a current preview are ready, preserving damage warnings; changing aim or canceling discards the pending cast.
- Fixed Delete in Equipment so it drops the focused vestige when the game allows it.
- Fixed the world scanner, navigation cursor and object sonar reporting objects beyond the current combat fence. Exploration objects become available again after combat.

- Fixed stray spaces before sentence-ending periods in speech, including the Verdant Seed description.
- Fixed turn-start damage, status and resource announcements appearing before the turn number, including Smite and Critical Charges.
- Fixed grid aiming position readouts so only polar aiming reports an angle.
- Fixed charge-edge rounding causing hazard audio to report clear ground where the charge can hit the character.
- Fixed outside hazard tones falsely indicating surrounding danger when standing just outside a hazard edge.
- Fixed quest offers showing a misleading Turn In action alongside Accept, and fixed Turn In being read as "Turn, In".
- Fixed the Party tree reading Find Party with a pause between words.
- Fixed Events announcing Will gains, status changes and other combat activity in the Atheneum; these now follow the native log's hub suppression.
- Fixed widget navigation so Tab and Shift+Tab reach every dialog action, and horizontal lists let Up/Down navigate their parent.
- Fixed sonar timers restarting after brief playback interruptions; movement updates retain pending pulses.
- Fixed loot-bearing breakables using reward-chest sounds and timing instead of the configured Destructibles preferences, including when quest-marked.
- Fixed single-line editors to reject typed or pasted newlines while retaining normal cursor and selection commands. All editors enforce their matching native game field's character limit.
- Fixed duplicate help text in setup naming and made the Reform Enclosure's display-name field immediately editable.
- Fixed Enter on dialog text to activate the affirmative default, including the remaining-Will warning, and restored speech when that warning reopens.
- Fixed silent parent navigation in simplified trees and silent focus return when panels close. Fixed Emotes reopening and the Cosmetic Vault announcing disabled Game View on exit.
- Fixed run configuration and daily challenge loading results remaining stale when a request completes without refreshed visual data.
- Fixed arrow-based inspection cursor movement crossing navigation walls and floor edges, and reset the cursor when a map reloads. Scanner placement and unit tracking still reach targets directly.
- Fixed automatic travel to characters whose nearby interaction positions extend beyond the walkable surface, including Nib & Bin.
- Fixed circular Blight Pools and lava puddles missing from hazard audio, ground-effect inspection and tutorial detection. Their readouts identify the circle and give its radius.
- Fixed Events omitting the source name from damage caused by Blight Pools, Creeping Blight and lava puddles.
- Delayed the second-combat Nib & Bin objective until victory and XP banners finish, followed by a three-second pause.

## [0.2.0] - 2026-11-13

### Added

- Added guided prologue lessons with spoken objectives in Events, plus contextual explanations for combat mechanics, co-op revival, the Atheneum, Sea Breaches and the Carver.
- Added first-use tutorials combining concepts and controls for reward drafts, progression screens, individual Logbook tabs, equipment, vestige extraction and run results.
- Added critical-charge readiness to binding and equipment readouts, and shared lives remaining to Run details and the Party tree.
- Added enabled-by-default Navigation settings to follow the cursor while aiming and measure cursor distance from the current casting point, including the Shardglobe.
- Added "Not enough movement" after cursor distance and direction when not aiming and the cursor is beyond the available combat movement range.
- Added separate hazard guidance modes inside and outside danger, reachable-exit pulses, distinct inside tones, and an optional low bed, with volume and timing settings in F12.
- Added per-category playback modes, sounds, volume and detection range for combat and exploration, with inherited defaults and Delete to restore shared volume and range.
- Added saved chat output settings shared between F12 and the chat panel: Disabled, History only, and History and speech for each message category.

### Changed

- Moved room zones to Environment / Rooms; passages remain in Travel.
- Changed scanner distances, directions, nearest-first ordering and zone coverage to use the navigation cursor as origin. K reads the cursor relative to the character or selected casting origin.
- Unified scanner sounds and object sonar under Object sonar in F12, with shared controls above In combat and Outside combat. Omitted Enemies outside combat.
- Removed the separate scanner-sound switches and Ctrl+F3/Ctrl+F4 sonar toggles.
- Grouped F12 announcements under Events and Chat. Set NPC conversations to History only by default; saved preferences take precedence.

### Fixed

- Fixed passage zones playing no exit sound; they now use the Travel sonar settings for selection cues and pulses.
- Fixed automatic travel through room and passage connections, with obstacle detours and limited replanning when movement is blocked. Scanner room and passage travel reaches inside the selected zone.
- Fixed automatic travel stopping at interaction range instead of reaching a close, collision-safe approach. Orbs and cultivated plants remain reachable at their actual positions.
- Fixed danger-zone coverage to account for the character's targeting footprint and retain warnings during temporary invulnerability. Automatic travel to a clear destination checks the actual arrival position before reporting Arrived.
- Delayed the loaded announcement until the game window is shown.
- Fixed NPC chat formatting to read NPCName: dialogue.
- Routed party level-ups, friendship increases, mid-run modifier activation and run-quest abandonment to Events instead of accessible chat, with local level-up echoes suppressed.
