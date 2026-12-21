// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B : IMachine
{
    private readonly VideoRenderer _renderer;

    /// <summary>Elapsed guest cycles since reset.</summary>
    public ulong Cycles => (ulong)Cpu.PendingCycles;

    /// <summary>Guest instructions executed since reset.</summary>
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
    public ushort[] Buttons { get; } = new ushort[4];

    /// <inheritdoc/>
    public void SetButton(int button, bool down, int port, int firstBit)
    {
        if ((uint)port >= Buttons.Length || (uint)button >= 16 || (uint)firstBit >= 16 || button + firstBit >= 16)
        {
            return;
        }
        int mask = 1 << (button + firstBit);
        Buttons[port] = (ushort)(down ? Buttons[port] & ~mask : Buttons[port] | mask);
    }

    /// <inheritdoc/>
    public ulong Frames => (ulong)VerticalBlanks / 2;

    /// <inheritdoc/>
    public void RunFrame()
    {
        // Hosts consume 30 frames/s. Both fields raise their own vertical interrupt.
        ulong start = Frames;
        Cpu.BeginExecution();
        try
        {
            while (Frames == start)
            {
                Cpu.Run(this, observeLoops: false);
            }
        }
        finally
        {
            Cpu.EndExecution();
        }
        Render(Pixels, PixelWidth, PixelHeight);
    }
}
