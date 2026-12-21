# GPL162xx implementation provenance

Evidence for behaviour that the references do not settle, or settle differently. The sources and what each subsystem rests on are in [hardware model status](HARDWARE_STATUS.md). "Firmware" is the one device tested; nothing here has been measured on hardware.

**Text page sizes.** MAME reads two size bits. Firmware's layer setup writes a third, bit 0 of `0x70B0`-`0x70B3`, and its size table lists eight pages from 512 × 256 to 4096 × 4096; for the upper four it counts tile sizes from 32 pixels. Without the bit, rooms were drawn with large black areas.

**Stopping a voice.** Clearing a sound channel's enable bit sets its stop flag. The vendor driver disables a channel, waits until it reads as idle, and then enables all channels again. Without the flag the stopped voice restarts at once. A GPL951xx device with the same driver hummed in its menus for this reason; its game sounds are unchanged.

**External interrupt.** `0x78A8` enables external interrupt 0 (bit 0) and selects its edge (bit 4, rising when set); its flag is bit 0 of `0x78A0`, cleared by writing 1, and it raises IRQ2. Firmware's barcode code uses it on both edges of IOB8 and times the bars between interrupts. Whether an edge that arrives while the interrupt is disabled is remembered is not known; the model ignores it.

**Barcode cards.** IOB8 is the reader's output and IOB7, driven low, its enable. A card carries six EAN "L" digits after a start guard: a zero, the card number in four digits, and a check digit, the sum of the others modulo 10. Firmware's own barcode test accepts such codes and rejects numbers above 864. The emulated card passes at 1000 modules a second, a speed that firmware reads reliably; real cards are swept by hand.

**Card numbers.** Firmware's card table has 864 records. The number is 1 + 432 × series + 72 × guild + 12 × item + 6 × design + a position from 0 to 5, whose age is (position + item) modulo 6. Items and ages were identified from the pictures and names the game shows; the two series differ slightly in strength. The guild order is unproven, so profiles number the guilds.
