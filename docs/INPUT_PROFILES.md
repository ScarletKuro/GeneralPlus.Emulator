# Device profiles

Device profiles describe board wiring. The emulator core receives GPIO and peripheral signals without knowing game names. The keys and on-screen controls of the frontends drive the logical actions a profile wires up.

The desktop app reads `profiles/<family>/*.json` beside its executable (beside `GeneralPlus.app` on macOS) at startup. Edit those files or add your own, then restart. Unpacking a new version over an old one replaces the files it ships, so give your own profiles other names. If a file has a mistake, the app names it in the status line and uses its built-in copy of the shipped profiles, as it does when the folder is missing. Android and the browser have the profiles built in: edit the repository copies and rebuild.

To use profiles from another folder:

```powershell
dotnet run --project src/GeneralPlus.Player -c Release -- --profiles "D:\Emulator\profiles"
```

The loader identifies the cartridge from its boot header; a parallel ROM has none and is recognised by its SHA-1, the profile you select or, without a reference BIOS, valid reset and interrupt vectors. Automatic selection then matches the original dump's SHA-1 against `romSha1` in that family. For a dump no profile lists, the apps ask which device it is from before anything of it runs. They offer the profiles for its chip and cartridge type and an import; a file without a boot header or valid vectors is refused, as no board could start it. With a reference BIOS, a file without a header may also be a GPL951xx one, so those profiles are offered too. The developer tools do not ask: they use the default board for the chip and cartridge type, or else the first such board, and Replay and Debug print a warning.

A profile chosen by hand is remembered for that ROM only, so it cannot carry its hardware into another game. The player is asked again only when the chosen profile is gone. A choice made while the ROM was not recognised gives way to automatic selection once a profile lists that ROM, with a notice in the status line; one made over a recognised profile stays. Selecting a profile with different display, flash, motion hardware or board straps restarts firmware initialization while preserving flash and RTC state. Input-only changes apply immediately. A restored checkpoint with incompatible display dimensions/controller or motion hardware also starts firmware again instead of attaching an uninitialized screen to a running CPU.

## Importing profiles

Every app can add profiles without touching its files. In the device profile list, **Import…** adds one from a `.json` file, and **Save a copy** saves the selected profile as a file to edit or share. When a ROM does not open, for example because its board exchanges address lines, **Import profile…** beside the message adds a profile and opens the ROM again with it.

An imported profile is marked **Imported** and is kept apart from the installed ones, also when both have the same ID: both are listed, so an update of the installed profile stays visible. Automatic selection prefers an installed profile that lists the ROM's SHA-1 and uses an imported one only when none does. Of several imports that list the ROM, the first by ID is automatic, but a game keeps the import it was last played with until an installed profile lists it; `isDefault` has no effect in an imported profile. Importing a file with the ID of an earlier import replaces that import. The running game keeps its wiring until you apply the profile; a profile with other storage circuits is used once the ROM is opened again. The profile in use cannot be removed.

The JSON names no chip family. A profile without `cartridge` is for GPL951xx, and one with `rom` or `nand` for GPL162xx. One with `spi` is for the family of the open game, and for GPL951xx when no game is open, unless it is valid only for the other family.

The desktop and Android apps keep imports in `imported-profiles/<family>/` in their data folder, the browser in the site's local storage. An import that a later version cannot read is left out with a message at start; import a corrected file with the same ID to replace it.

## A simple board

Put each profile in a separate JSON file:

```json
{
  "id": "custom-board",
  "name": "Custom board",
  "isDefault": false,
  "romSha1": [],
  "buttons": {
    "A": [{ "port": "F", "bit": 13, "activeLow": true }],
    "B": [
      { "type": "powerKey" },
      { "port": "F", "bit": 14, "activeLow": true }
    ],
    "C": [{ "port": "F", "bit": 15, "activeLow": true }]
  },
  "labels": { "A": "Left", "B": "OK / Power", "C": "Right" },
  "help": {
    "start": "Hold OK / Power to switch the device on.",
    "controls": { "A": "Move left", "B": "Confirm; hold for power", "C": "Move right" }
  }
}
```

Each button has an array of signals, so a physical button can drive both a GPIO and the dedicated power input. Pressing the power key while the device sleeps resets the chip, but pins keep the level the board drives. Several buttons and directions may share `powerKey` when each also drives a GPIO of its own; the key is held until the last one is released. GPIO `type` defaults to `gpio`. A `touch` signal is a capacitive channel and takes only its number, `bit` 0–15; it cannot be combined with `touchScreen`. Ports are uppercase A–F, bits are 0–15, and `activeLow` is required. A `wireless` signal is a key of a [wireless handle](#accessories) and takes only its number, `bit` 0–9. An active-low signal is low while pressed and high while released; active-high signals behave oppositely.

Profiles support one to four primary buttons. Button IDs are case-sensitive alphanumeric strings. Buttons appear in ordinal ID order, which also defines their numeric replay slots. Keep existing IDs and ordering to preserve old replay scripts. Labels are optional and default to the button ID; a label may also name a wired joystick direction (`up`, `down`, `left`, `right`), such as Previous on a rocker. Optional `symbols`, keyed by button ID, provide physical markings such as `◀`, `✕` or `○` while labels retain readable action names. Profile IDs are case-insensitive, contain letters, digits or hyphens, and cannot be `auto`.

Each installed family needs a profile with `isDefault` set to true, which the developer tools use for dumps no profile lists; it may have one for each cartridge type. IDs and ROM fingerprints must be unique. `romSha1` is optional and contains only 40-character hexadecimal hashes; profiles contain no ROM bytes. Unknown properties, duplicate JSON properties, invalid signals and conflicting pin assignments are rejected with configuration errors.

Game controllers follow the button IDs: on boards with a joystick the first four go by their letters, on others A, B and C are the left, lower and right button. `controller` moves a board's buttons where that is wrong, keyed by button ID, each to `a`, `b`, `x`, `y`, `select`, `up`, `down`, `left` or `right`: `"controller": { "A": "left", "C": "right" }`. A button whose usual place went to another takes a free one of a, b, x and y. Everything else on the board takes its place by itself (`ControllerMap`).

`help` fills the **How to play** dialog of every frontend; each part is optional. `start` says how to get from opening the ROM to playing. `controls` says what a control does, by button ID or by the name of another control the board has: `directions`, `touch`, `microphone`, `shake`, `throw`, `jump`, `home`, `insert`, `depth`, `identity`, `accessory`, `card` or `link`; naming one the board lacks is an error, and controls left out show their usual purpose. `linked` says what to do in the game once two devices are linked, for the link dialog, and needs a `link`. `tips` and `missing` are lists of sentences: further advice, and what the real device does but the emulator does not. The dialog adds the names and keys of the controls, so leave keys out of the texts.

## Board configuration

The folder under the profiles root names the board's chip family: `gpl951xx/` or `gpl162xx/`, each with a default profile. Other folders are ignored. A custom directory without family folders may hold GPL951xx profiles directly. `cartridge` is the storage the board boots from: `spi` for GPL951xx, which may leave it out, and `nand`, `spi` or `rom` (parallel ROM) for GPL162xx, which must state it. On GPL162xx, the SPI flash uses B4 for chip select, or B3 when the chip's internal ROM starts the program, and occupies the SPI controller. For GPL162xx boards that have one, the `eeprom` object gives the `port` (`D` by default), its bit numbers for `clock` and `data`, and the `size` in bytes (256, 512, 1024 by default, or 2048). A new device's chip is erased; `factoryContents` gives the bytes at its start, in hexadecimal, for a game that refuses an erased chip. A ROM board can also declare `romBankPins`, up to four pins (`port` and `bit`) that drive the top address lines of a ROM larger than 8 MiB, lowest line first (the ROM's size and their number give parts of 8 or 16 MiB), and a `blinker`, an oscillator whose `output` pin toggles every `halfPeriod` milliseconds while the chip drives all its `stops` pins low; some firmware refuses to run without one. On other boards the ROM's address lines A18-A23 share pins D10-D15, and firmware chooses which of them are addresses: `romAddressPins` set to `true` declares that, in place of `romBankPins`. `swappedRomAddressLines` names two word address lines from 16 to 23, such as `[20, 21]` for A20 and A21, that the board exchanges between the chip and the ROM: a dump read from the ROM itself then has the parts they select in another order. `internalRom` set to `true` says that the board's boot mode pins leave the chip's internal ROM visible below the part of `0x8000`-`0xFFFF` that shows the external ROM; firmware that uses the vendor's 16 kHz speech decoder reads its tables there. A `challengeChip` is a protection chip that answers the firmware's questions; it names its `data` and `clock` pins and its two `mode` pins, lowest first. A `counterChip` counts for the firmware of a multi-game handheld on its `data`, `clock` and `ready` pins. Controls are limited to GPIO buttons and directions on ports A-D. Live profile changes must preserve the EEPROM wiring, the bank and address pins, the exchanged address lines, the internal ROM, the blinker, the challenge chip, the counter chip and the external LCD.

Profiles can also declare `display` (`externalLcd`, `lcdBusWidth`, for an external LCD its panel `width` and `height`, and `rotation`, the degrees 0, 90, 180 or 270 the board turns a panel mounted on its side clockwise), `flash` (`manufacturerId`, `memoryType`), `portDefaults` (GPIO port names mapped to 16-bit idle values), `dumpedSave` (`offset` and `length` in bytes, whole 4 KiB sectors: where the images in `romSha1` hold their previous owner's save, which a game opened without a save starts with erased; an optional `romSha1` of its own limits it to some of those images; the image file never changes), and `directions` (left/right/up/down signal arrays: all four for a joystick, or one axis, up and down or left and right, for a rocker, which the touch interface and desktop show as its two labelled ends). The internal display takes its size from the TFT controller the game programs, starting at 128×128 until it does; omitted settings keep the default flash identity and high idle inputs. Flash density follows the ROM size.

Standalone joystick directions need no finger-contact action. The frontends display a direction pad and accept the configured direction keys. `portDefaults` supplies board straps and unused-input levels; releasing buttons preserves those defaults. `externalLcd` selects the I80 RGB565 controller for CPU-fed display boards. `lcdBusWidth` is the number of data lines the panel is wired to: 16 (the default; one transfer per pixel) or 8 (two transfers per pixel, high byte first, the panel reading the low byte of each). The firmware's pixel loop shows which: an 8-bit board latches `colour >> 8` and then the colour. The shipped arcade profiles demonstrate these settings. A GPL162xx board can have an external LCD beside a serial flash: a controller with registers, always 320 × 240 pixels with an `lcdBusWidth` of 8.

`display.syncPin` optionally connects vertical blank to a GPIO signal, for example `{ "port": "A", "bit": 0, "activeLow": false }`. The pin follows the emulated display clock rather than host UI timing. It must not also be assigned to a button or accessory. Board straps and inactive input levels survive a processor reset, including a dedicated power-key restart.

CPU timing is core hardware behavior and cannot be selected by a device profile. Firmware selects clock sources/dividers through the chip registers. All profiles use the shared documented µ'nSP 2.0 timing model; see [CPU](CPU.md) for its provenance and limits.

## Accessories

`trainLevers` wires independent three-position train handles beside four buttons. The two signals in each of `brake` and `power` correspond to the middle and bottom notches, in that order. The top notch opens both contacts. Tapping or dragging sets an absolute notch. A key press moves one step and releasing it leaves the handle in place.

`steeringWheel` set to `true` draws the contacts of `directions` `left` and `right` as a wheel that is dragged; they close when it is turned far. A wheel's contacts cannot be `wireless` signals. `gearLever` adds a lever beside it: `notches` lists three from top to bottom, each with a `name` and its `signals`. One notch has no signals, and the lever starts there. Up and Down move it by one notch.

`lever` defines a spring-return control with `left` and `right` GPIO signal arrays, `leftLabel`, `rightLabel` and `travelDegrees` (default 35). Mouse/touch dragging holds one contact until released; Left/Right keys do the same. The handle rests downward (270° in mathematical circle coordinates), with bounded travel on either side. It sends held contacts rather than encoder pulses. Both directions held together resolve to neutral. The lever is available on desktop and in the shared browser/Android interface.

`straw` defines a drinking straw standing in the device, with `left`, `right` and `push` GPIO signal arrays. Dragging it sideways, or Left/Right, stirs; dragging it down, or the Down key, pushes, also while it leans. Firmware can take both sides for the same contact and count a stir only when it closes, so a change of sides always passes the middle: each position is shown for 1/20 second (`StrawInput`), and stirring faster than that drops its oldest swings. The replay actions are `direction.left`, `direction.right` and `direction.down`.

The shipped profiles provide complete examples:

- `punirunes.json` and `punirunes-sanrio.json`: `finger.contact` is a signal array; `finger.directions` maps `left`, `right`, `up` and `down` to signal arrays, the contacts under the sides of the soft pad the finger presses. The frontends draw it as a small touchpad: pressing the middle closes all four contacts, and rubbing leans it the way the finger moves. The contact stays for half a second after the finger lifts, since firmware misses a shorter visit.
- `tamagotchi-smart.json`: `touchScreen.channels` lists four distinct capacitive channels (0–15), ordered upper-left, upper-right, lower-left, lower-right. A single mouse or finger contact on the game display supplies region transitions; letterboxing is excluded. `touch.region` records regions 1–4, or 0 to lift. Fast pointer transitions are queued with a minimum six-frame dwell (200 ms) so scans and firmware debounce can see them. The queue holds at most one gesture (four changes: a swipe across the other three regions, then the lift); faster input drops its oldest changes, so touch never keeps going after the player stops. This is a host gesture setting, not physical calibration. The firmware interprets swipes, holds and repeats; the host does not reverse swipe directions or change menu values. Only Home is a physical button. The independent `microphone.level` is 30000: hold B or the Mic button to simulate your voice in Call mode. Its `motionContact` drives A0 via the movement controls described below. Linking and external card loading remain unsupported.
- `monster-ball.json`: `microphone.level` is a nonzero signed 16-bit ADC sample. Releasing input restores silence. Alternatively, `microphone.signals` supplies GPIO signals from an external sound detector, as in `fuwatcho-uncho.json`. Tap or hold the **B key** or the on-screen microphone button on desktop, browser and Android; the button shows a microphone icon, since profile buttons use letters such as B. The microphone can coexist with an accessory controller.
- `kenshi-no-michi.json`: `sword.identityPins` and `sword.encoderPins` each contain two GPIO signals, least significant bit first. `identities` contains up to three names and their two-bit values (1–3). `maximumDepth`, `transitionsPerSecond`, `entryFrames` and the four quadrature `phases` configure the sensor. All frontends draw the chosen sword at the device's right side in its `handle`, `wrap`, `blade` and optional `guard` colours (`#RRGGBB`): it is dragged in and out, or moved with the Left and Right keys, and stays where it is left, because the firmware uses its depth as a position. V or Thrust holds it all the way in. Choosing another sword pulls the last one out first.
- `monster-ball-mecha-nage.json`: `motion` connects an SH3001 through GPIO-driven I²C using `clock`, `data` and an optional seven-bit `address` (default 54). Clock/data GPIO signals describe raw pins and require `activeLow: false`. The frontends hold the device upright, so gravity acts along X, with Y to the player's right and Z away from them. Arrow keys or the joystick say where the hand holds it: every change of direction is a movement that speeds up and slows down again, and a hand held at a side turns around there. `motion.shake` (B), `motion.throw` (N) and `motion.jump` (J) are timed gestures. All of them only change what the sensor measures, not game RAM.
- `punirunes-punistarz.json`: `motion` with `sensor` `da217` and no `clock` or `data` puts the sensor on the chip's I²C controller; `sensor` defaults to `sh3001`. `flip` describes a device played both ways up: upside down, the finger reaches a hard button, whose `contact` senses the finger and whose `press` is the button itself, and `swap` names two buttons whose places change with the way the player holds it. `flip` needs both `finger` and `motion`. The frontends then show the hard button in the touchpad's place (V), a tilt bar (Q and E, `motion.tilt`), Shake (B) and Turn over (F, `motion.flip`). The finger contact closes a quarter of a second before the press and stays for a second after it, since firmware ignores a press without a finger it has already noticed.
- `sumikko-gacha.json`: `rotary.pins` supplies quadrature contacts. The frontends show it as a ring with a dot for every click and a fixed indicator on top. The firmware moves one step for every four contact changes, in either direction, so the handle always moves by whole clicks (`transitionsPerDetent`, 4 here; 1, the default, lets an encoder rest anywhere). Turned slowly, the ring clicks into each dot as it nears the indicator; turned fast it runs free, and let go it rolls on to the nearest dot. A turning key makes one click for the press and then `detentsPerSecond` (4 here) while held. `transitionsPerSecond` is how fast the contacts change within a click: at 120 the firmware counts every one, at 240 it misses some. `detentsPerRevolution` (5) follows the real handle's five sectors. The [official guide](https://www.takaratomy.co.jp/support/manual/items/4904810946786_すみっコぐらし%E3%80%80すみっコガチャ_遊び方説明書.pdf) uses both directions for gathering/DIY (page 8) and slow/fast rotation for fishing (page 11).
- `sumikko-friend.json`: `motion` with `sensor` `lis3dh`, and `lean` for a device that the directions tilt in front of the player instead of moving it in the hand. `right`, `top` and `front` name the sensor axis that points out of each side (`x`, `-y` and so on; they must fit a right-handed sensor), and `restDegrees` (0–60) is how far the top leans back at rest. A direction leans it 45 degrees from there, and up lays it flat. The shake runs from top to bottom, `motion.flip` turns it upside down in the player's hands, the screen still facing them, and it cannot be thrown. `swap` (`sumikko-dx.json`) names two side buttons that the firmware reads the other way round once the device is upside down. Its `selector` with `shape` `cover` draws covers instead of jewels (`gem`, the default).
- `gpl162xx/bikini-bottom-500.json`: a steering wheel. `lean.wheelDegrees` (30–90) is how far Left and Right turn it while held; the frontends show a wheel that is dragged for anything less and pulled down for a shake; a wheel is only turned, so it has no Turn over and no other directions. `directions` may still name buttons for left and right, which are then pressed as well. `motion` with `sensor` `bma150` is on the SPI controller, and `motionSelect` is the pin that selects it while low. `externalRam` gives the bytes of RAM next to a parallel ROM, a power of two up to 8 MiB.
- `gpl162xx/power-rangers-force-in-time.json`: a sword that is held upright and swung. `lean.aimButton` names the button that aims with it: while that is held, Left and Right lean the sword, which stays where they leave it; otherwise the four `directions` are only buttons on its hilt. `motion.swing` (W, A, S, D) draws the sword back, sweeps it to a side and stops it, in a quarter of a second. Firmware looks at the whole movement: without the drawing back it takes the sweep for the end of the movement before. `motion.hold` (R) spins it. The frontends show a pad with a sword, where a flick swings and a circle spins, and put the aim button above it and the other buttons above the direction control, since one thumb holds a button while the other swings. It cannot be thrown or turned over.
- `design-palette.json`: four buttons on port B and a `selector` for the Kiratto Jewel, whose four contacts (B5-B7 and F8, active low) carry one of 15 patterns the firmware looks up; each choice names the jewel's character, its `detail` the design part it unlocks, and its `color` draws its gem. `display.rotation` 270 turns the sideways 320×240 panel upright.
- `mocchifuwa-pet.json`: one button with two signals, because the firmware reacts to the ears only when both of their contacts close.
- `puni-tapi-chan.json`: a `straw` on port B, whose side contacts B1 and B2 close high and whose push B4 closes low. The firmware joins B1 and B2 into one stir signal.
- `sumikko-catch.json`: `selector` supplies GPIO identity `pins` and named `choices`: None, Arm, Food and Hand (0/1/2/3). Its optional `encoder` adds two quadrature `pins`, `phases`, `maximumPosition`, `transitionsPerSecond` and `entryFrames`. All frontends draw the chosen stick over its slot, in the choice's `color`: it is dragged in and out, or moved with the Down and Up keys, and stays where it is left. Choosing another stick pulls the last one out at the encoder's rate and leaves the slot empty for `entryFrames` before the next goes in, because the firmware accepts a new stick only after an empty slot. Choosing the same stick again puts it away. Two-position switches use a toggle button (F) on all frontends, such as the cover in `pixel-stars-dreamhouse.json` and the lid in `monster-ball.json`. Their optional `releasedBy` names a button whose press puts the switch back to its first choice, as the catch of that lid does. Larger selections, up to one choice per contact pattern, show as an accessory slot, which shows what is set and opens a panel of tiles. A choice can add a `detail` line and a `#RRGGBB` `color`, drawn as a gem. Their position persists when held inputs are released and starts at the first choice when a session opens or restarts.
- `gpl162xx/3-in-1-smart-sports.json`: `wirelessHandle.receiver` is the GPIO pin of a receiver, and the buttons, directions and selector pins are `wireless` signals: bits of the word the handle sends while anything is held, and a few times after a change. The selector's choices name a `shape` (`bat`, `racket` or `club`), which the frontends draw as the piece on the handle.
- `gpl162xx/fun-2-learn-smart-fit-park.json`: `footMat.pads` are the twelve contacts of a mat from left to right, and `home` its button. The player stands on the four in the middle. Up runs and Down walks while held, Left and Right jump to that side and step back, J jumps on the spot and H presses Home. How long each foot stays down is assumed.

`link` describes a link to another device of the same kind, by sound or by infrared light. For sound, on GPL951xx boards, `timer` (A-D, default B) is the timer whose PWM output drives the speaker, and `level` (1-32767, default 12000) is the peak microphone sample of a received tone. A host joins two devices with an `ILinkPort` on each (`LinkPortFactory` picks the kind) and an `ILinkTransport` between them; `SoundLinkPort` sends the speaker's tone changes in emulated time and turns the other device's tones into microphone samples, so the firmware runs its own protocol. `tamagotchi-smart.json` and `punirunes-punitomo.json` use timer B. Each poll also sends the machine's emulated time; a host must not run a frame while `ILinkPort.AheadOfPeer` is true. The firmware times its protocol in emulated time, so the faster device waits for the slower one and both run at its pace while linked: two Tamagotchi Smart firmwares complete a link with one device at 70% speed. Two linked Tamagotchi Smart firmwares complete the exchange (Talk and Listen, then both pets meet); the Link button appears when the host has a way to link the board (`IEmulatorHost.LinkMethodsFor`).

For infrared, on GPL162xx boards, `link.infrared` names two different pins: `led` drives the LED and `receiver` is low while light is detected. The firmware makes the carrier itself by switching the LED about 76,000 times a second; `InfraredCarrier` turns that into light on and off, and `InfraredLinkPort` sends only those changes. The answer to a message must come within milliseconds of emulated time, sooner than a packet travels, so the port keeps one time scale for both devices: a program that reads its receiver waits while the other device is sending, and after its own message until an answer could have come. In the dark both run freely. Afterwards the host catches up, so an exchange over a slow connection costs smoothness before speed. `behero.json` is the example.

`motionContact` supplies independent GPIO `signals` and a maximum `pulsesPerSecond` (1–30). Movement intensity becomes contact pulses in emulated time, using the existing GPIO interrupt path. `motion.activity` takes 0–1000; `motion.hold` takes 0/1 and shares input slot 9. Hold R or the Shake button for continuous movement. Device-motion readings stay off until the player turns on Use phone motion in the options, which is shown for boards with a motion contact or a motion sensor, so carrying or holding the device does not count as movement; browsers request access then where permission is needed. The choice is remembered and applies when the next such board opens. Android uses its native gyroscope and accelerometer. Both ignore small sensor noise and stale samples; unavailable or denied sensors leave manual controls available. Host intensity and the eight-pulse/second cap are control settings, not measured physical calibration. The [browser API](https://developer.mozilla.org/en-US/docs/Web/API/DeviceMotionEvent) reports rotation in degrees/second and acceleration in m/s²; [MAUI sensors](https://learn.microsoft.com/en-us/dotnet/maui/platform-integration/device/sensors) supply the native readings.

On boards with a motion sensor the same option feeds the phone's acceleration and rotation to the emulated sensor (`PhoneMotion`, `PhoneHold`), so the firmware recognises the gestures itself. The axes follow the picture, the hold at the moment of turning it on becomes the device's resting position, and on-screen gestures take over while they run. `motion.phone` 1 takes the current hold as straight; 0 stops following.

Sword movement and sensor timing remain implemented in C#. JSON supplies wiring and parameters. A profile has at most one special control besides its buttons (`HandheldControls.Kind`): a joystick map, touch screen, lever, straw, finger, sword, motion sensor, rotary handle, foot mat or selector. A selector also goes with `lean` and with plain `directions`. The microphone, movement contact, link and card slot are add-ons that combine with any of them. Finger and sword profiles reserve the fourth input slot for their accessory and therefore allow at most three primary buttons; `HandheldControls.SlotAction` maps every input slot to its action.

The Fuwatcho Uncho sound detector drives active-high F15, sampled by firmware at `0x03fa4a`; it does not use the dedicated microphone ADC. Matched minigame replays counted eight calls while the simulated microphone was held, versus zero with silence. Its ordinary buttons are active-low B5 (Confirm) and B6 (Cancel). The lever uses active-low B3 for left/large flush and B4 for right/small flush. Replays confirm Right advances through the minigame list and Left returns to the previous entry. The 35° visual lever travel comes from the user's device description.

## Removable cards

`barcodeReader` declares a reader for printed cards and the cards the game knows, in sets (`gpl162xx/behero.json`):

```json
"barcodeReader": {
  "name": "Card",
  "note": "Swipe while the equipment page is open.",
  "signal": { "port": "B", "bit": 8, "activeLow": true },
  "enable": { "port": "B", "bit": 7, "activeLow": true },
  "items": ["Helmet", "Weapon"],
  "stats": ["Attack", "Speed"],
  "kinds": [{ "name": "Knight", "color": "#5AA9FF", "power": "Stun" }],
  "sets": [
    { "name": "the Tortoise", "kind": "Knight", "age": "Lost", "cards": [
      { "number": 73, "name": "Sallet", "stats": [5, 0], "ownAgeStats": [6, 1] },
      { "number": 90, "name": "Sword", "stats": [4, 0], "ownAgeStats": [5, 2] }
    ] }
  ]
}
```

`signal` is active over a dark bar. `enable` is the output with which the game switches the reader on; the interfaces offer a swipe only then. Without it the reader is always on. Each set belongs to one of the `kinds` and has one card per entry of `items`, in that order; a card's full name is its `name`, "of" and the set's. Without `items` every card stands alone: each set then holds one card without a `name` and gives the card its own (`gpl162xx/disney-princess-dress-mania-tv.json`). `stats` name what the numbers of a card count, `ownAgeStats` are its numbers in the set's own `age`; stats, ages and a kind's `power` are optional. `note` says when the game takes a card and is shown beside the swipe button. The interfaces search full names and numbers and filter by kind and age.

`symbology` is how a number is printed. `digits`, the default, is six digits of an EAN barcode with a check digit, for numbers from 1 to 9999. `wideNarrow` is six bits, lowest first, each a wide bar and a narrow space for one or the reverse for zero, for numbers from 1 to 127: from 64 on, the card has the short lead-out and carries the number less 64.

The `barcode.swipe` action takes one of these numbers. The interfaces ignore a swipe while the previous card is still passing; in a scenario it is an error. The reader needs a machine that samples its inputs during a frame (`ITimedInputMachine`).

`nfcReader` declares an NFC reader on the external SPI bus, the contact a card closes in its slot, and the cards the game knows (`gpl951xx/scsa-d-ark.json`):

```json
"nfcReader": {
  "chipSelect": { "port": "C", "bit": 12, "activeLow": true },
  "contact": { "port": "B", "bit": 2, "activeLow": true },
  "cards": [
    { "number": 9, "name": "Training Grips", "printedName": "トレーニングギプス", "kind": "Items", "included": true }
  ]
}
```

The interfaces search both names, filter by `kind` and list `included` cards, those that came with the device, first. The `nfc.slash` action takes the card number: the card stays in the slot for half a second. `NfcCardMaker` makes the cards from the secrets in the player's own ROM, which the repository does not contain; the firmware checks them as it does real ones. A board cannot have both a reader and a `cardSlot`, which share the bus.

`cardSlot` declares external SPI flash wiring and a UI label, for example:

```json
"cardSlot": {
  "name": "TamaSma Card",
  "chipSelect": { "port": "C", "bit": 12, "activeLow": true },
  "signatures": [{ "offset": 16, "text": "BANDAINTPD_0_0_0" }, { "offset": 32, "text": "TAMASUMA_TIM0000" }]
}
```

Card binaries remain separate from profiles. `signatures` lists header texts (printable ASCII, within the 4 KiB header) that identify the slot's card images; at least one is required. Import validates the sector count, those signatures, header MD5, payload word checksum and package bounds. Supported capacities are powers of two from 128 KiB to 4 MiB; the local official and translated set contains 128 KiB, 1 MiB and 2 MiB images. The layout follows the [published card format](https://zenzoa.com/pocketfriends/tama-smart/data-format.html); [smartypants](https://github.com/zenzoa/smartypants) is a useful independent inspection tool.

For profiles with a slot, the card icon offers Insert or Replace, a saved card and Eject; the firmware runs its own download and pairing. Imported cards live in a local library; see [save format](SAVE_FORMAT.md) for how sessions and the library share them.
