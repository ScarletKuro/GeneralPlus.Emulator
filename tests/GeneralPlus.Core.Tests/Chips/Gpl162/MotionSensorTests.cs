// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>A motion sensor on the SPI controller, selected by port B pin 3.</summary>
public sealed class MotionSensorTests
{
    private const uint TransmitData = 0x7942;
    private const uint ReceiveStatus = 0x7943;
    private const uint ReceiveData = 0x7944;
    private const uint Status = 0x7945;
    private const uint PortBOutput = 0x7868;
    private const uint PortBDirection = 0x786a;
    private const uint PortBAttribute = 0x786b;
    private const ushort Select = 1 << 3;
    private const byte ReadSamples = 0x82;

    private static Gpl162xx Chip(bool sensor = true)
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41); // jump to self
        var chip = new Gpl162xx(image);
        if (sensor)
        {
            chip.ConnectMotionSensor(new Bma150(), new PortPin(1, 3));
        }
        chip.Write(PortBOutput, Select);
        chip.Write(PortBDirection, Select);
        chip.Write(PortBAttribute, Select);
        return chip;
    }

    private static byte[] Transfer(Gpl162xx chip, params byte[] sent)
    {
        chip.Write(PortBOutput, 0);
        byte[] received = [.. sent.Select(value => Exchange(chip, value))];
        chip.Write(PortBOutput, Select);
        return received;
    }

    private static byte Exchange(Gpl162xx chip, byte value)
    {
        chip.Write(TransmitData, value);
        return (byte)chip.Read(ReceiveData);
    }

    private static (int X, int Y, int Z) Sample(Gpl162xx chip)
    {
        byte[] received = Transfer(chip, ReadSamples, 0, 0, 0, 0, 0, 0);
        return (Axis(1), Axis(3), Axis(5));

        int Axis(int low) => (short)(received[low] | (received[low + 1] << 8)) >> 6;
    }

    [Theory]
    [InlineData(0x00, 256)]
    [InlineData(0x08, 128)]
    [InlineData(0x10, 64)]
    public void FirmwareReadsTheAccelerationInTheSelectedRange(byte range, int stepsPerG)
    {
        Gpl162xx chip = Chip();
        Assert.NotNull(chip.MotionSensor);
        chip.MotionSensor.SetAcceleration(-1000, 500, 1000);
        Transfer(chip, 0x14, range);

        Assert.Equal((-stepsPerG, stepsPerG / 2, stepsPerG), Sample(chip));
        Assert.Equal(range, Transfer(chip, 0x94, 0)[1]);
        Assert.Equal(2, Transfer(chip, 0x80, 0)[1] & 7);
        Assert.Empty(chip.UnmodelledFeatures);
    }

    [Fact]
    public void StrongAccelerationStopsAtTheEndOfTheRange()
    {
        Gpl162xx chip = Chip();
        Assert.NotNull(chip.MotionSensor);
        chip.MotionSensor.SetAcceleration(-16000, 16000, 0);
        Transfer(chip, 0x14, 0x10);
        Assert.Equal((-512, 511, 0), Sample(chip));
    }

    [Fact]
    public void ASleepingSensorKeepsItsLastSample()
    {
        Gpl162xx chip = Chip();
        Assert.NotNull(chip.MotionSensor);
        Transfer(chip, 0x14, 0x10);
        chip.MotionSensor.SetAcceleration(0, 0, 1000);
        Transfer(chip, 0x0a, 0x01);
        chip.MotionSensor.SetAcceleration(1000, 0, 0);
        Assert.Equal((0, 0, 64), Sample(chip));
        Transfer(chip, 0x0a, 0x00);
        Assert.Equal((64, 0, 0), Sample(chip));

        // A soft reset returns the range to its power-on value.
        Transfer(chip, 0x0a, 0x02);
        Assert.Equal((128, 0, 0), Sample(chip));
    }

    [Fact]
    public void DeselectingTheSensorEndsATransfer()
    {
        Gpl162xx chip = Chip();
        chip.Write(PortBOutput, 0);
        Exchange(chip, 0x80);
        chip.Write(PortBOutput, Select);
        // Nothing answers while the sensor is not selected.
        Assert.Equal(0xff, Exchange(chip, 0));
        // The next first byte is a register again, not data for the previous one.
        Assert.Equal(2, Transfer(chip, 0x80, 0)[1] & 7);
    }

    [Fact]
    public void TheControllerCountsTheBytesItReceived()
    {
        Gpl162xx chip = Chip();
        Assert.Equal((0, 0x02), (chip.Read(ReceiveStatus), chip.Read(Status)));
        chip.Write(PortBOutput, 0);
        for (int count = 1; count <= 9; count++)
        {
            chip.Write(TransmitData, 0x80);
            int held = Math.Min(count, 8);
            Assert.Equal((held, held == 8 ? 0x0e : 0x06), (chip.Read(ReceiveStatus), chip.Read(Status)));
        }
    }

    [Fact]
    public void ACheckpointContinuesATransferAndAResetEndsIt()
    {
        Gpl162xx chip = Chip();
        Assert.NotNull(chip.MotionSensor);
        chip.MotionSensor.SetAcceleration(1000, 0, 0);
        Transfer(chip, 0x14, 0x10);
        chip.Write(PortBOutput, 0);
        chip.Write(TransmitData, ReadSamples);
        chip.Write(TransmitData, 0);

        Gpl162xx restored = Chip();
        Transfer(restored, 0x14, 0x08);
        Assert.True(restored.TryRestoreCheckpoint(chip.CreateCheckpoint(), out string? error), error);
        Assert.Equal(chip.CreateCheckpoint(), restored.CreateCheckpoint());
        Assert.Equal(2, restored.Read(ReceiveStatus));
        restored.Read(ReceiveData);
        restored.Read(ReceiveData);
        Assert.Equal(64 >> 2, Exchange(restored, 0));

        restored.Reset();
        Assert.Equal(0, restored.Read(ReceiveStatus));
    }

    [Fact]
    public void WithoutADeviceTheControllerIsReported()
    {
        Gpl162xx chip = Chip(sensor: false);
        chip.Write(TransmitData, 0x80);
        Assert.Equal(["SPI without a known device"], chip.UnmodelledFeatures);
    }

    /// <summary>Unread answers of the running machine, more or fewer than the saved ones, are replaced.</summary>
    [Fact]
    public void ACheckpointReplacesTheReceivedBytes()
    {
        for (int saved = 0; saved <= 8; saved++)
        {
            Gpl162xx source = Queued(saved);
            byte[] checkpoint = source.CreateCheckpoint();
            for (int running = 0; running <= 8; running++)
            {
                Gpl162xx chip = Queued(running);

                Assert.True(chip.TryRestoreCheckpoint(checkpoint, out string? error), error);

                Assert.Equal(saved, chip.Read(ReceiveStatus));
                Assert.Equal(checkpoint, chip.CreateCheckpoint());
            }
        }

        static Gpl162xx Queued(int count)
        {
            Gpl162xx chip = Chip();
            for (int sent = 0; sent < count; sent++)
            {
                chip.Write(TransmitData, (ushort)sent);
            }
            return chip;
        }
    }

    [Fact]
    public void AResetRestartsTheSensorHeldTheSameWay()
    {
        Gpl162xx chip = Chip();
        Assert.NotNull(chip.MotionSensor);
        Transfer(chip, 0x14, 0x10);
        Transfer(chip, 0x0a, 1); // Sleep.
        chip.MotionSensor.SetAcceleration(1000, 0, 0);
        Assert.NotEqual((128, 0, 0), Sample(chip));

        chip.Reset();
        chip.Write(PortBOutput, Select);
        chip.Write(PortBDirection, Select);
        chip.Write(PortBAttribute, Select);

        Assert.Equal((128, 0, 0), Sample(chip)); // The range at power-on is 4 g.
    }
}
