# Architecture

A map of the emulator: which project owns what, how a frame runs, and where
the details are documented. It describes boundaries and data flow, which change
rarely; lists, measurements and status belong in the topic documents linked at
the end.

## Projects

```mermaid
flowchart BT
    core["GeneralPlus.Core<br/>machine, CPU, bus, peripherals,<br/>video, audio, saves"]
    devices["GeneralPlus.Devices<br/>device profiles, input wiring"]
    diagnostics["GeneralPlus.Diagnostics<br/>sessions, traces, scenarios,<br/>debugger, graphics and sound inspectors,<br/>disassembler"]
    compilation["GeneralPlus.Compilation<br/>block translator"]
    wasm["GeneralPlus.Compilation.Wasm"]
    il["GeneralPlus.Compilation.IL"]
    hosting["GeneralPlus.Hosting<br/>host contract, in-process host"]
    ui["GeneralPlus.Interface<br/>shared Razor interface"]
    web["GeneralPlus.Web<br/>browser host"]
    mobile["GeneralPlus.Mobile<br/>Android app"]
    player["GeneralPlus.Player<br/>desktop app"]
    tools["tool/*<br/>Replay, Debug, RuntimeBench, CompilationCheck, ..."]
    devices --> core
    diagnostics --> devices
    compilation --> core
    wasm --> compilation
    il --> compilation
    hosting --> devices
    ui --> hosting
    web --> ui
    mobile --> ui
    mobile --> il
    player --> hosting
    player --> il
    web --> wasm
    web --> devices
    tools --> diagnostics
    tools -.-> ui
    tools -.-> wasm
    tools -.-> il
```

Arrows are project references. Tools reference what they exercise; the
compilation checks use the backends directly and the interface preview shows the shared
interface without a machine (dashed).

| Project | Owns | Does not know |
| --- | --- | --- |
| `GeneralPlus.Core` | The GPL951xx machine and experimental GPL162xx NAND boot, shared CPU, memory bus, registers and peripherals, video rendering, sound, SPI flash, RTC, checkpoints and the save container. The compiler contract (`Cpu/Compilation/`). | Games, device boards, frontends, code formats. |
| `GeneralPlus.Devices` | Device profiles (`profiles/<chip family>/*.json`): display, flash, board straps, which GPIO pins, ADC channels and sensors buttons and controls drive. Turns logical inputs into hardware signals. Validates expansion-card images and manages their local library through host-provided storage. | How a host reads its keyboard or touch screen. |
| `GeneralPlus.Diagnostics` | Read-only sessions for tools, per-second traces, input scenarios, the debugger, graphics and sound inspectors and disassembler. | Any frontend. |
| `GeneralPlus.Compilation`, `.Wasm`, `.IL` | Compiling hot guest code: one translator, two backends ([Recompiler](RECOMPILER.md)). | Core internals: they use the public contract only. |
| `GeneralPlus.Hosting` | What every player-facing app shares without a UI framework: the host contract (`IEmulatorHost`, `IEmulatorEvents`), the interface's state (`EmulatorClient`) and default keys, and `LocalEmulatorHost`, which runs the machine on its own thread in the app's process with saves, cards and links. | Razor, platforms and code formats: an app supplies picture (`IVideoOutput`), sound (`IAudioOutput`), profiles, export and the compiler. |
| `GeneralPlus.Interface` | The player-facing interface as a Razor class library: `EmulatorApp`, touch controls, options, styles and the page script for input (`interface.js`). It sends commands through `EmulatorClient` and shows the state it holds. | The machine and where it runs. |
| `GeneralPlus.Web` | The browser host: the emulation worker and its audio, behind `IEmulatorHost` (`WebEmulatorHost`, `page.js`). | Interface layout; it uses the shared one. |
| `GeneralPlus.Mobile` | The Android app (MAUI Blazor Hybrid on CoreCLR): the shared interface in a WebView over a native game surface, with `AndroidEmulatorHost` (a `LocalEmulatorHost`) running the machine in-process. It needs MAUI's Android workload, so the solution lists it but solution builds (`verify.ps1`) skip it; build it in the IDE or directly. | Interface layout. |
| `GeneralPlus.Player` | The desktop app for Windows, Linux and macOS (Avalonia): the shared interface's design as native controls, bound to `EmulatorClient`, with `PlayerHost` (a `LocalEmulatorHost`) running the machine in-process and SDL playing the sound. | Razor. |
| `tool/*` | Command-line utilities for development: replays, debugging, benchmarks, compilation checks, save migration, the interface preview. | |
| `tool/GeneralPlus.Ghidra` | The CPU as a Ghidra processor module. It shares no code with the emulator, which only checks it (`GeneralPlus.GhidraCheck`). | |
| `tests/*`, `GeneralPlus.Benchmarks` | Core and Devices own their xUnit regression suites and optional ROM replays. Both link fixtures from `tests/Shared`. BenchmarkDotNet runs the micro-benchmarks. | |

Core references nothing in the solution. Everything game- or board-specific
lives in profiles and is handed to Core as generic hardware signals, so Core
code never names a game.

The model has three layers: the µ'nSP 2.0 CPU (`Core/Cpu`, the only
instruction-set level implemented), a chip family built around it and the boards
that use the chip. The profile folder identifies the family (`ChipFamily`) the wiring fits; the profile
states which storage (`CartridgeFormat`) its cartridge uses. A boot header names both
(`CartridgeHeader`), and a board takes a cartridge only when both agree.
Desktop, browser and Android call `IMachine.RunFrame` at 30 Hz. `IMachine` also
gives them the picture, sound, GPIO inputs, CPU and counters of any chip. A chip
that samples its pins during a frame implements `ITimedInputMachine`, which is all a
barcode swipe needs; both chips do. One that also has a microphone, touch channels,
motion sensor and power key implements `IAccessoryMachine`, which the other accessory
models use; only `Gpl951xx` does so far. Each chip owns its
execution loop, memory accesses and interrupt scheduling. The GPL951xx hands its CPU an
`UnspMemoryLayout`: where RAM, the boot ROM, the flash window and the reset
vector lie, which the interpreter, block decoder, loop analysis and compiled
code take instead of fixed addresses. `LoopFastForward` (`Core/Machine`) records
and skips wait loops for any chip; the chip derives from it to state its next edge,
which register accesses may repeat and its latched I/O ports (`LatchedPort`: data
register, output latch, key-change latch), so the loop analysis knows no port layout. Shipped profiles and
chip-specific documents live in one folder per family (`gpl951xx/` and `gpl162xx/`
under `profiles/` and `docs/`); the CPU is documented once, in [CPU](CPU.md).

Core's folders follow who owns the code, each its own namespace:

| Folder | Holds |
| --- | --- |
| `Cpu/` | The µ'nSP 2.0 core and the compiler contract; knows no chip. |
| `Machine/` | Chip-independent machine plumbing: the contracts hosts and accessories use (`IMachine`, `IInputPins`, `IAccessoryMachine`, and `ITimedInputMachine` for inputs that change within a frame), the audio output format (`PcmFormat`), the register map and its timing, register handlers, bus observers. |
| `Peripherals`: `Video`, `Sound`, `Dma`, `Timers` | On-chip blocks that several GeneralPlus chips share: the video renderer and horizontal blank interrupt, the SPG sound engine, the system DMA controller, the timer and timebase clock selection, and the random number generator. |
| `External/` | Parts a board attaches outside the chip: SPI NOR flash, small-page NAND, serial EEPROM, the SH3001 and DA217 motion sensors, I²C slaves, the I80 LCD controller. |
| `Chips/Gpl951/` | One chip's integration (named apart from its `Gpl951xx` class so the namespace and type never collide): `Gpl951xx` and its partial files, its bus and register declarations, memory layout, boot, RTC and SPI flash controller. |
| `Chips/Gpl162/` | The experimental GPL162xx: NAND and ROM boot, word bus with its bank window, register declarations, GPIO, timers, interrupts, sound output and video integration. |
| `Storage/` | Save container, session archive and persistent sessions. |

A new chip family gets its own `Chips/<family>/` folder and reuses `Cpu`,
`Machine`, `Peripherals` and `External`; chips never reference each other.
The shared renderer has one deliberate exception to that direction: it can read
graphics straight from the GPL951xx `MemoryBus`, because a delegate call per
graphics word is costly under WebAssembly. The GPL162xx uses the delegate path,
with extended map pointers and four tile pages.

Game controllers are read by each frontend (SDL on desktop, the Gamepad API in the browser, the activity's events on Android) and reported to `EmulatorClient.OnController` as one `ControllerState`. `ControllerMap` gives every button the key code it stands for, so a controller drives the same controls as the keyboard.

In `GeneralPlus.Devices`, `Profiles/` holds the complete board schema. `Inputs/` implements controls and accessory behavior, `Cards/` manages card images and storage, and `Link/` contains the port and its transports.

`DeviceSession` in `GeneralPlus.Devices/Sessions/` opens the machine for a board.
The catalog identifies the original dump before decoding. File-backed sessions
use one `CartridgeFile` for identification and boot. In-memory hosts can resolve
the controls before retiring a running session. The boot header tells the cartridge type:
a plain or scrambled SPI header, or the word-swapped small-page NAND signature. The
board profile then selects the chip. The reference BIOS can also accept headerless
SPI images. A parallel ROM has no header either: its SHA-1, the selected profile or
its reset and interrupt vectors identify it. SHA-1 matches board wiring among the profiles for that cartridge type.
GPL162xx uses `Gpl162xxSession`, with a NAND, ROM or serial flash cartridge and the board's EEPROM, if any, and GPL951xx
uses `SpiSession`, with saved flash and RTC state. Both implement `ICartridgeSession`:
a save holds that storage and a checkpoint of the running machine, which every
`IMachine` can create and restore. The session checks the
restored hardware identity before configuring the selected wiring. Interactive
hosts can restart firmware on a mismatch. Diagnostics reject incompatible
checkpoints. Each host controls offline time and save storage.

Every interactive host (desktop, browser and Android) goes through
`DeviceInputs`, which translates held buttons, directions and accessory gestures
into GPIO levels and timed accessory signals; see [input configuration](INPUT_PROFILES.md).
The apps apply a press or release at the point of the next frame that matches when it
happened (`InputLatch`, `DeviceInputs.ScheduleSlot`), so buttons change at any moment of
a frame, as on the device; replays and the debugger change them between frames.

## The machine

`Gpl951xx` integrates the system on chip. Its parts:

- **CPU** (`UnspCpu`): u'nSP instructions with the documented timing model
  (pipeline hazards and stalls). It interprets single instructions or decoded
  blocks, skips provably repeating wait loops (loop fast-forward) and, with a
  compiler set, runs compiled blocks. All three give identical results.
- **Memory bus** (`MemoryBus`): word-addressed RAM, the boot ROM window, banked
  video windows, flash through the SPI controller, and the hardware registers,
  declared in a `RegisterMap` with their handlers and timing properties.
- **Peripherals**: timers and timebases, interrupts, DMA, GPIO, ADC, DAC, the
  SPG sound processor, RTC, SPI flash, the I80 LCD controller, motion sensor and
  microphone input.
- **Video** (`VideoRenderer`): tile layers and sprites into an RGBA frame
  buffer, or the external LCD controller's frame buffer.
- **Scheduler**: peripherals change state only at discrete edges (timer
  expiries, sample clocks, display blanking, RTC). The CPU runs until the next
  edge, and machine time is brought up to date before every peripheral
  register access, so firmware sees exact timing without peripherals ticking
  every cycle.

### How a frame runs

```mermaid
flowchart TD
    host["Host frame tick<br/>(web worker, desktop thread, tool)"] --> input["Apply inputs:<br/>profile wiring to GPIO, ADC, sensors"]
    input --> run["Gpl951xx.RunFrame"]
    run --> cpu["CPU runs until the next edge:<br/>blocks, compiled code, loop fast-forward"]
    cpu --> edge["Edge: timers, interrupts, audio samples,<br/>display blanking, DMA"]
    edge -- "frame not done" --> cpu
    edge -- "frame boundary" --> out["Frame complete:<br/>pixels, audio samples"]
    out --> present["Host presents video, queues audio,<br/>saves periodically"]
```

A machine also runs instruction by instruction (`StepInstruction`), which
tests and the debugger use as the reference: every faster path must leave
exactly the state stepping does.

### Startup and saves

A machine boots either through a supplied vendor boot ROM
(`BootMode.ReferenceRom`) or by entering the flash image's startup code
directly (`BootMode.Independent`), so no vendor code is required. A session
(`SpiSession`) keeps the game's flash changes, the RTC and optionally a
resume checkpoint in the save container ([Save format](SAVE_FORMAT.md)). A
checkpoint (`CreateCheckpoint`, `TryRestoreCheckpoint`) is the complete machine
state; restoring one continues exactly where it was taken.

Hashing and compressing a save takes longer than a frame on a slow device. A
save is therefore a `SaveCapture`: `CaptureSave` copies the state at a machine
boundary, and each `Advance` encodes one slice. Hosts advance their automatic
save once per frame (`PendingSave`), and drop it when anything else saves or
changes the session. Exports, card changes and leaving the app encode at once.

## Frontends

- **Interface** (`GeneralPlus.Interface`): one Razor interface for every host
  that shows a web page. `EmulatorApp` and `EmulatorClient` hold what the
  player sees and send commands to an `IEmulatorHost`; `interface.js` handles
  keyboard and touch input, the joystick, menus and settings in the page.
- **Browser** (`GeneralPlus.Web`, Blazor WebAssembly): the host runs the
  emulation in a Web Worker with its own .NET runtime (`WorkerEmulator`,
  `wwwroot/js/worker.js`), which paces frames, applies input, draws to its
  canvas, feeds an audio worklet and saves periodically. `WebEmulatorHost` and
  `page.js` connect the interface to the worker; the page never touches the
  machine. Guest code is compiled to WebAssembly.
- **Android** (`GeneralPlus.Mobile`): the shared interface runs in a
  transparent BlazorWebView over a native `SurfaceView`. `AndroidEmulatorHost`
  derives from `LocalEmulatorHost`, compiles game code to IL, draws
  frames on the surface where the interface's screen element is
  (`IEmulatorHost.SetScreenBounds`) and plays sound through `AudioTrack`, so
  video and audio never cross the WebView, and neither do ROMs, which Android's
  file picker hands to the host (`IEmulatorHost.PickFileAsync`). The
  app always uses the fullscreen layout (`IEmulatorHost.FillsScreen`) in
  immersive mode, saves to app storage, and saves and stops in the background.
  For devices with a link it hosts or joins a Bluetooth LE link
  (`BleLinkTransport`, with packets cut into chunks and reassembled by
  `LinkPacketWriter` and `LinkPacketReader` in Devices) and holds frames while `ILinkPort.AheadOfPeer` says
  the other device is behind.
- **Internet links** of the browser and Android apps share `internet-link.js` in
  `GeneralPlus.Interface`: a WebRTC data channel, opened with an invite and a reply
  code (`link-code.js`) instead of a signalling server. In the browser the page holds
  it and passes packets to and from the worker (`PageLinkTransport`); on Android the
  WebView does, for `InternetLinkTransport`. `MachineLink` joins the running
  machine to whichever transport is open, in every host.
- **Waiting for a packet in the browser.** An infrared port waits inside a frame
  (`IWaitingLinkTransport`), where the worker gets no messages. It sends a blocking
  request instead, which a service worker (`link-waiter.js`) passes to the page; the
  page answers with the packets the worker has not seen (`link-mailbox.js`), numbered
  so that none counts twice. `link-waiting.js` installs the service worker, and tries
  it, only when a player links such a game. It handles nothing but these requests, and
  the site needs no special headers.
- **Desktop** (`GeneralPlus.Player`): an Avalonia window. For devices with a
  link, `NetworkLinkTransport` finds another player by a broadcast on the local
  network and carries the link over TCP. `PlayerHost`
  derives from `LocalEmulatorHost`; `GameScreen` shows its frames and
  `DeviceControls` the device's buttons, and
  `SdlAudioOutput` plays its sound, which SDL pulls from `AudioStreamBuffer` on
  its own thread. Emulator events arrive on the emulation thread and
  `InterfaceEvents` passes them to the interface thread. `KeyLayout` maps the player's
  keys to the default ones, which are all that the shared code knows. Settings and saves are
  in a folder beside the app, or the user's data folder where that cannot be written, held
  by one running window at a time (`PlayerData`). `SaveFolder` names saves after their ROM
  files and finds them by the image hash in their headers.

All load the same profiles and drive the same machine API.

## Exactness and verification

Emulation must be deterministic and bit-exact across execution paths
(stepping, blocks, loop fast-forward, compiled code) and runtimes (desktop JIT,
Native AOT, WebAssembly). Per-second traces of every game (machine state, audio,
instruction counts) are compared against a baseline after each core change,
compiled code is compared against interpreted execution, and checkpoints must
restore to identical continuation. [Development tools](DEVELOPMENT_TOOLS.md)
describes the scripts and tools that check this, and the performance workflow.

## Further reading

| Topic | Document |
| --- | --- |
| Device profiles | [INPUT_PROFILES.md](INPUT_PROFILES.md) |
| The µ'nSP 2.0 CPU core: status, provenance and disassembler | [CPU.md](CPU.md) |
| Turning a game into C code with the debugger and Ghidra | [DECOMPILING.md](DECOMPILING.md) |
| GPL162xx devices, evidence and limits | [gpl162xx/COMPATIBILITY.md](gpl162xx/COMPATIBILITY.md), [gpl162xx/HARDWARE_STATUS.md](gpl162xx/HARDWARE_STATUS.md), [gpl162xx/REFERENCE_AUDIT.md](gpl162xx/REFERENCE_AUDIT.md) |
| What the GPL951xx model rests on, and what is not established | [gpl951xx/HARDWARE_STATUS.md](gpl951xx/HARDWARE_STATUS.md) |
| Provenance of GPL951xx reference-derived code, and deliberate differences | [gpl951xx/REFERENCE_AUDIT.md](gpl951xx/REFERENCE_AUDIT.md) |
| Compiling guest code (WebAssembly and IL) | [RECOMPILER.md](RECOMPILER.md) |
| Save container | [SAVE_FORMAT.md](SAVE_FORMAT.md) |
| Which GPL951xx games run, and how well | [gpl951xx/COMPATIBILITY.md](gpl951xx/COMPATIBILITY.md) |
| Tools, verification and performance work | [DEVELOPMENT_TOOLS.md](DEVELOPMENT_TOOLS.md) |

Removable cards cross the same host boundary as other UI commands: the shared interface requests import/insert/eject; each host performs the change at a machine boundary. Core owns the external SPI bus, chip-select framing, NOR contents and the slot's checkpoint state, which names the inserted card but leaves its contents to the library. Devices owns card-image validation against the profile's signatures and the content-hash library, which reinserts a restored session's card. Hosts provide IndexedDB or native file storage; card payloads are never embedded in profile JSON.
