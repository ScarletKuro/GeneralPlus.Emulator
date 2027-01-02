// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.InternalRomCheck;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests.InternalRomCheck;

/// <summary>Recordings that are broken on purpose have to fail.</summary>
public sealed class ComparisonTests
{
    private static Note Note(int frame, ushort wave = 100) => new(frame, 0, wave, 0xe000, 200, 0x407f, 12000);

    private static Voice Voice(int frame, int length, bool finished, int firstSample = 1)
    {
        var voice = new Voice(frame) { Finished = finished };
        voice.Samples.AddRange([0x8000, .. Enumerable.Range(firstSample, length).Select(sample => (ushort)sample), 0x8000]);
        return voice;
    }

    private static bool Same(List<Note> reference, List<Note> model)
        => Comparison.Print(new Recording([], reference, []), new Recording([], model, []), allowedPercent: 100);

    private static bool Same(Voice reference, Voice model) => Same([reference], [model], allowed: 0);

    private static bool Same(List<Voice> reference, List<Voice> model, double allowed)
        => Comparison.Print(new Recording([], [], reference), new Recording([], [], model), allowed);

    [Fact]
    public void EveryNoteNeedsOneOfItsOwn()
    {
        List<Note> notes = [.. Enumerable.Range(0, 100).Select(index => Note(index))];

        Assert.True(Same(notes, [.. notes.Select(note => note with { Frame = note.Frame + 4, Channel = 2 })]));
        Assert.False(Same(notes, [Note(0)]));
        Assert.False(Same([Note(0)], notes));
        Assert.False(Same(notes, notes[1..]));
        Assert.False(Same([Note(0)], [Note(0, wave: 101)]));
        Assert.False(Same([Note(0)], [Note(100)]));
    }

    /// <summary>A released note may last a beat more or less, of 6.7 ms, and a cut one a frame.</summary>
    [Theory]
    [InlineData(200, nameof(NoteEnd.Released), 206, nameof(NoteEnd.Released), true)]
    [InlineData(200, nameof(NoteEnd.Released), 213, nameof(NoteEnd.Released), false)]
    [InlineData(200, nameof(NoteEnd.Released), 156, nameof(NoteEnd.Released), false)]
    [InlineData(200, nameof(NoteEnd.Released), 3600, nameof(NoteEnd.Released), false)]
    [InlineData(200, nameof(NoteEnd.Cut), 156, nameof(NoteEnd.Released), true)]
    [InlineData(200, nameof(NoteEnd.Released), 244, nameof(NoteEnd.Cut), true)]
    [InlineData(200, nameof(NoteEnd.Cut), 290, nameof(NoteEnd.Cut), false)]
    [InlineData(200, nameof(NoteEnd.Recording), 3600, nameof(NoteEnd.Released), true)]
    [InlineData(200, nameof(NoteEnd.Recording), 100, nameof(NoteEnd.Released), false)]
    public void NotesLastAsLong(int reference, string referenceEnd, int model, string modelEnd, bool same)
    {
        Note one = Note(0) with { Length = (ulong)reference * 96_000, End = Enum.Parse<NoteEnd>(referenceEnd) };
        Note other = Note(0) with { Length = (ulong)model * 96_000, End = Enum.Parse<NoteEnd>(modelEnd) };

        Assert.Equal(same, Same([one], [other]));
        Assert.Equal(same, Same([other], [one]));
    }

    [Fact]
    public void OnlyTheAllowedShareOfVoicesMayDiffer()
    {
        List<Voice> voices = [.. Enumerable.Range(0, 100).Select(index => Voice(index, 200, finished: true))];

        Assert.True(Same(voices, voices[1..], allowed: 1));
        Assert.False(Same(voices, voices[2..], allowed: 1));
        Assert.False(Same(voices, voices[..1], allowed: 50));
    }

    [Fact]
    public void RepeatedNotesPairWithTheNearest()
    {
        List<Note> notes = [.. Enumerable.Range(0, 16).Select(index => Note(index))];

        Assert.All(Comparison.PairSounds(notes, notes, (one, other) => one.SoundsLike(other), note => note.Frame), pair => Assert.Equal(pair.Reference, pair.Model));
    }

    [Fact]
    public void AVoiceLeavesAPartnerToOneThatHasNoOther()
    {
        List<Voice> model = [Voice(0, 950, finished: true), Voice(0, 1000, finished: true)];

        Assert.True(Same([Voice(0, 1000, finished: true), Voice(0, 960, finished: true)], model, allowed: 0));
        Assert.True(Same([Voice(0, 960, finished: true), Voice(0, 1000, finished: true)], model, allowed: 0));
    }

    /// <summary>The ROM plays an old piece again when the program is late, which is no reason for the model to.</summary>
    [Fact]
    public void OnlyTheRomMayRepeatAPiece()
    {
        Voice voice = Voice(0, 1000, finished: true);
        Voice late = Voice(0, 1000, finished: true);
        late.Samples.InsertRange(500, late.Samples.GetRange(500 - 176, 88));

        Assert.True(Same(late, voice));
        Assert.False(Same(voice, late));
        late.Samples[540]++;
        Assert.False(Same(late, voice));
    }

    [Fact]
    public void AVoiceNeedsItsSamplesAndItsEnd()
    {
        Assert.True(Same(Voice(0, 1000, finished: true), Voice(4, 950, finished: true)));
        Assert.True(Same(Voice(0, 1000, finished: false), Voice(4, 2000, finished: false)));
        Assert.True(Same(Voice(0, 0, finished: false), Voice(0, 0, finished: false)));

        Assert.False(Same(Voice(0, 2, finished: true), Voice(0, 0, finished: true)));
        Assert.False(Same(Voice(0, 50, finished: false), Voice(0, 50, finished: false)));
        Assert.False(Same(Voice(0, 1000, finished: false), Voice(0, 0, finished: false)));
        Assert.False(Same(Voice(0, 1000, finished: true), Voice(0, 900, finished: true)));
        Assert.False(Same(Voice(0, 176, finished: true), Voice(0, 88, finished: true)));
        Assert.False(Same(Voice(0, 88, finished: true), Voice(0, 89, finished: true)));
        Assert.False(Same(Voice(0, 1000, finished: true), Voice(0, 1000, finished: false)));
        Assert.False(Same(Voice(0, 1000, finished: false), Voice(0, 10, finished: false)));
        Assert.False(Same(Voice(0, 1000, finished: true), Voice(0, 1000, finished: true, firstSample: 2)));
    }
}
