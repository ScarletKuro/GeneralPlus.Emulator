# GeneralPlus.Emulator

A C#/.NET 11 emulator for GeneralPlus GPL951xx handheld devices, with experimental support for GPL162xx. It has a desktop app for Windows, Linux and macOS, a browser version and an Android app.

**This emulator does not include or distribute commercial game ROMs, proprietary BIOS/firmware, or game assets. You must provide your own lawfully obtained dumps. ROM downloads are not provided.**

This is an independent, unofficial project. It is not affiliated with Generalplus Technology Inc.; see the [disclaimer](#disclaimer).

## Features

- Picture, sound, and controls by keyboard, mouse or touch.
- Open local ROM files; they are never uploaded.
- Independent boot without a vendor BIOS for supported software, plus an optional external BIOS mode.
- Automatic saves that continue where you left, with the game's clock moved on by the time away.
- Each device's own controls: touch screens, cards, handles, levers, swords, motion and links between two devices.

GPL162xx support is experimental: two devices (BeHero and Gormiti Game Arena) play with sound and resumable saves; browsers on slow phones run busy BeHero scenes below full speed. See its [controls and cards](docs/gpl162xx/COMPATIBILITY.md) and [hardware model status](docs/gpl162xx/HARDWARE_STATUS.md).

## What each app supports

Every supported device can be played in all three apps. These features depend on the app:

| Feature | Desktop | Browser | Android | Devices |
| --- | --- | --- | --- | --- |
| Linking two devices | ✅ local network | ❌ | ✅ Bluetooth | Tamagotchi Smart, Punirunes Punitomo |
| [Phone motion](docs/gpl951xx/COMPATIBILITY.md#phone-motion): tilt, shake, turn or throw the phone itself | ❌ use the on-screen controls | ✅ on phones, over HTTPS or localhost | ✅ | Punirunes Punistarz, Sumikko Friend, Sumikko Water DX, Mecha Nage! Monster Ball; shaking only: Tamagotchi Smart |
| Voice input | Simulated by a button | Simulated by a button | Simulated by a button | Monster Ball, Gachitto Monster Ball, Fuwatcho Uncho, Tamagotchi Smart |
| Cards | ✅ | ✅ | ✅ | Tamagotchi Smart, SCSA D-Ark, BeHero |
| Reading real NFC cards | ❌ | ❌ | ❌ | SCSA D-Ark |
| Starting from a vendor BIOS | ✅ | ❌ | ❌ | GPL951xx |

Which games run, and how to play them: [GPL951xx](docs/gpl951xx/COMPATIBILITY.md), [GPL162xx](docs/gpl162xx/COMPATIBILITY.md).

## Desktop app

The [releases](https://github.com/ScarletKuro/GeneralPlus.Emulator/releases) after 3.4.0 have it ready to run, without .NET installed:

| System | Download | Start |
| --- | --- | --- |
| Windows x64 | `GeneralPlus-jit-VERSION-win-x64.zip` | `GeneralPlus.exe` |
| Linux x64 | `GeneralPlus-jit-VERSION-linux-x64.tar.gz` | `GeneralPlus` |
| macOS 14 or later, Apple silicon | `GeneralPlus-jit-VERSION-osx-arm64.zip` | `GeneralPlus.app` |

Each also comes as `GeneralPlus-nativeaot-…`, a smaller version that uses less memory but emulates more slowly (the `jit` one compiles game code while it runs); on Linux it needs glibc 2.38 or later. The apps are not signed by a registered developer. Windows may ask for confirmation, and macOS blocks the first start until you choose **Open Anyway** in **System Settings → Privacy & Security**. The app has been tried on Windows; on Linux it has only been started without a sound device, and macOS is untested.

To build it yourself, install the .NET 11 SDK and run `run.cmd` on Windows, or anywhere:

```powershell
dotnet run --project src/GeneralPlus.Player -c Release -- "D:\Games\game.rom"
```

Choose **Open ROM**, or drop a file on the window. If the device is not recognised, choose it by its name under **GeneralPlus**.

Games start without a vendor BIOS. For software that needs its services, **Options → BIOS** takes a boot image you supply. Each way of starting has a save of its own.

Devices that can link do so over the local network: one player chooses **Link → Host** and the other **Link → Join**, then both start the game's own link. Two windows on one computer can link too, each with its own `--data` folder. The firewall must allow the hosting player's port 47951 (TCP and UDP). The Android app links over Bluetooth, so the two cannot link with each other.

## Browser

[Open the browser emulator](https://ScarletKuro.github.io/GeneralPlus.Emulator/).

`src/GeneralPlus.Web` is a Blazor WebAssembly frontend that runs entirely in the browser. Open a ROM from your disk; it is not uploaded anywhere. It offers independent boot, the on-screen and keyboard controls below, sound and automatic saves, which stay in the browser's IndexedDB storage and resume when the same ROM is opened again.

Publish it for real use: ahead-of-time compilation makes the CPU core an order of magnitude faster than the interpreter that `dotnet run` uses. Publishing requires the `wasm-tools` workload (`dotnet workload install wasm-tools`).

```powershell
dotnet publish src/GeneralPlus.Web -c Release -o artifacts/web
```

Serve `artifacts/web/wwwroot` with any static web server.

**Options → Your game → Restart device…** cold boots the open device. The confirmation pauses play and explains that flash progress is kept, changes not yet written by the game may be lost, and date/time setup may appear again. Cancel returns to the current session; restarting retains the previous pause and sound settings.

Choose a device profile by tapping the profile name beneath **GeneralPlus**, or through **Options → Emulation → Device profile**. In fullscreen and Android, open **Show toolbar** first. The scrollable picker lists **Automatic** first, followed by device names. An unknown ROM shows **No matching profile** and uses the default device until an explicit profile is chosen. Apply remembers the choice for that ROM; changing devices restarts the firmware while keeping flash progress. Returning to Automatic or explicitly selecting the already active device keeps the current screen. Save imports and cold boots retain the selected profile.

## Controls

| Input | Action |
| --- | --- |
| Z / X / C | Primary device buttons; X generally confirms or powers on |
| Space | Pause/resume |
| Ctrl+O | Open a ROM (desktop) |
| Ctrl+S | Save now (desktop) |
| F1 | How to play: the open device's controls and tips |
| F11 | Fullscreen |
| M | Mute/unmute |

Additional controls depend on the selected device: press **?** beside its name, or F1, to see them. See [device compatibility and controls](docs/gpl951xx/COMPATIBILITY.md) for profile-specific instructions.

The desktop app can use other keys: **Options → Keyboard…**. Device wiring is defined in `profiles/<chip family>/*.json`; the desktop app reads them from the `profiles` folder beside it, so you can edit or add devices and restart, without building anything; see [device profiles](docs/INPUT_PROFILES.md).

## Saves

Progress and running sessions are saved automatically, and continue when the same ROM is opened again. Each `.sav` is a single file containing the game's changed storage, the running checkpoint and, on boards with a clock, its state. The original matching ROM is required to load it. **Options → Export save…** and **Import save…** move saves between the desktop, browser and Android versions. An import keeps the save it replaces: **Options → Restore previous save** goes back to it, and once more returns to the imported one.

The desktop app keeps everything in a `GeneralPlusData` folder beside itself: settings, and saves named after their ROM files in `saves`. To move to another computer or a new version, copy that folder along. A save names its game inside, so it can be renamed, and one from somebody else only has to be put in the folder. Where the system does not allow writing beside the app, such as under `Program Files`, the folder is `%LOCALAPPDATA%\GeneralPlus` (`~/.local/share/GeneralPlus` on Linux, `~/Library/Application Support/GeneralPlus` on macOS) and the app says so when it starts. `--data DIRECTORY` chooses another one. Saves of version 3.4.0 and earlier, from the `Saves` folder beside that app, can be copied into `saves` as they are.

Saves in older formats do not load; [save migration](tool/GeneralPlus.SaveMigration/README.md) converts them while keeping the originals.

## Compatibility

Every GPL951xx image tested so far starts. How fully a device works depends mainly on its profile (button wiring) and on its accessory peripherals; see the [compatibility list](docs/gpl951xx/COMPATIBILITY.md) for per-device status and [hardware status](docs/gpl951xx/HARDWARE_STATUS.md) for what the core models exactly and what it approximates.

Some peripherals and audio decoding remain incomplete or approximate. Startup and working controls do not guarantee that every minigame or the complete game lifecycle works correctly.

For development setup, building, testing and contribution guidelines, see [CONTRIBUTING.md](CONTRIBUTING.md).

## Credits

- [MAME](https://github.com/mamedev/mame) and its contributors for the CPU and hardware implementations on which this port is based.
- [GMMan's punitapichan-notes](https://github.com/GMMan/punitapichan-notes) for GPL951xx hardware and software research.
- Sunplus and GeneralPlus datasheets, programming guides and driver sources; the [GPL951xx](docs/gpl951xx/HARDWARE_STATUS.md) and [GPL162xx](docs/gpl162xx/HARDWARE_STATUS.md) hardware notes list what each part rests on.
- [Samuele Voltan's mobigoemu](https://github.com/vs-sr-dev/mobigoemu) for ADPCM36 predictor research.
- [Avalonia](https://github.com/AvaloniaUI/Avalonia), [SDL](https://github.com/libsdl-org/SDL) and [SDL3-CS](https://github.com/ppy/SDL3-CS) for the desktop app's interface and sound.

## Disclaimer

GeneralPlus.Emulator is an independent open-source project. It is not affiliated with, authorised, sponsored or endorsed by Generalplus Technology Inc., Sunplus Technology Co., Ltd., or the makers, publishers and rights holders of the devices and games it can run.

"GeneralPlus" in the project's name, like the chip, device and game names in the app and its documentation, only says what the emulator is compatible with. All trademarks belong to their respective owners.

## License

GPL-2.0-or-later. See [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for component attribution and license terms.
