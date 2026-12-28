// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;

namespace GeneralPlus.Devices.Profiles;

/// <summary>A motion sensor on the chip's I²C controller, on two GPIO pins that firmware drives as a bus, or on the SPI controller.</summary>
/// <remarks>The hardware identity in released saves holds this record's text, so new properties must not join it.</remarks>
public sealed record MotionProfile
{
    /// <summary>The sensor boards connect to an SPI controller; see <see cref="DeviceProfile.MotionSelect"/>.</summary>
    internal const string Bma150 = "bma150";

    /// <summary>Sensor model: <c>sh3001</c>, <c>da217</c> or <c>lis3dh</c> on an I²C bus, <c>bma150</c> on the SPI controller.</summary>
    public string Sensor { get; init; } = "sh3001";
    /// <summary>The raw GPIO pin carrying the I²C clock, with <c>activeLow: false</c>; omitted together with <see cref="Data"/> for the chip's I²C controller.</summary>
    public InputSignal? Clock { get; init; }
    /// <summary>The raw GPIO pin carrying the I²C data line, with <c>activeLow: false</c>.</summary>
    public InputSignal? Data { get; init; }
    /// <summary>Seven-bit I²C address, 0x08–0x77; defaults to 0x36 (54).</summary>
    public byte Address { get; init; } = 0x36;

    /// <summary>The sensor and its connection.</summary>
    /// <exception cref="InvalidDataException">The model, address or pins are not valid.</exception>
    internal MotionSensorWiring GetWiring()
    {
        MotionSensorModel model = Sensor switch
        {
            "sh3001" => MotionSensorModel.Sh3001,
            "da217" => MotionSensorModel.Da217,
            "lis3dh" => MotionSensorModel.Lis3dh,
            _ => throw new InvalidDataException($"Unknown motion sensor '{Sensor}'."),
        };
        if (Address is < 8 or > 0x77 || (Clock is null) != (Data is null))
        {
            throw new InvalidDataException("A motion sensor needs a 7-bit I²C address, and both bus pins or neither.");
        }
        if (Clock is null || Data is null)
        {
            return new MotionSensorWiring(model, Address, null);
        }
        if (Clock is not { Type: "gpio", ActiveLow: false, Port: { } clockPort, Bit: { } clockBit }
            || Data is not { Type: "gpio", ActiveLow: false, Port: { } dataPort, Bit: { } dataBit })
        {
            throw new InvalidDataException("I²C pins are raw GPIO pins with activeLow false.");
        }
        return new MotionSensorWiring(model, Address, new I2cPins(clockPort[0] - 'A', clockBit, dataPort[0] - 'A', dataBit));
    }
}
