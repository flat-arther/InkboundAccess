# Inkbound Access

## Introduction

Inkbound Access lets you play [Inkbound](https://store.steampowered.com/app/1062810/Inkbound/) with a keyboard and a screen reader. You can play offline or online, including co-op.

The mod supports speech and braille through [Prism](https://github.com/ethindp/prism). If you don't have a screen reader running, it uses a Windows voice. So far, only the Windows version has been tested.

## Installing the mod

1. Download `InkboundAccessSetup.exe` from the [latest release](https://github.com/flat-arther/InkboundAccess/releases).
2. Run the installer. It looks for the game folder automatically. If it can't find it, choose **Browse** and select the folder containing `Inkbound.exe`.
3. Choose **Install**. Once it's finished, launch Inkbound as usual.

## Using the UI

Most screens have several parts. For example, in Game View, Tab takes you from gameplay to Equipment, then Party, then Menu. Use the arrow keys to move around within each part. If you open Equipment to check a binding, press Escape when you're ready to go back to gameplay.

| Key | What it does |
| --- | --- |
| Tab / Shift+Tab | Move to the next or previous stop |
| Up / Down | Move through a list or tree |
| Right / Left | Expand or collapse a tree item |
| Ctrl+Tab / Ctrl+Shift+Tab | Switch to the next or previous tab |
| Enter / Space | Activate a button or choose an item |
| Escape | Clear a search, cancel or go back |
| Shift+F2 | Hear where you are, from the screen name down to the current item |
| Ctrl | Stop speech |
| Ctrl+H | Show the shortcuts for this screen |
| Shift+F1 | Hear the shortcuts for the current control |
| Ctrl+M | Open the mod menu for settings, help and the audio glossary |

In a long list or tree, start typing the name of what you're looking for. Use the arrows to browse the matches. Press Escape to clear the search.

## Gameplay

### Getting around

The scanner lists people, items and places you can go. The navigation cursor lets you look around without moving your character. By default, the cursor follows you until you move it, and the scanner gives distances and directions from the cursor.

For example, to talk to someone, press N until you hear their name. You can walk towards them using W A S D, while using End or Apostrophe to hear their location again. Alternatively, you can press Home to put the cursor on them, and Backspace to walk over. Once you are close, press Enter to talk.

| Key | What it does |
| --- | --- |
| W / A / S / D | Walk north, west, south or east |
| Arrow keys | Primary cursor movement, 6 m/s outside combat and 4 m/s in combat by default |
| Shift+arrow keys | Secondary cursor movement, 0.1 meter steps by default |
| P / Shift+P | Toggle continuous or stepped movement for primary / secondary cursor controls |
| Ctrl+Left or Right | Rotate the cursor around you or the casting point by 30 degrees |
| Ctrl+Shift+Left or Right | Rotate by 5 degrees |
| C | Bring the cursor back to you so it follows you again |
| Ctrl+Page Up / Ctrl+Page Down | Change scanner category |
| Shift+Page Up / Shift+Page Down | Change scanner subcategory |
| Page Up / Page Down | Browse the current category |
| N / Shift+N | Review single targets in combat or characters outside combat |
| M / Shift+M | Find the next or previous item or service |
| V / Shift+V | Review target groups in combat or travel destinations outside combat. Groups are empty until you aim a binding. |
| Home or Slash | Put the cursor on the scanner selection |
| End or Apostrophe | Hear the direction and distance to the selection |
| Backspace | Walk towards the cursor |
| Enter | Interact with something nearby |
| O | Hear your tutorial objective or tracked quests |

### Combat

Your abilities are called bindings. To try one, press 1, then press N to browse valid targets. Press Home to aim at the one you want. Press Space to hear what will happen, then Enter to cast or Escape to cancel. If you hear a warning about damage to you or a teammate, press Enter again to confirm.

Before you end your turn, press Space while you're not aiming. If you're standing in danger, you'll hear which way to move to reach clear ground and what's about to hit you.

| Key | What it does |
| --- | --- |
| 1 to 5 | Select a binding |
| Enter | Beyond reach, review a proposed move and press again to walk into range. Press again after arriving to cast. |
| Shift+Enter | Try to cast from here without moving |
| 6 or 7 | Select a consumable, then press Enter to use it |
| Shift+1 to Shift+7 | Read a binding or consumable without selecting it |
| Period / Shift+Period | Browse enemies forward or backward |
| Arrow keys | Adjust your aim |
| Space / Shift+Space | Hear a short or detailed preview while aiming, or check for hazards at your feet |
| H | Check your health and shield |
| E | Check your Will |
| R | Check how far you can still move |
| Y / Shift+Y | Hear your active effects or their full descriptions |
| Ctrl+Space | End or resume your turn |

These are the default keys. To change gameplay shortcuts, open the mod menu with Ctrl+M and choose **Settings**, then **Controls**.

## Credits

Inkbound Access was developed by Flat-Arther.

Special thanks to ahicks for the hazard sounds, and to ahicks, Chaosbringer216 and Rashad for some of the systems ported to this mod.

Thanks to everyone who supports my work on [Patreon](https://patreon.com/flatarther). If you have questions, want to share feedback or are looking for people to play with, [join my Discord](https://discord.gg/3wrEKr75xA).
