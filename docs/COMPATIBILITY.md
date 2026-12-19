# Game compatibility and controls

These games have built-in profiles. On desktop, select your game in **Controls** if it is not detected automatically. The browser and Android apps select profiles automatically. Check the notes below for controls and startup help.

See the [verification backlog](PROFILE_BACKLOG.md) for missing games and unverified drafts.

## Available games and profiles

**✅ Supported:** required controls are available. **⚠️ Partial:** a feature is missing or still experimental. **❌ Unavailable:** essential accessory controls are missing, even if the game starts. These labels do not promise every minigame works.

| Game | Profile | Desktop | WASM (browser) | Android |
| --- | --- | --- | --- | --- |
| Chiikawa to Issho | `chiikawa` | ✅ | ✅ | ✅ |
| Pixel Stars Dreamhouse | `pixel-stars-dreamhouse` | ✅ | ✅ | ✅ |
| Kiratto Pri☆Chan Design Palette | `design-palette` | ✅ | ✅ | ✅ |
| Punirunes | `punirunes` | ✅: finger pad | ✅: Touch + directions¹ | ✅: Touch + directions¹ |
| Pokémon to Issho! Monster Ball | `monster-ball` | ✅ | ✅ | ✅ |
| Gachitto Get da ze! Monster Ball / Monster Ball Go! | `monster-ball-gachitto` | ✅ | ✅ | ✅ |
| Kenshi no Michi | `kenshi-no-michi` | ✅ | ❌ no sword controls | ❌ no sword controls |
| Dig Dug (Basic Fun mini arcade) | `arcade-dig-dug` | ✅ | ✅ | ✅ |
| Galaga (Basic Fun mini arcade) | `arcade-galaga` | ✅ | ✅ | ✅ |
| Pac-Man (Basic Fun mini arcade) | `arcade-pac-man` | ✅ | ✅ | ✅ |
| Ms. Pac-Man (Basic Fun mini arcade) | `arcade-ms-pac-man` | ✅ | ✅ | ✅ |
| Spy Hunter (Basic Fun mini arcade) | `arcade-spy-hunter` | ✅ | ✅ | ✅ |
| Tetris (Basic Fun mini arcade) | `arcade-tetris` | ✅ | ✅ | ✅ |
| Fix-It Felix Jr. (Basic Fun mini arcade) | `arcade-fix-it-felix` | ✅ | ✅ | ✅ |
| Where in the World Is Carmen Sandiego? (Basic Fun handheld) | `carmen-sandiego` | ✅ | ✅ | ✅ |
| Sumikko Water DX (`smkguras` / `smkgurasa`) | `sumikko-dx` | ⚠️ buttons only; motion missing | ⚠️ buttons only; motion missing | ⚠️ buttons only; motion missing |
| Sumikko Catch | `sumikko-catch` | ⚠️ sticks experimental | ❌ no stick selection/movement | ❌ no stick selection/movement |
| Sumikko Gacha | `sumikko-gacha` | ✅ | ✅ | ✅ |
| Mecha Nage! Monster Ball | `monster-ball-mecha-nage` | ⚠️ motion/capture experimental | ❌ no tilt, shake or throw input | ❌ no tilt, shake or throw input |
| Mocchifuwa Pet Mocchimaruzu (set 1) | `mocchifuwa-pet` | ⚠️ setup checked; ears missing | ⚠️ setup checked; ears missing | ⚠️ setup checked; ears missing |
| Fuwatcho Uncho (lavender) | `fuwatcho-uncho` | ✅ | ✅ | ✅ |
| 218-in-1 handheld (pink) | `multi-game-218` | ✅ | ✅ | ✅ |
| Tamagotchi Smart (two Japanese dumps; English translation 1.4) | `tamagotchi-smart` | ⚠️ linking missing | ⚠️ linking missing | ✅ |
| SCSA D-Ark ver. Li Jianliang (Terriermon) | `d-ark-terriermon` | ⚠️ card slash missing | ⚠️ card slash missing | ⚠️ card slash missing |

¹ Browser/Android have a **Touch** button and directional controls for Punirunes. Hold Touch while using the direction pad/joystick; with a keyboard, hold **V** and use the arrows. They do not have the desktop's dedicated finger pad.

## Common controls

All keys below are the defaults. You can also click the on-screen buttons. See [input configuration](INPUT_PROFILES.md) to change keyboard bindings.

| Key | Action |
| --- | --- |
| Space | Pause or resume the emulator |
| Ctrl+S | Save (desktop) |
| M | Mute or unmute |
| F5 | Restart the device (cold boot, desktop) |

Sword, stick and motion controls currently require the desktop application. Simulated microphone input, the rotating handle and flush lever are also available in the browser and Android. Finger contact is available there through **Touch + directions**.

## SCSA D-Ark ver. Li Jianliang (Terriermon)

The `spi_terriermon.bin` dump is the SCSA D-Ark character device. Its home screen, music player, voice function and menus match [Bandai's manual](https://toy.bandai.co.jp/manuals/files/2598151.pdf?ver=sf7ihx), pages 11–18.

Wait at least one emulated second after a fresh cold boot, then hold **Z for one second** to power on. The first initialization writes a battery-backed startup marker and sleeps; pressing Home after that sleep restarts it with the marker intact. Allow the egg/hatching introduction to finish.

The manual's diagrams (pages 2–3) show the layout: A is the small button on the left of the screen ring; below the screen, B (left) and C (right) flank a rocker whose upper end is D and lower end E. Menus mark the rocker with ^ and v, E stepping forward. The profile keeps that shape: three face buttons and an up/down rocker.

| Manual name | Control | Default key | Action | Active-low GPIO |
| --- | --- | --- | --- | --- |
| A | Home | Z | Power / Home; hold to turn off | C4 plus dedicated power input |
| B | Back | X | Music / Back | C8 |
| C | Confirm | C | Character voice / Confirm | C7 |
| D | Rocker up: Previous | ↑ | Menu / Previous | C6 |
| E | Rocker down: Next | ↓ | Menu / Next | C5 |

The firmware sampler at `0x02ec4e` reads C4–C8 into bits 0–4 of RAM `0x147b`; B2 supplies a separate sixth input and is not a face button. Replays confirm both selection directions, music, voice, confirm, back and Home. `scenarios/d-ark-terriermon-controls.json` reproduces startup and checks each button's sampled mask. Card slashing remains unsupported; some graphics have visible rendering artifacts. Android shares the controls but has not been tested on a device with this ROM.

## Pixel Stars Dreamhouse

| Control | Action |
| --- | --- |
| Z / X | ◀ Left / ▶ Right |
| C / V | ✕ Back / ○ Action |
| Cover toggle | Open / Closed; closing starts the window animation, then sleep |

[Original Skyrocket manual, archived on MobyGames](https://www.mobygames.com/game/150121/pixel-stars-digital-dreamhouse/cover/group-270882/cover-685396/). The profile uses the full 240×240 screen. The rooms are drawn with zoomed sprites, whose encoding is provisional (see the hardware status).

## Chiikawa to Issho

- **Z:** Select. **X:** OK. **C:** Back.
- **Hold OK (X) for 2–3 seconds to wake a black screen after standby.** The game sleeps when left idle.

## Punirunes

- **Z:** Next. **X:** OK. **C:** Back. Hold **X** to wake it.
- Use the **finger pad with the mouse**, or hold **V** for finger contact and use the **arrow keys** to move it.
- In the **browser or Android app**, hold **Touch** and use the on-screen directions. A phone can hold Touch with one finger while moving the joystick with another.

## Pokémon Monster Ball / Gachitto Get Monster Ball

- **Z / X / C:** Left / OK / Right.
- Hold **V** to close the lid; release it to open the lid.
- Tap the **B key** or the on-screen **Mic** button for a microphone tap gesture, or hold it for sustained sound.
- For **Pokémon to Issho!**, hold **OK (X) for about six seconds** on a cold start. Keep holding through initialization.
- For **Gachitto / Monster Ball Go!**, hold **OK (X)** to wake it. If the game asks you to open the lid, release **V**.

## Kenshi no Michi

- **Z / X / C:** Left / OK-Power / Right. Hold **X** to power on.
- With the sword withdrawn, choose **1: Tanjiro**, **2: Zenitsu**, or **3: Inosuke**.
- Hold **V** to insert the sword; release it to withdraw.
- Use **Up / Down** or the slider for partial insertion. You can also use the on-screen **Insert / Withdraw** buttons.

## Basic Fun arcade games and Carmen Sandiego

Use the **arrow keys** or drag the **on-screen joystick** to move. Press **X** after the opening logo to start or continue. Space pauses the emulator; X is the game's own Start/Pause button where supported.

| Game | Z | X | C |
| --- | --- | --- | --- |
| Dig Dug | Pump | Start/Pause | — |
| Galaga | Fire | Start/Pause | — |
| Pac-Man / Ms. Pac-Man | — | Start/Pause | — |
| Spy Hunter | — | Start | Fire |
| Tetris | Rotate counterclockwise | Start/Pause | Rotate clockwise |
| Fix-It Felix Jr. | Fix | Start | — |
| Carmen Sandiego | Back | Select | Menu |

- **Dig Dug:** turns happen at grid intersections. If a turn is pressed just after one, Dig Dug continues to the next intersection before turning.
- **Spy Hunter:** tap **Up twice quickly** for high gear; press **Down** for low gear.
- **Tetris:** choose **New Game** and confirm with **X**. Left/Right moves the piece, Down soft drops and Up hard drops.
- **Fix-It Felix Jr.:** **Up** jumps to the next floor. **Z** repairs the window in front of Felix.
- **Carmen Sandiego:** press a button to skip the typing intro. Use the arrows and **X** to enter your name and select choices; **Z** goes back and **C** opens the menu.

## Kiratto Pri☆Chan Design Palette

| Control | Action |
| --- | --- |
| Z / X | ○ OK / ✕ Back |
| C / V | ◀ Left / ▶ Right |
| Kiratto Jewel | Set or remove a jewel |

The portrait screen is shown upright (the panel is mounted on its side). Set a **Kiratto Jewel**, then choose **Jewel Get** (ジュエルでゲット) from the menu; the character on the jewel hands over its design parts. All 15 jewels the firmware knows are offered, named by their character and, where the game shows it, the part they unlock. Suzu, Rinka, Maria and Emo show no part on the checked dump because its save had already collected them. The firmware's key scan reads B1-B4 as the four buttons and B5-B7 with F8 as the jewel contacts; B0 is an output, so the six B0-B5 buttons MAME lists are four buttons and a jewel contact. MAME's ADC5 is the battery monitor, which the emulator reads as fresh batteries.

## Sumikko Water DX

- **Z / X / C / V:** Left / OK-Power / Right / Cancel. Hold **X** to turn off.
- Use **Z / C** to change setup values, then **X** to advance.
- At the final confirmation, select **Yes** before confirming. Choosing **No** returns to editing.
- **Partial support:** tilt, shake and upside-down controls are missing, including switching between land and water modes. See the [original instructions](https://www.takaratomy.co.jp/products/sumikko/goods/pdf/sumikkowaterdx_manual.pdf).

## Sumikko Catch

- **Z / X / C:** Select / OK-Power / Cancel. Hold **X** to start.
- Choose **1: Arm**, **2: Food**, or **3: Hand**. **0** removes the stick.
- **Down** pushes the selected stick in; **Up** pulls it out. Select a stick before trying to move it.
- Stick interaction is experimental and has been checked further in **Independent** BIOS mode.

## Sumikko Gacha

- **Z / X / C:** Select / Confirm-Power / Cancel. Hold **X** to start.
- Drag around the **rotating handle** with a mouse or finger. Turn faster or slower to control its speed. **Left / Right** provide slow keyboard turning.
- At the end of setup, select **Yes** before confirming; **No** returns to editing.

## Mecha Nage! Monster Ball

- **Z / X / C:** Left / OK-Power / Right.
- Cold startup is slow. **Keep OK (X) held until the strap prompt appears.**
- Use the **arrow keys / direction pad** to tilt, **B** to shake and **N** to throw.
- **Early support:** startup and early interaction work, but motion calibration and full capture gameplay are not yet confirmed. Motion gestures are approximate.

## Mocchifuwa Pet Mocchimaruzu

- **Z / X / C:** Left cheek / Nose-OK / Right cheek-Next.
- During setup, use **C** to change values and **X** to advance.
- **Partial support:** ear controls are missing; gameplay is unverified.

## 218-in-1 handheld (pink)

- **Arrow keys / pad:** Choose the language and a game.
- **C (Start):** Confirm, start the selected game, pause and resume.
- **Z (A) / X (B):** Game actions; **A** also confirms in menus.
- **Leaving a game:** **C (Start)** to pause, **X (B)** to the game's title screen, then **X (B)** again to the game menu. **B** during play is a game action, not an exit.
- **V (Power):** Turns the handheld off and on.
- About ten of the games were played without problems; they share one design, so the rest are expected to work too. Please report any game that does not.

## Fuwatcho Uncho

- **Z / X:** Cancel / Confirm.
- Drag the **flush lever** left or right and hold, or hold **Left / Right**. Release to return to neutral.
- Tap or hold the **B key** or the on-screen **Mic** button to simulate your voice; the **Confirm** button is on **X**. See the [official manual](https://www.happinettoys.com/wp/wp-content/uploads/2024/03/manual_fuwacchouncho.jpg).

## Tamagotchi Smart

| Control | Action |
| --- | --- |
| Mouse / finger on the display | Hold a region to select; drag to slide in any direction |
| X / Home button | Home / Back; hold to wake |
| B key / Mic button | Hold to simulate your voice |
| R / Shake button | Hold to move continuously; release to stop |
| Device motion (browser/Android) | Uses gyroscope/accelerometer readings when available; browsers need HTTPS or localhost and may request permission |
| Smartcard icon (top right) | Open card controls to insert, replace or select a saved `.bin`; download through Connect → TamaSma Card in the game |
| Eject card | Remove the card; downloaded content stays installed |
| Link icon (Android) | Host on one phone and Join on the other over Bluetooth, then start the game's link (Connect → Tamagotchi Smart) on both |

The screen has four touch regions: upper left, upper right, lower left and lower right. Only the center physical button works. Device linking works between two emulated devices (verified on one machine); the Android app links two phones over Bluetooth LE; the browser and desktop hosts cannot link. See [Bandai's manual](https://toy.bandai.co.jp/manuals/files/2567016.pdf?ver=tcfy06) and the [translated guide](https://gotchi-garden.blogspot.com/p/tamagotchi-smart-guide.html).

<details>
<summary>Developer notes and references</summary>

Support can vary by ROM revision; the profile list is not a complete-game certification. See [hardware model status](HARDWARE_STATUS.md) for implementation limits, [input configuration](INPUT_PROFILES.md) for wiring and [development tools](DEVELOPMENT_TOOLS.md) for reproducing scenarios. Basic Fun and additional handheld ROM fingerprints come from [MAME's GPL951xx driver](https://github.com/mamedev/mame/blob/master/src/mame/handheld/generalplus_gpl951xx.cpp).

Frontend columns describe the current input implementations, not completed playthroughs on every platform. Browser and Android use the shared touch interface and `DeviceInputs`: primary buttons, finger contact, direct GPIO directions, simulated microphone input, the rotating handle and flush lever reach the machine. Sword, selector and motion gesture controls remain available through the desktop frontend only.

Device names identify compatibility only. This independent project is not affiliated with their manufacturers or rights holders and does not distribute commercial ROMs, proprietary BIOS/firmware or game assets.

</details>
