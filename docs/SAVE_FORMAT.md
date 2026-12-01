# Compact save container, version 1

The `.sav` container is independent of device profiles and game names. It reconstructs flash from the original ROM plus sector differences, and bundles RTC, host timestamp and an optional native resume checkpoint. No per-game save layout is needed.

All integers use little-endian byte order. The fixed header is 72 bytes:

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 8 | Magic: `GPLSAVE` followed by a zero byte |
| 8 | 4 | Format version: 1 |
| 12 | 4 | Original ROM length |
| 16 | 4 | Flash sector size: 4096 |
| 20 | 4 | Number of changed sectors |
| 24 | 8 | Signed Unix host timestamp, or -1 when unknown |
| 32 | 4 | Native checkpoint length, or zero when absent |
| 36 | 4 | Uncompressed payload length |
| 40 | 32 | SHA-256 of the original ROM |

The header is followed by a Brotli-compressed payload and a 32-byte SHA-256 digest of the entire header and compressed payload. The digest detects corruption; it is not an authenticity signature.

The uncompressed payload contains:

1. The existing 264-byte RTC persistent state.
2. Changed-sector records, in increasing sector-index order. Each record contains a 4-byte sector index and 4096 bytes of XOR difference between the original ROM and current flash.
3. The native checkpoint bytes, if present.

Unchanged sectors are omitted. XOR differences retain zeros for unchanged bytes within a modified sector, allowing compression to remove that redundancy. Sectors restored to their original contents disappear from subsequent saves. Known SPI image scrambling is normalized before flash differences are calculated, while the header's ROM hash still identifies the original file byte for byte.

The outer container version describes disk storage. Existing 128×128 tile/sprite sessions retain native checkpoint version 2. Sessions with other display dimensions or an external I80 LCD use checkpoint version 3, which adds display configuration and controller state. An attached SH3001 sensor uses version 4: a sensor-presence flag, four signed 32-bit GPIO port/bit indices, an 8-bit I²C address, sensor registers/samples and the in-flight I²C transfer precede the version 3 payload. Versions 1–3 remain readable. Checkpoint ROM and flash identity checks still apply. The outer `.sav` format remains version 1 for every board and BIOS mode.

Loading checks the ROM length and SHA-256, container digest, version, lengths, sector bounds and ordering before installing flash and RTC state. Decompression is bounded by the validated payload length. Checkpoint restoration remains an explicit operation, with its existing validation and rollback behavior.

Saving writes the complete container to a uniquely named temporary file, flushes it, then atomically replaces the destination. Flash dirty state and the in-memory time anchor update only after replacement succeeds. `Save` stores flash/RTC/time without a resume checkpoint; `SaveSession` includes the running checkpoint. Disabled saving writes nothing.

Legacy multi-file saves remain readable. The next save writes a container at the same `.sav` path, leaving legacy sidecars untouched and ignoring them thereafter. The [migration tool](../tool/GeneralPlus.SaveMigration/README.md) provides conversion to a separate destination, preserving the original files. The new container is not directly readable by the C++ reference; reference comparisons export native fixtures in test code.
