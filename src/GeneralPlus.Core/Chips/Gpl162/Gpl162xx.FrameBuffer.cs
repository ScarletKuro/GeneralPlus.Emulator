// SPDX-License-Identifier: GPL-2.0-or-later
// Register names from MAME generalplus_gpl162xx_soc_video.cpp, BSD-3-Clause,
// copyright David Haywood and Ryan Holtz, which does not implement this mode.
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// Frame-base video, selected by PPU control bit 7. The PPU draws a picture into
/// the output buffer only when firmware starts it, and the display shows the input
/// buffer. Firmware swaps the two for every picture, so the last finished one stays
/// on screen while it loads graphics. Without the bit the display shows what the
/// PPU registers describe.
/// </summary>
/// <remarks>
/// In interlaced VGA every start draws the lines of one field, and firmware swaps the buffers after
/// both. Which field is next is a bit of the start register, which changes when a field is finished:
/// firmware prepares the other field's lines as soon as it has started one.
/// </remarks>
public sealed partial class Gpl162xx
{
    private const uint InputBufferAddress = 0x7078;
    private const uint OutputBufferAddress = 0x707a;
    private const uint FrameBufferStart = 0x707c;
    private const uint VideoControl = 0x707f;
    private const ushort FrameBase = 0x0080;
    // RGBG and the monochrome formats; the only modelled one is RGB565.
    private const ushort OtherFrameFormats = 0x0d00;
    private const ushort PictureScan = VgaPicture | 0x0020;
    private const ushort FieldFlag = 0x4000;
    private const ushort DrawingStarted = 0x0001;
    private uint[] _drawnPixels = [];

    private int FrameWords => ScreenWidth * ScreenHeight;

    private bool DrawsFields => (_memory[VideoControl] & (FrameBase | PictureScan)) == (FrameBase | VgaPicture);

    private void MapFrameBufferRegisters(RegisterMap map)
    {
        // The mode decides when the frame end is raised.
        map.Declare(VideoControl, VideoControl, RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges);
        // The display takes a new input buffer at once.
        map.MapRead(FrameBufferStart, address => (ushort)(0x8000 | (DrawsFields ? _memory[address] & FieldFlag : 0)));
        map.MapWrite(FrameBufferStart, (address, old, value) =>
        {
            if (DrawsFields)
            {
                _memory[address] = (ushort)((old & FieldFlag) | (value & DrawingStarted));
            }
            if ((value & 1) != 0 && (_memory[VideoControl] & FrameBase) != 0)
            {
                DrawFrameBuffer();
            }
        });
    }

    /// <summary>Draws the picture the PPU registers describe into the output buffer.</summary>
    private void DrawFrameBuffer()
    {
        if ((_memory[VideoControl] & PictureScan) == PictureScan)
        {
            NoteUnmodelled("640 x 240 picture");
        }
        if ((_memory[VideoControl] & OtherFrameFormats) != 0)
        {
            NoteUnmodelled("frame buffer format");
        }
        if (_horizontalBlank.Enabled)
        {
            NoteUnmodelled("horizontal blank while drawing a frame buffer");
        }
        Span<ushort> buffer = FrameBuffer(OutputBufferAddress, out uint address);
        if (buffer.IsEmpty || (_readOnlyExternal && !IsExternalRam(address)))
        {
            return;
        }
        if (_drawnPixels.Length != buffer.Length)
        {
            _drawnPixels = new uint[buffer.Length];
        }
        int width = ScreenWidth;
        int first = DrawsFields && (_memory[FrameBufferStart] & FieldFlag) != 0 ? 1 : 0;
        int step = DrawsFields ? 2 : 1;
        Render(_drawnPixels, width, ScreenHeight, first, ScreenHeight, step);
        for (int line = first; line < ScreenHeight; line += step)
        {
            StoreLine(_drawnPixels.AsSpan(line * width, width), buffer.Slice(line * width, width));
        }
        Cpu.OnCodeMemoryChanged(address, (uint)FrameWords);
    }

    private static void StoreLine(ReadOnlySpan<uint> pixels, Span<ushort> buffer)
    {
        for (int i = 0; i < buffer.Length; i++)
        {
            uint color = pixels[i];
            buffer[i] = (ushort)(((color >> 8) & 0xf800) | ((color >> 5) & 0x07e0) | ((color >> 3) & 0x001f));
        }
    }

    /// <summary>Ends the field firmware started drawing, when the next one can follow.</summary>
    private void FinishField()
    {
        if (DrawsFields && (_memory[FrameBufferStart] & DrawingStarted) != 0)
        {
            _memory[FrameBufferStart] ^= FieldFlag | DrawingStarted;
        }
    }

    /// <summary>Copies the input buffer to the screen.</summary>
    private void ShowFrameBuffer()
    {
        ReadOnlySpan<ushort> buffer = FrameBuffer(InputBufferAddress, out _);
        for (int i = 0; i < buffer.Length; i++)
        {
            uint word = buffer[i];
            uint red = word >> 11;
            uint green = (word >> 5) & 0x3f;
            uint blue = word & 0x1f;
            _screen[i] = 0xff000000
                | (((red << 3) | (red >> 2)) << 16)
                | (((green << 2) | (green >> 4)) << 8)
                | ((blue << 3) | (blue >> 2));
        }
    }

    /// <summary>The buffer an address register pair selects; empty outside the modelled external RAM.</summary>
    private Span<ushort> FrameBuffer(uint register, out uint address)
    {
        address = ((_memory[register + 1] & 0x7ffu) << 16) | _memory[register];
        if (address >= ExternalStart && address + FrameWords <= ExternalStart + _externalWords)
        {
            return _memory.AsSpan((int)address, FrameWords);
        }
        NoteUnmodelled("frame buffer address");
        return default;
    }
}
