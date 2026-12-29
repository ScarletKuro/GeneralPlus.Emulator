// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/imaadpcm.cpp. Copyright Andrew Gardner, Aaron Giles.
// License terms: THIRD_PARTY_NOTICES.md at the repository root.
namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>IMA ADPCM nibble decoder used by each SPU channel in ADPCM mode.</summary>
public sealed partial class ImaAdpcm
{
    private static readonly int[] Differences = BuildDifferences();
    private static readonly int[] IndexShift = [-1, -1, -1, -1, 2, 4, 6, 8];

    /// <summary>Current decoded 16-bit signal level.</summary>
    public int Signal { get; private set; }

    /// <summary>Current index into the 89-entry step-size table.</summary>
    public int Step { get; private set; }

    /// <summary>Signal level captured at the loop point by <see cref="Save"/>.</summary>
    public int LoopSignal { get; private set; }

    /// <summary>Step index captured at the loop point by <see cref="Save"/>.</summary>
    public int LoopStep { get; private set; }

    /// <summary>Whether the loop-point state has been captured since the last <see cref="Reset"/>.</summary>
    public bool Saved { get; private set; }

    /// <summary>Current signal as a signed 16-bit sample.</summary>
    public short Output => (short)Signal;

    /// <summary>Clears the signal, step index and saved loop-point state.</summary>
    public void Reset()
    {
        Signal = 0;
        Step = 0;
        LoopSignal = 0;
        LoopStep = 0;
        Saved = false;
    }

    /// <summary>Decodes one 4-bit ADPCM code, updating the signal and step index.</summary>
    /// <param name="nibble">ADPCM code in the low four bits; bit 3 is the sign.</param>
    /// <returns>The new decoded sample.</returns>
    public short Clock(byte nibble)
    {
        Signal = Math.Clamp(Signal + Differences[(Step * 16) + (nibble & 15)], -32768, 32767);
        Step = Math.Clamp(Step + IndexShift[nibble & 7], 0, 88);
        return Output;
    }

    /// <summary>Captures the current signal and step index as the loop point; later calls have no effect until <see cref="Reset"/>.</summary>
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

    /// <summary>Returns the decoder to the signal and step index captured at the loop point.</summary>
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
                result[((step + 8) * 16) + nibble] = ((nibble & 8) == 0 ? 1 : -1) *
                                                   (((nibble & 4) != 0 ? value : 0) +
                                                    ((nibble & 2) != 0 ? value / 2 : 0) +
                                                    ((nibble & 1) != 0 ? value / 4 : 0) + (value / 8));
            }
        }

        return result;
    }
}
