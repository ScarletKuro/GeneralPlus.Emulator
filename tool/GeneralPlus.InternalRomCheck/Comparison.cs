// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.InternalRomCheck;

/// <summary>Compares two recordings of a scenario.</summary>
internal static class Comparison
{
    // The routines of the ROM and the services take different times, so the same thing can happen some
    // frames apart, and a button then stops a song or a voice at another place.
    private const int PictureWindow = 8;
    private const double LeastShare = 0.98;
    private const int Examples = 3;

    /// <returns>Whether nearly every sound of one was heard from the other.</returns>
    public static bool Print(Recording reference, Recording model)
    {
        bool notes = PrintShared("notes", reference.Sound.Notes, model.Sound.Notes, (one, other) => one.SoundsLike(other), note => note.Frame, note => note.ToString());
        bool voices = PrintShared("voices", reference.Sound.Voices, model.Sound.Voices, (one, other) => one.SoundsLike(other), voice => voice.Frame,
            voice => $"{voice.Samples.Count} samples from frame {voice.Frame}");
        PrintPictures(reference.Pictures, model.Pictures);
        return notes && voices;
    }

    private static bool PrintShared<T>(string name, List<T> reference, List<T> model, Func<T, T, bool> same, Func<T, int> frame, Func<T, string> describe)
    {
        List<(int Reference, int Model)> pairs = LongestCommonSequence(reference, model, same);
        int most = Math.Max(reference.Count, model.Count);
        Console.WriteLine($"  {name}: ROM {reference.Count}, model {model.Count}, the same in both {pairs.Count}");
        if (pairs.Count > 0)
        {
            int[] delays = [.. pairs.Select(pair => frame(model[pair.Model]) - frame(reference[pair.Reference]))];
            Console.WriteLine($"    the model plays them {delays.Min()} to {delays.Max()} frames later");
        }
        List<T> onlyReference = [.. reference.Where(one => !model.Any(other => same(one, other)))];
        List<T> onlyModel = [.. model.Where(one => !reference.Any(other => same(one, other)))];
        Console.WriteLine($"    never heard from the other: ROM {onlyReference.Count}, model {onlyModel.Count}");
        foreach (T sound in onlyReference.Take(Examples))
        {
            Console.WriteLine($"      ROM   {describe(sound)}");
        }
        foreach (T sound in onlyModel.Take(Examples))
        {
            Console.WriteLine($"      model {describe(sound)}");
        }
        return onlyReference.Count + onlyModel.Count <= most * (1 - LeastShare);
    }

    private static List<(int Reference, int Model)> LongestCommonSequence<T>(List<T> reference, List<T> model, Func<T, T, bool> same)
    {
        // The longest from each pair of places to the ends.
        var lengths = new int[reference.Count + 1, model.Count + 1];
        for (int one = reference.Count - 1; one >= 0; one--)
        {
            for (int other = model.Count - 1; other >= 0; other--)
            {
                lengths[one, other] = same(reference[one], model[other])
                    ? lengths[one + 1, other + 1] + 1
                    : Math.Max(lengths[one + 1, other], lengths[one, other + 1]);
            }
        }
        var pairs = new List<(int, int)>();
        for (int one = 0, other = 0; one < reference.Count && other < model.Count;)
        {
            if (same(reference[one], model[other]))
            {
                pairs.Add((one++, other++));
            }
            else if (lengths[one + 1, other] >= lengths[one, other + 1])
            {
                one++;
            }
            else
            {
                other++;
            }
        }
        return pairs;
    }

    private static void PrintPictures(ulong[] reference, ulong[] model)
    {
        int found = 0;
        for (int frame = 0; frame < reference.Length; frame++)
        {
            int first = Math.Max(0, frame - PictureWindow);
            int last = Math.Min(model.Length, frame + PictureWindow + 1);
            found += model.AsSpan(first..last).Contains(reference[frame]) ? 1 : 0;
        }
        Console.WriteLine($"  pictures: {found} of the ROM's {reference.Length} are in the model's within {PictureWindow} frames");
    }
}
