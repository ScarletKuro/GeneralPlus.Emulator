// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// Turns the level changes of an infrared LED into the light a receiver would detect: a
/// receiver sees only a flickering LED, a few flashes after it starts, until a little
/// after the last one.
/// </summary>
internal sealed class InfraredCarrier(ulong cyclesPerSecond)
{
    // Six flashes of the carrier.
    private const int ChangesToDetect = 12;

    // Level changes further apart than this are no carrier: 0.1 ms, about eight half-periods at 38 kHz.
    private readonly ulong _gap = cyclesPerSecond / 10_000;
    private ulong _last;
    private int _changes;

    /// <summary>Whether the light is detected.</summary>
    public bool Lit { get; private set; }

    /// <summary>The light changed: when, and to what.</summary>
    public event Action<ulong, bool>? Changed;

    /// <summary>The LED changed level.</summary>
    public void Change(ulong time)
    {
        Advance(time);
        _last = time;
        if (!Lit && ++_changes == ChangesToDetect)
        {
            Set(time, true);
        }
    }

    /// <summary>Time has passed without the LED changing.</summary>
    public void Advance(ulong time)
    {
        if (time <= _last + _gap)
        {
            return;
        }
        _changes = 0;
        if (Lit)
        {
            Set(_last + _gap, false);
        }
    }

    private void Set(ulong time, bool lit)
    {
        Lit = lit;
        Changed?.Invoke(time, lit);
    }
}
