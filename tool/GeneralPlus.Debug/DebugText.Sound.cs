// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Diagnostics.Sound;

namespace GeneralPlus.Debug;

internal sealed partial class DebugText
{
    /// <summary>The channels playing now.</summary>
    public static string SoundChannels(SoundInspector sound)
    {
        SoundChannel[] channels = sound.DescribeChannels();
        SoundChannel[] playing = [.. channels.Where(channel => channel.Playing)];
        var text = new StringBuilder(Invariant($"sound {playing.Length} of {channels.Length} channels playing"));
        text.Append(sound.Recording ? ", recording" : "");
        foreach (SoundChannel channel in playing)
        {
            text.Append(Invariant($"\nchannel {channel.Number} {Source(channel)}, volume {channel.Volume}, pan {channel.Pan}, "));
            text.Append(Invariant($"envelope {channel.Envelope}{(channel.AutomaticEnvelope ? " automatic" : "")}{(channel.RampingDown ? ", fading out" : "")}"));
        }
        return text.ToString();
    }

    /// <summary>What a recording holds, source by source.</summary>
    public static string SoundTracks(SoundTrack[] tracks, string directory)
    {
        var text = new StringBuilder(Invariant($"wrote {tracks.Length} tracks and notes.csv to {directory}"));
        foreach (SoundTrack track in tracks)
        {
            text.Append(Invariant($"\n{track.File} peak {100 * track.Peak:f1}% at {Seconds(track.PeakSample)}"));
            if (track.Channel is null)
            {
                continue;
            }
            text.Append(Invariant($", started {track.Notes.Length} times"));
            // The samples it played most, which name the sound better than the first one does.
            foreach (IGrouping<uint, SoundNote> sample in track.Notes.GroupBy(note => note.Channel.Address)
                .OrderByDescending(group => group.Count()).Take(3))
            {
                SoundNote first = sample.First();
                text.Append(Invariant($"\n  {sample.Count()}x {Source(first.Channel)}, first at {Seconds(first.Sample)}"));
            }
        }
        return text.ToString();
    }

    private static string Source(SoundChannel channel)
    {
        string rate = Invariant($"{channel.Format} {channel.Rate:f0} Hz");
        return channel.Playback switch
        {
            SoundPlayback.Software => Invariant($"written by firmware, {rate}"),
            SoundPlayback.Once => Invariant($"sample {channel.Address:x6} once, {rate}"),
            _ => Invariant($"sample {channel.Address:x6} looping to {channel.LoopAddress:x6}, {rate}")
        };
    }

    private static string Seconds(int samples) => Invariant($"{samples / (double)PcmFormat.SampleRate:f3} s");
}
