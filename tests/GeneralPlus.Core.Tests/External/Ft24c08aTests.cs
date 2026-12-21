// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using Xunit;

namespace GeneralPlus.Core.Tests.External;

public sealed class Ft24c08aTests
{
    [Fact]
    public void PageWriteWrapsWithinSixteenBytesAndReadCrossesBlocks()
    {
        var initial = new byte[1024];
        initial[0x200] = 0x56;
        var device = new Ft24c08a(initial);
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
}
