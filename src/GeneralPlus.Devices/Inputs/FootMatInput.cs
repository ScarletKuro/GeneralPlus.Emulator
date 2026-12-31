// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// A player on a <see cref="FootMatProfile"/>: standing in the middle, running or walking on the
/// spot, jumping, or jumping to a side and shuffling back.
/// </summary>
/// <param name="profile">The mat's contacts.</param>
public sealed class FootMatInput(FootMatProfile profile)
{
    private const int Left = 0b0000_0011_0000;
    private const int Right = 0b0000_1100_0000;
    private const int Standing = Left | Right;
    private const int SideStep = 2;
    // Durations in thirtieths of a second, chosen for a child's pace; firmware measures only the order and rhythm.
    private const int RunStep = 4;
    private const int WalkStep = 8;
    private const int Air = 8;
    private const int Landed = 10;
    private const int Shuffle = 4;
    private const int HomePress = 4;
    private const ulong UnitsPerSecond = 30;
    private readonly Queue<(int Pads, int Units)> _steps = new();
    private FootMatMove? _next;
    private bool _running;
    private bool _walking;
    private bool _leftFoot;
    private bool _started = true;
    private bool _homePressed;
    private ulong _stepEnds;
    private ulong _homeEnds;

    /// <summary>Whether the player is moving or holds the home key.</summary>
    public bool Moving { get; private set; }

    /// <summary>Machine time before which sampling changes nothing the machine can observe.</summary>
    internal ulong NextChange
    {
        get
        {
            if (!Moving)
            {
                return ulong.MaxValue;
            }
            if (!_started)
            {
                return 0;
            }
            return Math.Min(_stepEnds, _homePressed ? _homeEnds : ulong.MaxValue);
        }
    }

    /// <summary>Runs or walks on the spot while held; running wins.</summary>
    public void Walk(bool running, bool walking)
    {
        bool wasStill = !_running && !_walking;
        _running = running;
        _walking = walking;
        if (wasStill && (running || walking))
        {
            Start();
        }
    }

    /// <summary>Jumps, after the jump under way; only the last one asked for meanwhile follows.</summary>
    public void Jump(FootMatMove move)
    {
        _next = move;
        Start();
    }

    /// <summary>Presses the home key for a moment.</summary>
    public void PressHome(IInputPins machine)
    {
        profile.Home.Apply(machine, true);
        _homePressed = true;
        _homeEnds = 0;
        Start();
    }

    /// <summary>Puts both feet back in the middle and lets go of the home key.</summary>
    public void Stand(IInputPins machine)
    {
        _steps.Clear();
        _next = null;
        _running = false;
        _walking = false;
        _leftFoot = false;
        _homePressed = false;
        Moving = false;
        _stepEnds = 0;
        _started = true;
        profile.Home.Apply(machine, false);
        SetPads(machine, Standing);
    }

    /// <summary>Drives the contacts for the machine time of one input tick.</summary>
    public void Sample(IInputPins machine, ulong ticksPerSecond, ulong cycles)
    {
        if (!Moving)
        {
            return;
        }
        ulong unit = ticksPerSecond / UnitsPerSecond;
        if (_homePressed && _homeEnds == 0)
        {
            _homeEnds = cycles + (HomePress * unit);
        }
        else if (_homePressed && cycles >= _homeEnds)
        {
            _homePressed = false;
            profile.Home.Apply(machine, false);
        }
        _started = true;
        if (cycles >= _stepEnds)
        {
            Step(machine, unit, cycles);
        }
        Moving = _homePressed || _stepEnds != ulong.MaxValue;
    }

    /// <summary>An independent copy, movements under way included.</summary>
    internal FootMatInput Copy()
    {
        var copy = new FootMatInput(profile)
        {
            _next = _next,
            _running = _running,
            _walking = _walking,
            _leftFoot = _leftFoot,
            _started = _started,
            _homePressed = _homePressed,
            _stepEnds = _stepEnds,
            _homeEnds = _homeEnds,
            Moving = Moving
        };
        foreach ((int Pads, int Units) step in _steps)
        {
            copy._steps.Enqueue(step);
        }
        return copy;
    }

    private void Start()
    {
        // Standing still has no end; a movement may begin at the next tick.
        if (!Moving || _stepEnds == ulong.MaxValue)
        {
            _stepEnds = 0;
        }
        Moving = true;
        _started = false;
    }

    private void Step(IInputPins machine, ulong unit, ulong cycles)
    {
        if (_steps.Count == 0)
        {
            PlanSteps();
        }
        if (_steps.TryDequeue(out (int Pads, int Units) step))
        {
            SetPads(machine, step.Pads);
            _stepEnds = cycles + ((ulong)step.Units * unit);
            return;
        }
        SetPads(machine, Standing);
        _stepEnds = ulong.MaxValue;
    }

    private void PlanSteps()
    {
        if (_next is { } move)
        {
            _next = null;
            _steps.Enqueue((0, Air));
            int landing = move switch
            {
                FootMatMove.HopLeft => Standing >> SideStep,
                FootMatMove.HopRight => Standing << SideStep,
                _ => Standing
            };
            _steps.Enqueue((landing, Landed));
            if (landing != Standing)
            {
                // One foot is already in place; the other follows.
                _steps.Enqueue((landing & Standing, Shuffle));
                _steps.Enqueue((Standing, Shuffle));
            }
            return;
        }
        if (_running || _walking)
        {
            _leftFoot = !_leftFoot;
            _steps.Enqueue((_leftFoot ? Left : Right, _running ? RunStep : WalkStep));
        }
    }

    private void SetPads(IInputPins machine, int pads)
    {
        for (int pad = 0; pad < profile.Pads.Length; pad++)
        {
            profile.Pads[pad].Apply(machine, ((pads >> pad) & 1) != 0);
        }
    }
}
