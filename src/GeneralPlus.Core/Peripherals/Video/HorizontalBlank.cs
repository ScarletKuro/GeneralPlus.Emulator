// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>
/// P_HB_Ctrl and P_HB_GO: the PPU stops before a chosen line and raises an interrupt,
/// so that firmware can change what the rest of the picture shows. The chip times the
/// stop and draws the lines above it with the registers of that moment.
/// </summary>
/// <remarks>
/// Documented for the GPL32900A, a later chip with the same registers. The PPU there
/// waits for P_HB_GO; here the picture always goes on, so firmware that starts it late
/// loses no lines.
/// </remarks>
internal sealed class HorizontalBlank(ushort[] memory)
{
    private const uint Control = 0x7073;
    private const uint Go = 0x7074;
    private const uint InterruptStatus = 0x7063;
    private const ushort Enable = 0x8000;
    private const ushort LineMask = 0x03ff;
    private const ushort Flag = 0x4000;

    // The drawn lines belong to a picture that is complete; the next stop starts another.
    private bool _complete;

    /// <summary>Lines of the current picture that stops have already drawn.</summary>
    internal int DrawnLines { get; private set; }

    internal bool Enabled => (memory[Control] & Enable) != 0;

    /// <summary>The line the PPU stops before.</summary>
    internal int Line => memory[Control] & LineMask;

    internal void Map(RegisterMap map)
    {
        map.Declare(Control, Control, RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges);
        map.MapWrite(Control, (address, _, value) => memory[address] = (ushort)(value & (Enable | LineMask)));
        map.MapWrite(Go, (address, _, _) => memory[address] = 0);
    }

    /// <summary>The PPU stops before its line: raises the interrupt flag.</summary>
    internal void Stop()
    {
        Raise(Flag);
    }

    /// <summary>Raises the flag of an interrupt inside the picture, which starts a new one after a complete one.</summary>
    internal void Raise(ushort flag)
    {
        memory[InterruptStatus] |= flag;
        if (_complete)
        {
            DiscardPicture();
        }
    }

    /// <summary>The first <paramref name="lines"/> lines are drawn; later ones follow the registers from here on.</summary>
    internal void KeepDrawnLines(int lines)
    {
        DrawnLines = lines;
    }

    /// <summary>The frame ends. Its picture can be drawn again until the next stop.</summary>
    internal void CompletePicture()
    {
        if (_complete)
        {
            // No stop came since the previous picture.
            DiscardPicture();
        }
        _complete = DrawnLines > 0;
    }

    internal void DiscardPicture()
    {
        DrawnLines = 0;
        _complete = false;
    }

    /// <param name="archive">The checkpoint being written or read.</param>
    /// <param name="lines">Lines of the picture.</param>
    internal void Archive(SessionArchive archive, int lines)
    {
        DrawnLines = archive.I32(DrawnLines);
        _complete = archive.Boolean(_complete);
        if (DrawnLines < 0 || DrawnLines > lines)
        {
            throw new InvalidDataException("Invalid session hardware state.");
        }
    }
}
