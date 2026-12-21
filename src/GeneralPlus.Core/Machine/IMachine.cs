// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Machine;

/// <summary>One host update at 30 Hz. Execution and bus dispatch remain chip-local.</summary>
public interface IMachine : IInputPins
{
    /// <summary>Advance the chip and publish its latest video and stereo samples.</summary>
    void RunFrame();

    /// <summary>Restart firmware while retaining persistent devices.</summary>
    void Reset();

    /// <summary>Completed host updates since reset.</summary>
    ulong Frames { get; }

    /// <summary>Width of the visible frame.</summary>
    int PixelWidth { get; }

    /// <summary>Height of the visible frame.</summary>
    int PixelHeight { get; }

    /// <summary>Reusable ARGB frame buffer, borrowed until the next update.</summary>
    uint[] Pixels { get; }

    /// <summary>Interleaved stereo PCM, empty for silent machines.</summary>
    List<short> Audio { get; }
}
