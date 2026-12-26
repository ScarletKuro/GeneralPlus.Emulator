# GPL951xx game compatibility and controls

These games have built-in profiles. They are chosen automatically; if your game is not detected, choose its device by tapping the name under **GeneralPlus**. Check the notes below for controls and startup help.

See the [verification backlog](PROFILE_BACKLOG.md) for missing games and known gaps.

## Available games and profiles

**✅ Supported:** required controls are available. **⚠️ Partial:** a feature is missing or still experimental. **❌ Unavailable:** essential accessory controls are missing, even if the game starts. These labels do not promise every minigame works.

The status holds for the desktop app, the browser and Android alike, except where it says otherwise. Linking, phone motion and similar features depend on the app: see [what each app supports](../APP_FEATURES.md).

| Game | Profile | Status |
| --- | --- | --- |
| [Pixel Stars Dreamhouse](#pixel-stars-dreamhouse) | `pixel-stars-dreamhouse` | ✅ |
| [Chiikawa to Issho](#chiikawa-to-issho) | `chiikawa` | ✅ |
| [Punirunes](#punirunes) | `punirunes` | ✅ |
| [Punirunes Sanrio Characters](#punirunes-sanrio-characters) | `punirunes-sanrio` | ✅ |
| [Punirunes Punistarz](#punirunes-punistarz) | `punirunes-punistarz` | ✅ |
| [Punirunes Punitomo Tsuushin](#punirunes-punitomo-tsuushin) | `punirunes-punitomo` | ⚠️ visitors from videos missing |
| [Pokémon to Issho! Monster Ball](#pokémon-monster-ball--gachitto-get-monster-ball) | `monster-ball` | ✅ |
| [Gachitto Get da ze! Monster Ball / Monster Ball Go!](#pokémon-monster-ball--gachitto-get-monster-ball) | `monster-ball-gachitto` | ⚠️ Go!'s linked mode missing |
| [Kenshi no Michi](#kenshi-no-michi) | `kenshi-no-michi` | ✅ |
| [Dig Dug](#basic-fun-arcade-games-and-carmen-sandiego) (Basic Fun mini arcade) | `arcade-dig-dug` | ✅ |
| [Galaga](#basic-fun-arcade-games-and-carmen-sandiego) (Basic Fun mini arcade) | `arcade-galaga` | ✅ |
| [Pac-Man](#basic-fun-arcade-games-and-carmen-sandiego) (Basic Fun mini arcade) | `arcade-pac-man` | ✅ |
| [Ms. Pac-Man](#basic-fun-arcade-games-and-carmen-sandiego) (Basic Fun mini arcade) | `arcade-ms-pac-man` | ✅ |
| [Spy Hunter](#basic-fun-arcade-games-and-carmen-sandiego) (Basic Fun mini arcade) | `arcade-spy-hunter` | ✅ |
| [Tetris](#basic-fun-arcade-games-and-carmen-sandiego) (Basic Fun mini arcade) | `arcade-tetris` | ✅ |
| [Fix-It Felix Jr.](#basic-fun-arcade-games-and-carmen-sandiego) (Basic Fun mini arcade) | `arcade-fix-it-felix` | ✅ |
| [Where in the World Is Carmen Sandiego?](#basic-fun-arcade-games-and-carmen-sandiego) (Basic Fun handheld) | `carmen-sandiego` | ✅ |
| [Kiratto Pri☆Chan Design Palette](#kiratto-prichan-design-palette) | `design-palette` | ✅ |
| [Sumikko Water DX](#sumikko-water-dx) (`smkguras` / `smkgurasa`) | `sumikko-dx` | ✅ |
| [Sumikko Catch](#sumikko-catch) | `sumikko-catch` | ✅ |
| [Sumikko Gacha](#sumikko-gacha) | `sumikko-gacha` | ✅ |
| [Sumikko Friend](#sumikko-friend) | `sumikko-friend` | ✅ |
| [Mecha Nage! Monster Ball](#mecha-nage-monster-ball) | `monster-ball-mecha-nage` | ✅ |
| [Mocchiri Pet Mocchimaruzu](#mocchiri-pet-and-mocchifuwa-pet-mocchimaruzu) (`segapet1` / `segapet1a`), Peach DX (`segaptdx`) | `mocchiri-pet` | ✅ |
| [Mocchiri Pet Mocchimaruzu Punitto Nyanko](#mocchiri-pet-and-mocchifuwa-pet-mocchimaruzu) (`segapet2` / `segapet2a`) | `mocchiri-pet-nyanko` | ✅ |
| [Mocchifuwa Pet Mocchimaruzu](#mocchiri-pet-and-mocchifuwa-pet-mocchimaruzu) (`segapet3` / `segapet3a`) | `mocchifuwa-pet` | ✅ |
| [218-in-1 handheld (pink)](#218-in-1-handheld-pink) | `multi-game-218` | ✅ |
| [Mazemaze Mix! Puni Tapi-chan](#mazemaze-mix-puni-tapi-chan) | `puni-tapi-chan` | ✅ |
| [Pocket Room Sanrio Characters](#pocket-room-sanrio-characters) | `pocket-room` | ✅ |
| [Fuwatcho Uncho](#fuwatcho-uncho) (lavender) | `fuwatcho-uncho` | ✅ |
| [Tamagotchi Smart](#tamagotchi-smart) (two Japanese dumps; English translation 1.4) | `tamagotchi-smart` | ✅ |
| [SCSA D-Ark](#scsa-d-ark) | `scsa-d-ark` | ✅ |

## New games

Many dumps were read from used toys and still hold the previous owner's save. For the dumps known to, the emulator leaves that save out of a new game, so the toy starts with its first setup as if new. The ROM file is not changed, and your own save is always used once there is one. To start over later, cold boot is not enough, because it keeps the toy's own save; use the game's reset option.

## Common controls

All keys below are the defaults; the desktop app can use others (**Options → Keyboard…**). You can also click the on-screen buttons.

| Key | Action |
| --- | --- |
| Space | Pause or resume the emulator |
| M | Mute or unmute; the speaker button has a volume slider |
| Ctrl+O, Ctrl+S | Open a ROM, save now (desktop) |
| F1 | How to play: the open device's controls and tips |
| F11 | Fullscreen |

A game controller works in every app. **How to play** shows its buttons for the open device while one is connected. The letters are an Xbox controller's; other controllers use the button in the same place.

| Controller | Action |
| --- | --- |
| D-pad, left stick | Directions, the handle, or sliding an accessory or sword |
| A, B, X, Y | The device's buttons; on most devices A confirms |
| Right stick | Rub the touchpad |
| LB, RB | Shake, microphone |
| LT, RT | Tilt, or throw and jump; otherwise RT chooses the next accessory or sword |
| View (Select) | Turn the device over; the device's own Start button on mini arcades and multi-game handhelds |
| Menu (Start) | Pause or resume the emulator |

Every device's own controls, such as handles, sticks, swords, levers, touchpads, covers and motion buttons, are on screen in all three apps. Games that listen get a simulated voice from the **Mic** button (**B** key); the real microphone is not used.

## Phone motion

In the browser and on Android, **Options → Use phone motion** lets the phone's own movement work these devices: Punirunes Punistarz, Sumikko Friend, Sumikko Water DX, Mecha Nage! Monster Ball and Tamagotchi Smart. The choice is remembered, and a green dot marks each control that the phone works. An amber dot on Shake means the browser wants a tap there before it shares its sensors again.

- The way the phone is held when this is turned on counts as straight. **Use this position as straight** in the options sets it again.
- The on-screen controls keep working and take over while they are used.
- Android keeps the picture from turning with the phone. Browsers can do so only in fullscreen, and some not at all (iPhone): turn on the phone's own rotation lock there.
- Browsers need HTTPS or localhost.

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

No official manual was found online.

## Punirunes

- **Z:** Next. **X:** OK. **C:** Back. Hold **X** for a few seconds to wake it.
- The **touchpad** is the soft button inside the finger hole. Tap it to press, or drag on it to rub. Pets like rubbing left and right or in circles; up and down only squeezes them. Hold one side and let go to make the pet jump that way.
- On a keyboard, hold **V** to rest a finger inside and use the **arrow keys** to rub.

[Official manual (Japanese)](https://www.takaratomy.co.jp/support/manual/other/2023021612947.html).

## Punirunes Sanrio Characters

The controls are those of Punirunes. Hold **X** or the middle of the touchpad for about two seconds to switch it on; hold **X** again to switch it off.

[Official manual (PDF, Japanese)](https://www.takaratomy.co.jp/products/punirunes/lineup/pdf/sanrio_manuall.pdf): page 3 shows three buttons (Cancel, OK, Select) and the soft button in the finger hole, and no other accessory.

## Punirunes Punistarz

- **Z:** Select. **X:** OK. **C:** Cancel. Hold **X** or the middle of the touchpad for about two seconds to switch it on.
- The **touchpad** works as on Punirunes.
- **F** or **Turn over** turns the device upside down, where the character visits another room with its own menu. A round hard button takes the touchpad's place: hold it (**V**) and let go to make the character jump.
- Drag the **Tilt** bar, or hold **Q** or **E**, to lean the device. **B** or **Shake** shakes it: choose the bell in the menu, then shake to call a friend.
- With [phone motion](#phone-motion), lean, shake or turn over the phone itself.

[Official manual (PDF, Japanese)](https://www.takaratomy.co.jp/products/punirunes/lineup/pdf/punisutaru_manual.pdf). Checked by replay: switching on, date and time setup, bathing by rubbing, the bell and a visiting friend, the upside-down room, jumping, and sliding by tilt. The minigames were not all played.

## Punirunes Punitomo Tsuushin

- **Z:** Select. **X:** OK. **C:** Cancel. Hold **X** for about three seconds to switch it on or wake it.
- The **touchpad** works as on Punirunes. At a door, hold it for a moment and let go to jump through.
- **To visit a friend:** connect two devices with the Link button, then open the pink heart in the menu on both. One picks the green screen (ぷにともをまつ) and waits. The other picks the red one (あそびにいく) and rubs the touchpad until the character flies off. Only a grown-up character can visit; any character can wait.
- If the visitor does not arrive, go back and try again without pausing on the red-button screen. The firmware checks its clock with a counter that overflows about 16 seconds after that screen opens; launching after that can send the second half of the message at the wrong pitch.

[Official manual (Japanese)](https://www.takaratomy.co.jp/support/manual/other/2024031114062.html). Checked by replay: setup, feeding, cleaning, bathing, growing from baby to adult, seven minigames opened, and a whole visit and return between two linked devices. The visit also works between two Android emulators over Bluetooth. The real device talks by sound; the emulator carries the same tones over its link, so it cannot reach a real device.

**Missing: visitors from videos.** The real device also listens to special episodes on Takara Tomy's YouTube channel, played on a TV or phone next to it: a tone code around 12 kHz in the soundtrack sends a character, an item or coins ([press release, Japanese](https://www.takaratomy.co.jp/product_release/pdf/p240131_2.pdf)). The emulator cannot hear a video on any platform, because it does not use the real microphone.

## Pokémon Monster Ball / Gachitto Get Monster Ball

- **Z / X / C:** Left / OK / Right.
- **F** or the **Lid** button closes the ball. **OK (X)** springs it open again, as on the real ball. Catch a Pokémon by closing the ball while the frame is red.
- Closed for a while, the ball goes to sleep. Hold **OK (X)** to open and wake it.
- Tap the **B key** or the on-screen **Mic** button where the game asks to tap the ball. Hold it to blow or call.
- Outside the home screen, holding **OK (X)** goes back.
- For **Pokémon to Issho!**, hold **OK (X) for about six seconds** on a cold start. Keep holding through initialization.
- A new game of **Pokémon to Issho!** first says that its data is broken and will be erased (データがこわれているのでしょうきょします), because it starts without the dump's old save. Press **OK (X)** to go on.
- For **Gachitto / Monster Ball Go!**, hold **OK (X)** to wake it.
- **Monster Ball Go!**'s linked mode is missing: it unlocks courses from the sound of a video, and the emulator does not use the real microphone.
- Checked by replay: setup and the first catch on both Gachitto games; on Pokémon to Issho!, a battle and the bath game won with taps, and sleeping and waking with the lid.

Official manuals (Japanese): [Pokémon to Issho!](https://www.takaratomy.co.jp/support/manual/pokemon/2024110614726.html), [Gachitto Get da ze!](https://www.takaratomy.co.jp/support/manual/pokemon/2023021512784.html), [Monster Ball Go!](https://www.takaratomy.co.jp/support/manual/pokemon/2023021712962.html).

## Kenshi no Michi

- **Z / X / C:** Left / OK-Power / Right. Hold **X** to power on.
- Choose the sword the game shows: **1: Tanjiro**, **2: Zenitsu**, or **3: Inosuke**. One that is in is pulled out first.
- Drag the sword into the device and out again, or hold **Left** and **Right**. It stays where it is left. In games where the character dodges, it follows the sword: further in is further left.
- Hold **V** or **Thrust** to push the sword all the way in; release to pull it out.

[Official manuals (Japanese)](https://www.takaratomy.co.jp/support/manual/kimetsu/2023021712976.html).

## Basic Fun arcade games and Carmen Sandiego

Use the **arrow keys** or drag the **on-screen joystick** to move. Press **X** after the opening logo to start or continue. Space pauses the emulator; X is the game's own Start / Pause button where supported.

| Game | Z | X | C |
| --- | --- | --- | --- |
| Dig Dug | Pump | Start / Pause | — |
| Galaga | Fire | Start / Pause | — |
| Pac-Man / Ms. Pac-Man | — | Start / Pause | — |
| Spy Hunter | — | Start | Fire |
| Tetris | Rotate counterclockwise | Start / Pause | Rotate clockwise |
| Fix-It Felix Jr. | Fix | Start | — |
| Carmen Sandiego | Back | Select | Menu |

- **Dig Dug:** turns happen at grid intersections. If a turn is pressed just after one, Dig Dug continues to the next intersection before turning.
- **Spy Hunter:** tap **Up twice quickly** for high gear; press **Down** for low gear.
- **Tetris:** choose **New Game** and confirm with **X**. Left/Right moves the piece, Down soft drops and Up hard drops.
- **Fix-It Felix Jr.:** **Up** jumps to the next floor. **Z** repairs the window in front of Felix.
- **Carmen Sandiego:** press a button to skip the typing intro. Use the arrows and **X** to enter your name and select choices; **Z** goes back and **C** opens the menu.

Official Basic Fun manuals (PDF): [Pac-Man](https://basicfun.com/wp-content/uploads/2023/02/09521_ArcadeClassics_Pacman_Instructions_Print.pdf), [Carmen Sandiego](https://www.basicfun.com/wp-content/uploads/2023/07/09613_Electronics_CarmenSandiego_Instructions_CustomerService-compressed.pdf). None was found online for the other games.

## Kiratto Pri☆Chan Design Palette

| Control | Action |
| --- | --- |
| Z / X | ○ OK / ✕ Back |
| C / V | ◀ Left / ▶ Right |
| Kiratto Jewel | Set or remove a jewel |

The portrait screen is shown upright (the panel is mounted on its side). Set a **Kiratto Jewel**, then choose **Jewel Get** (ジュエルでゲット) from the menu; the character on the jewel hands over its design parts. All 15 jewels the firmware knows are offered, named by their character and, where the game shows it, the part they unlock. Suzu, Rinka, Maria and Emo show no part on the checked dump because its save had already collected them.

No official manual was found online; see the [official product page (Japanese)](https://www.tv-tokyo.co.jp/anime/prichan/design/).

## Sumikko Water DX

| Control | Action |
| --- | --- |
| Z / Left button | Move left |
| X / OK button | Confirm, and stroke a character; hold for about three seconds to switch off or on |
| C / Right button | Move right |
| V / Cancel button | Go back |
| Arrow keys / Tilt | Lean the device that way while held |
| B / Shake | Shake it: cleans a room underwater and catches some characters |
| F / Turn over | Turn it upside down for the underwater mode, and back for the land mode |

- At the end of the setup, choose **Yes** before confirming. **No** returns to editing.
- Left and Right stay on the side you see them while the device is upside down.
- Without a button press the device switches itself off after about a minute.
- With [phone motion](#phone-motion), tilt, shake or turn over the phone itself.

[Official manual (PDF, Japanese)](https://www.takaratomy.co.jp/products/sumikko/goods/pdf/sumikkowaterdx_manual.pdf).

## Sumikko Catch

- **Z / X / C:** Select / OK-Power / Cancel. Hold **X** to start.
- Choose the stick the game asks for: **1: Arm** (yellow), **2: Food** (pink) or **3: Hand** (blue). **0**, or choosing the same stick again, puts it away.
- Drag the stick into the device and out again, or hold **Down** and **Up**. It stays where it is left.
- Digging with Hand, feeding with Food and a game with Arm were checked in **Independent** BIOS mode, including a change from the wrong stick.

[Official manuals (Japanese)](https://www.takaratomy.co.jp/support/manual/sumikko/2023021512773.html).

## Sumikko Gacha

- **Z / X / C:** Select / Confirm-Power / Cancel. Hold **X** to start.
- Drag around the **rotating handle** with a mouse or finger. It clicks into each of its five dots, and every click is one step. **Left / Right** make one click a press; hold them to keep turning.
- At the end of setup, select **Yes** before confirming; **No** returns to editing.

[Official manuals (Japanese)](https://www.takaratomy.co.jp/support/manual/sumikko/2025031115004.html).

## Sumikko Friend

| Control | Action |
| --- | --- |
| Z / Left button | Next choice; the character's left hand when a cover is on |
| X / Right button | Confirm; hold for three seconds to switch off or on. The right hand when a cover is on |
| C / Head | Go back; tap it repeatedly to stroke the head when a cover is on |
| Arrow keys / Tilt | Tilt the device while held; up lays it on its back |
| B / Shake | Shake it up and down |
| F / Turn over | Turn it upside down and back |
| Cover | Put on the Polar bear, the Lizard or the Cat, or take the cover off |

- Finish the setup with no cover on.
- With [phone motion](#phone-motion), tilt, shake or turn over the phone itself.
- Without a cover you visit the room, the town and the minigames. With one, the screen becomes that character's face, which reacts to stroking, tilting, shaking, being turned over and lying down.
- The cover also decides whose room you return to. The five play games in the room menu and exploring ask for a cover; taking it off ends them.
- While exploring, shaking counts as walking. The screen stays dark; hold the right button for a moment to look.
- The cat cover was sold with the later [Sumikko Friend Plus](https://www.takaratomy.co.jp/products/sumikko/goods/sumikkofriendplus/), but this firmware contains the cat too. A new game starts with all three characters.

[Official manual (PDF, Japanese)](https://www.takaratomy.co.jp/products/sumikko/goods/pdf/sumikkofriend_manual.pdf).

## Mecha Nage! Monster Ball

- **Z / X / C:** Left / OK-Power / Right.
- Cold startup is slow. **Keep OK (X) held until the strap prompt appears.**
- The **arrow keys / joystick** move the ball in your hand: around for a circle, to and fro for a zigzag, from corner to corner for a shape. **B** shakes it, **N** throws it and **J** jumps with it.
- Outside the home screen, holding **OK (X)** goes back.
- Before each catch the game shows the move to copy. Circles need about two turns a second.
- A save from release 3.4.0 or earlier was calibrated for another way of holding the ball. If moves are not recognised, set the gyro sensor again in the game's settings.
- With [phone motion](#phone-motion), throw, shake and move the phone itself. Throws need a firm swing (about 4 g in a simulated check), so hold it tightly.

Checked by replay: calibration, choosing a field with a throw, and all 26 catching moves with these controls.

[Official manuals (Japanese)](https://www.takaratomy.co.jp/support/manual/pokemon/2023022113175.html).

## Mocchiri Pet and Mocchifuwa Pet Mocchimaruzu

The buttons are the parts of the toy's face you squeeze.

| Key | Mocchiri Pet, Peach DX | Punitto Nyanko | Mocchifuwa Pet |
| --- | --- | --- | --- |
| **Z** | Left cheek: go back | Left cheek: previous choice | Left cheek: go back |
| **X** | Nose: confirm, open the menu | Nose: confirm, open the menu | Nose: confirm, open the menu |
| **C** | Right cheek: next choice | Right cheek: next choice | Right cheek: next choice |
| **V** | – | Paws: go back | Ears: fold them down |

- **Hard and soft:** squeeze both cheeks together, again and again, to make a hard pet soft. On the Mocchifuwa Pet, folding the ears down makes it hard.
- **Starting over:** use the eraser in the gear menu and choose YES both times.

No official manual was found online; see the press releases (Japanese): [Mocchiri Pet](https://resemom.jp/release/prtimes/20180522/43360.html), [Punitto Nyanko (PDF)](https://www.segatoys.co.jp/company/press_release/pdf/201905281.pdf), [Peach DX (PDF)](https://www.segatoys.co.jp/company/press_release/pdf/20200331.pdf), [Mocchifuwa Pet (PDF)](https://www.segatoys.co.jp/company/press_release/pdf/20200825.pdf).

## 218-in-1 handheld (pink)

- **Arrow keys / pad:** Choose the language and a game.
- **C (Start):** Confirm, start the selected game, pause and resume.
- **Z (A) / X (B):** Game actions; **A** also confirms in menus.
- **Leaving a game:** **C (Start)** to pause, **X (B)** to the game's title screen, then **X (B)** again to the game menu. **B** during play is a game action, not an exit.
- **V (Power):** Turns the handheld off and on.
- About ten of the games were played without problems; they share one design, so the rest are expected to work too. Please report any game that does not.

No official manual was found online.

## Mazemaze Mix! Puni Tapi-chan

| Control | Action |
| --- | --- |
| Z / Select (left heart) | Next choice; hold to change numbers quickly |
| X / OK / Power (middle) | Confirm; hold for two seconds to switch on or off |
| C / Cancel (right heart) | Go back; on the home screen, show the date and time |
| Straw, or Left / Right | Drag from side to side to stir; each swing is one stir |
| Straw, or Down | Drag straight down to push; hold to suck, let go to stop |

- To catch tapioca, stir gently until the mystery tapioca floats into the heart, then push the straw. While sucking, let go before the breath bar reaches the red end, and stir to shake off the others.
- The toy switches itself off after about a minute without input.

[Official manual (Japanese)](https://toy.bandai.co.jp/manuals/pdf.php?id=2517868).

## Pocket Room Sanrio Characters

| Control | Action |
| --- | --- |
| Z / Select (left) | Next choice; hold to change numbers quickly |
| X / Heart (middle) | Confirm; hold for three seconds to switch off, or for two to switch on, then let go |
| C / Cancel (right) | Go back |
| V / Door | With the lid closed, ring the doorbell to see who is in |
| F / Lid | Open or close the house |

- Setup, care and games need the lid open; with it closed, only the doorbell works.
- Coins for food, clothes and rooms come from the four games in the game center.

[Official manual (PDF, Japanese)](https://toy.bandai.co.jp/manuals/pdf.php?id=2756675).

## Fuwatcho Uncho

- **Z / X:** Cancel / Confirm.
- Drag the **flush lever** left or right and hold, or hold **Left / Right**. Release to return to neutral.
- Tap or hold the **B key** or the on-screen **Mic** button to simulate your voice; the **Confirm** button is on **X**.

[Official manual (image, Japanese)](https://www.happinettoys.com/wp/wp-content/uploads/2024/03/manual_fuwacchouncho.jpg).

## Tamagotchi Smart

| Control | Action |
| --- | --- |
| Mouse / finger on the display | Hold a region to select; drag to slide in any direction |
| X / Home button | Home / Back; hold to wake |
| B key / Mic button | Hold to simulate your voice |
| R / Shake button | Hold to move continuously; release to stop |
| Shaking the phone (browser/Android) | Turn on **Options → Use phone motion** ([phone motion](#phone-motion)) |
| Smartcard icon (top right) | Open card controls to insert, replace or select a saved `.bin`; download through Connect → TamaSma Card in the game |
| Eject card | Remove the card; downloaded content stays installed |
| Link icon | Invite a player on one device and Join a player on the other, then start the game's link (Connect → Tamagotchi Smart) on both |

The screen has four touch regions: upper left, upper right, lower left and lower right. Only the center physical button works. Two devices exchange visits with the Link button. See [Bandai's manual](https://toy.bandai.co.jp/manuals/files/2567016.pdf?ver=tcfy06) and the [translated guide](https://gotchi-garden.blogspot.com/p/tamagotchi-smart-guide.html).

## SCSA D-Ark

| Manual name | Control | Key | Action |
| --- | --- | --- | --- |
| A | Home | Z | Power / Home; hold to turn off |
| B | Back | X | Music / Back |
| C | Confirm | C | Character voice / Confirm |
| D | Rocker up: Previous | ↑ | Menu / Previous |
| E | Rocker down: Next | ↓ | Menu / Next |

- Wait at least a second after a fresh cold boot, then hold **Z for one second** to power on. The device prepares its memory and goes to sleep the first time; press Home again to start it. Let the egg and hatching introduction finish.
- **Cards:** press **Card**, find one of the 40 cards by name or kind, and slash it on the home screen, or on the slash screen that holding Back there opens. The game ignores a card while music, a sound or the last card's animation plays.

[Official manual (Japanese)](https://toy.bandai.co.jp/manuals/files/2598151.pdf?ver=sf7ihx): pages 11–18 explain the home screen, music player, voice function and menus.

<details>
<summary>Developer notes and references</summary>

Support can vary by ROM revision; the profile list is not a complete-game certification. See [hardware model status](HARDWARE_STATUS.md) for implementation limits, [input configuration](../INPUT_PROFILES.md) for wiring and [development tools](../DEVELOPMENT_TOOLS.md) for reproducing scenarios. Basic Fun and additional handheld ROM fingerprints come from [MAME's GPL951xx driver](https://github.com/mamedev/mame/blob/master/src/mame/handheld/generalplus_gpl951xx.cpp).

The status describes the current input implementations, not completed playthroughs in every app. All three apps drive the same `DeviceInputs`.

Wiring read from the firmware:

- **SCSA D-Ark:** active-low Home C4 (which also drives the power input), Next C5, Previous C6, Confirm C7 and Back C8. The sampler at `0x02ec4e` reads C4–C8 into bits 0–4 of RAM `0x147b`; B2 supplies a separate sixth input and is not a face button. In the manual's diagrams (pages 2–3) A is the small button on the left of the screen ring, and B and C flank a rocker whose upper end is D and lower end E. Replays confirm both selection directions, music, voice, confirm, back and Home; `scenarios/scsa-d-ark-controls.json` reproduces startup and checks each button's sampled mask. Not tested on an Android device.
- **Punirunes Sanrio Characters:** unlike on the original board, every input is active-high, Select is F13 and Cancel F14, and OK and the finger contacts also drive the power key. The firmware samples F8 as well, but driving it changed nothing on the home screen, in the menu or with the finger inside.
- **Kiratto Pri☆Chan Design Palette:** the key scan reads B1–B4 as the four buttons and B5–B7 with F8 as the jewel contacts; B0 is an output, so the six B0–B5 buttons MAME lists are four buttons and a jewel contact. MAME's ADC5 is the battery monitor, which the emulator reads as fresh batteries.
- **Sumikko Friend:** a new save has two or three characters according to pin B7, which idles high here and gives three. The dump holds a two-character save of its previous owner, so a new game starts without it.

Device names identify compatibility only. This independent project is not affiliated with their manufacturers or rights holders and does not distribute commercial ROMs, proprietary BIOS/firmware or game assets.

</details>
