# Device compatibility and controls

The emulator has been exercised with the devices below. Support remains experimental and varies by ROM revision. Some peripherals and audio decoding remain incomplete or approximate; startup and working controls do not guarantee that every minigame or the complete game lifecycle works correctly.

Names identify devices and software for compatibility purposes. This project is independent and is not affiliated with or endorsed by their manufacturers or rights holders. It does not include or distribute commercial ROMs, proprietary BIOS/firmware, or game assets.

## Device profiles

| Device/software | Profile ID |
| --- | --- |
| Chiikawa to Issho | `chiikawa` |
| Punirunes | `punirunes` |
| Pokémon to Issho! Monster Ball | `monster-ball` |
| Kenshi no Michi | `kenshi-no-michi` |
| Dig Dug (Basic Fun mini arcade) | `arcade-dig-dug` |
| Galaga (Basic Fun mini arcade) | `arcade-galaga` |
| Pac-Man (Basic Fun mini arcade) | `arcade-pac-man` |
| Ms. Pac-Man (Basic Fun mini arcade) | `arcade-ms-pac-man` |
| Spy Hunter (Basic Fun mini arcade) | `arcade-spy-hunter` |
| Tetris (Basic Fun mini arcade) | `arcade-tetris` |
| Fix-It Felix Jr. (Basic Fun mini arcade) | `arcade-fix-it-felix` |
| Where in the World Is Carmen Sandiego? (Basic Fun handheld) | `carmen-sandiego` |
| Gachitto Get da ze! Monster Ball / Monster Ball Go! | `monster-ball-gachitto` |
| Sumikko Gurashi DX (both listed revisions) | `sumikko-dx` |
| Sumikko Catch | `sumikko-catch` |
| Sumikko Gacha | `sumikko-gacha` |
| Mecha Nage! Monster Ball | `monster-ball-mecha-nage` |

Select a profile from the **Controls** menu if automatic selection does not match your image. The following instructions use the default keyboard bindings. See [input configuration](INPUT_PROFILES.md) to remap them.

## Additional controls

### Punirunes

Use the finger pad with the mouse, or hold V and use the arrow keys.

### Pokémon to Issho! Monster Ball

V closes the lid; B simulates microphone sound. Tap B briefly for a tap gesture, or hold it for sustained sound.

### Kenshi no Michi

Select Tanjiro, Zenitsu or Inosuke with 1/2/3 while the sword is withdrawn. Hold V to insert and release to withdraw. The slider or Up/Down controls partial insertion; Insert/Withdraw buttons are also available.

### Basic Fun

Use the arrow keys or drag the on-screen joystick for directions. X is Start/Pause; press it after the opening logo. Space pauses the emulator itself. With the default key bindings:

| Device | Z | X | C |
| --- | --- | --- | --- |
| Dig Dug | Pump | Start/Pause | Unbound |
| Galaga | Fire | Start/Pause | Unbound |
| Pac-Man / Ms. Pac-Man | Unbound | Start/Pause | Unbound |
| Spy Hunter | Action (C13) | Start | Action 2 (C14) |
| Tetris | Rotate counterclockwise | Start/Pause | Rotate clockwise |
| Fix-It Felix Jr. | Fix | Start | Unbound |
| Carmen Sandiego | Back | Select | Menu |

Every title needs its normal title and start sequence: an opening logo or instruction screen is not yet gameplay.

Tetris uses a menu: select New Game and confirm with Start. Left/right move the piece, Down soft drops and Up hard drops. Its two rotation buttons, documented in the [Basic Fun instructions](https://www.basicfun.com/wp-content/uploads/2025/06/09686_1L_IM.pdf), are wired to C13/C14, as firmware input tracing shows; C3 is an output. Spy Hunter also reads C13/C14; its action labels stay generic until a manual for that revision is verified.

Fix-It Felix Jr. uses Dig Dug's wiring: the joystick moves Felix and Up jumps to the next floor, and its one action button, Fix (C3), repairs the window in front of him, as its instruction screen shows. Carmen Sandiego reads Start's C1 as Select and C13/C14 as Back and Menu, as input tracing and play show; it ignores C3, so MAME's Pac-Man input set does not apply. Its typing intro skips on any key; the name keyboard then takes the joystick and Select.

Dig Dug turns only on its 16-pixel grid. A turn pressed just after a grid point first continues to the next one, about a third of a second later. That is the game's own movement, not input lag.

The eight profile hashes match MAME's [GPL951xx driver](https://github.com/mamedev/mame/blob/master/src/mame/handheld/generalplus_gpl951xx.cpp). Their SPI images use word scrambling, decoded automatically without modifying the source file. The boards have 320×240 displays, active-high port C controls and GigaDevice flash identification. Tetris drives an external I80 LCD controller through CPU register writes instead of the usual tile/sprite output.

Startup, audio output and exact save/resume have been exercised in both BIOS modes on the listed revisions. Gameplay checks compare Dig Dug movement and digging and both Tetris rotations against no-input playback from the same checkpoint. Fix-It Felix Jr. was played through fixing a window and jumping a floor, and Carmen Sandiego through name entry, case briefing and its first city. These are bounded checks, not complete-game walkthroughs. Instruction cache and SPI latency and exact panel timing are not modelled; see [hardware model status](HARDWARE_STATUS.md).

### Additional handhelds

The additional handheld fingerprints also match the GPL951xx MAME driver. They have separate board profiles; sharing the default profile gives incorrect input levels or missing controls.

| Software | Bounded checks in both BIOS modes |
| --- | --- |
| Gachitto Get Monster Ball / Go | Startup and open-lid prompt |
| Pokémon to Issho! Monster Ball | Startup and room screen |
| Sumikko Gurashi DX, both revisions | Date/time setup and running hide-and-seek minigame |
| Sumikko Gacha | Date/time/birthday setup, crank operation and a character reward |
| Sumikko Catch | Startup and date entry; progression beyond setup remains unresolved |
| Mecha Nage | SH3001 initialization, strap/title screens and early interaction; full motion calibration and capture gameplay remain unverified |

Disk save/resume restored exact checkpoint bytes for all eight images in both BIOS modes. These results do not establish complete handheld playability. Catch tool interaction, camera features, sensor timing and Mecha Nage's slow cold startup remain experimental.

Monster Ball's cold initialization can take several seconds: keep OK held through it. Catch combines power and OK on X, while Gacha exposes Power separately on V. DX exposes all four GPIO buttons on Z/X/C/V. On a setup confirmation screen, select Yes before confirming; confirming the default No returns to editing. Gacha supplies the display synchronization input its firmware waits on, and the internal battery ADC reports an emulated supply instead of zero volts.

For Gacha, hold Left or drag the pad left to turn its handle. Mecha Nage exposes tilt on the direction pad, Shake on B and Throw on N; gestures are approximate sensor inputs. Catch exposes three provisional tool identities through the dropdown or 1/2/3, with 0 for no tool and V for tool touch. These accessory controls are implemented independently of the game firmware and still require broader gameplay validation.
