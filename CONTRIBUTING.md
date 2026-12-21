# Contributing

## Prerequisites

- The .NET 11 SDK or a newer SDK that supports targeting .NET 11.
- Git.
- Windows to run the desktop frontend and its checks. Core unit tests run on Windows and Linux.
- PowerShell 7.2 or newer to use the optional verification script.

Core unit tests and synthetic regression checks require no commercial ROMs or BIOS images. `global.json` selects Microsoft Testing Platform as the test runner; it contains no SDK-selection settings.

## Getting Started

Clone the repository and open a terminal in its root directory. Restore dependencies and build:

```powershell
dotnet restore GeneralPlus.Emulator.slnx
dotnet build GeneralPlus.Emulator.slnx -c Release
```

On Windows, launch the desktop frontend:

```powershell
dotnet run --project src/GeneralPlus.Desktop -c Release
```

The frontend opens without a ROM. Use **File → Open ROM…** to select a dump you provide locally. Close the emulator before rebuilding its output directory to avoid locked files.

## Browser Styles

The web frontend uses Tailwind CSS 4.3.3 through `Scarlet.Tailwind.MSBuild` 1.1.0.
Edit `src/GeneralPlus.Web/Styles/app.css` or use Tailwind utility classes in Razor
and HTML files. Build or publish the web project to generate
`src/GeneralPlus.Web/wwwroot/css/app.css`; the generated CSS and Debug source map
are ignored by Git. Release builds minify the stylesheet.

The first build downloads the standalone Tailwind executable to
`artifacts/tailwind`, so it needs network access. No Node.js or npm installation
is needed. `dotnet watch --project src/GeneralPlus.Web` also watches the stylesheet
and files that can contain utility classes.

## Unit Tests

The core test project uses `xunit.v3.aot` with Microsoft Testing Platform v2. Run it from the repository root:

```powershell
dotnet test --project tests/GeneralPlus.Core.Tests/GeneralPlus.Core.Tests.csproj --configuration Release
```

These are individual facts and theories covering CPU instructions, memory, flash, GPIO, interrupts, DMA, timers, RTC, audio, video and checkpoints. The default run uses synthetic data. See [optional ROM replays](#optional-rom-replays) for tests that require external fixtures.

Save-container and migration tests cover compact flash differences, resume/time preservation, corrupt input and failed writes. The [migration utility](tool/GeneralPlus.SaveMigration/README.md) is included in the solution; its disk format is documented in [SAVE_FORMAT.md](docs/SAVE_FORMAT.md).

The device test project covers device profiles, board identities, input wiring, link ports, motion contacts and the card library:

```powershell
dotnet test --project tests/GeneralPlus.Devices.Tests/GeneralPlus.Devices.Tests.csproj --configuration Release
```

To run one test class:

```powershell
dotnet test --project tests/GeneralPlus.Core.Tests/GeneralPlus.Core.Tests.csproj --configuration Release --filter-class GeneralPlus.Core.Tests.Cpu.CpuTests
```

To produce a TRX report:

```powershell
dotnet test --project tests/GeneralPlus.Core.Tests/GeneralPlus.Core.Tests.csproj --configuration Release --report-trx --results-directory artifacts/core-tests
```

## Game Traces and Speed

For interactive guest debugging, desktop input recording, named replay scenarios,
assertions and first-frame divergence reports, see [development tools](docs/DEVELOPMENT_TOOLS.md).

Changes that should not alter emulated behaviour, such as refactors and performance work, can be checked against local game dumps. The [replay tool](tool/GeneralPlus.Replay/README.md) fingerprints RAM, video, audio and machine time after every emulated second and reports host time per emulated second:

```powershell
./scripts/trace-roms.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -Output artifacts/traces/before
./scripts/trace-roms.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -Output artifacts/traces/after -Baseline artifacts/traces/before
```

Report real-time speed from these host times. Emulated-time checks alone cannot show whether the emulator keeps up.

To compare speed against a revision, `scripts/compare-speed.ps1` runs every game under the desktop JIT, and `scripts/compare-runtimes.ps1` runs one game and save under WebAssembly AOT (Node.js) and Native AOT. WebAssembly is the priority; see [development tools](docs/DEVELOPMENT_TOOLS.md#speed-under-webassembly-and-native-aot) for both and for inspecting the generated code.

## Optional ROM replays

Both replays are explicit xUnit tests. Use `--explicit only` to run a project's replay and pass absolute fixture paths with `--environment` for that invocation. Ordinary test runs skip both replays even if the shell has fixture variables set.

For independent boot, supply a cartridge image and its gathering activity CSV. Each row gives the frame relative to the end of setup, button index (0–3) and pressed state (0 or 1).

```powershell
dotnet test --project tests/GeneralPlus.Core.Tests/GeneralPlus.Core.Tests.csproj -c Release `
  --explicit only `
  --environment "GENERALPLUS_INDEPENDENT_ROM=D:\fixtures\game.bin" `
  --environment "GENERALPLUS_INDEPENDENT_INPUT=D:\fixtures\input.csv"
```

For session import, supply a finger-control board image and the base file of a legacy save bundle with adjacent `.rtc`, `.clock` and `.resume` files. If the bundle needs a boot ROM, append `--environment "GENERALPLUS_SESSION_BOOT=D:\fixtures\boot.bin"` to the command.

```powershell
dotnet test --project tests/GeneralPlus.Devices.Tests/GeneralPlus.Devices.Tests.csproj -c Release `
  --explicit only `
  --environment "GENERALPLUS_SESSION_ROM=D:\fixtures\game.bin" `
  --environment "GENERALPLUS_SESSION_SAVE=D:\fixtures\session.sav"
```

Both replays use temporary save files and check that their source files stay unchanged.

## Verification and desktop checks

The verification script builds the solution, runs core unit and regression tests, and includes desktop startup, input, audio and emulation-loop checks on Windows:

```powershell
pwsh -File scripts/verify.ps1
```

To include the Windows ROM-picker and boot-mode menu checks:

```powershell
pwsh -File scripts/verify.ps1 -DesktopMenus
```

To also trace local game dumps, require real-time speed and optionally match a baseline:

```powershell
pwsh -File scripts/verify.ps1 -RomDirectory D:\Games -Boot D:\Firmware\gpl951.bin -TraceBaseline artifacts/traces/before
```

The script writes generated output under `artifacts/`. It also runs the synthetic
device and diagnostics/CLI tests and, on Windows, desktop recording/replay checks.

## Continuous Integration

[CI](.github/workflows/ci.yml) runs `scripts/verify.ps1` on GitHub Actions for pushes and pull requests, using .NET 11 on Windows and Linux, and uploads the TRX results of every test project. It also checks generated code against the interpreter and builds the Android app. The workflow can also be started manually.

## Making Changes

Keep each type in its own matching file and subsystem partials in files such as `Gpl951xx.Gpio.cs`. Use readable multiline methods and control flow. Declare project settings explicitly in each `.csproj`; follow [AGENTS.md](AGENTS.md) for repository conventions.

For hardware changes, describe the expected behavior and the reference or observation supporting it. Before removing reference-derived members or arguments that appear unused, check their use in the C++ reference and record relevant findings in the reference audit ([CPU core](docs/CPU.md) or [GPL951xx](docs/gpl951xx/REFERENCE_AUDIT.md)). Record anything inferred or unverified in the hardware model status ([CPU core](docs/CPU.md) or [GPL951xx](docs/gpl951xx/HARDWARE_STATUS.md)).

Add focused tests for behavior changes and run the checks relevant to the affected subsystem. Keep test inputs synthetic. Do not commit commercial ROMs, proprietary firmware, extracted game assets or private save files.

For device wiring and key assignments, see [input configuration](docs/INPUT_PROFILES.md).

## Pull Requests

Describe the problem, the resulting behavior and how you verified the change. Include relevant limitations or remaining hardware uncertainties. Keep changes focused, preserve attribution notices, and avoid unrelated formatting changes.

When reporting a bug, include the emulator commit, operating system, selected boot mode and device profile, reproduction steps, and expected versus actual behavior. Identify a ROM revision by its hash when useful; do not attach the ROM itself.
