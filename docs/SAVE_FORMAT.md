# Compact save container, version 3

The `.sav` container is independent of device profiles and game names. It reconstructs flash from the original ROM plus sector differences, and bundles RTC, host timestamp and an optional native resume checkpoint. No per-game save layout is needed.

All integers use little-endian byte order. The fixed header is 80 bytes:

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 8 | Magic: `GPLSAVE` followed by a zero byte |
| 8 | 4 | Format version: 3 |
| 12 | 4 | Original ROM length |
| 16 | 4 | Flash sector size: 4096 |
| 20 | 4 | Number of changed sectors |
| 24 | 8 | Signed Unix host timestamp, or -1 when unknown |
| 32 | 4 | Native checkpoint length, or zero when absent |
| 36 | 4 | Uncompressed payload length |
| 40 | 32 | SHA-256 of the original ROM |
| 72 | 8 | 64-bit FNV-1a hash of the BIOS image the session was started from, or 0 without a BIOS |

Version 2, which release 3.4.0 writes, lacks the last field and is still read. Hosts that keep saves in a folder find a game's save by the ROM and BIOS hashes, not by its name; for a version 2 save they take the BIOS from the memory in its checkpoint. A save without a checkpoint, and a GPL162xx save, continues whichever way the game starts. Importing a save works whichever way it was started, and stores it anew for the way the game is started now.

The header is followed by the payload compressed as a raw Deflate stream (RFC 1951) and a 32-byte SHA-256 digest of the entire header and compressed payload. The digest detects corruption; it is not an authenticity signature.

The uncompressed payload contains:

1. The existing 264-byte RTC persistent state.
2. Changed-sector records, in increasing sector-index order. Each record contains a 4-byte sector index and 4096 bytes of XOR difference between the original ROM and current flash.
3. The native checkpoint bytes, if present.

Unchanged sectors are omitted. XOR differences retain zeros for unchanged bytes within a modified sector, allowing compression to remove that redundancy. Sectors restored to their original contents disappear from subsequent saves. Known SPI image scrambling is normalized before flash differences are calculated, while the header's ROM hash still identifies the original file byte for byte.

The outer container version describes disk storage. Sessions use native checkpoint version 14 in both BIOS modes. Its payload starts with the sensor-presence/configuration block (an absent sensor is a single zero byte; otherwise its model, whether it is on GPIO pins and which, its address and its state) and the display configuration, followed by the machine state: CPU registers, memory, pixels, the picture lines that horizontal blanks have already drawn, peripherals, interrupt shift buffers and optional I80 controller state, four 32-bit pipeline-history words, two 64-bit CPU clock-phase values and a Boolean byte recording CPU WAIT state. For boards with an external LCD, the bus width (32-bit) and a half-sent pixel (a Boolean and its high byte) follow. Then come the microphone ADC conversions not yet read, a count byte (0-16) and that many 16-bit samples, oldest first (only a host microphone signal, as from a device link, fills them), and the card slot: a Boolean, then the slot state below when a card is inserted. The payload ends with the board identity (64-bit): the front end's hash of the profile hardware the session ran on (display, flash chip, motion sensor, card chip select and port defaults). A session restored under a profile whose hardware hashes differently boots again from the saved flash and RTC instead of resuming, as firmware may have read the old straps at boot. Timer phases use frequency-weighted master ticks so fractional input periods survive clock changes and resume. Restore also reads the five layouts earlier releases wrote. Version 13 (4.0.0-preview.4) stores the same fields, but its DAC levels ignore the sample format firmware selected, so restore corrects them. Version 12 (4.0.0-preview.1 to 4.0.0-preview.3) holds the 32-bit state of another random number generator, whose halves start the two documented ones, and no picture lines. Version 11 (3.2.0 to 3.4.0) names no sensor model or connection, as only an SH3001 on GPIO pins existed. Version 10 (3.1.0) also lacks the board identity. Version 6 (1.0.0 to 3.0.0) held four unused reference CPU words after the DIVQ state, and resumes with no half-sent LCD pixel, no conversions waiting and the card slot empty. Without a board identity only the display and motion sensor are checked against the profile. Tests restore a checkpoint written by a release of each layout. Other versions were development layouts and are rejected. Checkpoint ROM and flash identity checks still apply. The outer `.sav` format is version 3 for every GPL951xx board and BIOS mode.

Loading checks the ROM length and SHA-256, container digest, version, lengths, sector bounds and ordering before installing flash and RTC state. Decompression is bounded by the validated payload length. Checkpoint restoration remains an explicit operation, with its existing validation and rollback behavior. Restoring also rejects timing no machine can reach (clock phases, sound rates and timers), which would stall emulation, and then leaves the machine as it was.

Saving writes the complete container to a uniquely named temporary file, flushes it, then atomically replaces the destination. The apps do this, not the session: a session reads the save it is opened with and returns new containers, and what it resumes from or measures time away against does not change while it runs.

The apps open an imported container completely before storing it. The running session is stored first as the game's previous save, one per game, and can be restored, which swaps the two: a `.sav.bak` file beside the save (a `.sav.bak.new` file while the swap is under way, which the next start completes if it was interrupted), or a `previous:` entry in the browser, written in one transaction with the import. The apps write automatic saves off the emulation thread; anything that saves afterwards waits for that write, so an older save never replaces a newer one.

Version 1 compressed the same payload with Brotli, which is unavailable under WebAssembly. The emulator does not read it: loading a version 1 container or a legacy multi-file save (full flash plus `.rtc`, `.clock` and `.resume` sidecars) fails rather than starting fresh, so the next save cannot replace that progress. The [migration tool](../tool/GeneralPlus.SaveMigration/README.md) converts both at a separate destination, preserving the original files. The container is not directly readable by the C++ reference; tests that exchange state with it write and import native sidecars through the migration tool, the only code that reads that layout.

A card slot holding a card records chip-select wiring and transaction state, the card size, original image SHA-256, UTF-8 filename, NOR command state and pending SPI0 receive bytes. It does not hold the card's contents, which belong to the card rather than the device: a restored machine waits with the card pending, and the host inserts it again from its card library, continuing an interrupted transfer, or ejects it with a message when the library does not have it. A checkpoint taken while a card is pending records it the same way. A board with an NFC reader records the reader's registers and FIFO, but not a tag in front of it, which leaves as a held button is released.

Hosts also keep imported cards in a local library keyed by the original image SHA-256: each card is a contents entry and its own listing entry, with no shared index, so libraries sharing storage (browser tabs, desktop windows) cannot drop each other's cards. Hosts capture the card together with the session checkpoint and store the card first: if that fails, the previous save stays in place. A card snapshot older than one already stored is not written. Pairing writes change the private stored image, not its library identity or the imported source file. Native hosts use their application data directory; the browser uses IndexedDB. The library is the only home of a card's contents, so loading an older session save never rewinds a card. Hosts store a card only when its contents changed since they last stored or loaded it. Exported session saves name the inserted card but do not carry it: on another device the card must be imported there, and pairing writes made elsewhere stay with the original library.

## GPL162xx saves

GPL162xx boards boot from NAND, parallel ROM or serial flash. Their `.sav` holds the serial EEPROM on boards that keep progress in one. Like the other format it can also hold a checkpoint of the running machine. All integers are little-endian:

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 8 | Magic: `GPLNAND` followed by a zero byte |
| 8 | 4 | Format version: 1 |
| 12 | 4 | EEPROM size, *E*: 512 or 1024, or 0 on a board without one |
| 16 | 32 | SHA-256 of the original cartridge image |
| 48 | *E* | EEPROM contents |
| 48 + *E* | 4 | Uncompressed checkpoint length; absent without a checkpoint |
| 52 + *E* | variable | Checkpoint as a raw Deflate stream; absent without a checkpoint |
| last 32 | 32 | SHA-256 of everything before it |

Loading rejects a save whose size, magic, digest, version, cartridge image, EEPROM size or checkpoint length does not match. A save without a checkpoint, such as one the [migration tool](../tool/GeneralPlus.SaveMigration/README.md) makes from a raw 1 KiB EEPROM dump, starts the firmware with that EEPROM. So does one whose checkpoint cannot be restored, or whose board wiring differs from the selected profile.

On serial flash boards the SPI section of the checkpoint holds the active command, a flag per 4096-byte sector followed by the contents of that sector when different from the original image, then the receive FIFO. A restart keeps those changes and resets the command. Like other host inputs, the handles start at rest when opening a save.

The checkpoint, layout version 4, has the same 44-byte header as the GPL951xx one with the magic `GPL162CP`: it is bound to the cartridge image and the EEPROM contents. It holds the CPU, internal RAM and registers, video memory, timers, interrupts, DMA, NAND and EEPROM transfers in progress, sound, the frame-buffer setup, the external RAM (not a ROM, which cannot change) and the board identity. All-zero pages of RAM take one byte each. Two older layouts are still read. Version 3, which 4.0.0-preview.3 writes, holds the state of another random number generator, which starts the two documented ones. Version 2, which 4.0.0-preview.1 and 4.0.0-preview.2 write, also has one table where the video hardware has two banks, and both banks get its words. It also lacks the state of sound channels 16-31, which start stopped. The picture is not stored but drawn again from the restored state, except for the lines that a horizontal blank has already drawn, and pressed buttons are left to the host. The board has no clock, so no host time is recorded. The compression favours speed over size, as hosts save while the game runs: a save in the middle of a game is around 1-3 MB.
