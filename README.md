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

## Compatibility

| Chip family | Support | Games and controls | What the emulation covers |
| --- | --- | --- | --- |
| GPL951xx | Main target | [Compatibility list](docs/gpl951xx/COMPATIBILITY.md) | [Hardware status](docs/gpl951xx/HARDWARE_STATUS.md) |
| GPL162xx | Experimental | [Compatibility list](docs/gpl162xx/COMPATIBILITY.md) | [Hardware status](docs/gpl162xx/HARDWARE_STATUS.md) |

Every GPL951xx image tested so far starts. How fully a device works depends mainly on its profile (button wiring) and on its accessory peripherals.

Some peripherals and audio decoding remain incomplete or approximate. Startup and working controls do not guarantee that every minigame or the complete game lifecycle works correctly.

A few features, such as linking and tilting the phone, depend on the app; see [what each app supports](docs/APP_FEATURES.md).

## Getting the emulator

### Desktop

The [releases](https://github.com/ScarletKuro/GeneralPlus.Emulator/releases) after 3.4.0 have it ready to run, without .NET installed:

| System | Download | Start |
| --- | --- | --- |
| Windows x64 | `GeneralPlus-jit-VERSION-win-x64.zip` | `GeneralPlus.exe` |
| Linux x64 | `GeneralPlus-jit-VERSION-linux-x64.tar.gz` | `GeneralPlus` |
| macOS 14 or later, Apple silicon | `GeneralPlus-jit-VERSION-osx-arm64.zip` | `GeneralPlus.app` |

Each also comes as `GeneralPlus-nativeaot-…`, a smaller version that uses less memory but emulates more slowly (the `jit` one compiles game code while it runs); on Linux it needs glibc 2.38 or later. The apps are not signed by a registered developer. Windows may ask for confirmation, and macOS blocks the first start until you choose **Open Anyway** in **System Settings → Privacy & Security**. The app has been tried on Windows; on Linux it has only been started without a sound device, and macOS is untested.

### Browser

[Open the browser emulator](https://ScarletKuro.github.io/GeneralPlus.Emulator/). It runs entirely in the browser, and saves stay in the browser's own storage.

### Android

Install `GeneralPlus-VERSION.apk` from the [releases](https://github.com/ScarletKuro/GeneralPlus.Emulator/releases). It needs Android 8.0 or later.

## Playing

Choose **Open ROM**, or drop a file on the desktop window. The device is recognised from the ROM. If it is not, the app asks which device the ROM is from before it starts, and remembers your choice for that ROM. If you chose the wrong one, tap the device name under **GeneralPlus** or use **Options → Device profile**; in fullscreen and on Android, open **Show toolbar** first. Changing the device restarts the game but keeps its saved progress.

**Options → Restart device…** cold boots the open device. Saved progress is kept, but changes the game has not written yet may be lost, and it may ask for the date and time again.

### Controls

| Input | Action |
| --- | --- |
| Z / X / C | Primary device buttons; X generally confirms or powers on |
| Space | Pause/resume |
| Ctrl+O | Open a ROM (desktop) |
| Ctrl+S | Save now (desktop) |
| F1 | How to play: the open device's controls and tips |
| F11 | Fullscreen |
| M | Mute/unmute; the speaker button has a volume slider |

Each device adds its own controls: press **?** beside its name, or F1, to see them. The desktop app can use other keys: **Options → Keyboard…**.

A game controller works in all three apps: connect it and play. **Start** pauses, and **How to play** shows the open device's controller buttons.

### Linking two devices

Connect both players with the link button, then start the game's own link on both.

- **Over the internet**, between browsers and Android phones: one player chooses **Invite a player** and sends the code through any chat, the other joins with it and sends back the reply code. The two then connect directly.
- **Nearby**: one player chooses **Host** and the other **Join**. Android phones link over Bluetooth and desktop apps over the local network, where the firewall must allow the hosting player's port 47951 (TCP and UDP). Two desktop windows on one computer can link too, each with its own `--data` folder.

An internet link asks a public server of Google or Cloudflare for your network address, which the codes contain; game data does not pass through it. Some mobile and office networks do not allow direct connections. Keep the game visible in a browser: one in a hidden tab stands still.

### Starting from a BIOS

Games start without a vendor BIOS. For software that needs its services, **Options → BIOS** in the desktop app takes a boot image you supply. Each way of starting has a save of its own.

### Adding or editing devices

Device wiring is defined in `profiles/<chip family>/*.json`. The desktop app reads them from the `profiles` folder beside it, so you can edit or add devices and restart, without building anything. Every app can also import a profile file from its device profile list; see [device profiles](docs/INPUT_PROFILES.md).

## Saves

Progress and running sessions are saved automatically, and continue when the same ROM is opened again. Each `.sav` is a single file containing the game's changed storage, the running checkpoint and, on boards with a clock, its state. The original matching ROM is required to load it. **Options → Export save…** and **Import save…** move saves between the desktop, browser and Android versions. An import keeps the save it replaces: **Options → Restore previous save** goes back to it, and once more returns to the imported one.

The desktop app keeps everything in a `GeneralPlusData` folder beside itself: settings, and saves named after their ROM files in `saves`. To move to another computer or a new version, copy that folder along. A save names its game inside, so it can be renamed, and one from somebody else only has to be put in the folder. Where the system does not allow writing beside the app, such as under `Program Files`, the folder is `%LOCALAPPDATA%\GeneralPlus` (`~/.local/share/GeneralPlus` on Linux, `~/Library/Application Support/GeneralPlus` on macOS) and the app says so when it starts. `--data DIRECTORY` chooses another one. Saves of version 3.4.0 and earlier, from the `Saves` folder beside that app, can be copied into `saves` as they are.

Saves in older formats do not load; [save migration](tool/GeneralPlus.SaveMigration/README.md) converts them while keeping the originals. Releases after 4.0.0-preview.4 include it in the [tools archive](tool/README.md).

## Building from source

Install the .NET 11 SDK. For the desktop app, run `run.cmd` on Windows, or anywhere:

```powershell
dotnet run --project src/GeneralPlus.Player -c Release -- "D:\Games\game.rom"
```

The browser version, `src/GeneralPlus.Web`, also needs the `wasm-tools` workload (`dotnet workload install wasm-tools`). Publish it for real use: ahead-of-time compilation makes the CPU core an order of magnitude faster than the interpreter that `dotnet run` uses. Serve `artifacts/web/wwwroot` with any static web server.

```powershell
dotnet publish src/GeneralPlus.Web -c Release -o artifacts/web
```

For development setup, testing and contribution guidelines, see [CONTRIBUTING.md](CONTRIBUTING.md).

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
