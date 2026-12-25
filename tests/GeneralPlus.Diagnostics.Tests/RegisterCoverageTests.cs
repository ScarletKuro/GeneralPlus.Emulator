// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Diagnostics.Debugging;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class RegisterCoverageTests
{
    // Registers neither chip has a handler for.
    private const uint Unknown = 0x70f0;
    private const uint Setting = 0x70f1;
    private const uint Status = 0x70f2;
    private const uint LateSetting = 0x70f3;
    private const uint RandomNumber = 0x70e1;

    [Fact]
    public void OnlyReadsNothingStandsBehindAreUnanswered()
    {
        Gpl951xx machine = TestMachine.Create();
        using var coverage = new RegisterCoverage(machine);
        machine.Bus.Write(Setting, 0x1234);
        machine.Bus.Read(Setting);
        machine.Bus.Read(RandomNumber);
        machine.Bus.Memory[Status] = 1; // as a peripheral raises a flag
        machine.Bus.Read(Status);
        machine.Bus.Read(Unknown);
        machine.Bus.Read(Unknown);

        machine.Bus.Read(LateSetting);
        machine.Bus.Write(LateSetting, 1);

        Assert.Equal([new UnansweredRead(Unknown, 2, machine.Frames)], coverage.Unanswered());
        Assert.Equal([LateSetting], coverage.ReadBeforeWritten());
        Assert.Equal([Setting], coverage.ReadBack());
    }

    [Fact]
    public void AnEarlierObserverKeepsReceivingAccessesAndIsRestored()
    {
        Gpl951xx machine = TestMachine.Create();
        int observed = 0;
        Action<uint, ushort, bool> observer = (_, _, _) => observed++;
        machine.Bus.RegisterAccessed = observer;
        using (new RegisterCoverage(machine))
        {
            machine.Bus.Read(Unknown);
        }

        Assert.Equal(1, observed);
        Assert.Same(observer, machine.Bus.RegisterAccessed);
    }
}
