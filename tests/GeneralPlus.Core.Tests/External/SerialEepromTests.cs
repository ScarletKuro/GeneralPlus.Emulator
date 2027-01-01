// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using Xunit;

namespace GeneralPlus.Core.Tests.External;

public sealed class SerialEepromTests
{
    [Fact]
    public void PageWriteWrapsWithinSixteenBytesAndReadCrossesBlocks()
    {
        var initial = new byte[1024];
        initial[0x200] = 0x56;
        var device = new SerialEeprom(initial);
        bool level = true;
        var master = new I2cTestMaster((clock, data) => level = device.Update(clock, data), () => level);
        master.Start();
        Assert.False(master.Write(0xa8));
        master.Stop();
        master.Start();
        Assert.True(master.Write(0xa2));
        Assert.True(master.Write(0xff));
        Assert.True(master.Write(0x12));
        Assert.True(master.Write(0x34));
        master.Stop();
        master.Start();
        Assert.True(master.Write(0xa2));
        Assert.True(master.Write(0xff));
        master.Start();
        Assert.True(master.Write(0xa3));
        Assert.Equal(0x12, master.Read(true));
        Assert.Equal(0x56, master.Read());
        master.Stop();
        master.Start();
        Assert.True(master.Write(0xa2));
        Assert.True(master.Write(0xf0));
        master.Start();
        Assert.True(master.Write(0xa3));
        Assert.Equal(0x34, master.Read());
        master.Stop();
        Assert.Equal(0, initial[0x1ff]);
    }

    /// <summary>The smallest device writes half as many bytes at once as the others.</summary>
    [Fact]
    public void ThePagesOfTheSmallestDeviceHoldEightBytes()
    {
        var device = new SerialEeprom(new byte[256]);
        bool level = true;
        var master = new I2cTestMaster((clock, data) => level = device.Update(clock, data), () => level);
        master.Start();
        Assert.True(master.Write(0xa0));
        Assert.True(master.Write(0x0f));
        Assert.True(master.Write(0x12));
        Assert.True(master.Write(0x34));
        master.Stop();
        Assert.Equal(0x12, device.Contents[0x0f]);
        Assert.Equal(0x34, device.Contents[0x08]);
        Assert.Equal(0, device.Contents[0x10]);
    }

    [Theory]
    [InlineData(256, 0xa0)]
    [InlineData(512, 0xa2)]
    [InlineData(1024, 0xa6)]
    [InlineData(2048, 0xae)]
    public void ReadsWrapAfterTheLastBlock(int size, byte lastBlock)
    {
        var initial = new byte[size];
        initial[0] = 0x12;
        initial[^1] = 0x34;
        var device = new SerialEeprom(initial);
        bool level = true;
        var master = new I2cTestMaster((clock, data) => level = device.Update(clock, data), () => level);
        master.Start();
        Assert.False(master.Write((byte)(lastBlock + 2)));
        master.Stop();
        master.Start();
        Assert.True(master.Write(lastBlock));
        Assert.True(master.Write(0xff));
        master.Start();
        Assert.True(master.Write((byte)(lastBlock + 1)));
        Assert.Equal(0x34, master.Read(true));
        Assert.Equal(0x12, master.Read());
        master.Stop();
        Assert.Throws<InvalidDataException>(() => new SerialEeprom(new byte[128]));
    }
}
