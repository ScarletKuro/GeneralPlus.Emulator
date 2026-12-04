# Scripted replays

Plays a game headlessly with an input script, from boot or from a save, and records what happened: a screenshot after every script step, the host time and instruction count of every frame, and the values of chosen RAM words. Board wiring comes from the same device profiles the frontends use.

Use it to reproduce a report ("after this, the character does that"), to look at a game screen without playing by hand, or to see what particular frames cost.

```powershell
dotnet run --project tool/GeneralPlus.Replay -c Release -- --rom "D:\Games\game.bin" --save "D:\Saves\game.sav" --script play.txt --output artifacts/replay --watch 1726,1727 --repeat 3
```

- `--save` resumes a save container: one written by the desktop, or exported from the web frontend with **Export save**. The save is only read. Without it the game boots.
- `--boot` uses the reference BIOS; omit it for independent mode.
- `--profile` selects a board profile by id when automatic detection does not match.
- `--watch` takes hexadecimal RAM word addresses, recorded after every frame. Searching for a value that changes with an input (a position that grows while Right is held, for example) finds where a game keeps it.
- `--repeat N` runs the script `N` times and reports each frame's fastest time. Emulation is deterministic, so the runs execute the same frames; the fastest time shows the frame's own cost without host interruptions.

## Scripts

One step per line: a frame count, then the inputs held for those frames. The machine runs 30 frames per emulated second.

```text
# Unpause, dig left, then pump twice.
4 B
20 -
40 left
3 A
5 -
3 A
```

`-` holds nothing; inputs combine with commas (`10 up,A`). Directions are `left`, `right`, `up` and `down`; buttons use the profile's ids (case-sensitive, usually `A` to `D`). An unknown name fails with the board's list of inputs.

## Output

In the output folder:

- `step-NNN-frame-NNNNN.png` after each step;
- `frames.csv`: frame, step, inputs, host milliseconds, instructions and one column per watched word.

The console shows the frame-time median, 95th percentile and maximum, the slowest frames with their step, and the watched words at the end of each step.

Exit codes: 0 success, 1 invalid arguments, script or I/O failure, 4 the game cannot run in the requested mode.
