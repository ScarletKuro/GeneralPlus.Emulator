# GPL162xx game compatibility and controls

What the emulated chip does and does not do is in [hardware model status](HARDWARE_STATUS.md).

| Game | Profile | Status |
| --- | --- | --- |
| [BeHero](#behero) | `behero` | ✅ |
| [Gormiti Game Arena](#gormiti-game-arena) | `gormiti-game-arena` | ✅ |
| [The Amazing Spider-Man and the Masked Menace](#the-amazing-spider-man-and-the-masked-menace) | `spider-man-masked-menace` | ✅ |
| [Beijue 16 Bit Handheld Games (220-in-1)](#beijue-16-bit-handheld-games-220-in-1) | `beijue-220-in-1` | ✅ |
| [BornKid 16 Bit Handheld Games (100-in-1)](#bornkid-16-bit-handheld-games-100-in-1) | `bornkid-100-in-1` | ✅ |
| [BornKid 16 Bit Handheld Games (220-in-1)](#bornkid-16-bit-handheld-games-220-in-1) | `bornkid-220-in-1` | ✅ |
| [BornKid BC-19 (218-in-1)](#bornkid-bc-19-218-in-1) | `bornkid-218-in-1` | ✅ |
| [PCP 8718 (788-in-1)](#pcp-8718-and-8728-788-in-1) | `pcp-8718` | ✅ |
| [PCP 8728 (788-in-1)](#pcp-8718-and-8728-788-in-1) | `pcp-8728` | ✅ |
| [I'm Game! GP120 (120-in-1)](#im-game-gp120-120-in-1) | `im-game-gp120` | ✅ |
| [Arcade Game 2.0 (176-in-1)](#arcade-game-20-176-in-1) | `arcade-game-176-in-1` | ✅ |
| [TaiKee Mini Arcade Games Console (220-in-1)](#taikee-mini-arcade-games-console-220-in-1) | `taikee-mini-arcade-220` | ✅ |
| [My Arcade Go Gamer Portable (220-in-1)](#my-arcade-go-gamer-portable-220-in-1) | `go-gamer-portable` | ✅ |
| [Play Portable Color GameU+ (50-in-1)](#play-portable-color-gameu) | `play-portable-gameu-50` | ✅ |
| [Play Portable Color GameU+ (90-in-1)](#play-portable-color-gameu) | `play-portable-gameu-90` | ✅ |
| [Play Portable Color GameU+ (108-in-1)](#play-portable-color-gameu) | `play-portable-gameu-108` | ✅ |
| [Bejeweled Deluxe](#bejeweled-deluxe) | `bejeweled-deluxe` | ✅ |
| [Power Rangers to the Rescue](#power-rangers-to-the-rescue) | `power-rangers-to-the-rescue` | ✅ |
| [Power Rangers: Force in Time](#power-rangers-force-in-time) | `power-rangers-force-in-time` | ✅ |
| [SpongeBob SquarePants Bikini Bottom 500](#spongebob-squarepants-bikini-bottom-500) | `bikini-bottom-500` | ✅ |
| [Boku wa Plarail Untenshi: Shinkansen de Ikou! Plus](#boku-wa-plarail-untenshi-shinkansen-de-ikou-plus) | `plarail-shinkansen-plus` | ✅ |
| [Boku wa Tomica Driver: Hataraku Norimono Daishuugou!](#boku-wa-tomica-driver-hataraku-norimono-daishuugou) | `boku-wa-tomica-driver` | ✅ |
| [Retro Arcade featuring Space Invaders](#retro-arcade-featuring-space-invaders) | `retro-arcade-space-invaders` | ✅ |
| [Pac-Man Connect & Play](#pac-man-connect--play) | `pac-man-connect-and-play` | ✅ |
| [The Price Is Right](#the-price-is-right) | `the-price-is-right` | ✅ |
| [GPDevice 230-in-1](#gpdevice-230-in-1) | `gpdevice-230-in-1` | ✅ |
| [Disney Princess: Dress Mania TV](#disney-princess-dress-mania-tv) | `disney-princess-dress-mania-tv` | ✅ |
| [3-in-1 Smart Sports!](#3-in-1-smart-sports) | `3-in-1-smart-sports` | ✅ |
| [Fun 2 Learn Smart Fit Park](#fun-2-learn-smart-fit-park) | `fun-2-learn-smart-fit-park` | ✅ |
| [Track & Field Game Mat](#track--field-game-mat) | `track-and-field-mat` | ✅ one player |

The status holds for the desktop app, the browser and Android alike, except where it says otherwise. See [what each app supports](../APP_FEATURES.md) for features that depend on the app.

Open the raw NAND dump of BeHero or the ROM or flash image of the other games. The game is saved automatically and continues where it was left; progress a game keeps in an EEPROM is part of the same save.

## Game controller

A controller works in every app. The keys in the tables below have these counterparts; **How to play** shows them for the open device while a controller is connected. The letters are an Xbox controller's; other controllers use the button in the same place.

| Controller | Action |
| --- | --- |
| D-pad, left stick | Direction pad |
| A, B, X, Y | The device's buttons A, B, C and D; BeHero's **X** is on X and its **C** on Y |
| View (Select) | The device's own Start or Menu button |
| Menu (Start) | Pause or resume the emulator |

## BeHero

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Confirm |
| B | X | Back |
| C | C | Hint |
| X | V | Open the book |

**Cards.** The console reads the barcode of a card swept through its slot. Open the book, go to the equipment page and press **A**, or choose **Equip** before a fight; the game then says "Scan cards to equip". Now press **Card**, choose a card and swipe it. The game switches the reader on only on these screens, and off for about four seconds after each card. The swipe button shows whether the reader is on and works only then. The game keeps running behind the card dialog, so you can choose the next card while you wait.

The 864 cards form 144 sets of six: helmet, weapon, shield, armor, shoes and sidekick. A set belongs to one of six guilds and one of six ages, and its cards share a name, such as Sallet and Sword of the Tortoise. The card dialog finds cards by name, number, guild and age and shows what each one, and its full set, adds to attack, defence and speed. Cards are stronger in their own age, and a full set gives its guild's power: Extra Attack (Warrior), Stun (Knight), Heal (Magician), Leech (Alchemist), Critical Hit (Adventurer) or Combo Attack (Ninja).

The game speaks the names but never writes them, so they are written here as heard. A few spellings are uncertain: Elusia, Havoc, the Dragon Chamber and the Crystal Conch.

**Battles between two consoles.** The consoles fight over infrared; here the apps carry the light: over the local network on desktop, over Bluetooth or the internet on Android, and over the internet in the browser. The farther apart the players, the slower the game runs while it searches. Connect both players with the link button, then choose **Battle** and **Versus** on the title screen of both. Battle appears once there is a saved game. If the search ends with "No challengers found", choose Retry on both, one a moment after the other: when both start calling at the same time, neither hears the other. If one player takes long to choose a move, the game may say "Connection dropped"; press A on each console that shows it, and the battle goes on.

### Choosing a guild

Early in a new game the Book of Time asks four questions, and the answers alone decide the hero's guild. Move between the answers with Up and Down and confirm with A.

| Question | Answer 1 | Answer 2 | Answer 3 |
| --- | --- | --- | --- |
| 1. Someone is keeping a secret from you | Charm him | Scare him | Search his things |
| 2. Your friend stole something from you | Confront him | Plan your revenge | Find a more honest friend |
| 3. You promised to help a neighbor, but your friends are meeting | Keep your word | Say you're sick | |
| 4. Packing for a trip | Everything | Only the bare essentials | |

Pick a guild and give its four answers in order. For example, 2-1-1-1 means answer 2 to the first question and answer 1 to the other three.

| Guild | Strong in | Answers | Other answers that lead there |
| --- | --- | --- | --- |
| Warrior | attack | **1-1-1-1** | 1-1-1-2, 1-2-1-2, 1-3-1-2, 2-1-2-2, 3-1-1-2 |
| Knight | attack | **2-1-1-1** | 1-2-1-1, 1-3-1-1, 2-2-1-1, 2-3-1-1, 2-3-2-1 |
| Magician | defence | **1-1-2-2** | 1-3-2-2, 2-1-1-2, 2-2-1-2, 2-3-2-2, 3-1-2-2 |
| Alchemist | defence | **1-1-2-1** | 1-3-2-1, 2-1-2-1, 2-2-2-1, 3-1-2-1, 3-2-2-1 |
| Adventurer | speed | **3-1-1-1** | 2-3-1-2, 3-2-1-1, 3-3-1-1, 3-3-1-2, 3-3-2-1 |
| Ninja | speed | **2-2-2-2** | 1-2-2-1, 1-2-2-2, 3-2-1-2, 3-2-2-2, 3-3-2-2 |

## Gormiti Game Arena

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, jump, choose |
| A | Z | Attack; confirm in menus |
| B | X | Attack; back in menus |
| C | C | Attack |
| Start | V | Leave the title; pause a fight |

The console keeps no progress of its own. Tried so far: the menus, and fights in the tournament and training modes.

## The Amazing Spider-Man and the Masked Menace

A JAKKS Pacific TV game.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, climb, choose; Down crawls |
| A | Z | Fight; choose in menus |
| B | X | Jump, twice for a double jump; choose in menus |
| C | C | Shoot webs, swing after a jump; back in menus |
| Menu | V | Pause and show the map |

Hold Down and jump to drop through a platform. Hold Up and press C to shoot webs both ways. The game teaches the moves one at a time, and a button does nothing in play before its lesson.

The three player profiles and the high scores are kept in the game's EEPROM. Tried so far: the menus, the first lessons and the demonstration fight.

## Power Rangers to the Rescue

A JAKKS Pacific TV game on the same board as the one above.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Punch, hold for a flurry; choose in menus |
| B | X | Kick, hold for a flurry; back in menus |
| C | C | Jump; with a direction, flip |
| Menu | V | Pause |

Press B and C together to switch between weapon and fists, and A then Up for an uppercut. **Options → Help** in the game shows every move.

The high scores are kept in the game's EEPROM. Tried so far: the menus, options and the first fights of Rescue Mode.

## Power Rangers: Force in Time

A JAKKS Pacific TV game in the shape of a sword, which you swing at the enemies.

| Control | Key | In the game |
| --- | --- | --- |
| Swing | W, A, S, D | Swing the sword up, left, down or right; several swings to the same side make a combo |
| Spin | Hold R | Sprint between fights, which also breaks rocks for gems and health |
| Left, Right | Arrows | Step aside; choose in menus |
| Down | Arrow | Block |
| A (Power) | Z | Special move; choose in menus |
| B (Aim) | X | Hold to aim and let go to shoot; back in menus |
| C (Menu) | C | Pause |

**On a phone.** The pad on the right is the sword. Flick it to a side for a swing, or draw circles to spin. Your left thumb steps aside, blocks, or holds A meanwhile. You can also turn on **Use phone motion** in the options, hold the phone upright and swing it with short, quick flicks. Slow swings do not count, and long ones can count twice.

**On a controller.** The right stick swings and RB spins.

**Time Strike.** With two gems, press A. While the picture of A and the circle is shown, hold A again and spin the sword. The press that brought up the picture does not count.

**Shooting.** Hold B until the sight appears, move it with Left and Right, and let go of B. It stays where you leave it. Each shot costs a gem.

Tried so far: the menus, the first stage's lessons and fights, sprinting, Time Strike, shooting, and continuing a saved game. Power Blast, which needs three gems, has not been tried.

## SpongeBob SquarePants Bikini Bottom 500

A JAKKS Pacific TV game in the shape of a steering wheel.

| Control | Key | In the game |
| --- | --- | --- |
| Left, Right | Arrows | Turn the wheel while held; choose in menus |
| A | Z | Hold to accelerate; choose in menus |
| B | X | Fire the weapon you picked up; back in menus |
| C | C | Pause |
| Pull (Shake) | ↓ or B | Jerk the wheel towards you |

**Big jumps.** Just before some ramps the game shows PULL and then NOW!. Pull while it says NOW! to jump far; too early or too late gives only a small hop.

**Repairs.** Press Left and Right in turn, as fast as you can, until the bar is full.

On a controller, D-pad down or RB pulls; the left stick only steers.

On a phone, turn on **Use phone motion** in the options and turn the phone like a wheel.

The three save slots are kept in the game's EEPROM. A new game starts with a short story; press A to go on to the garage, where the Race Map leads to the races.

Tried so far: the menus, a whole race with its result, a repair, big jumps, and continuing a saved game after a restart.

## Beijue 16 Bit Handheld Games (220-in-1)

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose; the main action in most games |
| B | X | Back in menus; a second action in some games |
| Start | C | Start a game that says Press Start; pause, resume or leave most others |

The main menu holds 19 games. **Mini Game**, at the end of its row, opens the other 201 in six lists. Games with a pointer move it with the directions and click with A; FreeCell deals from its **Game** menu.

The console keeps no progress of its own. Tried so far: every one of the 220 games was started from the menu and run for some seconds with a few button presses, and X-Racer III was driven for most of a minute. None was played to its end.

**Cat's Guide** ignores about half the presses on its Level 1 screen: it looks for a new press only at every second display field. Press Start again until the level begins.

## BornKid 16 Bit Handheld Games (100-in-1)

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose; the main action in most games |
| B | X | Back in menus; a second action in some games |
| Start | C | Start a game that says Press Start; pause, resume or leave most others |

Model GB-10X. The main menu holds 15 games; **85 in 1 Mini Games**, at the end of its row, opens the rest in six lists.

Tried so far: every one of the 100 games was started from the menu and run for some seconds with a few button presses, and Speed Rider was driven for a quarter of a minute. None was played to its end.

## BornKid 16 Bit Handheld Games (220-in-1)

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose; the main action in most games |
| B | X | Back in menus; a second action in some games |
| Start | C | Start a game that says Press Start; pause, resume or leave most others |

The main menu holds 19 games; **201 in 1 Mini Games**, at the end of its row, opens the rest in six lists.

After about five minutes without a button press the console switches itself off, as the firmware does on the real one: the screen goes dark. **Restart device** switches it on again.

Tried so far: every one of the 220 games was started from the menu and run for some seconds with a few button presses, and Speed Rider was driven for a quarter of a minute. None was played to its end.

## BornKid BC-19 (218-in-1)

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | The main action in most games |
| B | X | A second action in some games; on a game's title, back to the list |
| Start | C | Choose a language or game, start it from its title, pause, resume |
| Sound | V | Three volumes and off |

Open the image of its serial flash. The program also uses the chip's internal ROM; the emulator has its own replacement, so no dump of that ROM is needed.

The console has no memory that lasts without power: it keeps its state in the chip's RAM while the batteries are in. The save continues it where it was left, but **Restart device** clears everything, as taking the batteries out does. The On/Off button is left out.

The program draws its pictures with the CPU instead of the chip's video hardware, which takes the emulator far more work than any other game here. The desktop app has speed to spare, but a browser on a desktop PC only just reaches full speed in a busy game. Expect it to be too slow on a phone; it has not been tried on one.

Tried so far: every one of the 218 games was opened from the list and run for nine seconds with random button presses. None was played to its end.

## PCP 8718 and 8728 (788-in-1)

Two models with the same games and controls.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | The main action in most games |
| B | X | A second action in some games; on a game's title, back to the list |
| Start | C | Choose a language or game, start it from its title, pause, resume |
| Sound | V | Three volumes and off |

Open the image of its serial flash. Like the [BC-19](#bornkid-bc-19-218-in-1), they need no dump of the chip's internal ROM, and they draw their pictures with the CPU, which takes the emulator much work, though less than the BC-19 in the game measured: the desktop app and a browser on a desktop PC should keep up, a phone probably not. They have not been tried on one.

The 8718 also has X and Y buttons, but its program reads only A and B. Playing against a second handheld by radio is not supported, and its menu entry stays hidden. The On/Off button is left out.

**Restart device** clears the state of a game; the save continues it where it was left. The 788 entries of the list repeat a smaller number of games.

Tried so far: every one of the 788 entries was opened from the list on each model and run for five seconds with random button presses. None was played to its end.

## I'm Game! GP120 (120-in-1)

[Manual](https://www.manualslib.com/manual/807770/I-M-Game-Gp120.html)

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose; the main action in most games |
| B | X | Back in menus; a second action in some games |
| Menu | C | Pause, resume or leave a game |

The main menu holds 12 sports. **Mini Game**, one step Left of Tennis, opens the other 108 games in six lists. Games with a pointer move it with the directions and click with A.

After about seven minutes without a button press the console switches itself off, as the firmware does on the real one: the screen goes dark. **Restart device** switches it on again.

Tried so far: every one of the 120 games was started from the menu and run for some seconds with a few button presses, and Rally was driven for a quarter of a minute. None was played to its end.

## Arcade Game 2.0 (176-in-1)

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose; the main action in most games |
| B | X | Back in menus; a second action in some games |
| Menu | C | Pause, resume or leave a game |

The main menu holds 19 sports. **Mini Game**, one step Left of Tennis, opens the other 157 games in six lists. Games with a pointer move it with the directions and click with A.

After a little over three minutes without a button press the console switches itself off, as the firmware does on the real one: the screen goes dark. **Restart device** switches it on again.

Tried so far: every one of the 176 games was started from the menu and run for some seconds with a few button presses, and Rally was driven for a quarter of a minute. None was played to its end.

## TaiKee Mini Arcade Games Console (220-in-1)

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose; the main action in most games |
| B | X | Back in menus; a second action in some games |
| Start | C | Pause, resume or leave a game |

The main menu holds 19 sports. **Mini Game**, one step Left of Tennis, opens another 161 games in six lists, and **Education**, one step further, 40 learning games. Games with a pointer move it with the directions and click with A.

After a little over three minutes without a button press the console switches itself off, as the firmware does on the real one: the screen goes dark. **Restart device** switches it on again.

Tried so far: every one of the 220 games was started from the menu and run for some seconds with a few button presses, and Rally was driven for a quarter of a minute. None was played to its end.

## My Arcade Go Gamer Portable (220-in-1)

[Manual](https://www.manualslib.fr/manual/50164/Dreamgear-My-Arcade-Go-Gamer.html?page=3)

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose; the main action in most games |
| B | X | Back in menus; a second action in some games |
| Start | C | Pause, resume or leave a game |

The main menu holds 19 sports. **Mini Game**, one step Left of Tennis, opens another 160 games in six lists, and **Education**, one step further, 41 learning games. Games with a pointer move it with the directions and click with A.

The Reset button of the real console is **Restart device** here.

After a little over three minutes without a button press the console switches itself off, as the firmware does on the real one: the screen goes dark. **Restart device** switches it on again.

Tried so far: every one of the 220 games was started from the menu and run for some seconds with a few button presses, and Rally was driven for a quarter of a minute. None was played to its end.

## Play Portable Color GameU+

Three YSN handhelds with 50, 90 and 108 games. Many games are on more than one of them, and the larger lists repeat some games with other levels.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose; in the list, Left and Right turn a page of five games |
| A | Z | The main action; confirm in the pause menu |
| B | X | A second action in some games |
| Start | C | Start a game from the list and at its title; pause it |

To go back to the list, press Start during a game, choose **Quit** and press A. Start does nothing while a game is still counting down.

The console keeps no progress of its own. Tried so far: every entry of the three lists was started and run for some seconds with a few button presses, and almost all were left again through Quit. No pause menu was found in **Stone** and **Mobile Blocks**; **Restart device** leaves them. No game was played to its end.

Three entries of the 90 and 108 lists cannot be played here: **Angelwishes** (76) and **Collect Fruits** (78) show an empty wooden board, and **Hunting Monster** (89) a magenta screen. The ROM's own list starts each with the number of a level that its game does not have, so the real handhelds most likely show the same, but that has not been checked on one.

## Bejeweled Deluxe

A JAKKS Pacific TV game.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Pick up a gem, swap it, choose in menus |
| Hint | X | Shows a move, for some of the points |
| Menu | C | Options and leaving the game |

Pick up a gem with A, move to its neighbor and press A again to swap the two. Classic has no clock; Action does.

The game's EEPROM keeps the high scores. Changing a setting under Options does not write to it. Tried so far: both modes, hints, the menus and a new high score.

## Boku wa Plarail Untenshi: Shinkansen de Ikou! Plus

Takara Tomy's train controller, running in TV mode. The [Japanese manual](https://www.takaratomy.co.jp/support/manual/plarail/2023020312411.html) shows the controls and driving prompts.

| Control | Key | Gamepad | In the game |
| --- | --- | --- | --- |
| Brake, left | W / S | Left shoulder / trigger | Release, light, full |
| Power, right | ↑ / ↓ | Right shoulder / trigger | Off, slow, fast |
| Horn/OK | Z | A | Confirm or sound the horn |
| Menu | X | B | Back. Hold for about three seconds during a drive to choose another train |
| Door | C | X | Choose left or close the doors |
| Light | V | Y | Choose right or switch on the light |

Tap a notch or drag a handle. Pulling down applies more power or brake. Each key or gamepad press moves one notch. Both handles stay where you leave them.

Wait for the red button on the title screen, press Z, then press Z to choose the first mode and again to choose a train. Wait for the door prompt and press C. Release the brake and pull down the power handle to leave the station.

Tried so far: the mode and train menus, closing the doors, leaving the station, both speeds, both braking strengths stopping on the first route, resuming a save and holding Menu to choose another train. The mini-games and a full journey have not been checked.

## Boku wa Tomica Driver: Hataraku Norimono Daishuugou!

Takara Tomy's dashboard with a steering wheel and a gear lever. The emulator shows the picture the toy sends to a television. The menus are in Japanese.

| Control | Key | Gamepad | In the game |
| --- | --- | --- | --- |
| Wheel | ← / → | D-pad or left stick | Steer; choose in menus |
| Gear lever | ↑ / ↓ | RB / LB | D2 (60 km/h), D1 (40 km/h), B (brake) |
| OK | Z | A | The red button in the wheel: confirm, and act during a job |
| Menu | X | B | Back to the main menu |

On screen, drag the wheel sideways and let go to straighten it. The gear lever stays where you leave it.

From left to right the main menu has Settings (せってい), Drive (ドライブ), Work (おしごと), Time Attack (タイムアタック) and Picture Book (ずかん). Start with Work, where only the police car is open:

1. Put the lever in D2 when the game shows it.
2. Chase the black car and avoid the yellow ones.
3. Press OK once you are right behind it, and it stops.

A finished job earns a licence. The first one opened a bus in Drive and the chase in Time Attack, and a better grade opened the fire engine. In Drive, move the lever to B at a red light and back to D when it turns green.

Tried so far: the police job from start to licence, the first stretch of Drive, the Time Attack chase, the Picture Book, Settings, and progress after a cold boot. The other jobs have not been played.

## Retro Arcade featuring Space Invaders

A JAKKS Pacific TV joystick with ten games. Press A at the title, choose a game and press A to open it. Press A again at the arcade title to play.

| Control | Key | Gamepad | In the game |
| --- | --- | --- | --- |
| Joystick | Arrows | D-pad or left stick | Move or choose |
| A | Z | A | Confirm, fire in Space Invaders, blow bubbles in Bubble Bobble |
| B | X | B | Jump in Bubble Bobble |
| Menu | C | View (Select) | Pause, continue or leave a game |

To return to the list, open Menu, choose Quit and confirm Yes with A.

The game's EEPROM keeps the high scores and the last game chosen. A new high score is stored only when the game is left through Quit. Tried so far: each of the ten games was started, played for a short while, paused and left through Quit, and a high score in Space Invaders was still there after a restart. None was played to its end.

## Pac-Man Connect & Play

A Bandai TV joystick from 2012 with twelve Namco arcade games: Pac-Man, Super Pac-Man, Pac & Pal, Pac-Man Plus, Pac-Man 256, Mappy, New Rally-X, Bosconian, Xevious, Dig Dug, Galaga and Galaxian.

| Control | Key | Gamepad | In the game |
| --- | --- | --- | --- |
| Joystick | Arrows | D-pad or left stick | Move or choose |
| A | Z | A | Choose, one credit, fire or the game's own action |
| B | X | B | Two credits, bombs in Xevious |

Choose a game and press A. Press A for a credit and A again to play, or press B twice for two players, who take turns with the one joystick. To return to the list, hold A and B together until the game asks, then press A.

View Hi-Scores is below the games: press right on Mappy or left on Galaxian. The game's EEPROM keeps the scores, and A erases the chosen one there.

Two errors belong to the toy itself, according to [MAME](https://github.com/mamedev/mame/blob/master/src/mame/tvgames/generalplus_gpl16250_romram.cpp): the lower power pellets in Pac-Man are squashed, and the left shot of a double ship in Galaga has the wrong picture.

Tried so far: each of the twelve games was started and played for a short while, and a high score in Pac-Man was still there after a restart. None was played to its end.

## The Price Is Right

A JAKKS Pacific TV game from 2009 based on the American game show. The toy has a joystick, buttons and the show's big wheel.

| Control | Key | Gamepad | In the game |
| --- | --- | --- | --- |
| Joystick | Arrows | D-pad or left stick | Choose |
| A | Z | A | Choose, bid and continue |
| B | X | B | Back |
| Wheel | C | X | Spin the big wheel |
| Menu | V | View (Select) | Pause, change settings or quit |

Press A at the title and choose Come On Down to play the show for one to nine players. When it is your turn at the big wheel, press Wheel while the marker moves along the bar: the higher the marker, the harder the spin.

The wheel is a button here because that is all the game reads: it looks for a single press and takes the strength from the marker, not from how fast the wheel turns. Only the toy's factory test measures its speed. This comes from the game's program; no manual was found.

The seventeen pricing games and three bonus games are locked at first. One opens for replay once it has come up in the show. The game's EEPROM keeps the players, their winnings and the games they opened.

Tried so far: bidding, two of the pricing games, weak and strong spins, the pause menu, shows with one player, and winnings and opened games after a restart. The Showcase, the bonus games and the other pricing games have not been checked.

## GPDevice 230-in-1

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose; the main action in most games |
| B | X | Back in menus; a second action in some games |
| Menu | C | Pause, resume or leave a game |

The main menu opens on **Game Menus**, which holds 212 games in six lists. Left and Right lead to 15 more: 13 sports, City Battle and Crazy Moto. That makes 227 titles that can be chosen, although the title screen promises 230. Games with a pointer move it with the directions and click with A.

After about a minute without a button press the console switches itself off, as the firmware does on the real one: the screen goes dark. **Restart device** switches it on again.

Tried so far: every one of the 227 games was started from the menu and run for some seconds with a few button presses, and Rally was driven for a quarter of a minute. None was played to its end.

## Disney Princess: Dress Mania TV

A Japanese Takara Tomy TV toy with a slot for printed cards. The game is in Japanese.

| Control | Key | In the game |
| --- | --- | --- |
| Direction pad | Arrows | Move, choose |
| A | Z | Choose, continue |
| B | X | Back; delete a letter while entering a name |

**First start.** The game asks for your name. Choose at least one letter, then the key at the lower right to finish, and make your character. It remembers both.

**Cards.** When the game asks for a card, press **Card**, choose one and swipe it. The reader is on only while the game waits for a card. There are four kinds:

| Kind | Cards | Where the game takes them |
| --- | --- | --- |
| Dress | 34 | Princess Room, first |
| Arrange | 11 | Princess Room, after the dress: colors, hair, jewels and background |
| Outing | 3 | Princess Room, last: a place for the photo |
| Secret | 3 | My Room: opens a hidden scene |

A card of another kind makes the game say that the scan failed. Two dresses fit only one princess: **Ariel's Cream Gown** and **Aurora's Pink Gown**.

The real cards' names are not known, so the names in the card list describe what each card shows in the game.

After about two and a half minutes without a button press the toy switches itself off and the screen goes dark. **Restart device** switches it on again.

Tried so far: all 51 cards, entering a name, making a character, a card dress-up up to the photo, and the saved name after a restart. Princess Lesson, dress design, interior design and My Room were only started, not played to their end.

## 3-in-1 Smart Sports!

A Fisher-Price TV game from 2008 with a wireless handle that takes a bat, a tennis racket or a golf club.

| Control | Key | Gamepad | In the game |
| --- | --- | --- | --- |
| Direction pad | Arrows | D-pad or left stick | Choose; move the player in some games |
| Swing | Z | A | Swing; start the chosen game |
| Yellow, Green, Blue | X, C, V | B, X, Y | Start the game with that mark; go back to the menu |
| Sport piece | Click its slot | Right trigger for the next one | Attach the bat, racket or golf club, or take it off |

Attach a piece first: each has three games of its own. The game only reads that the handle was swung, not how hard, so a swing is a button here.

The game treats up like left and down like right. Which of the handle's contacts is which could not be told from its program.

Tried so far: all nine games start and react to the handle. None was played to its end.

## Fun 2 Learn Smart Fit Park

A Fisher-Price TV game played with the feet on a mat. The UK English, Spanish and French versions share one profile.

| Control | Key | Gamepad | In the game |
| --- | --- | --- | --- |
| Up | ↑ | D-pad or left stick | Run on the spot while held |
| Down | ↓ | D-pad or left stick | Walk on the spot while held |
| Left, Right | ← → | D-pad or left stick | Jump to that side and step back to the middle |
| Jump | J | Right trigger | Jump on the spot |
| ● Circle, ■ Square, ▲ Triangle, ★ Star | Z, X, C, V | A, B, X, Y | Choose what has that shape on the screen |
| Home | H | View (Select) | Back to the main menu |

Choose a character with the circle or the star, then clothes and an activity. The player stands in the middle of the mat, and a jump to the side answers the activities that ask for one.

Tried so far: every activity starts and reacts to the mat, though not in each language. None was played to its end.

## Track & Field Game Mat

Sold by Mad Monkey, among others, with 25 games. Each player's half of the mat has a red pad for each foot, four arrow pads around them, and Start and Select.

| Control | Key | In the game |
| --- | --- | --- |
| Left foot | Z | Step with the left foot |
| Right foot | X | Step with the right foot |
| Start | C | Choose, start |
| Select | V | Leave the game, back to the list |
| Arrow pads | Arrows | Choose; move in the football games and Strike the Wall; Up jumps or throws in the athletics events |

Choose a game with Up and Down, turn the page with Left and Right, press Start, and press it again for Single Player. Run by tapping the two feet in turn: the faster, the better, but not before the gun in the 100M Race. On the trampoline, press both together, let go and press again. Press Up just before the line, the bar or the hurdle to jump or throw.

The second half of the mat has no controls here, so **Player 1 VS Player 2** can be chosen but not played.

Tried so far: every one of the 25 games was started alone and each pad pressed in it; 100M Race was run, one or two attempts made in five other events and Trampoline played for some seconds. No other game was played to its end. Which foot pad is the left one is taken from the order in which the firmware reads them, not measured on a real mat.
