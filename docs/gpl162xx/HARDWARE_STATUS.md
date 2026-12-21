# GPL162xx hardware status

The experimental GPL16238B model runs raw small-page NAND firmware through the
shared µ'nSP 2.0 interpreter. The diagnostic runner can reach a rendered menu.
Desktop, browser and Android open the profiled 66 MiB raw NAND dump, including
spare bytes. The chip runs two vertical blanks per 30 Hz host update.

The desktop uses a same-name `.eeprom` file as a 1 KiB seed when no save exists.
Browser and Android can import that file. Without a seed, startup can leave
the display dark while firmware initializes erased storage. Saves contain the
EEPROM and NAND identity. Reopening a save restarts the firmware.

## Reproducing startup

```powershell
dotnet run --project tool/GeneralPlus.Debug -c Release -- --nand $image --eeprom $eeprom --steps 420000000 --png $output
```

The example budget includes software I²C delays and startup screens. With no
`--eeprom` the runner supplies erased storage and initialization can take longer.
Neither image is written back. The default budget is one million instructions.
Add `--until HEX_PC` to stop before a word address. An unreached target returns
exit code 1. The log shows elapsed instructions and cycles, PC, SP, frame and
DMA counts, NAND bytes, EEPROM bytes read/written and the latest I/O read.
The PNG is a 320 × 240 snapshot of the current PPU state.

## Evidence and limits

- The simulated boot loader reads the GPnandnand signature, five chip-select
  words, little-endian word destination at byte 0x14 and page count at 0x18.
  It copies the complete block including the header, skipping each 16-byte
  spare area after 512 bytes, and enters at destination + 0x20 words. The
  observed first stage calls code beyond a fixed 0x2000-word copy.
- The [MAME B-series map](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl162xx_b_soc.cpp)
  gives the 38B 12K words of internal RAM. The first loader fits there. The
  main program moves the stack near 0x7000 and installs two-word jump slots
  at 0x6fea–0x6fff. The model exposes this additional RAM and dispatches
  interrupts through the slots. Exact silicon and RAM mapping remain open.
  External memory currently uses a flat 22-bit word space. No bank switching,
  chip-select timing, internal ROM services or direct execution mappings yet.
- The NAND data port implements ID, status, first half, second half and spare
  reads. DMA handles synchronous transfers including packed FIFO reads and
  write-one-to-clear completion. ECC, bad blocks, program/erase, asynchronous
  DMA, demand signals and DMA interrupts remain open.
- IRQ5 supplies vertical blank and IRQ4 carries timer B. Software acknowledges
  these through 0x7063 and 0x78c8. The 48 MHz CPU, 60 Hz frame rate and
  32768 Hz timer source are estimates. Other sources and priorities, audio,
  checkpoint support and the second action button remain unverified.
- Palette and sprite banks, sprite DMA, a fourth tile page and high map
  pointers at 0x70b4–0x70bb feed the shared renderer. Frame-buffer ready is
  immediate. Rendering reconstructs the layers at capture time, without
  modeling scanout, buffer swaps or mid-frame writes.
- The board profile connects the serial EEPROM to D3 (SCL) and D4 (SDA).
  The firmware releases SDA through the direction register. Writes affect a
  private copy immediately. Write-cycle delay remains open.
- Active-low directions use A8–A11 and confirm uses A12. Menu navigation and
  confirmation have been exercised. The A13 mapping is provisional.

Other reference points include the MAME
[NAND driver](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/mame/tvgames/generalplus_gpl16250_nand.cpp),
[SoC register map](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl162xx_soc.cpp)
and [DMA controller](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl_dma.cpp).
