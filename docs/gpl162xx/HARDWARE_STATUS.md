# GPL162xx hardware model status

What each part of the experimental GPL162xx model rests on, how it is checked, and what is not yet established. No part of the model has been measured against physical hardware; "checked" below means against the stated reference or firmware. Two devices' firmware has been run: one from NAND, through its opening scenes with music, and one from a parallel ROM, through its menus and fights with music and effects. The µ'nSP 2.0 CPU core shared with other chip families is described in [CPU](../CPU.md); evidence that goes beyond the references is in the [reference audit](REFERENCE_AUDIT.md), and controls are in [compatibility](COMPATIBILITY.md).

Sources, in the order this project trusts them: observed firmware behaviour (what the tested firmware writes and expects), then MAME's GPL162xx drivers at revision [fae79e2a](https://github.com/mamedev/mame/tree/fae79e2a5c8b99e325f00e515c2610e094773276): the [SoC](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl162xx_soc.cpp), its [B series](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl162xx_b_soc.cpp), the [DMA controller](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/devices/machine/generalplus_gpl_dma.cpp) and the [NAND games](https://github.com/mamedev/mame/blob/fae79e2a5c8b99e325f00e515c2610e094773276/src/mame/tvgames/generalplus_gpl16250_nand.cpp). Where MAME is silent, the sources below stand in.

| Source | Used for |
|---|---|
| [GPL16238B datasheet v1.0](https://github.com/The007who/behero-decomp/blob/main/docs/GPL16238B.pdf), kept with a decompilation of the tested firmware | The chip named in the firmware's build paths, but [probably not the one in the device](REFERENCE_AUDIT.md): a close relative. 96 MHz maximum clock, interrupt sources, the EINT pin, DAC FIFOs, text sizes. Its 12K words of RAM and two-channel DMA are not used. It names features, not registers |
| GPL162004A datasheet v0.5 | Another relative, without the video hardware: 28K words of RAM, 96 MHz, four-channel DMA. Shows what a 28K member has; nothing in the model rests on it alone |
| GPL951xx vendor register header | Bit names of the DMA, DAC and interrupt registers, which both families share |
| [LiteracyBridge firmware](https://github.com/LiteracyBridge/firmware) | Vendor headers and sound library source for the GPL162002, an older member of this family |
| [MobiGo2Emulator](https://github.com/MaxNiftyNine/MobiGo2Emulator) and [mobigoemu](https://github.com/vs-sr-dev/mobigoemu) | Independent emulators of the related GPL16250: interrupt routing, DAC clocking, DMA requests. Compared, not copied |

## Status by subsystem

| Subsystem | Basis | Checked by | Not established |
|---|---|---|---|
| NAND boot | MAME; firmware boot header | Synthetic images; firmware start | The internal boot ROM is simulated: it reads the `GPnandnand` signature, five chip-select words, the destination (byte 0x14) and page count (0x18), copies whole pages without their spare bytes, and enters at destination + 0x20 |
| ROM boot | MAME's GPL16218B machine | Synthetic images; firmware start | For boards with a parallel ROM in place of the internal boot ROM: 0x8000-0xFFFF shows the image's words 0x8000-0xFFFF, reset vector included, and the whole image starts at 0x20000. Images from 128 KiB to 8 MiB; writes have no effect |
| Memory map | MAME B series: 12K words of internal RAM | The NAND device's first loader fits; its main program puts its stack near 0x7000 and interrupt jump slots at 0x6FEA-0x6FFF, so RAM extends to there. The ROM device stays below 0x3000 | Chip-select timing and internal ROM services. The model gives every board 28K words |
| Bank switch | MAME (0x7810); [firmware's far reads](REFERENCE_AUDIT.md) | Tests of CPU, DMA and code in the window | 0x200000-0x3FFFFF shows any 2M-word bank of external memory; DMA and video take physical addresses. What bank 0 shows below 0x20000 is unknown: the model reads zero |
| NAND controller | MAME; firmware reads | ID, both halves, spare area and packed reads | Reads only. No ECC, bad blocks, program or erase; always ready |
| Clock and frame rate | 96 MHz: firmware selects 32 × 3 MHz (0x7817), and its infrared carrier timer gives 38 kHz only at that rate; both datasheets allow it. 60 Hz is assumed | Speech and music play at their intended rates | The frame rate, and changing clocks: the model always runs at 96 MHz. External memory has no wait states. WAIT, HALT and sleep are not modelled |
| Interrupts | MAME register comments; vendor bit names; firmware's handlers | One test per modelled source, and FIQ routing | Modelled: IRQ0 (DAC FIFOs), IRQ2 (external interrupt 0 on IOB8), IRQ3 (DMA), IRQ4 (timers A-D, sound beat and channels), IRQ5 (video), IRQ6 and IRQ7 (timebases), with the priority registers 0x78A4-0x78A6 that send a source to FIQ. The other sources never interrupt |
| Timers and timebases | Register layout from MAME; clock sources and overlapping crystal edges from the GPL951xx | Stepped versus batched runs; one test per interrupt line. mobigoemu's firmware uses source 4 as a 4096 Hz clock, which agrees | Firmware exercises only the 32768 Hz source on timer B. Gating (source B), capture/compare, chaining and pin clocks are not modelled |
| DMA | MAME's controller, the same device as on GPL951xx; vendor bit names | Latching, packed-read and paced-stream tests; firmware | The number of channels: four as in MAME; in the benchmark scenario firmware uses only the first. Transfers complete at once, except external-request transfers to a DAC, which its FIFO paces and which hold two queued blocks. Other devices' requests, and the sprite-size and line-length registers, are not modelled |
| GPIO | MAME; as on GPL951xx, data and buffer writes set the output latch | Latch, direction and input tests | Ports A-D only; key-change latches and attributes are stored without effect |
| Video | MAME's shared video device; text-page sizes up to 4096 × 4096, with tiles up to 256 pixels, from firmware's layer setup and its size table (`0x70B0`–`0x70B3` bit 0, which MAME does not use). Turning and zooming of text layers 3 and 4 (control bit 5) from vendor driver sources for the GPL95xx and GPL32xx chips, which name the registers, and the number format in the latter's library and in firmware | Firmware menus, rooms, dialogs, fights and fades, drawn correctly; page size, page rotation, sprite transfer, bank, map and frame-buffer tests | Frame-base mode (`0x707F` bit 7) draws a whole RGB565 picture at once when firmware writes `0x707C`, without the hardware's drawing time, and shows the buffer `0x7078` selects; other buffer formats are not modelled. Without that mode the picture is drawn once per host frame. No scanout or mid-frame changes. Assumed for turned layers: the direction, and which of the position and offset registers is the map's point; firmware gives both the same value. Layer 3's per-line 2.5D mode and turned bitmap layers are not modelled. Behaviour of the [shared renderer](../gpl951xx/HARDWARE_STATUS.md) established from GPL951xx firmware (sprite zoom centres, rotation, blending) is unproven here |
| CPU wait | As on GPL951xx: writing 0x5005 to 0x780C stops the CPU until an interrupt it takes, while peripherals run | Firmware idles in it between frames; tests of waking, stepping and saves | Halt and sleep (0x780D, 0x780E) are not modelled |
| Random numbers | MAME (0x70E0, bit 15 clear) | Test | The hardware's sequence; the model's repeats after each reset |
| Video interrupts | Bit 0 at vertical blank and bit 2 after a sprite transfer from MAME; bit 11 with the blank from MAME and mobigoemu | Tests; firmware acknowledges them | Position (light-gun and line) interrupts |
| Sound | The GPL951xx [sound processor](../gpl951xx/HARDWARE_STATUS.md): firmware drives the same registers with the same vendor library. Channels 16-31 repeat them at `0x7BA0`, `0x7D00` and `0x7F00`, as firmware's driver addresses them; volume, beat, control and compressor are shared. DAC FIFOs from the GPL16238B datasheet and vendor bit names, clocked by every second overflow of timer E, the rate at which firmware's stream settings give 8-32 kHz. A change of clock starts its period again, which is assumed | Stream, FIFO, format, upper-channel and interrupt tests; firmware's music, on one board mostly on channels 16-31 | Envelope interrupts (0x7B95, 0x7B97) and DAC gain. Whether the compressor's threshold counts 16 or 32 channels is unknown; it counts 16. No firmware speech has been heard yet, only its DMA sequence in a test |
| Serial EEPROM | 24C04 and 24C08 protocol; wired to two pins of any port | Firmware reads; protocol tests | Writes take effect at once, without the write-cycle delay |
| Controls | Firmware: directions A8-A11, buttons A12-A15, active low | Firmware's key test and menus | - |
| Barcode reader | Firmware: output IOB8, enable IOB7 | Firmware's barcode test and equipment page; waveform and interrupt tests | The speed of a real swipe, and edges while the interrupt is disabled. The enable pin does not blank the emulated reader |
| Infrared link | - | - | Not modelled: battles between two consoles are unavailable |

The model lists the hardware firmware switches on that it lacks (`Gpl162xx.UnmodelledFeatures`), which the debugger's `peripherals` command prints; it covers timers and power-down, not every register above.

## Running a device

Desktop, browser and Android open the raw 66 MiB NAND dump with its spare bytes, or the ROM image. A ROM has no boot header: a dump whose SHA-1 no profile lists opens on the first ROM board if its reset and interrupt vectors are valid, and the right profile can then be selected. Unrelated data can pass that test by chance; it then shows no picture. On the NAND board, without a save the EEPROM starts erased, and the display can stay dark for a while as firmware initializes erased storage. [Saves](../SAVE_FORMAT.md#gpl162xx-saves) hold the EEPROM, if the board has one, and the running machine, so reopening one continues the game. The [migration tool](../../tool/GeneralPlus.SaveMigration/README.md#eeprom-dumps) turns a raw EEPROM dump into one.

## Speed

NAND firmware runs from writable external memory, where the CPU executes [decoded blocks](../CPU.md) and discards them when their code is overwritten; ROM firmware uses the same blocks, except in the bank window, which it interprets. Compiled code does not apply yet. [Loop fast-forward](../ARCHITECTURE.md#the-machine) skips loops that wait in RAM for an interrupt handler, and delay loops that count in memory up to a limit, which firmware runs for most of its startup. It executes loops that access a register, write among their own code or read through the window while another bank is selected.

On a desktop PC, the last six emulated seconds of the [benchmark scenario](../../scenarios/benchmarks/behero.json) take 0.36 s under Native AOT and 0.50 s under WebAssembly AOT. Eight seconds of fighting on the [ROM device](../../scenarios/benchmarks/gormiti-game-arena.json) take 0.8 s and 1.2 s; it has not been measured on a phone.

In Chrome on a Kirin 710F phone, the NAND device's scenario runs at 96–105% speed after the first second, apart from one second at 82%, with little time to spare. Automatic saves, every 30 emulated seconds, are spread over several seconds: the average speed stays about the same, but one frame can pause for about 0.1 s. Busier scenes fall short of full speed there: a village with several characters and fires runs at 85–102% while walking and at 79–90% during its dialogs.

## Inspecting firmware

The [debugger](../../tool/GeneralPlus.Debug/README.md) and [Replay](../../tool/GeneralPlus.Replay/README.md) take the NAND dump or ROM image as `--rom`. For example, to run the startup, see which missing hardware it used and capture the screen:

```text
frames 600
peripherals
capture D:\Debug\screen.png
```
