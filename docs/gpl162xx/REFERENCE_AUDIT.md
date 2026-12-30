# GPL162xx implementation provenance

Evidence for behaviour that the references do not settle, or settle differently. The sources and what each subsystem rests on are in [hardware model status](HARDWARE_STATUS.md). "Firmware" is the NAND device's unless the ROM device is named; nothing here has been measured on hardware.

**Which chip.** The NAND device's main chip has not been identified: no marking or die has been read. The model is named after the family and has 28K words of internal RAM.

- Against the GPL16238B: its datasheet gives 12K words of RAM, up to 0x2FFF, but the main program sets its stack to 0x6FDF. That rules it out as documented. Firmware also drives 32 sound channels, where the datasheet has 16, and one ROM board plays most of its music on the upper 16.
- For it: firmware's build paths name a `GPL16238B` directory, which could come from an earlier project, and the datasheet's text layers reach 4096 × 4096, the largest size firmware's table lists.
- MAME [moved the device](https://github.com/mamedev/mame/pull/16696) to its GPL16250VA machine for the RAM, as "a good bet". Its GPL16230A and GPL16240VA have the same RAM and NAND support, and firmware has not been seen using what sets the three apart: 640 × 480 output and 3D sprites.

**Sound channels 16-31.** MAME's GPL162xx notes place these channels' registers at `0x7BA0`, `0x7D00` and `0x7F00`, but it plays only the first 16. The vendor driver treats both halves alike: it repeats each per-channel control register 0x20 words on and each voice bank 0x100 words on, and hands out notes across both.

**Turned text layers.** MAME has no rotation or zoom of text layers. Vendor driver sources and firmware use it on layers 3 and 4, and layer 3's cosine and sine are in the second bank of `0x7100`, selected by `0x707E`.

**Text page sizes.** MAME reads two size bits. Firmware's layer setup writes a third, bit 0 of `0x70B0`-`0x70B3`, and its size table lists eight pages from 512 × 256 to 4096 × 4096; for the upper four it counts tile sizes from 32 pixels. Without the bit, rooms were drawn with large black areas.

**Sprite positions.** MAME wraps sprites at 512 pixels in both directions. The SPG290 programming guide gives ten-bit positions, and firmware writes ten bits. With the wrap at 512, parts of a large tree standing left of the screen came back at its right edge, another tree appeared over a palm, and in a second game a message that had scrolled out on the left came in again on the right. The model wraps at 1024 on both chip families.

**Stopping a voice.** Clearing a sound channel's enable bit sets its stop flag. The vendor driver disables a channel, waits until it reads as idle, and then enables all channels again. Without the flag the stopped voice restarts at once. A GPL951xx device with the same driver hummed in its menus for this reason; its game sounds are unchanged.

**End of a one-shot sample.** A 16-bit PCM sample that ends sets its channel's stop flag, as 8-bit and ADPCM samples do. MAME omits it for 16-bit samples. The ROM device's sound driver leaves its channels enabled and starts the next note only by clearing that flag, so without it every channel plays once and the game falls silent after its title jingle. The rule is in the sound engine shared with the GPL951xx, whose tested games are unchanged.

**Bank switch.** The window at 0x200000 shows physical word (address - 0x200000) + bank × 0x200000, with the bank in the low six bits of `0x7810`. The ROM device's far-read routine divides a physical segment that way, selects the bank, reads through segment 0x20 and up, and restores the old bank. The register must read 1 after reset, so that the window continues the memory in front of it: code there works before firmware first writes the register, and the NAND device never does.

**Address lines on port D.** Three handhelds with 32 MiB ROMs place a game at the start of external memory by taking address lines over as GPIO pins. MAME names `0x7841` `Addr_Ctrl` without modelling it, and for these boards adds the port's top six bits to every address. In firmware's use, bits 3-8 choose for each of D10-D15 whether it carries A18-A23 or the pin's level, so a game keeps the lines within its own size. Some lines are left as inputs with the buffer bit set and the attribute bit clear; games were found at the right place only when that reads as high, a pull-up. Another board's bank pins, which are ordinary GPIO pins, must read low in the same state: its firmware sets it while running from part 0. The GPL162002A guide describes the same pull for every port, so something on that other board probably holds its pins low. The model applies the pull to the shared lines only.

**Code after the ROM moved.** On leaving a game, one handheld's firmware writes `0x7841` from the ROM it is about to move and jumps to the list a few words later. In eleven of its games that code is in ROM, and in two of them the jump lies in the next line of eight words. Read from the new place, those words are not code, and execution stops on an invalid opcode. `0x7819`, MAME's `Cache_Ctrl`, reads as switched on at that point. The model therefore keeps two lines for the CPU's fetches; the line size and the reading ahead are the least that explains all eleven, not a documented layout.

**RAM next to a ROM.** A motion game with an 8 MiB ROM copies its program to the chip select after the ROM's and runs it there through the bank window. It keeps its two frame buffers at the end of the same 8 MiB. MAME lists the game as not working.

**Waiting in a pause menu.** Firmware waits for `0x7038` to reach zero and then leave it before polling buttons again. [MAME](https://github.com/mamedev/mame/blob/master/src/devices/machine/generalplus_gpl162xx_soc.cpp) names this the current line. We count the same 262 lines as the horizontal stop and put zero at the first visible line.

**Startup seed in direct mode.** A driving game reads the line at `0x24A71A` and adds eleven times its value to the random seed at `0x0E2E`. The counter reads 212 there, changing the starting seed from 69 to 2401. The recorded race then shows a different loading tip. Audio and persistent storage match throughout the 2,900 frames. The exact line on the original device is unknown.

**DAC refill.** An audio handler checks interrupt source `0x10`, fills the DAC FIFO and returns without writing its control register. Leaving the interrupt asserted starves the main program.

**Moving the ROM boundary.** Firmware sets `0x7820` to `0x3F0F`, copies its program to word `0x420000`, writes `0x000F` and jumps to `0x300E0`. The [MAME board driver](https://github.com/mamedev/mame/blob/master/src/mame/tvgames/generalplus_gpl16250.cpp) counts 64K-word pages in the high byte plus one. RAM follows those pages. We assume a full ROM window until configured, including a zero register at reset.

**Bitmap zoom and colour.** The same firmware puts the centre in both pairs of layer 3 coordinates. It writes cosine and sine of `0x400` and zero for the menu, then `0x249` and zero to enlarge the playfield. The tile layer's fixed-point steps give a centred picture in both. The [video device](https://github.com/mamedev/mame/blob/master/src/devices/machine/generalplus_gpl162xx_soc_video.cpp) identifies bit 1 of `0x703A` as 25-bit palette mode. Firmware writes green and blue in bank 0 and red in bank 2, inferred from the colours on screen. Bit 24 as transparency and pairing banks 1 and 3 the same way are assumptions.

**Fields of a 640 × 480 picture.** With frame buffers, each write to `0x707C` draws one field, every second line. Bit 14 of the register says which one is next and changes when a field that was started ends. The same firmware enables the interrupts of bit 0 and bit 11 and expects them apart: the first at the blank, the second at its end.

**Line tables at 640 × 480.** The tables at `0x7100` and `0x7200` keep 240 entries, one for two lines. Firmware bends its road with them. The line's movement is added before the line is scaled about its middle; the other order tears the road's edges. It counts twice as much as at 320 × 240: only then do the fences keep their distance from the road in curves, within 3 pixels on average over 400 frames of a race against 18, and the curves look as in videos of the toy.

**Blank interrupt with frame buffers.** A sword game draws each picture over two blanks: it starts the drawing at one and swaps its buffers in the handler of bit 0. Raised at every blank, the interrupt swaps them twice and shows a buffer that is still to be drawn. It must come once for each write to `0x707C`. A second game agrees: its handler counts drawings at bit 0 and frames of the TV at bit 11, and lets bit 0 count for both only while `0x707F` bit 7 is clear. How long the hardware draws is not known; the model finishes at the next blank.

**Bitmap layers.** The same game puts its menus and backgrounds on bitmap text pages. With both horizontal size bits set and the attributes taken from the registers (control bit 1), it gives no line table, and the PPU works out where each line is, as the vendor's GPL951xx driver describes; other firmware sets the size bits with control bit 1 clear and does write a table. Vertical compression applies to these layers as it does to tiles.

**Line widths have one bank.** `0x707E` selects a second bank for sprite memory and for `0x7100`-`0x71FF`. The game writes the widths at `0x7200` while the register is still at 1 for its sprites, and expects the PPU to use them.

**A sword's movements.** The game adds up what its sensor measures, letting the sum fade by a tenth at each reading. A swing counts when the sum passes a limit and falls again; a change of direction before that ends it. A spin is found among the last 60 readings, and counts at three to four turns a second.

**Middle of the picture at 640 × 480.** Centred sprites are placed around line 256, as they are around line 128 at 320 × 240, not around the middle of the visible lines. In a video of the toy at the start of a race, the sprites, the sky and the road then all lie within 3 pixels of the emulated picture; around line 240 the scenery floats 16 pixels above the ground. The vendor's [driver for the later GPL32900](https://github.com/CE1CECL/linux-vtechkids/blob/826b4def7a7cb7af986e53ff23d3b6620bb74ab1/arch/arm/mach-gpl32900/ppu.org/gp_ppu_sprite.c) converts with a middle of 247 at this size. Here that would leave the fences 10 pixels off the road on average, against 3 around line 256.

**Beside a scaled line.** The road's picture is 1024 pixels wide and fades to one flat green at both edges. Far away it is scaled to a third of the screen, and videos of the toy show plain grass beside it: the pixel at the page's edge continues, where an unscaled page would repeat. The road pictures in the SPG290 programming guide do not repeat either.

**Stretched sprites.** With bit 9 of `0x707F` set, the second bank of sprite memory holds four corners for each sprite, and firmware draws its cars and scenery that way. The vendor's PPU driver for the GPL951xx packs the four corners into the words in the same way, which it calls 2.5D sprites, and takes them clockwise from the top left. No source found describes how the chip fills the shape. A sprite with both flip bits set is an ordinary, unflipped one.

**Motion sensor on SPI.** The game reads a BMA150 through `0x7940`-`0x7945` with IOB3 low, and switches it from 4 g to 8 g. Its wheel reaches full lock at about 64 degrees.

**Its EEPROM.** Firmware clocks a two-wire bus on IOA6 and IOA7 and reads four records from the 512 bytes of a 24C04. Without an answer it still plays, but every save slot stays empty.

**Challenge chip.** The same handhelds question a chip on port A and compare its answers with a table. MAME has no such chip; for two of them it replaces with no-ops the calls firmware makes when the check has failed, noting only that the program otherwise jumps to 0. The two functions were worked out from the questions and the table: XOR with 0x5A, and one step of an 8-bit shift register with inverted feedback. The ROMs run unchanged.

**Panel window.** MAME disables resolution control for these handhelds. Their firmware sets bit 0 of `0x7050` and writes 128 to `0x706D` and 159 to `0x706F`; firmware for 320 × 240 panels writes 240 and 320 there. The model reads them as the row after the last and the last column, limited to the picture. No firmware seen moves the window's start.

**External interrupt.** `0x78A8` enables external interrupt 0 (bit 0) and selects its edge (bit 4, rising when set); its flag is bit 0 of `0x78A0`, cleared by writing 1, and it raises IRQ2. Firmware's barcode code uses it on both edges of IOB8 and times the bars between interrupts. Whether an edge that arrives while the interrupt is disabled is remembered is not known; the model ignores it.

**Barcode cards.** IOB8 is the reader's output and IOB7, driven low, its enable. A card carries six EAN "L" digits after a start guard: a zero, the card number in four digits, and a check digit, the sum of the others modulo 10. Firmware's own barcode test accepts such codes and rejects numbers above 864. The emulated card passes at 1000 modules a second, a speed that firmware reads reliably; real cards are swept by hand.

**Card numbers.** Firmware's card table has 864 records. The number is 1 + 432 × series + 72 × guild + 12 × item + 6 × design + a position from 0 to 5, whose age is (position + item) modulo 6. Items and ages were identified from the pictures and names the game shows; the two series differ slightly in strength. A record holds 15 words: the number, a tier, guild, age, item slot, item type, an unidentified field, the item word and the set of the spoken name, then attack, defence and speed, and the same three for the card's own age. The sums on the equipment page match the table. The six cards with one set value share guild and age.

**Guild names.** The game's text gives each guild a strength: attack for Warriors and Knights, defence for Magicians and Alchemists, speed for Adventurers and Ninjas. The cards' stats divide the same way, in the order Warrior, Knight, Magician, Alchemist, Adventurer, Ninja; a Warrior's full set of the first guild has its power unlocked. Within the other pairs the order follows from the item names, such as staff and wand against detonator and amalgam.

**DAC gain register.** `0x78FB` has no handler. Three devices read it while starting; the NAND device waits there for bit 8 to clear, so it reads as ready at once. MAME toggles the bit on each read.
