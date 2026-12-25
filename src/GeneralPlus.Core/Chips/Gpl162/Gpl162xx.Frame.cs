// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private readonly VideoRenderer _renderer;

    /// <inheritdoc/>
    public ulong Cycles => (ulong)Cpu.PendingCycles;

    /// <inheritdoc/>
    public ulong Instructions => Cpu.InstructionCount;

    /// <inheritdoc/>
    public int PixelWidth => 320;

    /// <inheritdoc/>
    public int PixelHeight => 240;

    /// <inheritdoc/>
    public uint[] Pixels { get; } = new uint[320 * 240];

    /// <inheritdoc/>
    public List<short> Audio { get; } = [];

    /// <inheritdoc/>
    public ulong Frames => (ulong)VerticalBlanks / 2;

    /// <inheritdoc/>
    public void RunFrame()
    {
        // Hosts consume 30 frames/s. Both fields raise their own vertical interrupt.
        ulong start = Frames;
        Audio.Clear();
        _steppedFrame = false;
        Cpu.BeginExecution();
        try
        {
            while (Frames == start)
            {
                if (Waiting || Sleeping)
                {
                    AdvanceStopped();
                    continue;
                }
                Cpu.Run(this, observeLoops: true);
            }
        }
        finally
        {
            Cpu.EndExecution();
        }
        _horizontalBlank.CompletePicture();
        Render();
    }

    /// <inheritdoc/>
    public void Render()
    {
        if (Sleeping)
        {
            Array.Fill(Pixels, 0xff000000u);
        }
        else if ((_memory[VideoControl] & FrameBase) != 0)
        {
            ShowFrameBuffer();
        }
        else
        {
            Render(Pixels, PixelWidth, PixelHeight, _horizontalBlank.DrawnLines, PixelHeight);
        }
    }
}
