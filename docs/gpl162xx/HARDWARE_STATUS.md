# GPL162xx hardware model status

What each part of the experimental GPL16238B model rests on, how it is checked, and what is not yet established. No part of the model has been measured against physical hardware; "checked" below means against the stated reference or firmware. One device's firmware has been run: it boots to its menu, which can be navigated. The µ'nSP 2.0 CPU core shared with other chip families is described in [CPU](../CPU.md).

Sources, in the order this project trusts them: observed firmware behaviour (what the tested firmware writes and expects), then MAME's GPL162xx drivers at revision [fae79e2a](https://github.com/mamedev/mame/tree/fae79e2a5c8b99e325f00e515c2610e094773276): the [SoC](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl162xx_soc.cpp), its [B series](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl162xx_b_soc.cpp), the [DMA controller](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl_dma.cpp) and the [NAND games](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/mame/tvgames/generalplus_gpl16250_nand.cpp). Where MAME is silent, the GPL951xx, which has the same timer registers, stands in, and [mobigoemu](https://github.com/vs-sr-dev/mobigoemu)'s findings on the related GPL16250. No GPL162xx datasheet has been available.

## Status by subsystem

| Subsystem | Basis | Checked by | Not established |
|---|---|---|---|
| NAND boot | MAME; firmware boot header | Synthetic images; firmware start | The internal boot ROM is simulated: it reads the `GPnandnand` signature, five chip-select words, the destination (byte 0x14) and page count (0x18), copies whole pages without their spare bytes, and enters at destination + 0x20 |
| Memory map | MAME B series: 12K words of internal RAM | The first loader fits; the main program puts its stack near 0x7000 and interrupt jump slots at 0x6FEA-0x6FFF, so RAM extends to there | External memory is a flat 22-bit word space: no bank switching, chip-select timing or internal ROM services |
| NAND controller | MAME; firmware reads | ID, both halves, spare area and packed reads | Reads only. No ECC, bad blocks, program or erase; always ready |
| Clock and frame rate | Assumed 48 MHz (as mobigoemu) and 60 Hz | The menu runs at a plausible speed | Both, and every clock and PLL register. WAIT, HALT and sleep are not modelled |
| Interrupts | MAME register comments | Timer, timebase and video tests | IRQ4 (timers A-D), IRQ5 (video), IRQ6 (timebase C) and IRQ7 (timebases A, B) only. No other sources, and no priority registers or FIQ routing |
| Timers and timebases | Register layout from MAME; clock sources and overlapping crystal edges from the GPL951xx | Stepped versus batched runs; one test per interrupt line. mobigoemu's firmware uses source 4 as a 4096 Hz clock, which agrees | Firmware exercises only the 32768 Hz source on timer B. Gating (source B), capture/compare, chaining and pin clocks are not modelled |
| DMA | MAME's controller, the same device as on GPL951xx | Latching and packed-read tests; firmware | Transfers complete at once. No DMA interrupt, demand signals, sprite-size or line-length registers |
| GPIO | MAME; as on GPL951xx, data and buffer writes set the output latch | Latch, direction and input tests | Ports A-D only; key-change latches and attributes are stored without effect |
| Video | MAME's shared video device | Firmware menu, drawn correctly; sprite transfer, bank and map tests | Drawn once per host frame: no scanout, mid-frame changes or frame-buffer engine (always idle). Behaviour of the [shared renderer](../gpl951xx/HARDWARE_STATUS.md) established from GPL951xx firmware (sprite zoom centres, rotation, blending) is unproven here |
| Random numbers | MAME (0x70E0, bit 15 clear) | Test | The hardware's sequence; the model's repeats after each reset |
| Video interrupts | Bit 0 at vertical blank and bit 2 after a sprite transfer from MAME; bit 11 with the blank from MAME and mobigoemu | Tests; firmware acknowledges them | Position (light-gun and line) interrupts |
| Sound | - | - | Not modelled: the device is silent. Firmware starts DAC channel A |
| Serial EEPROM | FT24C08A protocol; firmware's port D wiring | Firmware reads; protocol tests | Writes take effect at once, without the write-cycle delay |
| Controls | Firmware | Menu navigation (A8-A11) and confirmation (A12) | The second action button (A13) is provisional |

The model lists the hardware firmware switches on that it lacks (`Gpl16238B.UnmodelledFeatures`), which the debug runner prints; it covers timers, DACs, DMA interrupts and power-down, not every register above.

## Running a device

Desktop, browser and Android open the raw 66 MiB NAND dump with its spare bytes. The desktop uses a same-name `.eeprom` file as the 1 KiB seed when no save exists; the browser and Android can import that file. Without a seed the display can stay dark for a while as firmware initializes erased storage. [Saves](../SAVE_FORMAT.md#nand-cartridge-saves) hold the EEPROM, so reopening one restarts the firmware.

## Speed

The model interprets every instruction: firmware runs from writable memory, so neither decoded blocks, compiled code nor loop fast-forward applies yet. Over the first 40 emulated seconds on a desktop PC, a 33 ms frame takes about 18 ms under Native AOT and 39 ms under WebAssembly AOT. The browser therefore runs below full speed even on that PC. Phones have not been measured; expect them to be slower.

## Reproducing startup

```powershell
dotnet run --project tool/GeneralPlus.Debug -c Release -- --nand $image --eeprom $eeprom --steps 420000000 --png $output
```

The step count covers the software I²C delays and startup screens; without `--eeprom` the storage starts erased and initialization can take longer. The default is one million instructions. `--until HEX_PC` stops before a word address, with exit code 1 when it is not reached. The log shows instructions, cycles, PC, SP, frames, completed DMA transfers, NAND bytes, EEPROM bytes read/written and the latest register read, and the PNG is the 320 × 240 picture at the end. Neither input file is written.
