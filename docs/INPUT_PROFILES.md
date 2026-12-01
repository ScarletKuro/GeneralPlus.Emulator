# Device profiles and keyboard bindings

Device profiles describe board wiring. Keyboard bindings connect PC keys to logical actions independently of that wiring. The emulator core receives GPIO and peripheral signals without knowing game names.

The desktop application loads `profiles/*.json` and `bindings.json` beside its executable at startup. Building or publishing copies the repository's configuration files there. Edit the repository copies when developing, or the files beside the executable when using a published build. Restart to apply changes.

You can keep your own configuration elsewhere:

```powershell
dotnet run --project src/GeneralPlus.Desktop -c Release -- --profiles "D:\Emulator\profiles" --bindings "D:\Emulator\bindings.json" --controls custom-board
```

`--controls` accepts a profile's `id`, or `auto`. The Controls menu lists every loaded profile. Automatic selection matches the complete ROM's SHA1 against `romSha1`; otherwise it selects the single profile marked `isDefault`. The shipped fallback is Chiikawa, preserving the previous behavior. Select another profile manually for an unrecognized image revision.

Opening a different ROM returns selection to Automatic, so a manual override for the previous device cannot carry its hardware into the new game. Changing the boot mode for the same ROM preserves its selection. Selecting a profile with different display, flash, CPU timing, motion hardware or board straps restarts firmware initialization while preserving flash and RTC state. Input-only changes apply immediately. A restored checkpoint with incompatible display dimensions/controller or motion hardware also starts firmware again instead of attaching an uninitialized screen to a running CPU.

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
  "help": "Hold confirm to power on."
}
```

Each button has an array of signals, so a physical button can drive both a GPIO and the dedicated power input. Signals apply in array order; put `powerKey` before GPIO signals when pressing it may reset the hardware. GPIO `type` defaults to `gpio`. Ports are uppercase A–F, bits are 0–15, and `activeLow` is required. An active-low signal is low while pressed and high while released; active-high signals behave oppositely.

Profiles support one to four primary buttons. Button IDs are case-sensitive alphanumeric strings. Buttons appear in ordinal ID order, which also defines their numeric replay slots. Keep existing IDs and ordering to preserve old replay scripts. Labels are optional and default to the button ID. Profile IDs are case-insensitive, contain letters, digits or hyphens, and cannot be `auto`.

Exactly one loaded profile must set `isDefault` to true. IDs and ROM fingerprints must be unique. `romSha1` is optional and contains only 40-character hexadecimal hashes; profiles contain no ROM bytes. Unknown properties, duplicate JSON properties, invalid signals and conflicting pin assignments are rejected with configuration errors.

## Keyboard bindings

The keyboard map connects logical actions to arrays of keys:

```json
{
  "keyboard": {
    "button.A": ["Z", "Q"],
    "button.B": ["X"],
    "button.C": ["C"],
    "app.pause": ["Space"],
    "app.save": ["Control+S"],
    "app.openRom": ["Control+O"],
    "app.exit": ["Escape"]
  }
}
```

Use Windows Forms key names such as `Up`, `D1`, `Escape` or `F5`. Modifiers are `Control` (or `Ctrl`), `Shift` and `Alt`, for example `Control+Shift+S`. Use an empty array or omit an action to leave it unbound. Multiple keys can hold the same button; releasing one preserves another held key. A key may serve multiple actions, so avoid assigning competing actions supported by the same device.

Available actions:

| Actions | Purpose |
| --- | --- |
| `button.<ID>` | A primary button declared by the selected profile |
| `finger.contact` | Finger contact |
| `direction.left`, `direction.right`, `direction.up`, `direction.down` | Joystick or finger directions |
| `microphone` | Hold the configured microphone level; release for silence |
| `sword.hold` | Insert while held, withdraw on release |
| `sword.increase`, `sword.decrease` | Adjust target insertion depth |
| `sword.select.1`, `.2`, `.3` | Select a configured sword identity while withdrawn |
| `app.pause`, `app.save`, `app.coldBoot`, `app.mute`, `app.openRom`, `app.exit` | Desktop commands |

Accessory actions apply only when the selected profile supports them. Button captions and the Open ROM menu shortcut reflect configured keys. Mouse controls remain available.

## Board configuration

Profiles can also declare `display` (`width`, `height`, `externalLcd`), `flash` (`manufacturerId`, `memoryType`), `portDefaults` (GPIO port names mapped to 16-bit idle values), and `directions` (left/right/up/down signal arrays). Omitted settings preserve the original 128×128 display, default flash identity and high idle inputs. Flash density follows the ROM size.

Standalone joystick directions need no finger-contact action. The frontend displays a mouse joystick and accepts the configured direction keys. `portDefaults` supplies board straps and unused-input levels; releasing buttons preserves those defaults. `externalLcd` selects the I80 RGB565 controller for CPU-fed display boards. The shipped arcade profiles demonstrate these settings.

`display.syncPin` optionally connects vertical blank to a GPIO signal, for example `{ "port": "A", "bit": 0, "activeLow": false }`. The pin follows the emulated display clock rather than host UI timing. It must not also be assigned to a button or accessory. Board straps and inactive input levels survive a processor reset, including a dedicated power-key restart.

`cpuTiming` defaults to `Reference`, preserving the C++ interpreter's instruction costs. `PipelinedEstimate` estimates the faster µ'nSP 2.0 pipeline by halving those costs, rounded upward to at least one cycle. It changes CPU throughput against the existing peripheral clock, without changing audio or RTC rates. This is an explicit approximation, not a measured per-opcode timing table. It currently enables Dig Dug's rendering and input processing to fit between display interrupts. The setting belongs to board configuration and is reapplied when loading a checkpoint; it does not change the save format.

## Accessories

The shipped profiles provide complete examples:

- `punirunes.json`: `finger.contact` is a signal array; `finger.directions` maps `left`, `right`, `up` and `down` to signal arrays.
- `monster-ball.json`: `microphone.level` is a nonzero signed 16-bit ADC sample. Releasing input restores silence.
- `kenshi-no-michi.json`: `sword.identityPins` and `sword.encoderPins` each contain two GPIO signals, least significant bit first. `identities` contains up to three names and their two-bit values (1–3). `maximumDepth`, `transitionsPerSecond`, `entryFrames` and the four quadrature `phases` configure the sensor.
- `monster-ball-mecha-nage.json`: `motion` connects an SH3001 through GPIO-driven I²C using `clock`, `data` and an optional seven-bit `address` (default 54). Clock/data GPIO signals describe raw pins and require `activeLow: false`. Arrow keys or the pad tilt the sensor; `motion.shake` (B) and `motion.throw` (N) generate approximate sample sequences. These are host gestures, not game RAM changes.
- `sumikko-gacha.json`: `rotary.pins` supplies the two contacts of a quadrature encoder, and `transitionsPerSecond` defaults to 120. Left and Right turn in opposite directions; release to stop. The physical Gacha firmware accepts the leftward direction for its handle.
- `sumikko-catch.json`: `selector` supplies a display name, GPIO identity `pins`, and up to four named `choices` with integer contact values. The first choice must use value zero. The dropdown or `selector.select.0`–`.3` actions (0/1/2/3) selects contacts that survive CPU resets. Tool names remain generic while their physical identities and interaction details are being checked.

Sword movement and sensor timing remain implemented in C#. JSON supplies wiring and parameters. The current desktop layout supports one accessory controller per profile. Finger and sword profiles reserve the fourth replay input slot for their accessory and therefore allow at most three primary buttons. Motion, rotary and selector profiles also reserve the direction pad when applicable and cannot combine with a separate joystick map.
