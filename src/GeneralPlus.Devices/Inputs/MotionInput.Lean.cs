// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

public sealed partial class MotionInput
{
    // How far a held direction leans the device sideways or towards the player, in degrees.
    private const int LeanDegrees = 45;
    // Leaned back all the way it lies flat, screen up.
    private const int FlatDegrees = 90;
    private const int DegreesPerSecond = 300;
    // A shake swings smoothly, as a hand does: a sensor read a few times a second sees every
    // strength in between, where a sudden change could leave its range from one read to the next.
    private const int ShakeStrength = 1500;
    private const double ShakesPerSecond = 4.5;

    private readonly Mounting? _mounting = lean is null ? null : new Mounting(lean);
    // How far the device leans to the right, and its top away from the player.
    private Swing _side = new(0, SideSpeed(lean));
    private Swing _back = new(lean?.RestDegrees ?? 0, DegreesPerSecond);
    // How far it is turned over in the hands, with the screen still towards the player.
    private Swing _over = new(0, DegreesPerSecond);

    // A wheel is turned further than a device is leaned, in the same time.
    private int SideDegrees => lean?.WheelDegrees ?? LeanDegrees;
    private bool Steered => lean?.WheelDegrees is not null;
    private int RestDegrees => _mounting?.RestDegrees ?? 0;
    private int OverDegrees => Flipped ? 180 : 0;

    private void Lean(int side, int lift, IMotionMachine machine)
    {
        int back = lift switch
        {
            _ when Steered => RestDegrees,
            > 0 => FlatDegrees,
            < 0 => RestDegrees - LeanDegrees,
            _ => RestDegrees
        };
        int sideDegrees = side == 0 ? _wheel * SideDegrees / MaximumTilt : side * SideDegrees;
        _side.MoveTo(sideDegrees, machine.Cycles, machine.CyclesPerSecond);
        _back.MoveTo(back, machine.Cycles, machine.CyclesPerSecond);
        _over.MoveTo(OverDegrees, machine.Cycles, machine.CyclesPerSecond);
        _moving = true;
    }

    private static int SideSpeed(LeanProfile? lean)
    {
        return lean?.AimButton is not null ? AimDegreesPerSecond : DegreesPerSecond * (lean?.WheelDegrees ?? LeanDegrees) / LeanDegrees;
    }

    private void StraightenUp()
    {
        _side = new Swing(0, SideSpeed(lean));
        _back = new Swing(RestDegrees, DegreesPerSecond);
        _over = new Swing(OverDegrees, DegreesPerSecond);
    }

    // At rest a sensor feels one g straight up, which each side of the device shares in as
    // far as it points that way. A shake runs along the device, from top to bottom.
    private void SampleLeaned(Mounting mounting, MotionSensor sensor, ulong cycles, ulong elapsed, ulong second)
    {
        int side = _side.At(cycles, second);
        int back = _back.At(cycles, second);
        int over = _over.At(cycles, second);
        _moving = _gesture != MotionGesture.None || _spinning || side != _side.Target || back != _back.Target || over != _over.Target;
        double sideways = side * Math.PI / 180;
        double backwards = back * Math.PI / 180;
        double turned = over * Math.PI / 180;
        // What the player's right and up share in, then the device's own sides, turned from them.
        double playerRight = -Math.Sin(sideways);
        double playerUp = Math.Cos(sideways) * Math.Cos(backwards);
        int right = Milli((playerRight * Math.Cos(turned)) - (playerUp * Math.Sin(turned)));
        int top = Milli((playerUp * Math.Cos(turned)) + (playerRight * Math.Sin(turned)));
        int front = Milli(Math.Cos(sideways) * Math.Sin(backwards));
        if (Swung)
        {
            (int across, int towards) = BladeAcceleration(cycles, elapsed, second);
            right += across;
            front += towards;
        }
        else if (_gesture == MotionGesture.Shake)
        {
            top += (int)(Math.Sin(2 * Math.PI * ShakesPerSecond * elapsed / second) * ShakeStrength);
        }
        Span<int> axes = stackalloc int[3];
        mounting.Place(new Vector3(right, top, front), axes);
        sensor.SetAcceleration(axes[0], axes[1], axes[2]);
    }

    private static int Milli(double share) => (int)Math.Round(share * Gravity);

    private sealed class Mounting(LeanProfile profile)
    {
        public (int Index, int Sign) Right { get; } = LeanProfile.Axis(profile.Right);
        public (int Index, int Sign) Top { get; } = LeanProfile.Axis(profile.Top);
        public (int Index, int Sign) Front { get; } = LeanProfile.Axis(profile.Front);
        public int RestDegrees { get; } = profile.RestDegrees;

        /// <summary>Turns a vector along right, top and front into the sensor's X, Y and Z.</summary>
        public void Place(Vector3 sides, Span<int> axes)
        {
            axes[Right.Index] = (int)MathF.Round(sides.X) * Right.Sign;
            axes[Top.Index] = (int)MathF.Round(sides.Y) * Top.Sign;
            axes[Front.Index] = (int)MathF.Round(sides.Z) * Front.Sign;
        }
    }
}
