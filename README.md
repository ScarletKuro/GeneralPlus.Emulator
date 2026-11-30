# GeneralPlus.Emulator

A managed C# emulator for GeneralPlus GPL951xx handheld hardware, targeting .NET 10. The solution includes the emulator core, a Windows desktop frontend, and synthetic regression tests.

## Build and run

Install the .NET 10 SDK. The desktop frontend requires Windows; the core and its tests are platform-independent.

```powershell
dotnet build GeneralPlus.Emulator.slnx -c Release
dotnet run --project src/GeneralPlus.Desktop -c Release
```

On Windows, `run.cmd` launches the frontend. It starts without an image loaded. Use **File → Open ROM…** to select your own local file. Independent boot is the default and does not require a vendor boot image. Software requiring vendor boot services can use **Boot mode → Reference BIOS** with an explicitly selected local boot image.

```powershell
dotnet run --project src/GeneralPlus.Desktop -c Release -- --rom "D:\LocalImages\game.rom" --bios independent
```

Default saves are stored under `%LOCALAPPDATA%\GeneralPlus.Emulator\Saves`. `--save PATH` selects another location; `--no-save` disables persistence. Existing native-compatible flash, RTC and resume formats are retained. The app asks whether to apply time spent away when reopening a save.

## Controls

Z/X/C operate the primary buttons. Space pauses; Ctrl+S saves; F5 cold boots; M mutes. Board profiles in **Controls** configure physical GPIO wiring without adding game-specific behavior to the core.

Profiles supporting a finger sensor show a drag pad and arrow-key controls. The sword profile provides three accessory identities, an insertion-depth slider, and Insert/Withdraw buttons. Hold V to insert and release to withdraw; 1/2/3 select an accessory when withdrawn, and Up/Down adjust partial depth. The microphone profile uses B to supply a simulated sound input.

Audio/frame production runs independently of the UI. Playback uses a bounded jitter buffer. Emulation is incomplete: some peripherals and sound-decoder coefficients remain approximate, and not every software feature or minigame is verified.

## Tests

```powershell
dotnet run --project tests/GeneralPlus.Tests -c Release
pwsh -File eng/verify.ps1
pwsh -File eng/verify.ps1 -DesktopMenus
```

Default checks generate their own small test programs, flash patterns and checkpoints. They require no vendor boot image, game dump, C++ checkout or external oracle. Optional comparison runners accept caller-supplied fixtures and reference executables; those inputs are not included.

## Repository contents

Only emulator source, synthetic tests, build configuration, documentation and license notices are distributed. No vendor firmware, game images, extracted graphics/audio, patches, save states, captured screens or compiled binaries are included. Keep local images and generated data outside this repository. Ignore rules and `eng/audit-public.ps1` provide additional checks before sharing a commit.

Board fingerprints and format signatures in source are identification/compatibility metadata, not copies of program images. The independently written bootstrap contains no vendor instruction sequences or captured boot-state snapshots. This repository starts with a new source-only history rather than importing a development repository's history.

Run `pwsh -File eng/audit-public.ps1` before committing or sharing. To enable the included commit hook, run `git config core.hooksPath .githooks` (PowerShell 7.2+ is required). The audit checks staged/untracked public files and historical paths; it is a repository-content check, not a legal determination.

## Layout

```text
src/                  Emulator core and Windows frontend
tests/                Core and desktop regression projects
eng/                  Verification and public-content audit scripts
docs/                 Implementation and reference notes
artifacts/            Generated build/test output (ignored)
```

The root solution groups production and test projects separately. `Directory.Build.props` provides shared settings and centralizes build output under `artifacts/`; `.editorconfig` defines formatting conventions. `global.json` selects the .NET SDK, and `run.cmd` remains a convenient Windows launcher.

## License and provenance

Distributed under GPL-2.0-or-later. MAME-derived portions retain their copyright and BSD/GPL notices. NAudio and the attributed ADPCM predictor research retain their MIT notices. See [LICENSE](LICENSE), [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [REFERENCE_AUDIT.md](docs/REFERENCE_AUDIT.md). A C++ compiler, native emulator and original reference checkout are not needed to build or run this repository.
