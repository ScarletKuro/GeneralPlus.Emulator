// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.InternalRomCheck;

/// <summary>Compares two recordings of a scenario.</summary>
internal static class Comparison
{
    // The ROM's routines and the services take different times, so the same thing can happen some frames apart.
    private const int PictureWindow = 8;
    private const int SoundWindow = 15;
    private const int Examples = 5;

    /// <param name="reference">What the machine with the ROM did.</param>
    /// <param name="model">What the machine with the services did.</param>
    /// <param name="allowedPercent">How many voices may be missing or additional, of the ROM's.</param>
    /// <returns>Whether every note, and every other voice, has one of its own in the other recording.</returns>
    public static bool Print(Recording reference, Recording model, double allowedPercent)
    {
        bool notes = PrintSounds("notes", reference.Notes, model.Notes, (one, other) => one.SoundsLike(other), note => note.Frame, allowedPercent: 0);
        bool voices = PrintSounds("voices", reference.Voices, model.Voices, (one, other) => one.SoundsLike(other, out _), voice => voice.Frame, allowedPercent);
        PrintRepeats(reference.Voices, model.Voices);
        PrintPictures(reference.Pictures, model.Pictures);
        return notes && voices;
    }

    private static bool PrintSounds<T>(string name, List<T> reference, List<T> model, Func<T, T, bool> same, Func<T, int> frame, double allowedPercent)
    {
        List<(int Reference, int Model)> pairs = PairSounds(reference, model, same, frame);
        List<T> missing = [.. reference.Where((_, index) => !pairs.Any(pair => pair.Reference == index))];
        List<T> additional = [.. model.Where((_, index) => !pairs.Any(pair => pair.Model == index))];
        bool passed = missing.Count + additional.Count <= reference.Count * allowedPercent / 100;
        int inOrder = LongestCommonSequence(reference, model, same).Count;
        Console.WriteLine($"  {name}: ROM {reference.Count}, model {model.Count}: {pairs.Count} the same, {missing.Count} missing, {additional.Count} additional, {Math.Max(pairs.Count - inOrder, 0)} in another order: {(passed ? "passed" : "FAILED")}");
        if (pairs.Count > 0)
        {
            int[] delays = [.. pairs.Select(pair => frame(model[pair.Model]) - frame(reference[pair.Reference]))];
            Console.WriteLine($"    the model plays them {delays.Min()} to {delays.Max()} frames later");
        }
        foreach (T sound in missing.Take(Examples))
        {
            Console.WriteLine($"    missing    {sound}");
        }
        foreach (T sound in additional.Take(Examples))
        {
            Console.WriteLine($"    additional {sound}");
        }
        return passed;
    }

    private static void PrintRepeats(List<Voice> reference, List<Voice> model)
    {
        int repeats = 0;
        int voices = 0;
        foreach (Voice voice in model.Count == 0 ? [] : reference)
        {
            int most = model.Max(other => voice.SoundsLike(other, out int count) ? count : 0);
            repeats += most;
            voices += most > 0 ? 1 : 0;
        }
        Console.WriteLine($"    the program was late for the ROM, which repeated {repeats} pieces in {voices} voices; the model never does");
    }

    /// <summary>Gives as many sounds of the ROM as possible one of the model that is like it, trying the nearest first.</summary>
    internal static List<(int Reference, int Model)> PairSounds<T>(List<T> reference, List<T> model, Func<T, T, bool> same, Func<T, int> frame)
    {
        int[][] alike = [.. reference.Select(one => Enumerable.Range(0, model.Count)
            .Where(other => Distance(one, model[other]) <= SoundWindow && same(one, model[other]))
            .OrderBy(other => Distance(one, model[other]))
            .ToArray())];
        var owners = new int[model.Count];
        Array.Fill(owners, -1);
        for (int one = 0; one < reference.Count; one++)
        {
            FindPartner(one, alike, owners, new bool[model.Count]);
        }
        return [.. owners.Select((one, other) => (Reference: one, Model: other)).Where(pair => pair.Reference >= 0).OrderBy(pair => pair.Reference)];

        int Distance(T one, T other) => Math.Abs(frame(one) - frame(other));
    }

    // Takes a free partner, or one whose owner can take another.
    private static bool FindPartner(int one, int[][] alike, int[] owners, bool[] tried)
    {
        foreach (int other in alike[one])
        {
            if (tried[other])
            {
                continue;
            }
            tried[other] = true;
            if (owners[other] < 0 || FindPartner(owners[other], alike, owners, tried))
            {
                owners[other] = one;
                return true;
            }
        }
        return false;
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
