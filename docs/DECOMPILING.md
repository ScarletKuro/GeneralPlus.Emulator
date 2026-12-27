# Decompile a game

This guide turns a running game into C code you can read, name and check. It uses the
[debugger](../tool/GeneralPlus.Debug/README.md) to record the code and
[Ghidra](https://github.com/NationalSecurityAgency/ghidra) with the
[GeneralPlus module](../tool/GeneralPlus.Ghidra/README.md) to decompile it.

The result is a starting point, not finished source code. Names, structures and comments are lost when a
game is built, and you add them back as you understand each part.

## 1. Collect saves

A recording contains only the code that ran, so visit as much of the game as you can. Play in any of the
apps and export a save just before each different part: a menu, a shop, a fight, a minigame, a dialog.
Those saves let you reach that code in seconds later.

## 2. Record the code

Write a short input script for each save (see the [Replay guide](../tool/GeneralPlus.Replay/README.md)),
then record all of them in one go:

```text
export start
play D:\Debug\boot.txt
load D:\Debug\fight.sav
play D:\Debug\fight.txt
load D:\Debug\shop.sav
play D:\Debug\shop.txt
export stop D:\Debug\game
quit
```

```powershell
dotnet run --project tool/GeneralPlus.Debug -c Release -- --rom D:\Games\game.bin --commands D:\Debug\record.txt
```

- Start with a cold boot, which runs the code that sets the game up.
- Recording runs several times slower than the game. `export` on its own line prints how many instructions
  were found so far. When that number hardly grows, go to another part of the game.
- More saves help more than longer play. For one GPL162xx game, a cold boot and its first fight gave 35,000
  instructions; nine saves from other places raised that to 64,000.

## 3. Open it in Ghidra

Install the module and load the export as its [README](../tool/GeneralPlus.Ghidra/README.md) describes. The
script disassembles what ran, creates the functions and declares their parameters.

Functions are called `FUN_` and their address, such as `FUN_000823f9`. That is the address the debugger
uses too: `0x823f9`.

## 4. Look for the names the game kept

Some games still contain their assertions: checks that report a source file, a line and the condition that
failed. In the C code they look like this, all calling the same function:

```c
if (param_1 == (undefined2 *)0x0) {
  FUN_000897c1(0x5f42,5,0xbe,0x5f8f,5);
}
```

To find out, search for `.c` in **Window → Defined Strings** and look for the code that uses such a text.
Then put the cursor on the function that is called and run `NameSourcesFromAssertions.java` from the Script
Manager. The calls then show the texts, and each function with an assertion gets a comment such as
`Source: ...\GameEngine\AssetManager.c, assertions in lines [38, 190]`. Neighbouring functions
usually come from the same file.

## 5. Give structures a shape

Most functions work on a structure through a pointer:

```c
param_1[0x21a] = param_1[0x219];
param_1[0x21c] = 1;
```

Create a structure in the Data Type Manager, for example `Layout`, and change the function's signature so
that the parameter is a `Layout *32`. The code then reads `param_1->line = param_1->top`, and the functions it
calls can be changed the same way.

- `*32` makes a far pointer, which reaches all memory. A plain `*` is a near pointer to the first 64K words.
- Addresses count 16-bit words, but Ghidra's structure editor counts bytes: word `0x21a` is byte `0x434`.
- `int` and `uint` have 16 bits, `long` has 32.

## 6. Ask the running game

What the code does not tell, the debugger does:

| Question | Command |
| --- | --- |
| When does this function run, and who calls it? | `watch 0x823f9 1 r`, then `hits 5` |
| What changes this variable? | `watch 0x4500b 1 w`, then `hits 5` |
| Where is the player's money? | `search start`, then `search = 100` as the number changes |
| What does this register do? | `disasm` shows the vendor's name |

Put names you are sure of in a file for `--labels`. The next export hands them to Ghidra.

## 7. Check your version

Play the same input script in the original with [Replay](../tool/GeneralPlus.Replay/README.md) and compare
its screenshots and watched memory with your version's.

## What still needs your judgement

- `CONCAT22(high,low)` joins two words into one 32-bit value. It remains where a far pointer comes from a
  structure or a global variable. Declaring that field as a far pointer often removes it.
- `halt_baddata` marks code that never ran while recording. Record that part of the game and export again.
- `in_r1` and similar names are registers a function reads without setting them. These are usually
  hand-written helpers.
- Argument counts come from the function's own code and its callers. A function with a variable number of
  arguments, such as one that formats text, shows too few.

A new export is a new Ghidra program. Record widely before you start naming things, or move your names over with
Ghidra's Version Tracking.
