# GPL162xx game compatibility and controls

GPL162xx support is experimental. What the emulated chip does and does not do is in [hardware model status](HARDWARE_STATUS.md).

| Game | Profile | Status |
| --- | --- | --- |
| [BeHero](#behero) | `behero` | ⚠️ no battle link; busy scenes run below full speed in browsers on slow phones |
| [Gormiti Game Arena](#gormiti-game-arena) | `gormiti-game-arena` | ✅ |
| [The Amazing Spider-Man and the Masked Menace](#the-amazing-spider-man-and-the-masked-menace) | `spider-man-masked-menace` | ✅ |
| [Bejeweled Deluxe](#bejeweled-deluxe) | `bejeweled-deluxe` | ✅ |
| [Power Rangers to the Rescue](#power-rangers-to-the-rescue) | `power-rangers-to-the-rescue` | ✅ |

The status holds for the desktop app, the browser and Android alike, except where it says otherwise. See [what each app supports](../APP_FEATURES.md) for features that depend on the app.

Open the raw NAND dump of BeHero or the ROM image of the other games. The game is saved automatically and continues where it was left; progress a game keeps in an EEPROM is part of the same save.

## BeHero

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Confirm |
| B | X | Back |
| C | C | Hint |
| X | V | Open the book |

**Cards.** The console reads the barcode of a card swept through its slot. Press **Card**, choose the card, and swipe it while the book's equipment page is open. The game switches the reader off for about four seconds after each card, so a card swiped sooner is not read.

A card is named by its item, age, guild, series and design: 6 × 6 × 6 cards, each in two series of two designs, 864 in all. Guilds are numbered because the order of their names has not been established.

**Not available:** battles between two consoles, which use infrared.

## Gormiti Game Arena

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, jump, choose |
| A | Z | Attack; confirm in menus |
| B | X | Attack; back in menus |
| C | C | Attack |
| Start | V | Leave the title; pause a fight |

The console keeps no progress of its own. Tried so far: the menus, and fights in the tournament and training modes.

## The Amazing Spider-Man and the Masked Menace

A JAKKS Pacific TV game.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, climb, choose; Down crawls |
| A | Z | Fight; choose in menus |
| B | X | Jump, twice for a double jump; choose in menus |
| C | C | Shoot webs, swing after a jump; back in menus |
| Menu | V | Pause and show the map |

Hold Down and jump to drop through a platform. Hold Up and press C to shoot webs both ways. The game teaches the moves one at a time, and a button does nothing in play before its lesson.

The three player profiles and the high scores are kept in the game's EEPROM. Tried so far: the menus, the first lessons and the demonstration fight.

## Power Rangers to the Rescue

A JAKKS Pacific TV game on the same board as the one above.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Punch, hold for a flurry; choose in menus |
| B | X | Kick, hold for a flurry; back in menus |
| C | C | Jump; with a direction, flip |
| Menu | V | Pause |

Press B and C together to switch between weapon and fists, and A then Up for an uppercut. **Options → Help** in the game shows every move.

The high scores are kept in the game's EEPROM. Tried so far: the menus, options and the first fights of Rescue Mode.

## Bejeweled Deluxe

A JAKKS Pacific TV game.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Pick up a gem, swap it, choose in menus |
| Hint | X | Shows a move, for some of the points |
| Menu | C | Options and leaving the game |

Pick up a gem with A, move to its neighbor and press A again to swap the two. Classic has no clock; Action does.

The game's EEPROM keeps the high scores. Changing a setting under Options does not write to it. Tried so far: both modes, hints, the menus and a new high score.
