# GeneralPlus tools

Command-line tools for the GeneralPlus emulator. Playing needs none of them.

| Tool | Use it to |
| --- | --- |
| `GeneralPlus.SaveMigration` | convert a save in an older format, which the emulator refuses to load |
| `GeneralPlus.Debug` | step through a game's code and inspect its memory, picture and sound |
| `GeneralPlus.Replay` | play a script of inputs without a window, for screenshots, sound recordings and exact comparisons |

## Running them

The `GeneralPlus-tools-VERSION.zip` of a [release](https://github.com/ScarletKuro/GeneralPlus.Emulator/releases)
runs on Windows, Linux and macOS. Install the [.NET 11 runtime](https://dotnet.microsoft.com/download/dotnet/11.0)
or a later one, unpack the archive, and open a terminal in its folder. For example, to convert an old save:

```console
dotnet GeneralPlus.SaveMigration.dll --rom game.bin --save old.sav --output new.sav
```

Then open the game in the emulator and choose **Options → Import save…**. The old save is not changed.

`--help` after a tool's name lists its options. The full guides are online:
[save migration](https://github.com/ScarletKuro/GeneralPlus.Emulator/blob/master/tool/GeneralPlus.SaveMigration/README.md),
[debugger](https://github.com/ScarletKuro/GeneralPlus.Emulator/blob/master/tool/GeneralPlus.Debug/README.md) and
[Replay](https://github.com/ScarletKuro/GeneralPlus.Emulator/blob/master/tool/GeneralPlus.Replay/README.md).
They run the tools from the source code: where they say `dotnet run --project tool/GeneralPlus.Debug -c Release --`,
type `dotnet GeneralPlus.Debug.dll`.

To read a game as C code, follow
[Decompile a game](https://github.com/ScarletKuro/GeneralPlus.Emulator/blob/master/docs/DECOMPILING.md). It uses the
debugger and a separate download, the Ghidra extension `GeneralPlus-ghidra12.2-VERSION.zip`.
