// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/imaadpcm.cpp. Copyright Andrew Gardner, Aaron Giles.
// License terms: THIRD_PARTY_NOTICES.md at the repository root.
namespace GeneralPlus.Core.Audio;

public sealed partial class ImaAdpcm
{
    private static readonly int[] Differences = BuildDifferences();
    private static readonly int[] IndexShift = [-1, -1, -1, -1, 2, 4, 6, 8];

    public int Signal { get; private set; }

    public int Step { get; private set; }

    public int LoopSignal { get; private set; }

    public int LoopStep { get; private set; }

    public bool Saved { get; private set; }

    public short Output => (short)Signal;

    public void Reset()
    {
        Signal = 0;
        Step = 0;
        LoopSignal = 0;
        LoopStep = 0;
        Saved = false;
    }

    public short Clock(byte nibble)
    {
        Signal = Math.Clamp(Signal + Differences[Step * 16 + (nibble & 15)], -32768, 32767);
        Step = Math.Clamp(Step + IndexShift[nibble & 7], 0, 88);
        return Output;
    }

    public void Save()
    {
        if (Saved)
        {
            return;
        }

        LoopSignal = Signal;
        LoopStep = Step;
        Saved = true;
    }

    public void Restore()
    {
        Signal = LoopSignal;
        Step = LoopStep;
    }

    private static int[] BuildDifferences()
    {
        var result = new int[89 * 16];
        for (int step = -8; step <= 80; step++)
        {
            int value = (int)Math.Min(Math.Floor(16.0 * Math.Pow(11.0 / 10.0, step)), 32767.0);
            if (step is -5 or -4)
            {
                value++;
            }

            for (int nibble = 0; nibble < 16; nibble++)
            {
                result[(step + 8) * 16 + nibble] = ((nibble & 8) == 0 ? 1 : -1) *
                                                   (((nibble & 4) != 0 ? value : 0) +
                                                    ((nibble & 2) != 0 ? value / 2 : 0) +
                                                    ((nibble & 1) != 0 ? value / 4 : 0) + value / 8);
            }
        }

        return result;
    }
}
