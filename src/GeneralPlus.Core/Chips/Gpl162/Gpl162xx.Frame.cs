// SPDX-License-Identifier: GPL-2.0-or-later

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
    public List<short> Audio { get; } = [];

    /// <inheritdoc/>
    public ulong Frames => (ulong)VerticalBlanks / 2;

    /// <inheritdoc/>
    public void RunFrame()
    {
        if (_internalRomDump is not null)
        {
            StepFrame();
            return;
        }
        // Hosts consume 30 frames/s. Both fields raise their own vertical interrupt.
        ulong start = Frames;
        Audio.Clear();
        _steppedFrame = false;
        SettleExternalInterrupt();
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
        if (_lcd is not null)
        {
            ShowLcd(_lcd);
            return;
        }
        FollowPanel();
        if (Sleeping)
        {
            Array.Fill(_screen, 0xff000000u);
        }
        else if ((_memory[VideoControl] & FrameBase) != 0)
        {
            ShowFrameBuffer();
        }
        else
        {
            Render(_screen, ScreenWidth, ScreenHeight, _horizontalBlank.DrawnLines, PixelHeight);
        }
        ShowPanel();
    }
}
