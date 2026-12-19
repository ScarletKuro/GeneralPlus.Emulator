# Hardware model status

What each part of the GPL951xx model rests on, how it is checked, and what is not yet established. No part of the model has been measured against physical hardware; "verified" below means checked against the stated reference, not against silicon. Provenance and licensing details are in [the reference audit](REFERENCE_AUDIT.md).

Sources, in the order this project trusts them: the GPL95101UA datasheet and `GPL951_Body.h`, the unSP Programmer's Guide, observed firmware behaviour (what every tested game writes and expects), and MAME's GPL951xx and SPG2xx drivers. MAME is a reference implementation, not a specification; several of its values (a 48 MHz clock, a zero PLL reset value) were guesses that firmware contradicts.

## Status by subsystem

| Subsystem | Basis | Checked by | Not established |
|---|---|---|---|
| CPU instruction semantics | MAME u'nSP core, ported and extended | Synthetic unit tests; block, compiled and single-step differential tests; whole-ROM traces | Deliberate differences from the C++ reference: stores to `[imm6]` and extended stores to `[BP+imm6]` do not perform the reference's unused operand read (which could trigger read side effects in I/O); arithmetic shift right keeps 16-bit results where the reference stores a sign-extended 32-bit value; a few `ed`/`ef` forms differ only in that representation; RETI after a FIQ, DIVQ and MULS us are corrected (see the reference audit) |
| Instruction timing | unSP Programmer's Guide 6.1, 6.3 and Appendix D | Synthetic cycle tests per form and dependency rule | Appendix D gives RETF/RETI 2 cycles (nested RETI 3); the guide's main tables give 6/7. Appendix D is used throughout |
| Clocks | Datasheet 5.3 (8 MHz oscillator, 96 MHz PLL, 32768 Hz, divider to 1/128) and `GPL951_Body.h` | Most firmware selects `PLL_Sel` 24 and the fast PLL: 96 MHz, one of the three system clock options the datasheet lists; Pixel Stars Dreamhouse runs the PLL at 48 MHz | `PLL_Sel` × 4 MHz is inferred from the datasheet's 4 MHz PLL steps, not read from a register table. Reset value assumed 24. PLL lock time and oscillator start-up are not modelled |
| Instruction fetch and I-cache | Datasheet: 8 KB I-cache in front of XIP SPI flash; `P_Cache_Ctrl` (0x7819) | Every probed game (Chiikawa, Punirune, Mecha Nage! Monster Ball, Arcade Classics Tetris, Sumikko Gurashi DX) writes `0x000D`: cache on, 4 KB setting, no burst | Fetches are modelled as cache hits; line size, replacement and miss penalty are undocumented. See [instruction cache bounds](#instruction-cache-bounds). `P_Cache_HitRate` (0x781A) returns its stored word; no tested game reads it |
| Interrupts | `GPL951_Body.h`, MAME | Synthetic tests; whole-ROM traces; firmware FIQ handlers | Entry costs 4 cycles (nested IRQ 5) from the timing model; not measured. P_INT_Priority1-3 route timers, DAC FIFOs, the microphone FIFO, external interrupts and touch to the FIQ; other FIQ sources (UART, SPI, USB, DMA, RTC, keys) are not modelled |
| Timers and timebases | `GPL951_Body.h`, MAME | Batched versus per-instruction tests; whole-ROM traces | Timer sources follow the selected system clock; source 0 (SYSCLK/2 in the header) counts SYSCLK itself for Timer F, measured from firmware; timers on the 32768, 8192 and 4096 Hz crystal sources count that clock's shared edges, so equal timers overflow together whenever they were enabled; crystal timebases follow elapsed time |
| Event scheduling and loop fast-forward | Exact by construction: peripheral state changes only at edges and register writes | Batched versus stepped execution tests; bit-identical whole-ROM traces | None known: these are not approximations of the hardware |
| Block execution | Exact by construction: pre-decoded runs of read-only code with timing resolved at decode; a block leaves at bus accesses, taken jumps, unpredicted returns and wherever an event or interrupt could fall | Randomized block versus instruction-by-instruction differential tests; per-opcode access tests; bit-identical whole-ROM traces | None known: not an approximation of the hardware |
| CPU WAIT, HALT and sleep | `GPL951_Body.h` keys | Firmware power and wake tests | — |
| GPIO data and key latches | Register map, firmware key-release polls | Six-port input/output sampling; restored Smart standby and Home wake | Key-latch reads sample port levels; analog synchronization timing is not calibrated |
| Display timing | Provisional | Firmware runs and polls blanking correctly | 30 Hz frame and a blank over the final 10% of the frame are provisional; TFT pixel-clock and porch registers are not decoded |
| PPU rendering | MAME SPG2xx/GPL951xx renderer | Synthetic video tests; traces hash frames | Sprite zoom (sprite control bit 7, six Y-word bits), about the sprite's centre: codes 32-63 enlarge by 1 + n/4 (the datasheet's 8.75 times maximum is code 63; firmware confirms 0, 36 and 44), codes 1-31 shrink to n/32 (down to the datasheet's 1/32) and code 0 is full size. With rotation off, 64-pixel dimensions scale about a point 5/8 across instead (40 pixels at 2x rather than 32), measured from one game's firmware; other zoom levels are assumed to follow. In the virtual 3D mode zoom applies only to sprites with both flip bits set; sprites whose coordinate words carry zoom or rotation have 10-bit coordinates and wrap at 1024 lines, and a sprite zoomed taller than its coordinate space draws every row that wraps onto a line. Vertical compression maps every screen line, up to the 512 map lines of a double-height page. Blending follows the GPL951xx PPU headers: text control bit 9 blends a page at the 64-level value in bits 10-15 and sprite control bit 2 takes 64-level sprite blend levels from the extended attributes, both otherwise using the 4-level register 0x702a. Sprite mosaic (sprite control bit 5, extended-attribute bits 14-15) is not drawn: four images enable the mode but none sets a level. Sprite rotation (sprite control bit 6, six X-word bits) turns a sprite clockwise by 5.625 degrees a level about its centre, within its own (zoomed) box; corners turned outside the box are not drawn, which is unconfirmed. The internal display takes its size from the TFT controller: lines and columns less one in P_TFT_V_Width and P_TFT_H_Width (0x7051, 0x7055), as the vendor TFT driver programs them, narrowed to the PPU free size (0x70db, 0x70dc) when set; one game scans 129 columns of a 128-pixel picture. Other TFT timing and the visible-window registers (0x706c-0x706f) are not modelled. Not implemented, and used by no game seen: horizontal compression (text control bit 5, table at 0x7200), page 3's offsets (0x7002-0x7003) and cosine/sine table, map pointer high words (0x70b4-0x70b9), the blend colour (0x707d, 0x70d8), the PPU RAM bank (0x707e, set by one game) and the display upscaler (0x7064-0x706a). Line-map (bitmap) pages keep the reference's 256-line wrap and 320-pixel width and ignore horizontal scroll; seven games use them |
| External I80 LCD | MAME `unknown_bftetris_lcdc`; 8-bit bus from firmware pixel loops | Arcade board runs; 8-bit pixel assembly and checkpoint tests | Only window, memory-write, sleep and display on/off commands act; scan direction (`36`) and pixel format (`3a`) are assumed to match the firmware's landscape RGB565 |
| Sound processor | MAME SPG2xx audio | Synthetic sound tests; traces hash audio | Channel status reads idle for enabled channels left unconfigured (software mode, zero phase, zero volume), which cannot play (provisional, from firmware that waits on such channels); ADPCM36 coefficients partly provisional; A1800 decoding not implemented; SPG2xx fields such as pitch bend and envelope IRQs, and the GPL951 attack/release and wave-bank registers, are stored without effect; no available game uses the former, and the latter two are undocumented (see [provenance](REFERENCE_AUDIT.md)) |
| DAC and FIFOs | MAME | Traces hash audio | — |
| RTC | Firmware behaviour, MAME | Persistence, resume and activity tests | — |
| SPI flash and controller | MAME, flash datasheets | Save and persistence tests | SPI clock selection (`P_PLL_Sel` bits 13-9) and exact transfer timing are not modelled |
| Capacitive touch controller | Register names and firmware conversion/IRQ handlers | Four selected channels, latched count, FIFO pop and IRQ; both Smart dumps reach setup | Synthetic counts (100 idle, 110 touched) and divider-based conversion period; analog calibration and exact timing unmeasured |
| External SPI0 | Register map and firmware polling | Removable serial NOR flash, GPIO chip select, eight-byte receive FIFO; Smart card downloads | Transfers complete immediately; transfer timing and SPI interrupts are not modelled |
| ADC | MAME register descriptions, firmware arithmetic | Battery measurement checks | Bounded electrical model at 3 V; no discharge |
| Microphone ADC | `GPL951_Body.h`, firmware | Conversion, FIFO and format tests | Timer F triggers conversions; P_MICADC_Setup bit 12 selects signed or unsigned data. A host signal is sampled at each conversion's time (for device links); gain, AGC and the peak and flag registers are not modelled |
| Timer PWM output | `GPL951_Body.h` (CCP, PWM) | Configuration tests | Timers A-D report their PWM frequency and duty to the host (a board's speaker for links); pins carry no output inside the emulated machine |
| DMA | MAME | Hardware tests | Transfer duration is not modelled (completes at once) |
| Watchdog | — | — | Not modelled; `P_WatchDog_Clear` writes have no effect |

## Instruction cache bounds

How much the unmodelled cache misses could matter was estimated rather than guessed.

The boot code configures the SPI flash controller for execute-in-place as a quad-I/O read. It sets `P_SPIFC_Ctrl1` = `0x0028`: command on one line, address and data on four. `P_SPIFC_PARA` = `0x080F`, or `0x04A0` on the arcade boards, gives 8 or 4 dummy clocks and a mode byte. The boot code then scans the low bits of `P_SPIFC_TIMING` (0x7B49) from `0x0200` to `0x0207` and settles on `0x0207`. That looks like a sampling-delay calibration; the register's bits are undocumented. Refilling an 8-word line therefore takes roughly 50-56 SPI clocks, or about 50-110 CPU cycles depending on the undocumented SPI clock divider.

Flash instruction fetches recorded from real games were replayed through candidate cache layouts: 8 KB and 4 KB; 4-, 8- and 16-word lines; direct-mapped, 2-way and 4-way. Taking 100 CPU cycles per miss:

| Game | Hit rate, worst layout | Time lost, worst layout | Any 2-way layout |
|---|---|---|---|
| Arcade Classics Tetris (gameplay) | 99.935% | about 4% | under 0.01% |
| Chiikawa | 98.6% | about 11% | about 0.1% |
| Punirune | 99.96% | under 0.5% | about 0.2% |
| Mecha Nage! Monster Ball | 99.996% | under 0.1% | under 0.1% |

The model's instruction throughput is therefore at most about 11% higher than hardware's, and only if the cache is direct-mapped. With any set-associative layout the difference is negligible. Flash contention from the PPU, sound processor and DMA, which also read flash, is not included.

## How the model is checked

- **Unit and regression tests** (`tests/`) build synthetic instruction sequences, register patterns and archives in code.
- **Differential tests** run decoded blocks, generated code and loop recording against single stepping, on random programs and on every game (`scripts/check-compiled.ps1` for the WebAssembly and IL backends).
- **Whole-ROM traces** (`tool/GeneralPlus.Replay`, `scripts/trace-roms.ps1`) fingerprint RAM, frames, audio and time once per emulated second. Performance and structural changes must leave every trace identical.

## Adding to this list

A hardware change should name its source. Behaviour taken from firmware observation, inference or a guess should say so here, under "Not established", until it is checked against documentation or hardware.
