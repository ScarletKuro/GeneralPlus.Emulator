// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class InfraredLinkPortTests
{
    private const uint PortCData = 0x7870;
    private const uint PortCDirection = 0x7872;
    private const uint PortCAttribute = 0x7873;
    private const ushort Led = 0x0040;
    private const ushort Receiver = 0x0080;

    private static Gpl162xx Chip()
    {
        var image = new byte[0x20000];
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x9000), 0xee41); // jump to self
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectInfrared(new PortPin(2, 6), new PortPin(2, 7));
        chip.Write(PortCAttribute, Led);
        chip.Write(PortCDirection, Led);
        return chip;
    }

    private static ulong Milliseconds(Gpl162xx chip, double time) => (ulong)(chip.CyclesPerSecond * time / 1000);

    /// <summary>Flickers the LED at 38 kHz for a time, as firmware does.</summary>
    private static void Flicker(Gpl162xx chip, ulong start, ulong length)
    {
        ulong halfPeriod = chip.CyclesPerSecond / 76_000;
        for (ulong time = start; time < start + length; time += halfPeriod)
        {
            chip.InfraredLedChanged!(time);
        }
    }

    private static bool SeesLight(Gpl162xx chip) => (chip.Read(PortCData) & Receiver) == 0;

    /// <summary>Two linked machines that have agreed on their times, the second started later.</summary>
    private static (Gpl162xx Sender, InfraredLinkPort SenderPort, Gpl162xx Receiver, InfraredLinkPort ReceiverPort) Link(
        ILinkTransport first, ILinkTransport second)
    {
        Gpl162xx sender = Chip();
        for (int frame = 0; frame < 7; frame++)
        {
            sender.RunFrame();
        }
        Gpl162xx receiver = Chip();
        var senderPort = new InfraredLinkPort(sender, first);
        var receiverPort = new InfraredLinkPort(receiver, second);
        for (int round = 0; round < 3; round++)
        {
            senderPort.Poll();
            receiverPort.Poll();
        }
        return (sender, senderPort, receiver, receiverPort);
    }

    [Fact]
    public void LightArrivesTheDelayLaterForAsLongAsItWasSent()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            ulong sent = sender.Cycles + Milliseconds(sender, 2);
            Flicker(sender, sent, Milliseconds(sender, 4));
            ulong arrival = receiver.Cycles + Milliseconds(receiver, 2 + InfraredLinkPort.DelayMilliseconds);
            sender.RunFrame();
            senderPort.Poll();

            Func<ulong, bool>? receives = receiver.InfraredReceived;
            Assert.NotNull(receives);
            Assert.False(receives(arrival));
            Assert.True(receives(arrival + Milliseconds(receiver, 0.3)));
            Assert.True(receives(arrival + Milliseconds(receiver, 3.9)));
            Assert.False(receives(arrival + Milliseconds(receiver, 4.3)));
            Assert.Equal(0, receiverPort.TakeStatistics().LateChanges);
        }
    }

    [Fact]
    public void ASteadyLedIsNotLight()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            sender.Write(PortCData, Led);
            sender.RunFrame();
            senderPort.Poll();
            receiver.RunFrame();

            Assert.False(SeesLight(receiver));
            Assert.Equal(0, senderPort.TakeStatistics().SentChanges);
        }
    }

    [Fact]
    public void AfterItsOwnLightAProgramWaitsUntilTheOtherDeviceCouldHaveAnswered()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            Func<ulong, bool>? answers = sender.InfraredReceived;
            Assert.NotNull(answers);
            ulong start = sender.Cycles;
            Flicker(sender, start, Milliseconds(sender, 1));
            bool light = false;
            var reader = new Thread(() => light = answers(start + Milliseconds(sender, 14)));
            reader.Start();
            Assert.False(reader.Join(50));

            // Seen after 5 ms, answered at once, and the answer takes another 5 ms.
            receiverPort.Poll();
            Flicker(receiver, receiver.Cycles + Milliseconds(receiver, 6), Milliseconds(receiver, 10));
            receiver.RunFrame();
            receiverPort.Poll();

            Assert.True(reader.Join(TimeSpan.FromSeconds(10)));
            Assert.True(light);
        }
    }

    [Fact]
    public void AHostWithOneThreadPullsTheAnswerWhileTheProgramWaits()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        var pulled = new PulledLinkTransport(first);
        (Gpl162xx sender, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = LinkPulled(pulled, second);
        using (senderPort)
        using (receiverPort)
        {
            Func<ulong, bool>? answers = sender.InfraredReceived;
            Assert.NotNull(answers);
            ulong start = sender.Cycles;
            Flicker(sender, start, Milliseconds(sender, 1));
            pulled.OtherDevice = () =>
            {
                receiverPort.Poll();
                Flicker(receiver, receiver.Cycles + Milliseconds(receiver, 6), Milliseconds(receiver, 10));
                receiver.RunFrame();
                receiverPort.Poll();
            };

            Assert.True(answers(start + Milliseconds(sender, 14)));
            Assert.Equal(1, pulled.Waits);
        }
    }

    [Fact]
    public void AHostThatCannotWaitContinuesInTheDarkAtOnce()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        var pulled = new PulledLinkTransport(first);
        (Gpl162xx sender, InfraredLinkPort senderPort, _, InfraredLinkPort receiverPort) = LinkPulled(pulled, second);
        using (senderPort)
        using (receiverPort)
        {
            Func<ulong, bool>? answers = sender.InfraredReceived;
            Assert.NotNull(answers);
            ulong start = sender.Cycles;
            Flicker(sender, start, Milliseconds(sender, 1));

            Assert.False(answers(start + Milliseconds(sender, 14)));
            Assert.False(answers(start + Milliseconds(sender, 15)));
            Assert.Equal(1, pulled.Waits);
        }
    }

    /// <summary>As <see cref="Link"/>, with the first machine getting its packets only between frames.</summary>
    private static (Gpl162xx Sender, InfraredLinkPort SenderPort, Gpl162xx Receiver, InfraredLinkPort ReceiverPort) LinkPulled(
        PulledLinkTransport first, ILinkTransport second)
    {
        Gpl162xx sender = Chip();
        Gpl162xx receiver = Chip();
        var senderPort = new InfraredLinkPort(sender, first);
        var receiverPort = new InfraredLinkPort(receiver, second);
        for (int round = 0; round < 3; round++)
        {
            first.Deliver();
            senderPort.Poll();
            receiverPort.Poll();
        }
        first.Deliver();
        senderPort.Poll();
        return (sender, senderPort, receiver, receiverPort);
    }

    [Fact]
    public void ASingleFlashThatAnswersDoesNotWaitForAnAnswerItself()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            Func<ulong, bool>? receives = receiver.InfraredReceived;
            Assert.NotNull(receives);
            ulong start = receiver.Cycles;
            Flicker(sender, sender.Cycles, Milliseconds(sender, 2));
            sender.RunFrame();
            senderPort.Poll();
            Assert.True(receives(start + Milliseconds(receiver, 6)));

            // The other device says nothing more, so waiting for it would take half a second.
            Flicker(receiver, start + Milliseconds(receiver, 14), Milliseconds(receiver, 5));
            Assert.False(receives(start + Milliseconds(receiver, 30)));
            Assert.Equal(0, receiverPort.TakeStatistics().WaitedMilliseconds);
        }
    }

    [Fact]
    public void AMessageOfSeveralFlashesWaitsEvenRightAfterTheOtherDevicesLight()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            Func<ulong, bool>? receives = receiver.InfraredReceived;
            Assert.NotNull(receives);
            ulong start = receiver.Cycles;
            Flicker(sender, sender.Cycles, Milliseconds(sender, 2));
            sender.RunFrame();
            senderPort.Poll();
            Assert.True(receives(start + Milliseconds(receiver, 6)));

            Flicker(receiver, start + Milliseconds(receiver, 14), Milliseconds(receiver, 2));
            Flicker(receiver, start + Milliseconds(receiver, 20), Milliseconds(receiver, 2));
            Assert.False(receives(start + Milliseconds(receiver, 35)));
            Assert.NotEqual(0, receiverPort.TakeStatistics().WaitedMilliseconds);
        }
    }

    [Fact]
    public void WhileBothAreDarkReadingTheReceiverDoesNotWait()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (_, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            Func<ulong, bool>? receives = receiver.InfraredReceived;
            Assert.NotNull(receives);

            Assert.False(receives(receiver.Cycles + Milliseconds(receiver, 100)));
            Assert.Equal(0, receiverPort.TakeStatistics().WaitedMilliseconds);
        }
    }

    [Fact]
    public void LightThatArrivesTooLateStartsNowAndTheAnswerStillFits()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            Func<ulong, bool>? receives = receiver.InfraredReceived;
            Func<ulong, bool>? answers = sender.InfraredReceived;
            Assert.NotNull(receives);
            Assert.NotNull(answers);
            // The receiver is 100 ms ahead when the light comes.
            ulong ahead = receiver.Cycles + Milliseconds(receiver, 100);
            Assert.False(receives(ahead));
            ulong start = sender.Cycles;
            Flicker(sender, start, Milliseconds(sender, 4));
            sender.RunFrame();
            senderPort.Poll();

            Assert.True(receives(ahead + Milliseconds(receiver, 1)));
            Assert.True(receives(ahead + Milliseconds(receiver, 3.8)));
            Assert.False(receives(ahead + Milliseconds(receiver, 4.3)));
            Assert.Equal(1, receiverPort.TakeStatistics().LateChanges);

            // An answer 6 ms after the light began reaches the sender 16 ms after it began.
            Flicker(receiver, ahead + Milliseconds(receiver, 6), Milliseconds(receiver, 5));
            while (receiver.Cycles < ahead + Milliseconds(receiver, 20))
            {
                receiver.RunFrame();
            }
            receiverPort.Poll();
            Assert.False(answers(start + Milliseconds(sender, 15)));
            Assert.True(answers(start + Milliseconds(sender, 18)));
        }
    }

    [Fact]
    public void AProgramGivesUpOnASilentPeerWhichCanReturn()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, Gpl162xx receiver, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            Func<ulong, bool>? answers = sender.InfraredReceived;
            Func<ulong, bool>? receives = receiver.InfraredReceived;
            Assert.NotNull(answers);
            Assert.NotNull(receives);
            Flicker(sender, sender.Cycles, Milliseconds(sender, 1));
            Assert.False(answers(sender.Cycles + Milliseconds(sender, 14)));
            sender.RunFrame();

            // The sender introduces itself again, and both agree on the times once more.
            Thread.Sleep(350);
            for (int round = 0; round < 3; round++)
            {
                senderPort.Poll();
                receiverPort.Poll();
            }
            ulong start = receiver.Cycles;
            Flicker(sender, sender.Cycles, Milliseconds(sender, 10));
            sender.RunFrame();
            senderPort.Poll();

            Assert.True(receives(start + Milliseconds(receiver, InfraredLinkPort.DelayMilliseconds + 5)));
        }
    }

    [Fact]
    public void ADeviceThatDoesNotReadItsReceiverIsHeldOnlyWhenFarAhead()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, _, InfraredLinkPort receiverPort) = Link(first, second);
        using (senderPort)
        using (receiverPort)
        {
            sender.RunFrame();
            Assert.False(senderPort.AheadOfPeer);
            for (int frame = 0; frame < 10; frame++)
            {
                sender.RunFrame();
            }

            Assert.True(senderPort.AheadOfPeer);
        }
    }

    [Fact]
    public void DisposingDisconnectsThePins()
    {
        (ILinkTransport first, ILinkTransport second) = LoopbackLinkTransport.CreatePair();
        (Gpl162xx sender, InfraredLinkPort senderPort, _, InfraredLinkPort receiverPort) = Link(first, second);
        receiverPort.Dispose();
        senderPort.Dispose();

        Assert.Null(sender.InfraredLedChanged);
        Assert.Null(sender.InfraredReceived);
    }
}
