// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Hosting.Tests;

public sealed class MachineLinkTests
{
    private readonly LinkProfile _profile = new();

    [Fact]
    public void APortLastsAsLongAsItsMachineAndTransport()
    {
        var link = new MachineLink();
        var machine = new Gpl951xx();
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();

        link.Sync(machine, _profile, null);
        Assert.Null(link.Port);
        link.Sync(machine, _profile, first);
        ILinkPort? port = link.Port;
        Assert.NotNull(port);
        link.Sync(machine, _profile, first);
        Assert.Same(port, link.Port);

        link.Sync(machine, _profile, second);
        Assert.NotSame(port, link.Port);
        port = link.Port;
        link.Sync(new Gpl951xx(), _profile, second);
        Assert.NotSame(port, link.Port);

        link.Sync(machine, null, second);
        Assert.Null(link.Port);
    }

    [Fact]
    public void ARestartedLinkGetsANewPort()
    {
        var link = new MachineLink();
        var machine = new Gpl951xx();
        (ILinkTransport transport, _) = LoopbackLinkTransport.CreatePair();
        link.Sync(machine, _profile, transport);
        ILinkPort? port = link.Port;

        link.Restart();
        Assert.Null(link.Port);
        link.Sync(machine, _profile, transport);

        Assert.NotNull(link.Port);
        Assert.NotSame(port, link.Port);
    }
}
