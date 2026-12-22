# GeneralPlus.Emulator

A C#/.NET 11 emulator for GeneralPlus GPL951xx handheld devices, with experimental support for GPL162xx. It has a Windows desktop frontend, a browser frontend and an Android app.

**This emulator does not include or distribute commercial game ROMs, proprietary BIOS/firmware, or game assets. You must provide your own lawfully obtained dumps. ROM downloads are not provided.**

## Features

- Display, audio, keyboard and mouse controls.
- Open local ROM files from the File menu.
- Independent boot without a vendor BIOS for supported software, plus an optional external BIOS mode.
- Save/resume, pause, volume controls and optional elapsed-time advancement.
- Board-specific controls for finger input, microphone gestures and sword insertion.

GPL162xx support is experimental: two devices (BeHero and Gormiti Game Arena) play with sound and resumable saves; browsers on slow phones run busy BeHero scenes below full speed. See its [controls and cards](docs/gpl162xx/COMPATIBILITY.md) and [hardware model status](docs/gpl162xx/HARDWARE_STATUS.md).

## Running

Requires Windows and the .NET 11 SDK.

1. Run `run.cmd` to build and launch the emulator.
2. Select **File → Open ROM…** and choose your local game dump.
3. Use **Controls** to select the appropriate device profile if automatic selection does not match your image.

Independent boot is selected by default. Software that needs vendor BIOS services can use **Boot mode → Reference BIOS** with a boot image you supply separately.

You can also launch a ROM from the command line:

```powershell
dotnet run --project src/GeneralPlus.Desktop -c Release -- --rom "D:\Games\game.rom"
```

### New desktop player

`src/GeneralPlus.Player` is a new desktop app for Windows, Linux and macOS, with the browser version's design. It is still in development: it plays with the keyboard or the device's controls on screen (buttons, touch screen, cards, jewels, levers, handles, swords, sticks and motion gestures) and saves automatically. It has been tried on Windows; on Linux it has only been started without a sound device, and macOS is untested.

```powershell
dotnet run --project src/GeneralPlus.Player -c Release -- "D:\Games\game.rom"
```

From the next version on, [releases](https://github.com/ScarletKuro/GeneralPlus.Emulator/releases) have it ready to run, without .NET installed:

| System | Download | Start |
| --- | --- | --- |
| Windows x64 | `GeneralPlus-jit-VERSION-win-x64.zip` | `GeneralPlus.exe` |
| Linux x64 | `GeneralPlus-jit-VERSION-linux-x64.tar.gz` | `GeneralPlus` |
| macOS 14 or later, Apple silicon | `GeneralPlus-jit-VERSION-osx-arm64.zip` | `GeneralPlus.app` |

Each also comes as `GeneralPlus-nativeaot-…`, a smaller version that uses less memory but emulates more slowly (the `jit` one compiles game code while it runs); on Linux it needs glibc 2.38 or later. The apps are not signed by a registered developer. Windows may ask for confirmation, and macOS blocks the first start until you choose **Open Anyway** in **System Settings → Privacy & Security**.

Settings and saves are in `%LOCALAPPDATA%\GeneralPlus` (`~/.local/share/GeneralPlus` on Linux, `~/Library/Application Support/GeneralPlus` on macOS); `--data DIRECTORY` chooses another folder. To continue a save from the app above, open the ROM and use **Options → Import save…**.

Devices that can link do so over the local network: one player chooses **Link → Host** and the other **Link → Join**, then both start the game's own link. Two windows on one computer can link too, each with its own `--data` folder. The firewall must allow the hosting player's port 47951 (TCP and UDP). The Android app links over Bluetooth, so the two cannot link with each other.

## Browser

[Open the browser emulator](https://ScarletKuro.github.io/GeneralPlus.Emulator/).

`src/GeneralPlus.Web` is a Blazor WebAssembly frontend that runs entirely in the browser. Open a ROM from your disk; it is not uploaded anywhere. It offers independent boot, the on-screen and keyboard controls below, sound and automatic saves, which stay in the browser's IndexedDB storage and resume when the same ROM is opened again. Finger contact uses the Touch button and direction pad. Reference BIOS mode is desktop-only for now, and motion gestures, swords and stick selection have no on-screen controls in the browser. See [game compatibility](docs/gpl951xx/COMPATIBILITY.md) for Desktop, WASM and Android support.

Publish it for real use: ahead-of-time compilation makes the CPU core an order of magnitude faster than the interpreter that `dotnet run` uses. Publishing requires the `wasm-tools` workload (`dotnet workload install wasm-tools`).

```powershell
dotnet publish src/GeneralPlus.Web -c Release -o artifacts/web
```

Serve `artifacts/web/wwwroot` with any static web server.

In the browser and Android app, **Options → Your game → Restart device…** cold boots the open device. The confirmation pauses play and explains that flash progress is kept, changes not yet written by the game may be lost, and date/time setup may appear again. Cancel returns to the current session; restarting retains the previous pause and sound settings.

Choose a device profile by tapping the profile name beneath **GeneralPlus**, or through **Options → Emulation → Device profile**. In fullscreen and Android, open **Show toolbar** first. The scrollable picker lists **Automatic** first, followed by device names. An unknown ROM shows **No matching profile** and uses the default device until an explicit profile is chosen. Apply remembers the choice for that ROM; changing devices restarts the firmware while keeping flash progress. Returning to Automatic or explicitly selecting the already active device keeps the current screen. Save imports and cold boots retain the selected profile.

## Controls

| Input | Action |
| --- | --- |
| Z / X / C | Primary device buttons; X generally confirms or powers on |
| Space | Pause/resume |
| Ctrl+S | Save |
| F5 | Cold boot |
| M | Mute/unmute |

Additional controls depend on the selected device. See [device compatibility and controls](docs/gpl951xx/COMPATIBILITY.md) for profile-specific instructions.

Device wiring is defined in `profiles/<chip family>/*.json`; keyboard assignments are in `bindings.json`. You can add profiles and remap keys without changing C# code. See [input configuration](docs/INPUT_PROFILES.md) for examples and custom configuration paths. Restart the emulator after editing configuration.

## Saves

Progress and running sessions are saved automatically in a `Saves` folder beside the emulator executable. Each `.sav` is a single file containing the game's changed storage, the running checkpoint and, on boards with a clock, its state. The original matching ROM is required to load it. The folder is created when a game is loaded:

```text
GeneralPlus.Desktop.exe
Saves/
```

The emulator offers to advance the game clock by the time spent away when reopening a save. Use `--save PATH` for a different save location, or `--no-save` to disable saving.

Saves in older formats do not load; [save migration](tool/GeneralPlus.SaveMigration/README.md) converts them while keeping the originals.

## Compatibility

Every GPL951xx image tested so far starts. How fully a device works depends mainly on its profile (button wiring) and on its accessory peripherals; see the [compatibility list](docs/gpl951xx/COMPATIBILITY.md) for per-device status and [hardware status](docs/gpl951xx/HARDWARE_STATUS.md) for what the core models exactly and what it approximates.

Some peripherals and audio decoding remain incomplete or approximate. Startup and working controls do not guarantee that every minigame or the complete game lifecycle works correctly.

For development setup, building, testing and contribution guidelines, see [CONTRIBUTING.md](CONTRIBUTING.md).

## Credits

- [MAME](https://github.com/mamedev/mame) and its contributors for the CPU and hardware implementations on which this port is based.
- [GMMan's punitapichan-notes](https://github.com/GMMan/punitapichan-notes) for GPL951xx hardware and software research.
- [Samuele Voltan's mobigoemu](https://github.com/vs-sr-dev/mobigoemu) for ADPCM36 predictor research.
- [NAudio](https://github.com/naudio/NAudio) for Windows audio output.
- [Avalonia](https://github.com/AvaloniaUI/Avalonia), [SDL](https://github.com/libsdl-org/SDL) and [SDL3-CS](https://github.com/ppy/SDL3-CS) for the new desktop player's interface and sound.

## License

GPL-2.0-or-later. See [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for component attribution and license terms.
