# GeneralPlus.Emulator

A C#/.NET 10 emulator for GeneralPlus GPL951xx handheld devices, with a Windows desktop frontend.

**This emulator does not include or distribute commercial game ROMs, proprietary BIOS/firmware, or game assets. You must provide your own lawfully obtained dumps. ROM downloads are not provided.**

## Features

- Display, audio, keyboard and mouse controls.
- Open local ROM files from the File menu.
- Independent boot without a vendor BIOS for supported software, plus an optional external BIOS mode.
- Save/resume, pause, volume controls and optional elapsed-time advancement.
- Board-specific controls for finger input, microphone gestures and sword insertion.

## Getting started

Requires Windows and the .NET 10 SDK.

1. Run `run.cmd` to build and launch the emulator.
2. Select **File → Open ROM…** and choose your local game dump.
3. Use **Controls** to select the appropriate device profile if automatic selection does not match your image.

Independent boot is selected by default. Software that needs vendor BIOS services can use **Boot mode → Reference BIOS** with a boot image you supply separately.

You can also launch a ROM from the command line:

```powershell
dotnet run --project src/GeneralPlus.Desktop -c Release -- --rom "D:\Games\game.rom"
```

## Controls

| Input | Action |
| --- | --- |
| Z / X / C | Primary device buttons; X generally confirms or powers on |
| Space | Pause/resume |
| Ctrl+S | Save |
| F5 | Cold boot |
| M | Mute/unmute |

Additional controls depend on the selected device:

- **Punirunes:** use the finger pad with the mouse, or hold V and use the arrow keys.
- **Monster Ball:** V closes the lid; B simulates microphone sound. Tap B briefly for a tap gesture, or hold it for sustained sound.
- **Kenshi no Michi:** select Tanjiro, Zenitsu or Inosuke with 1/2/3 while the sword is withdrawn. Hold V to insert and release to withdraw. The slider or Up/Down controls partial insertion; Insert/Withdraw buttons are also available.

Device wiring is defined in `profiles/*.json`; keyboard assignments are in `bindings.json`. You can add profiles and remap keys without changing C# code. See [input configuration](docs/INPUT_PROFILES.md) for examples and custom configuration paths. Restart the emulator after editing configuration.

## Saves

Progress and running sessions are saved automatically in a `Saves` folder beside the emulator executable. The folder is created when a game is loaded:

```text
GeneralPlus.Desktop.exe
Saves/
```

The emulator offers to advance the game clock by the time spent away when reopening a save. Use `--save PATH` for a different save location, or `--no-save` to disable saving.

If upgrading from a version that saved under `%LOCALAPPDATA%\GeneralPlus.Emulator\Saves`, move your existing save files into the new `Saves` folder, keeping each game's `.sav`, `.sav.resume`, `.sav.rtc` and `.sav.clock` files together.

## Compatibility

The project has been exercised with Chiikawa to Issho, Punirunes, Pokémon to Issho! Monster Ball and Kenshi no Michi. Support remains experimental and varies by ROM revision.

Some peripherals and audio decoding remain incomplete or approximate. Startup and working controls do not guarantee that every minigame or the complete game lifecycle works correctly.

## Building and testing

```powershell
dotnet build GeneralPlus.Emulator.slnx -c Release
dotnet run --project tests/GeneralPlus.Tests -c Release
```

The core regression tests use synthetic programs and require no commercial ROMs or BIOS images. Additional desktop checks can be run with `pwsh -File eng/verify.ps1`.

## Credits

- [MAME](https://github.com/mamedev/mame) and its contributors for the CPU and hardware implementations on which this port is based.
- [GMMan's punitapichan-notes](https://github.com/GMMan/punitapichan-notes) for GPL951xx hardware and software research.
- [Samuele Voltan's mobigoemu](https://github.com/vs-sr-dev/mobigoemu) for ADPCM36 predictor research.
- [NAudio](https://github.com/naudio/NAudio) for Windows audio output.

## License

GPL-2.0-or-later. See [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for component attribution and license terms.
