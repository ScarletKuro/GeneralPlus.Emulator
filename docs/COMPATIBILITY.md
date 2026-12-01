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

### Basic Fun mini arcades

Use the arrow keys or drag the on-screen joystick for directions. X is Start; press it when the game prompts, after any opening logo. Z is the primary action, and C supplies the second action on boards that have one. X also pauses/resumes games such as Spy Hunter. Space pauses the emulator itself.

Tetris uses a menu: select New Game and confirm with Start. Direction and action inputs then control the falling piece. The other titles also need their normal title/start sequence; an opening logo or instruction screen is not yet active gameplay.

The six profile hashes match MAME's [GPL951xx driver](https://github.com/mamedev/mame/blob/master/src/mame/handheld/generalplus_gpl951xx.cpp). Their SPI images use word scrambling, decoded automatically without modifying the source file. The boards have 320×240 displays, active-high port C controls and GigaDevice flash identification. Tetris drives an external I80 LCD controller through CPU register writes instead of the usual tile/sprite output.

Both independent and reference BIOS modes have been checked through startup, interactive gameplay, audio output and exact save/resume restoration on the listed revisions. These are bounded gameplay checks, not complete-game walkthroughs. Audio accuracy and optional peripherals remain subject to the limitations above.

### Additional handhelds

The additional handheld fingerprints also match the GPL951xx MAME driver. They have separate board profiles; sharing the default profile gives incorrect input levels or missing controls. These checks are separate from the arcade gameplay checks above:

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
