// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>Preserves single-contact transitions when several pointer events arrive between frames.</summary>
public sealed class TouchInput(TouchScreenProfile profile)
{
    private readonly Queue<int> _pending = new();
    private int _requested;
    private ulong _next;

    /// <summary>Queue region 1–4, or zero to lift the contact.</summary>
    public void SetRegion(Gpl951xx machine, int region)
    {
        if (region == _requested)
        {
            return;
        }
        _requested = region;
        _pending.Enqueue(region);
        Sample(machine, machine.Cycles);
    }

    /// <summary>Allow each region to pass the controller's scan filter and firmware debounce.</summary>
    public void Sample(Gpl951xx machine, ulong cycles)
    {
        if (_pending.Count != 0 && cycles >= _next)
        {
            int region = _pending.Dequeue();
            machine.CapacitiveTouchMask = region == 0 ? (ushort)0 : (ushort)(1 << profile.Channels[region - 1]);
            _next = cycles + Gpl951xx.FrameCycles * 6;
        }
    }

    /// <summary>Immediately lift the contact and discard queued movement.</summary>
    public void Release(Gpl951xx machine)
    {
        _pending.Clear();
        _requested = 0;
        _next = 0;
        machine.CapacitiveTouchMask = 0;
    }
}
