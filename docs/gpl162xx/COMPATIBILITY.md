# GPL162xx game compatibility and controls

GPL162xx support is experimental. What the emulated chip does and does not do is in [hardware model status](HARDWARE_STATUS.md).

| Game | Profile | Desktop | WASM (browser) | Android |
| --- | --- | --- | --- | --- |
| BeHero | `behero` | ⚠️ no battle link | ⚠️ no battle link; below full speed | ⚠️ no battle link |

Open the raw NAND dump. Saves hold the cartridge's EEPROM: reopening one restarts the game with its progress. See [running a device](HARDWARE_STATUS.md#running-a-device) for EEPROM files.

## BeHero

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Confirm |
| B | X | Back |
| C | C | Hint |
| X | V | Open the book |

**Cards.** The console reads the barcode of a card swept through its slot. Press **Card** (browser and Android) or use the lists under the buttons (desktop), choose the card, and swipe it while the book's equipment page is open. The game switches the reader off for about four seconds after each card, so a card swiped sooner is not read.

A card is named by its item, age, guild, series and design: 6 × 6 × 6 cards, each in two series of two designs, 864 in all. Guilds are numbered because the order of their names has not been established.

**Not available:** battles between two consoles, which use infrared.
