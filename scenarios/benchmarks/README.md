# Gameplay benchmark scenarios

Input scenarios for many of the device profiles, named by the profile's ID, for
`tool/GeneralPlus.RuntimeBench --script` and `scripts/compare-runtimes.ps1
-Script`. Each starts from independent boot, NAND boards with erased storage,
gets past the title and intro screens, starts play and keeps playing with a
repeating pattern of moves and button presses. The benchmark times the last
`--seconds` of the scenario; every scenario here plays at least 8 seconds after
play starts, so `--seconds 8` measures gameplay only.

The patterns keep the game busy; they do not aim to play well, and a game may
lose a life during the timed part. Every run replays the same inputs from a fresh
machine and must reach the same end state.

Start presses are held 8 frames. The mini-arcade titles ignore presses during
their copyright or intro screens, and several need two presses (credit, then
start).

Check a scenario after changing it, or for a new profile, with Replay's
screenshots:

```powershell
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom D:\Games\game.bin --script scenarios/benchmarks/arcade-tetris.json --output artifacts/bench-check
```
