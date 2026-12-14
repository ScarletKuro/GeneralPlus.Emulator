# Compact save container, version 2

The `.sav` container is independent of device profiles and game names. It reconstructs flash from the original ROM plus sector differences, and bundles RTC, host timestamp and an optional native resume checkpoint. No per-game save layout is needed.

All integers use little-endian byte order. The fixed header is 72 bytes:

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 8 | Magic: `GPLSAVE` followed by a zero byte |
| 8 | 4 | Format version: 2 |
| 12 | 4 | Original ROM length |
| 16 | 4 | Flash sector size: 4096 |
| 20 | 4 | Number of changed sectors |
| 24 | 8 | Signed Unix host timestamp, or -1 when unknown |
| 32 | 4 | Native checkpoint length, or zero when absent |
| 36 | 4 | Uncompressed payload length |
| 40 | 32 | SHA-256 of the original ROM |

The header is followed by the payload compressed as a raw Deflate stream (RFC 1951) and a 32-byte SHA-256 digest of the entire header and compressed payload. The digest detects corruption; it is not an authenticity signature.

The uncompressed payload contains:

1. The existing 264-byte RTC persistent state.
2. Changed-sector records, in increasing sector-index order. Each record contains a 4-byte sector index and 4096 bytes of XOR difference between the original ROM and current flash.
3. The native checkpoint bytes, if present.

Unchanged sectors are omitted. XOR differences retain zeros for unchanged bytes within a modified sector, allowing compression to remove that redundancy. Sectors restored to their original contents disappear from subsequent saves. Known SPI image scrambling is normalized before flash differences are calculated, while the header's ROM hash still identifies the original file byte for byte.

The outer container version describes disk storage. Sessions without an inserted card use native checkpoint version 8 in both BIOS modes; an inserted removable card uses version 9. Its payload starts with the version 4 sensor-presence/configuration block (an absent sensor is a single zero byte), followed by version 3 display configuration and the existing machine state. Four 32-bit pipeline-history words and two 64-bit CPU clock-phase values follow the existing interrupt shift buffers and optional I80 controller state. Version 6 appends one Boolean byte recording CPU WAIT state. Version 7 then appends, only for boards with an external LCD, its bus width (32-bit) and a half-sent pixel: a Boolean and its high byte. Version 8 appends the microphone ADC conversions not yet read: a count byte (0-16) and that many 16-bit samples, oldest first. Only a host microphone signal (a device link) fills them, so the count is usually zero. Timer phases use frequency-weighted master ticks so fractional input periods survive clock changes and resume. Versions 1-7 remain readable: versions before 5 have their timer phases converted and unavailable pipeline/CPU sub-tick state initialized; versions before 6 resume with WAIT inactive; versions before 7 keep the configured LCD bus width with no half-sent pixel; versions before 8 resume with no conversions waiting. Older C++ executables do not read versions 5 or later. Checkpoint ROM and flash identity checks still apply. The outer `.sav` format is version 2 for every board and BIOS mode.

Loading checks the ROM length and SHA-256, container digest, version, lengths, sector bounds and ordering before installing flash and RTC state. Decompression is bounded by the validated payload length. Checkpoint restoration remains an explicit operation, with its existing validation and rollback behavior.

Saving writes the complete container to a uniquely named temporary file, flushes it, then atomically replaces the destination. Flash dirty state and the in-memory time anchor update only after replacement succeeds. `Save` stores flash/RTC/time without a resume checkpoint; `SaveSession` includes the running checkpoint. Disabled saving writes nothing.

Version 1 compressed the same payload with Brotli, which is unavailable under WebAssembly. The emulator reads only version 2: loading a version 1 container or a legacy multi-file save (full flash plus `.rtc`, `.clock` and `.resume` sidecars) fails rather than starting fresh, so the next save cannot replace that progress. The [migration tool](../tool/GeneralPlus.SaveMigration/README.md) converts both to version 2 at a separate destination, preserving the original files. The container is not directly readable by the C++ reference; tests that exchange state with it write and import native sidecars through the migration tool.

Version 9 appends removable-flash state to the machine-state section, before the microphone FIFO: chip-select wiring and transaction state, the card size, original image SHA-256, UTF-8 filename, NOR command state and pending SPI0 receive bytes. It does not hold the card's contents, which belong to the card rather than the device: a restored machine waits with the card pending, and the host inserts it again from its card library, continuing an interrupted transfer, or ejects it with a message when the library does not have it. A checkpoint taken while a card is pending records it the same way. Restoring an older checkpoint ejects any inserted card. Sessions without a card retain their existing checkpoint bytes and diagnostic hashes.

Hosts also keep imported cards in a local library keyed by the original image SHA-256: each card is a contents entry and its own listing entry, with no shared index, so libraries sharing storage (browser tabs, desktop windows) cannot drop each other's cards. Hosts capture the card together with the session checkpoint and store the card first: if that fails, the previous save stays in place. A card snapshot older than one already stored is not written. Pairing writes change the private stored image, not its library identity or the imported source file. Native hosts use their application data directory; the browser uses IndexedDB. The library is the only home of a card's contents, so loading an older session save never rewinds a card. Hosts store a card only when its contents changed since they last stored or loaded it. Exported session saves name the inserted card but do not carry it: on another device the card must be imported there, and pairing writes made elsewhere stay with the original library.
