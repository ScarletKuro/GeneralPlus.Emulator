# Third-party notices

## MAME

Source: https://github.com/mamedev/mame

Reference MAME revision: ef4b85092f1b3709ddca0ee74ce5cc5de5d2793e. Per-file license headers identify the adapted components. This standalone repository contains the managed adaptations.

The µ'nSP CPU interpreter and disassembly code is GPL-2.0-or-later, copyright Segher Boessenkool, Ryan Holtz, and David Haywood. The complete GPL version 2 text is in `LICENSE`. This project is distributed under GPL-2.0-or-later.

`src/GeneralPlus.Diagnostics/Disassembly/UnspDisassembler*.cs` are an altered managed adaptation
of the retained MAME `unspdasm*.cpp` files at the revision above, copyright Segher
Boessenkool and David Haywood, under GPL-2.0-or-later.

The C# CPU in `src/GeneralPlus.Core/Cpu/` is an altered, managed adaptation of the standalone C++ interpreter and retains these GPL terms and copyright notices. The managed IMA ADPCM decoder is an altered adaptation of `src/imaadpcm.cpp`, BSD-3-Clause, copyright Andrew Gardner and Aaron Giles. It retains the BSD terms reproduced below. These managed sources are not the original MAME implementation.

The managed renderer in `src/GeneralPlus.Core/Peripherals/Video/` is an altered adaptation of `src/renderer.cpp` and `src/renderer.hpp`, BSD-3-Clause, copyright David Haywood and Ryan Holtz. Its source headers retain those notices and the BSD terms below apply. The managed machine's rendering integration derives from `Machine::render` in the GPL-2.0-or-later `src/machine.cpp`.

The managed SPG sound engine in `src/GeneralPlus.Core/Peripherals/Sound/SpgSoundProcessor*.cs` and its diagnostic state types in `SpgSoundState.cs`, `SoundTimerState.cs`, `ImaSoundState.cs` and `Adpcm36SoundState.cs` are altered adaptations of `src/audio.cpp` and `src/audio.hpp`, BSD-3-Clause, copyright Ryan Holtz and Jonathan Gevaryahu. These source headers retain the attribution and the BSD terms below apply. The engine uses the separately attributed IMA ADPCM port.

SPI descrambling in `src/GeneralPlus.Core/Storage/SpiImageEncoding.cs`, I80 dispatch in `Chips/Gpl951/Gpl951xx.Display.cs` and the LCD controller in `External/I80LcdController.cs` adapt MAME's `generalplus_gpl951xx.cpp`, `generalplus_gpl951xx_soc.cpp` and `unknown_bftetris_lcdc.cpp`, BSD-3-Clause, copyright David Haywood. Their source headers retain the attribution; the BSD terms below apply to these portions as well.

The managed memory mapping, SPI, cycle scheduling, timers, RTC, GPIO and DAC implementation in `src/GeneralPlus.Core/Chips/Gpl951/`, `Machine/` and `External/` is an altered adaptation of `src/machine.cpp`, distributed under GPL-2.0-or-later. Its GPL951xx behavior derives from the MAME BSD-3-Clause implementations attributed to David Haywood; the video window behavior also retains Ryan Holtz's attribution. The BSD terms below continue to apply to those portions.

The GPL162xx in `src/GeneralPlus.Core/Chips/Gpl162/` adapts the register layout, sprite transfer and video interrupt behavior of MAME's `generalplus_gpl162xx_soc.cpp`, `generalplus_gpl162xx_b_soc.cpp` and `generalplus_gpl162xx_soc_video.cpp`, and its NAND boot follows `generalplus_gpl16250_nand.cpp`, all at revision fae79e2a5c8b99e325f00e515c2610e094773276. `Peripherals/Dma/DmaController.cs` adapts `generalplus_gpl_dma.cpp` and `Peripherals/Timers/TimerClock.cs` takes its timebase rates from `generalplus_gpl_timebase.cpp`. All are BSD-3-Clause, copyright David Haywood, the video portions also Ryan Holtz; the BSD terms below apply.

The managed persistence implementation in `src/GeneralPlus.Core/Storage/`, `Chips/Gpl951/Gpl951xx.Checkpoint.cs` and the owning `*.Persistence.cs` files in `Chips/Gpl951/` and `External/` adapts the file formats and state archive in the GPL-2.0-or-later `src/machine.cpp`. `Peripherals/Sound/SpgSoundProcessor.Persistence.cs` and `Peripherals/Sound/ImaAdpcm.Persistence.cs` archive state derived from the BSD-3-Clause sound and IMA implementations attributed above; their headers retain those notices.

`src/GeneralPlus.Core/Chips/Gpl951/IndependentBoot.cs` is an independently written high-level SPI/XIP bootstrap under GPL-2.0-or-later. It contains no vendor BIOS dump, vendor instruction sequences or captured vendor boot-state snapshots. It uses the supported BIOS fingerprint for native checkpoint compatibility without embedding its instructions.

The GPL951xx SoC, DMA, RTC, timebase, CHX and handheld driver references are BSD-3-Clause, copyright David Haywood. The GPL renderer and video implementation are BSD-3-Clause, copyright David Haywood and Ryan Holtz. SPG2xx audio is BSD-3-Clause, copyright Ryan Holtz and Jonathan Gevaryahu. IMA ADPCM is BSD-3-Clause, copyright Andrew Gardner and Aaron Giles. Additional copyright holders, where present, remain identified in individual files.

BSD-3-Clause terms for these portions:

Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.
3. Neither the name of the copyright holder nor the names of its contributors may be used to endorse or promote products derived from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

## Avalonia, SDL and their components (desktop app)

These are confined to `GeneralPlus.Player`; the managed emulator core references none of them.

- Avalonia 12.2.2, https://github.com/AvaloniaUI/Avalonia, MIT license, Copyright 2013-2026 © The AvaloniaUI Project.
- SkiaSharp and HarfBuzzSharp, https://github.com/mono/SkiaSharp, MIT license, © Microsoft Corporation. They contain Skia (BSD-3-Clause, Copyright Google Inc.) and HarfBuzz (MIT-style license).
- ANGLE, on Windows, through Avalonia.Angle.Windows.Natives, BSD-3-Clause, Copyright The ANGLE Project Authors.
- The Inter typeface, through Avalonia.Fonts.Inter, https://github.com/rsms/inter, SIL Open Font License 1.1, Copyright The Inter Project Authors.
- SDL3-CS 2026.1217.0, https://github.com/ppy/SDL3-CS, MIT license, Copyright (c) 2024 ppy Pty Ltd.
- SDL 3, https://github.com/libsdl-org/SDL, zlib license, Copyright (C) Sam Lantinga and the SDL contributors.

The MIT license:

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## ADPCM36 predictor research (mobigoemu)

The ADPCM36 predictor table in `src/audio.cpp` and `src/GeneralPlus.Core/Peripherals/Sound/SpgSoundProcessor.Adpcm36.cs` is adapted from Samuele Voltan's MIT-licensed mobigoemu research:
https://github.com/vs-sr-dev/mobigoemu/blob/main/src/gpl16250_audio.c
https://github.com/vs-sr-dev/mobigoemu/blob/main/docs/RECON.md

The source marks filters 1, 2, 4, 5, 6, 9, 13, 19, 23, 24, 27 and 29 as measured. The other coefficients are provisional estimates, not a claim of bit-exact hardware audio. Both production cores use the same table. Header sample counts, signed residuals, two-sample prediction, saturation, partial block alignment and header end-marker handling replace the earlier incomplete decoder. Existing checkpoint fields and their word-counter representation are retained.
MIT License

Copyright (c) 2026 Samuele Voltan

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Speech code tables (vgmstream)

The tables in `src/GeneralPlus.Core/Chips/Gpl162/SpeechCodeTables.cs` are constants of ITU-T Recommendation G.722.1. They were taken from
vgmstream's `src/coding/libs/g7221_data.h` and rearranged as the chip's decoder reads them: https://github.com/vgmstream/vgmstream

## Ghidra module

`tool/GeneralPlus.Ghidra` and `tool/GeneralPlus.GhidraCheck/CompareOpcodes.java` are original works under the
Apache License 2.0; its text is in `tool/GeneralPlus.Ghidra/LICENSE`. Ghidra itself is not included.
