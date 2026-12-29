// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>The board's sword identity contacts and two-phase insertion encoder.</summary>
public sealed class SwordInput
{
    private const ulong FramesPerSecond = 30;
    private readonly SwordProfile _profile;

    /// <summary>Number of encoder steps between withdrawn and fully inserted.</summary>
    public int MaximumDepth => _profile.MaximumDepth;
    private ulong _nextEdge;
    private ulong _lastCycles;
    private ulong _emptyUntil;
    private bool _present;
    private int _inserted = 1;

    /// <summary>One-based index of the configured sword identity reported while inserted.</summary>
    public int Sword { get; private set; } = 1;

    /// <summary>Current insertion depth in encoder steps, zero when withdrawn.</summary>
    public int Depth { get; private set; }

    /// <summary>Depth the sword moves toward, one encoder step per transition interval.</summary>
    public int TargetDepth { get; private set; }

    /// <summary>Whether the sword is fully withdrawn and idle, so another identity may be selected.</summary>
    public bool CanChangeSword => TargetDepth == 0;

    /// <summary>Creates a withdrawn sword using the first configured identity.</summary>
    /// <param name="profile">Identity and encoder wiring, depth range and timing.</param>
    public SwordInput(SwordProfile profile)
    {
        _profile = profile;
    }

    /// <summary>Selects the sword identity to report on the next insertion.</summary>
    /// <param name="sword">One-based identity index.</param>
    /// <returns>False when the index is out of range or the sword is not withdrawn.</returns>
    public bool SelectSword(int sword)
    {
        if (sword < 1 || sword > _profile.Identities.Length || !CanChangeSword)
        {
            return false;
        }
        Sword = sword;
        return true;
    }

    /// <summary>Sets the target insertion depth; zero withdraws the sword.</summary>
    /// <param name="depth">Target depth, clamped to 0 through <see cref="MaximumDepth"/>.</param>
    public void MoveTo(int depth)
    {
        TargetDepth = Math.Clamp(depth, 0, MaximumDepth);
    }

    /// <summary>Holds the sword at its current depth.</summary>
    public void Stop()
    {
        TargetDepth = Depth;
    }

    /// <summary>Withdraws the sword immediately and drives the idle identity and encoder levels.</summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    public void Reset(IAccessoryMachine machine)
    {
        Depth = 0;
        TargetDepth = 0;
        _present = false;
        _nextEdge = 0;
        _lastCycles = 0;
        _emptyUntil = 0;
        ApplyPins(machine);
    }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange
    {
        get
        {
            if (_present)
            {
                // A sword that is out is removed at once; one that is as deep as it is held rests.
                int target = Sword != _inserted ? 0 : TargetDepth;
                return Depth == 0 && target == 0 ? 0 : Depth == target ? ulong.MaxValue : _nextEdge;
            }
            return TargetDepth == 0 ? ulong.MaxValue : Sword != _inserted ? _emptyUntil : 0;
        }
    }

    /// <summary>
    /// Advances insertion toward the target: identity contacts engage first, then
    /// timed encoder edges step the depth so firmware counts depth and direction.
    /// </summary>
    /// <param name="machine">The emulated SoC whose input ports are driven.</param>
    /// <param name="cycles">Current machine cycle count.</param>
    public void Sample(IAccessoryMachine machine, ulong cycles)
    {
        if (cycles < _lastCycles)
        {
            _emptyUntil = 0;
            _nextEdge = cycles + (machine.CyclesPerSecond / FramesPerSecond * (ulong)_profile.EntryFrames);
            ApplyPins(machine);
        }
        _lastCycles = cycles;
        // A sword chosen while the last one is still sliding out goes in once that one is out.
        int target = _present && Sword != _inserted ? 0 : TargetDepth;
        if (_present && Depth == 0 && target == 0)
        {
            Remove(machine, cycles);
            return;
        }
        if (!_present && target > 0)
        {
            if (Sword != _inserted && cycles < _emptyUntil)
            {
                return;
            }
            _inserted = Sword;
            _present = true;
            ApplyPins(machine);
            // Identity contacts engage before the encoder. Allow the firmware's
            // normal frame scanner to enable both external interrupt inputs.
            _nextEdge = cycles + (machine.CyclesPerSecond / FramesPerSecond * (ulong)_profile.EntryFrames);
            return;
        }
        if (Depth == target || cycles < _nextEdge)
        {
            return;
        }

        Depth += target > Depth ? 1 : -1;
        if (Depth == 0)
        {
            Remove(machine, cycles);
        }
        else
        {
            ApplyPins(machine);
        }
        // Timed sensor edges let the actual ROM count depth and direction.
        _nextEdge = cycles + (machine.CyclesPerSecond / (ulong)_profile.TransitionsPerSecond);
    }

    // Firmware takes another sword only after it has seen the slot empty, as when changing by hand.
    private void Remove(IAccessoryMachine machine, ulong cycles)
    {
        _present = false;
        _emptyUntil = cycles + (machine.CyclesPerSecond / FramesPerSecond * (ulong)_profile.EntryFrames);
        ApplyPins(machine);
    }

    private void ApplyPins(IAccessoryMachine machine)
    {
        int identity = _present ? _profile.Identities[_inserted - 1].Value : 0;
        int phase = _profile.Phases[Depth % _profile.Phases.Length];
        for (int bit = 0; bit < 2; bit++)
        {
            _profile.IdentityPins[bit].Apply(machine, (identity & (1 << bit)) != 0);
        }
        for (int bit = 0; bit < 2; bit++)
        {
            _profile.EncoderPins[bit].Apply(machine, (phase & (1 << bit)) != 0);
        }
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal SwordInput Copy() => (SwordInput)MemberwiseClone();
}
