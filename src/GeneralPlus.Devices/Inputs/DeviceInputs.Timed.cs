// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

public sealed partial class DeviceInputs
{
    private const ulong FramesPerSecond = 30;
    private readonly Queue<(int Slot, bool Down, ulong Time)> _scheduled = new();

    /// <summary>
    /// Presses or releases an input slot during the frame about to run. Call in
    /// order of position, and <see cref="FinishFrame"/> after the frame.
    /// </summary>
    /// <param name="slot">A slot as in <see cref="SetSlot"/>.</param>
    /// <param name="down">True to press.</param>
    /// <param name="position">When: 0 at the start of the frame, 1 at its end.</param>
    public void ScheduleSlot(int slot, bool down, double position)
    {
        if (_timed is null || (position <= 0 && _scheduled.Count == 0))
        {
            SetSlot(slot, down);
            return;
        }
        ulong frame = _timed.CyclesPerSecond / FramesPerSecond;
        _scheduled.Enqueue((slot, down, _timed.Cycles + (ulong)(frame * position)));
        UpdateSampling();
    }

    /// <summary>Applies the scheduled changes that the frame did not reach.</summary>
    public void FinishFrame()
    {
        if (_scheduled.Count == 0)
        {
            return;
        }
        while (_scheduled.TryDequeue(out (int Slot, bool Down, ulong Time) change))
        {
            SetSlot(change.Slot, change.Down);
        }
        UpdateSampling();
    }

    // The power key resets a sleeping machine, which only works between frames.
    private void ApplyScheduled(ulong cycles)
    {
        while (_scheduled.TryPeek(out (int Slot, bool Down, ulong Time) change) && change.Time <= cycles
            && _timed is { Sleeping: false })
        {
            _scheduled.Dequeue();
            SetSlot(change.Slot, change.Down);
        }
    }
}
