// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Tests;

/// <summary>Repeatable register writes that leave a machine in an arbitrary state, so lifecycle tests also cover state nobody listed.</summary>
internal static class RegisterNoise
{
    /// <summary>Writes every register of the range twice, in a shuffled order.</summary>
    /// <returns>The number of writes the machine accepted.</returns>
    internal static int Write(Action<uint, ushort> write, int seed, uint first, uint last, params uint[] except)
    {
        var random = new Random(seed);
        int accepted = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            uint[] addresses = [.. Enumerable.Range((int)first, (int)(last - first + 1)).Select(address => (uint)address)];
            random.Shuffle(addresses);
            foreach (uint address in addresses.Except(except))
            {
                try
                {
                    write(address, (ushort)random.Next(0x10000));
                    accepted++;
                }
                catch (NotSupportedException)
                {
                    // The chip has no such register.
                }
            }
        }
        return accepted;
    }
}
