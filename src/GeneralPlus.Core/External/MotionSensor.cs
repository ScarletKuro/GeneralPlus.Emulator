// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>A motion sensor with an I²C register interface, fed with the acceleration and rotation the board feels.</summary>
public abstract class MotionSensor
{
    private readonly byte[] _registers = new byte[256];
    private readonly int[] _acceleration = [0, 0, 1000];
    private readonly int[] _rotation = new int[3];

    private protected MotionSensor()
    {
    }

    private protected Span<byte> Registers => _registers;

    /// <summary>Acceleration on X, Y and Z in milli-g.</summary>
    private protected ReadOnlySpan<int> Acceleration => _acceleration;

    /// <summary>Angular velocity around X, Y and Z in degrees per second.</summary>
    private protected ReadOnlySpan<int> Rotation => _rotation;

    /// <summary>Set acceleration in milli-g, including gravity.</summary>
    public void SetAcceleration(int x, int y, int z)
    {
        _acceleration[0] = Math.Clamp(x, -16000, 16000);
        _acceleration[1] = Math.Clamp(y, -16000, 16000);
        _acceleration[2] = Math.Clamp(z, -16000, 16000);
    }

    /// <summary>Set angular velocity in degrees per second; an accelerometer ignores it.</summary>
    public void SetRotation(int x, int y, int z)
    {
        _rotation[0] = Math.Clamp(x, -2000, 2000);
        _rotation[1] = Math.Clamp(y, -2000, 2000);
        _rotation[2] = Math.Clamp(z, -2000, 2000);
    }

    /// <summary>Read a register over the bus.</summary>
    /// <param name="register">Register address.</param>
    public abstract byte ReadRegister(byte register);

    /// <summary>Write a register over the bus.</summary>
    /// <param name="register">Register address.</param>
    /// <param name="value">Byte written by the firmware.</param>
    public abstract void WriteRegister(byte register, byte value);

    /// <summary>The register that follows one in a transfer of several bytes.</summary>
    internal virtual byte NextRegister(byte register) => (byte)(register + 1);

    /// <summary>Restores the power-on state, still held the same way.</summary>
    internal virtual void Reset()
    {
        Registers.Clear();
    }

    internal virtual void Archive(SessionArchive archive)
    {
        archive.Values(_registers);
        for (int axis = 0; axis < 3; axis++)
        {
            _acceleration[axis] = archive.I32(_acceleration[axis]);
            _rotation[axis] = archive.I32(_rotation[axis]);
            if (_acceleration[axis] is < -16000 or > 16000 || _rotation[axis] is < -2000 or > 2000)
            {
                throw new InvalidDataException("Invalid motion sensor sample.");
            }
        }
    }
}
