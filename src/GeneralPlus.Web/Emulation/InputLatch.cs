// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Web.Emulation;

/// <summary>
/// Input state between emulated frames. A press counts for at least one
/// frame, so a tap that is pressed and released while a frame runs still
/// reaches the game.
/// </summary>
/// <remarks>
/// Key and button events arrive between frames, as messages; without the
/// latch, a short tap whose press and release land in the same gap would set
/// and clear the button before the game could read it.
/// </remarks>
internal sealed class InputLatch
{
    private uint _held;
    private uint _pressedSinceFrame;

    /// <summary>Record a press or release of an input index below 32.</summary>
    public void Set(int input, bool down)
    {
        uint bit = 1u << input;
        if (down)
        {
            _held |= bit;
            _pressedSinceFrame |= bit;
        }
        else
        {
            _held &= ~bit;
        }
    }

    /// <summary>The inputs down for the next frame: held now, or pressed since the last frame.</summary>
    public uint FrameState => _held | _pressedSinceFrame;

    /// <summary>A frame ran with <see cref="FrameState"/>.</summary>
    public void FrameRan()
    {
        _pressedSinceFrame = 0;
    }

    public void Clear()
    {
        _held = 0;
        _pressedSinceFrame = 0;
    }
}
