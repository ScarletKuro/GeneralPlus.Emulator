// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class SoundLinkPortTests
{
    // The receiver's microphone is sampled at 48 kHz: every 1000 master ticks.
    private const ulong SampleTicks = Gpl951xx.TimebaseHz / 48000;
    private const ulong Delay = Gpl951xx.TimebaseHz * 15 / 100;

    [Fact]
    public void ReceivedToneBecomesTheMicrophoneSignalAfterTheJitterBuffer()
    {
        using var link = new Link();
        link.Tone(222);
        double frequency = link.Sender.PwmOutputOf(1).FrequencyHz;
        ulong start = link.Receiver.Cycles;

        Assert.Equal(0, link.Signal(start));
        Assert.Equal(0, link.Signal(start + Delay - SampleTicks));
        double measured = link.Frequency(start + Delay, Gpl951xx.TimebaseHz / 4);

        Assert.InRange(measured, frequency * 0.99, frequency * 1.01);
    }

    [Fact]
    public void ToneAfterAStaleChangePlaysWithoutTheStaleDelay()
    {
        // The receiver starts listening two seconds after the sender attached:
        // all it has is the sender's initial "off", and the tone comes later.
        using var link = new Link();
        ulong listening = link.Receiver.Cycles + (2 * Gpl951xx.TimebaseHz);
        link.Signal(listening);
        for (int frame = 0; frame < 60; frame++)
        {
            link.Sender.RunFrame();
        }
        link.Tone(222);
        double frequency = link.Sender.PwmOutputOf(1).FrequencyHz;
        ulong arrival = listening + (2 * Gpl951xx.TimebaseHz);

        double measured = link.Frequency(arrival + Delay, Gpl951xx.TimebaseHz / 4);

        Assert.InRange(measured, frequency * 0.99, frequency * 1.01);
    }

    [Fact]
    public void ToneArrivingWhileAStaleChangeIsPendingStillPlaysOnTime()
    {
        // As above, but the tone arrives before the stale "off" has played.
        using var link = new Link();
        ulong listening = link.Receiver.Cycles + (2 * Gpl951xx.TimebaseHz);
        link.Signal(listening);
        for (int frame = 0; frame < 60; frame++)
        {
            link.Sender.RunFrame();
        }
        link.Tone(222);
        double frequency = link.Sender.PwmOutputOf(1).FrequencyHz;
        ulong arrival = listening + (Delay / 3);
        link.Signal(arrival);

        double measured = link.Frequency(arrival + Delay, Gpl951xx.TimebaseHz / 4);

        Assert.InRange(measured, frequency * 0.99, frequency * 1.01);
    }

    [Fact]
    public void ToneChangesKeepTheirTimingAtTheReceiver()
    {
        using var link = new Link();
        link.Tone(222);
        ulong first = link.Sender.Cycles;
        link.Sender.RunFrame();
        link.Tone(444);
        ulong gap = link.Sender.Cycles - first;
        ulong start = link.Receiver.Cycles;
        link.Signal(start);

        // Half the frequency after the change: the zero-crossing spacing doubles.
        ulong change = start + Delay + gap;
        double before = link.Frequency(change - (Gpl951xx.TimebaseHz / 50), Gpl951xx.TimebaseHz / 50);
        double after = link.Frequency(change, Gpl951xx.TimebaseHz / 50);

        Assert.InRange(before / after, 1.9, 2.1);
    }

    [Fact]
    public void TurningThePwmOffSilencesTheOtherMicrophone()
    {
        using var link = new Link();
        link.Tone(222);
        link.Sender.RunFrame();
        link.Sender.Bus.Write(0x7a09, 0x0000);
        link.Port.Poll();
        ulong start = link.Receiver.Cycles;
        link.Signal(start);
        ulong silent = start + Delay + Gpl951xx.FrameCycles + (SampleTicks * 10);

        Assert.All(Enumerable.Range(0, 100), step => Assert.Equal(0, link.Signal(silent + ((ulong)step * SampleTicks))));
    }

    [Fact]
    public void AClockSourceChangeWithTheSamePeriodChangesTheTone()
    {
        using var link = new Link();
        link.Tone(240);
        double before = link.Sender.PwmOutputOf(1).FrequencyHz;
        // Same period, another timer clock source.
        link.Sender.Bus.Write(0x7a08, 0x2061);
        link.Port.Poll();
        double after = link.Sender.PwmOutputOf(1).FrequencyHz;
        ulong start = link.Receiver.Cycles;
        link.Signal(start);
        ulong settled = start + Delay + Gpl951xx.FrameCycles;

        Assert.NotEqual(before, after);
        Assert.InRange(link.Frequency(settled, Gpl951xx.TimebaseHz / 2), after * 0.95, after * 1.05);
    }

    [Fact]
    public void ASystemClockChangeReportsTheNewPwmFrequency()
    {
        Gpl951xx machine = TestMachine.Create("tamagotchi-smart");
        StartPwm(machine);
        machine.Bus.Write(0x7a0a, (ushort)(65536 - 240));
        var reported = new List<PwmOutput>();
        machine.PwmOutputChanged = reported.Add;
        double before = machine.PwmOutputOf(1).FrequencyHz;

        machine.Bus.Write(0x7807, (ushort)((machine.Bus.Read(0x7807) & ~7) | ((machine.Bus.Read(0x7807) + 1) & 7)));

        Assert.Contains(reported, output => output.Timer == 1 && output.FrequencyHz != before);
    }

    [Fact]
    public void DisconnectingSilencesTheOtherMicrophone()
    {
        using var link = new Link();
        link.Tone(222);
        link.Sender.RunFrame();
        link.Port.Dispose();
        ulong start = link.Receiver.Cycles;
        link.Signal(start);
        ulong silent = start + Delay + Gpl951xx.FrameCycles + (SampleTicks * 10);

        Assert.All(Enumerable.Range(0, 100), step => Assert.Equal(0, link.Signal(silent + ((ulong)step * SampleTicks))));
    }

    [Fact]
    public void ManyChangesAreBatchedIntoCompactPackets()
    {
        var (sending, receiving) = LoopbackLinkTransport.CreatePair();
        var sizes = new List<int>();
        receiving.Received += packet => sizes.Add(packet.Length);
        Gpl951xx sender = TestMachine.Create("tamagotchi-smart");
        using var port = new SoundLinkPort(sender, Profile, sending);
        StartPwm(sender);
        // A glide: the period moves by a few counts at every symbol-clock tick.
        for (int step = 0; step < 1000; step++)
        {
            sender.Bus.Write(0x7a0a, (ushort)(65536 - 200 - (step % 50)));
        }
        port.Poll();

        // Tone packets only (time packets are 9 bytes): a glide step is a few
        // ticks and a few counts, so changes stay near three bytes each.
        List<int> tones = sizes.Where(size => size != 9).ToList();
        Assert.True(tones.Count >= 1000 / 128);
        Assert.True(tones.Sum() - (tones.Count * 14) < 1000 * 4);
        Assert.All(tones, size => Assert.True(size <= 14 + (128 * 10)));
    }

    // Firmware times its protocol in emulated time: a device running at half
    // speed must hold the other back, so neither gets ahead by more than the
    // replay delay and every tone keeps its emulated length.
    [Fact]
    public void TheFasterDeviceWaitsForTheSlowerOne()
    {
        using var link = new Link();
        int held = 0;
        for (int tick = 0; tick < 240; tick++)
        {
            if (link.Port.AheadOfPeer)
            {
                held++;
            }
            else
            {
                link.Sender.RunFrame();
            }
            if (tick % 2 == 0 && !link.ReceiverPort.AheadOfPeer)
            {
                link.Receiver.RunFrame();
            }
            link.Port.Poll();
            link.ReceiverPort.Poll();
            Assert.True(link.Sender.Cycles <= link.Receiver.Cycles + Delay + Gpl951xx.FrameCycles);
        }

        Assert.InRange(held, 100, 140);
    }

    // A device restarted soon after its boot goes back by less than the other notices
    // as a jump; waiting for its old time would hold both for good.
    [Theory]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(200)]
    public void ARestartedDeviceDoesNotHoldBothForGood(int framesBefore)
    {
        var (sending, receiving) = LoopbackLinkTransport.CreatePair();
        Gpl951xx kept = TestMachine.Create("tamagotchi-smart");
        using var keptPort = new SoundLinkPort(kept, Profile, sending);
        Gpl951xx first = TestMachine.Create("tamagotchi-smart");
        using (var firstPort = new SoundLinkPort(first, Profile, receiving))
        {
            Run(framesBefore, kept, keptPort, first, firstPort);
        }

        Gpl951xx restarted = TestMachine.Create("tamagotchi-smart");
        using var restartedPort = new SoundLinkPort(restarted, Profile, receiving);
        ulong before = kept.Cycles;
        Run(60, kept, keptPort, restarted, restartedPort);

        Assert.True(kept.Cycles - before >= 50 * Gpl951xx.FrameCycles);
        Assert.True(restarted.Cycles >= 50 * Gpl951xx.FrameCycles);

        static void Run(int ticks, Gpl951xx one, SoundLinkPort onePort, Gpl951xx other, SoundLinkPort otherPort)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                if (!onePort.AheadOfPeer)
                {
                    one.RunFrame();
                }
                if (!otherPort.AheadOfPeer)
                {
                    other.RunFrame();
                }
                onePort.Poll();
                otherPort.Poll();
            }
        }
    }

    [Fact]
    public void StatisticsCountChangesAndTheLatestLateArrival()
    {
        using var link = new Link();
        link.Tone(222);
        ulong start = link.Receiver.Cycles;
        link.Signal(start);
        link.Port.TakeStatistics();
        link.ReceiverPort.TakeStatistics();

        // The sender has not run, so this change belongs where the first one played:
        // sampled one replay delay later, it is that late.
        link.Tone(300);
        link.Signal(start + (2 * Delay));
        LinkPortStatistics sent = link.Port.TakeStatistics();
        LinkPortStatistics received = link.ReceiverPort.TakeStatistics();

        Assert.Equal(1, sent.SentChanges);
        Assert.Equal(1, received.ReceivedChanges);
        Assert.Equal(1, received.LateChanges);
        Assert.InRange(received.LongestLateMilliseconds, 149, 151);
        Assert.Equal(default, link.ReceiverPort.TakeStatistics());
    }

    [Fact]
    public void WithoutAPeerNothingWaits()
    {
        var (sending, _) = LoopbackLinkTransport.CreatePair();
        Gpl951xx machine = TestMachine.Create("tamagotchi-smart");
        using var port = new SoundLinkPort(machine, Profile, sending);
        for (int frame = 0; frame < 30; frame++)
        {
            machine.RunFrame();
            port.Poll();
            Assert.False(port.AheadOfPeer);
        }
    }

    private static LinkProfile Profile => TestMachine.Controls("tamagotchi-smart").Link!;

    private static void StartPwm(Gpl951xx machine)
    {
        machine.Bus.Write(0x7a09, 0xc000);
        machine.Bus.Write(0x7a08, 0x2060);
    }

    private sealed class Link : IDisposable
    {
        public Link()
        {
            var (first, second) = LoopbackLinkTransport.CreatePair();
            Sender = TestMachine.Create("tamagotchi-smart");
            Receiver = TestMachine.Create("tamagotchi-smart");
            Port = new SoundLinkPort(Sender, Profile, first);
            ReceiverPort = new SoundLinkPort(Receiver, Profile, second);
            StartPwm(Sender);
        }

        public Gpl951xx Sender { get; }

        public Gpl951xx Receiver { get; }

        public SoundLinkPort Port { get; }

        public SoundLinkPort ReceiverPort { get; }

        public void Tone(int period)
        {
            Sender.Bus.Write(0x7a0a, (ushort)(65536 - period));
            Port.Poll();
        }

        public short Signal(ulong time)
        {
            Assert.NotNull(Receiver.MicrophoneSignal);
            return Receiver.MicrophoneSignal(time);
        }

        // Frequency from zero crossings of the signal sampled at 48 kHz.
        public double Frequency(ulong from, ulong length)
        {
            int crossings = 0;
            short previous = Signal(from);
            for (ulong time = from + SampleTicks; time < from + length; time += SampleTicks)
            {
                short sample = Signal(time);
                if ((previous < 0) != (sample < 0))
                {
                    crossings++;
                }
                previous = sample;
            }
            return crossings / 2.0 / ((double)length / Gpl951xx.TimebaseHz);
        }

        public void Dispose()
        {
            Port.Dispose();
            ReceiverPort.Dispose();
        }
    }
}
