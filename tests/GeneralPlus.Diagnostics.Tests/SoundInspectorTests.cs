// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Diagnostics.Sound;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class SoundInspectorTests
{
    private const uint Samples = 0x3000;
    private const uint Controls = 0x7b80;
    private const uint UpperControls = 0x7ba0;

    /// <summary>
    /// Channels of every format, with and without the compressor: recording changes neither the sound nor
    /// the machine, and the tracks add up to what was played.
    /// </summary>
    [Theory]
    [InlineData(false, 0x0040)]
    [InlineData(false, 0x0840)]
    [InlineData(true, 0x0040)]
    [InlineData(true, 0x0840)]
    public void TheTracksAddUpToTheSoundPlayed(bool upperChannels, int control)
    {
        IMachine plain = Machine(upperChannels, control);
        IMachine recorded = Machine(upperChannels, control);
        var recorder = new SoundRecorder();
        Record(recorded, recorder);
        var expected = new List<short>();
        for (int frame = 0; frame < 12; frame++)
        {
            plain.RunFrame();
            recorded.RunFrame();
            Assert.Equal(plain.Audio, recorded.Audio);
            expected.AddRange(recorded.Audio);
        }

        Assert.Equal(plain.CreateDiagnosticState(), recorded.CreateDiagnosticState());
        Assert.True(expected.Max() > 1000);
        Assert.Equal(expected, recorder.Mix.TakeLast(expected.Count));
        IReadOnlyList<short>[] tracks = [.. Enumerable.Range(0, 32).Select(recorder.Channel).Append(recorder.Software).Append(recorder.Dac)
            .OfType<IReadOnlyList<short>>()];
        Assert.Equal(upperChannels ? 6 : 5, tracks.Length);
        for (int i = 0; i < recorder.Mix.Count; i++)
        {
            // Each track is rounded by itself.
            Assert.InRange(tracks.Sum(track => track[i]) - recorder.Mix[i], -tracks.Length, tracks.Length);
        }
    }

    [Fact]
    public void ARecordingTellsWhatEachChannelPlayed()
    {
        using var directory = new TemporaryDirectory();
        IMachine machine = Machine(upperChannels: true, 0x0080);
        var sound = new SoundInspector(machine);
        sound.Start();
        Assert.Throws<InvalidOperationException>(sound.Start);
        machine.RunFrame();
        // Channel 5 starts a frame later.
        int before = machine.Audio.Count / 2;
        Channel(machine, 5, 0x2000 | (int)(Samples >> 16), Samples + 0x20, Samples + 0x24);
        Write(machine, Controls + 0x0b, 0x20);
        Write(machine, Controls, 0x3f);
        machine.RunFrame();
        SoundChannel[] channels = sound.DescribeChannels();
        Assert.Equal(32, channels.Length);
        Assert.True(channels[5].Playing);
        Assert.False(channels[6].Playing);

        string output = Path.Combine(directory.Path, "sound");
        SoundTrack[] tracks = sound.Stop(output);

        Assert.False(sound.Recording);
        Assert.Equal("mix.wav", tracks[0].File);
        SoundTrack track = Assert.Single(tracks, track => track.Channel == 5);
        SoundNote note = Assert.Single(track.Notes);
        Assert.InRange(note.Sample, before - 2, before + 2);
        Assert.Equal((Samples + 0x20, Samples + 0x24, SoundPlayback.Loop, SoundFormat.Pcm8),
            (note.Channel.Address, note.Channel.LoopAddress, note.Channel.Playback, note.Channel.Format));
        Assert.True(track.PeakSample >= note.Sample);
        // Channels that already played are listed from the start.
        Assert.Contains(tracks, track => track.Channel == 16 && track.Notes[0].Sample == 0);
        long[] lengths = [.. Directory.GetFiles(output, "*.wav").Select(file => new FileInfo(file).Length).Distinct()];
        Assert.Single(lengths);
        byte[] wave = File.ReadAllBytes(Path.Combine(output, "channel-05.wav"));
        Assert.Equal(0, BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(44 + (4 * (note.Sample - 1)))));
        Assert.Contains("5,0x003020,0x003024,Pcm8,Loop", File.ReadAllText(Path.Combine(output, "notes.csv")));
        Assert.Throws<InvalidOperationException>(() => sound.Stop(output + "2"));
    }

    [Fact]
    public void AnExistingDirectoryIsLeftAloneAndTheRecordingGoesOn()
    {
        using var directory = new TemporaryDirectory();
        IMachine machine = Machine(upperChannels: false, 0x0080);
        var sound = new SoundInspector(machine);
        sound.Start();
        machine.RunFrame();
        Assert.Throws<IOException>(() => sound.Stop(directory.Path));
        Assert.True(sound.Recording);
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    private static IMachine Machine(bool upperChannels, int control)
    {
        IMachine machine = upperChannels ? Gpl162() : TestMachine.Create();
        var random = new Random(3);
        for (uint i = 0; i < 0x200; i++)
        {
            Write(machine, Samples + i, (ushort)((random.Next(0x20, 0xe0) << 8) | random.Next(0x20, 0xe0)));
        }
        Write(machine, Samples + 0x1ff, 0xffff);
        Write(machine, Controls + 1, 0x60);
        Write(machine, Controls + 0x0d, (ushort)control);
        Write(machine, Controls + 0x0e, 0x8803);
        // Eight-bit, sixteen-bit, ADPCM, and a sample that firmware writes.
        Channel(machine, 0, 0x2000, Samples, Samples);
        Channel(machine, 1, 0x6000, Samples + 0x40, Samples);
        Channel(machine, 2, 0xa000, Samples + 0x80, Samples);
        Channel(machine, 3, 0x0000, 0, 0);
        Write(machine, 0x7c00 + (3 * 16) + 0x0b, 0xd000);
        Write(machine, Controls + 0x15, 0xffff);
        Write(machine, Controls, 0x0f);
        if (upperChannels)
        {
            Channel(machine, 16, 0x6000, Samples + 0xc0, Samples);
            Write(machine, UpperControls + 0x15, 0xffff);
            Write(machine, UpperControls, 1);
        }
        Write(machine, Controls + 0x10, 0x8400);
        return machine;
    }

    private static Gpl162xx Gpl162()
    {
        byte[] image = new byte[64 * 528];
        "PGandnandn"u8.CopyTo(image);
        // Load one page to 0x300, where a loop follows the header.
        image[21] = 3;
        image[24] = 1;
        return new Gpl162xx(image);
    }

    private static void Channel(IMachine machine, uint channel, int mode, uint start, uint loop)
    {
        uint registers = 0x7c00 + (channel * 16);
        Write(machine, registers, (ushort)start);
        Write(machine, registers + 1, (ushort)mode);
        Write(machine, registers + 2, (ushort)loop);
        Write(machine, registers + 3, (ushort)(0x2070 + (channel * 0x100)));
        Write(machine, registers + 5, 0x7f);
        // About 13 kHz.
        Write(machine, registers + 0x204, (ushort)(0x6000 + (channel * 0x100)));
    }

    private static void Write(IMachine machine, uint address, ushort value)
    {
        if (machine is Gpl951xx chip)
        {
            chip.Bus.Write(address, value);
        }
        else if (machine is Gpl162xx other)
        {
            other.Write(address, value);
        }
    }

    private static void Record(IMachine machine, SoundRecorder recorder)
    {
        if (machine is Gpl951xx chip)
        {
            chip.RecordSound(recorder);
        }
        else if (machine is Gpl162xx other)
        {
            other.RecordSound(recorder);
        }
    }
}
