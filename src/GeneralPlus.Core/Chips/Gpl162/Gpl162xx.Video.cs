// SPDX-License-Identifier: GPL-2.0-or-later
// Sprite transfer and video interrupts derived from MAME generalplus_gpl162xx_soc_video.cpp,
// BSD-3-Clause, copyright David Haywood and Ryan Holtz.
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals;
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private const uint VideoInterruptEnable = 0x7062;
    private const uint VideoInterruptStatus = 0x7063;
    private const ushort VerticalBlankFlag = 0x0001;
    // Set with the blank's interrupt, for which some firmware tests it, and cleared by the end of
    // the blank: other firmware acknowledges only the interrupt, then waits for this bit to go.
    // In frame-base mode the TV reads the buffer on its own while the PPU draws, and firmware takes
    // the two interrupts one at a time, counting TV frames in this one. It is raised there at the end
    // of the blank instead, and stays until acknowledged.
    private const ushort FrameEndFlag = 0x0800;
    private const ushort SpriteTransferFlag = 0x0004;
    private readonly ushort[] _palette = new ushort[4096];
    private readonly ushort[] _sprites = new ushort[4096];

    // The time up to which ends of the blank have been handled.
    private long _blankTime;

    private readonly RandomNumberGenerator _random;

    private uint PaletteIndex(uint address) => ((_memory[0x703a] & 12u) << 6) + address - 0x7300;

    private uint SpriteIndex(uint address) => ((_memory[VideoRamBank] & 3u) << 10) + address - 0x7400;

    private void MapVideoRegisters(RegisterMap map)
    {
        map.MapWrite(VideoInterruptEnable, (_, _, _) => UpdateInterrupts());
        map.MapWrite(VideoInterruptStatus, (address, old, value) =>
        {
            _memory[address] = (ushort)(old & ~value);
            UpdateInterrupts();
        });
        map.MapWrite(0x7072, (_, _, value) => CopySprites(value));
        MapLineTables(map);
        MapFrameBufferRegisters(map);
        _random.Map(map);
        map.Declare(LineCounter, LineCounter, RegisterTiming.ReadsCurrentTime);
        map.MapRead(LineCounter, _ => CurrentLine());
        _horizontalBlank.Map(map);
        MapPositionInterrupt(map);
    }

    private long BlankEnd => (VerticalBlanks * FramePeriod) + BlankPeriod;

    private bool DrawsIntoBuffer => (_memory[VideoControl] & FrameBase) != 0;

    /// <summary>When the vertical blank under way ends, if that changes its flag, or never.</summary>
    private long NextBlankEnd()
        => (DrawsIntoBuffer || (_memory[VideoInterruptStatus] & FrameEndFlag) != 0) && Cpu.PendingCycles < BlankEnd
            ? BlankEnd
            : long.MaxValue;

    private void RaiseBlank()
    {
        // Also when firmware has switched the buffers off since it started the drawing.
        bool finished = FinishDrawing();
        if (!DrawsIntoBuffer)
        {
            _memory[VideoInterruptStatus] |= VerticalBlankFlag | FrameEndFlag;
        }
        else if (finished)
        {
            _memory[VideoInterruptStatus] |= VerticalBlankFlag;
        }
    }

    private void AdvanceBlank()
    {
        bool ended = _blankTime < BlankEnd && Cpu.PendingCycles >= BlankEnd;
        _blankTime = Cpu.PendingCycles;
        if (!DrawsIntoBuffer)
        {
            if (Cpu.PendingCycles >= BlankEnd)
            {
                _memory[VideoInterruptStatus] &= unchecked((ushort)~FrameEndFlag);
            }
        }
        else if (ended)
        {
            _memory[VideoInterruptStatus] |= FrameEndFlag;
        }
    }

    private void CopySprites(ushort count)
    {
        uint source = _memory[0x7070];
        uint destination = _memory[0x7071] & 0x3ffu;
        for (uint i = 0; i <= (count & 0x3ff) && destination + i < 0x400; i++)
        {
            ushort value = Read(source + i);
            _sprites[SpriteIndex(0x7400 + destination + i)] = value;
            _dma.Accessed?.Invoke(new DmaAccess(DmaAccess.SpriteCopy, source + i, value, Write: false, 0x7400 + destination + i));
            _dma.Accessed?.Invoke(new DmaAccess(DmaAccess.SpriteCopy, 0x7400 + destination + i, value, Write: true, source + i));
        }
        _memory[0x7072] = 0;
        if ((_memory[VideoInterruptEnable] & SpriteTransferFlag) != 0)
        {
            _memory[VideoInterruptStatus] |= SpriteTransferFlag;
            UpdateInterrupts();
        }
    }

    /// <summary>Renders the picture the PPU registers describe to an ARGB buffer, also in frame-base mode.</summary>
    public void Render(Span<uint> pixels, int width, int height)
    {
        Render(pixels, width, height, 0, height);
    }

    private void Render(Span<uint> pixels, int width, int height, int firstLine, int endLine)
    {
        _renderer.Render(_memory, _palette, _sprites, pixels, width, height, extendedPages: true,
            thirdPageRotation: _rotationTable, firstLine, endLine);
    }
}
