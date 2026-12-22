// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>
/// Input state between emulated frames. A press counts for at least one
/// frame, so a tap that is pressed and released while a frame runs still
/// reaches the game.
/// </summary>
/// <remarks>
/// Without the latch, a short tap whose press and release land between two
/// frames would set and clear the button before the game could read it.
/// </remarks>
public sealed class InputLatch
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

    /// <summary>The inputs down for the frame about to run: held now, or pressed since the last one was taken.</summary>
    public uint TakeFrameState()
    {
        uint state = _held | _pressedSinceFrame;
        _pressedSinceFrame = 0;
        return state;
    }

    /// <summary>Forget everything held or pressed.</summary>
    public void Clear()
    {
        _held = 0;
        _pressedSinceFrame = 0;
    }
}
