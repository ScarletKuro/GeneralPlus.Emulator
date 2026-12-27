// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Diagnostics.Sound;

/// <summary>Shows a machine's sound channels and records them apart.</summary>
/// <param name="machine">The machine to listen to; recording does not change what it does.</param>
public sealed class SoundInspector(IMachine machine)
{
    private const int Channels = 32;
    private SoundRecorder? _recorder;

    /// <summary>Whether a recording runs.</summary>
    public bool Recording => _recorder is not null;

    /// <summary>The sound channels, also those not playing.</summary>
    public SoundChannel[] DescribeChannels() => machine switch
    {
        Gpl951xx chip => chip.DescribeSoundChannels(),
        Gpl162xx chip => chip.DescribeSoundChannels(),
        _ => throw Unsupported()
    };

    /// <summary>Records every source from now on.</summary>
    /// <exception cref="InvalidOperationException">A recording runs already.</exception>
    public void Start()
    {
        if (Recording)
        {
            throw new InvalidOperationException("A sound recording runs already.");
        }
        var recorder = new SoundRecorder();
        Connect(recorder);
        _recorder = recorder;
    }

    /// <summary>
    /// Ends the recording and writes mix.wav (what the machine played), channel-NN.wav of each channel
    /// that was heard, dac.wav and software.wav for sound that firmware makes itself, and notes.csv.
    /// </summary>
    /// <param name="directory">A new directory.</param>
    /// <returns>The mix, then the sources in it.</returns>
    /// <exception cref="InvalidOperationException">No recording runs.</exception>
    /// <exception cref="IOException">The directory exists; the recording goes on.</exception>
    public SoundTrack[] Stop(string directory)
    {
        SoundRecorder recorder = _recorder ?? throw new InvalidOperationException("No sound recording runs.");
        if (Path.Exists(directory))
        {
            throw new IOException($"{directory} exists; name a new directory.");
        }
        Directory.CreateDirectory(directory);
        Connect(null);
        _recorder = null;

        var tracks = new List<SoundTrack> { Write(directory, "mix.wav", null, recorder.Mix, []) };
        for (int channel = 0; channel < Channels; channel++)
        {
            if (recorder.Channel(channel) is { } samples)
            {
                SoundNote[] notes = [.. recorder.Notes.Where(note => note.Channel.Number == channel)];
                tracks.Add(Write(directory, string.Create(CultureInfo.InvariantCulture, $"channel-{channel:d2}.wav"), channel, samples, notes));
            }
        }
        if (recorder.Dac is { } dac)
        {
            tracks.Add(Write(directory, "dac.wav", null, dac, []));
        }
        if (recorder.Software is { } software)
        {
            tracks.Add(Write(directory, "software.wav", null, software, []));
        }
        WriteNotes(Path.Combine(directory, "notes.csv"), recorder.Notes);
        return [.. tracks];
    }

    private void Connect(SoundRecorder? recorder)
    {
        switch (machine)
        {
            case Gpl951xx chip:
                chip.RecordSound(recorder);
                break;
            case Gpl162xx chip:
                chip.RecordSound(recorder);
                break;
            default:
                throw Unsupported();
        }
    }

    private static SoundTrack Write(string directory, string file, int? channel, IReadOnlyList<short> samples, SoundNote[] notes)
    {
        short[] copy = [.. samples];
        using (var wave = new WaveWriter(Path.Combine(directory, file)))
        {
            wave.Append(copy);
        }
        int peak = 0;
        int peakAt = 0;
        for (int i = 0; i < copy.Length; i++)
        {
            int level = Math.Abs((int)copy[i]);
            if (level > peak)
            {
                peak = level;
                peakAt = i / 2;
            }
        }
        return new SoundTrack(file, channel, peak / 32768.0, peakAt, notes);
    }

    private static void WriteNotes(string path, IReadOnlyList<SoundNote> notes)
    {
        using var file = new StreamWriter(path);
        file.WriteLine("seconds,channel,address,loop_address,format,playback,rate,volume,pan,envelope");
        foreach (SoundNote note in notes)
        {
            SoundChannel channel = note.Channel;
            file.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{note.Sample / (double)PcmFormat.SampleRate:f4},{channel.Number},0x{channel.Address:x6},0x{channel.LoopAddress:x6},{channel.Format},{channel.Playback},{channel.Rate:f0},{channel.Volume},{channel.Pan},{channel.Envelope}"));
        }
    }

    private static NotSupportedException Unsupported() => new("Diagnostics do not support this machine.");
}
