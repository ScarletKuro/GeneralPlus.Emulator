// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

static class HardwareDifferentialTests
{
    public static void Run(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadUInt32() != 0x48575031)
        {
            throw new InvalidDataException("Unrecognized hardware fixture format.");
        }

        MemoryBus? bus = null;
        int transactions = 0;
        int snapshots = 0;
        while (true)
        {
            uint operation = reader.ReadUInt32();
            if (operation == 0)
            {
                break;
            }
            if (operation == 4)
            {
                bool populated = reader.ReadUInt32() != 0;
                bus = CreateBus(populated);
                continue;
            }
            if (bus is null)
            {
                throw new InvalidDataException("Hardware fixture has no initial machine.");
            }

            switch (operation)
            {
                case 1:
                    uint writeAddress = reader.ReadUInt32();
                    ushort value = (ushort)reader.ReadUInt32();
                    uint expectedBacking = reader.ReadUInt32();
                    bus.Write(writeAddress, value);
                    if (expectedBacking != 0x10000)
                    {
                        Compare(expectedBacking, bus.Memory[writeAddress & MemoryBus.AddressMask],
                            $"write backing at {writeAddress:x6}, transaction {transactions}");
                    }

                    Compare(reader.ReadUInt32(), bus.Flash.Dirty ? 1u : 0u, "write dirty flag");
                    transactions++;
                    break;

                case 2:
                    uint readAddress = reader.ReadUInt32();
                    Compare(reader.ReadUInt32(), bus.Read(readAddress),
                        $"read at {readAddress:x6}, transaction {transactions}");
                    Compare(reader.ReadUInt32(), bus.Flash.Dirty ? 1u : 0u, "read dirty flag");
                    transactions++;
                    break;

                case 3:
                    bus.Reset();
                    Compare(reader.ReadUInt32(), bus.Flash.Dirty ? 1u : 0u, "reset dirty flag");
                    break;

                case 5:
                    for (int address = 0; address < bus.Memory.Length; address++)
                    {
                        Compare(reader.ReadUInt32(), bus.Memory[address],
                            $"snapshot {snapshots}, memory {address:x4}");
                    }

                    int length = (int)reader.ReadUInt32();
                    Compare((uint)length, (uint)bus.Flash.Data.Length, "flash snapshot length");
                    byte[] expectedFlash = reader.ReadBytes(length);
                    if (!bus.Flash.Data.Span.SequenceEqual(expectedFlash))
                    {
                        throw new Exception($"Flash snapshot {snapshots} differs from C++.");
                    }

                    snapshots++;
                    break;

                default:
                    throw new InvalidDataException($"Unknown hardware fixture operation {operation}.");
            }
        }

        if (reader.BaseStream.Position != reader.BaseStream.Length)
        {
            throw new InvalidDataException("Trailing hardware fixture data.");
        }
        if (snapshots != 4 || transactions == 0)
        {
            throw new InvalidDataException("Incomplete hardware fixture coverage.");
        }

        Console.WriteLine($"PASS: {transactions} C++ memory/SPI transactions and {snapshots} exact snapshots.");
    }

    private static MemoryBus CreateBus(bool populated)
    {
        var boot = new byte[MemoryBus.BootRomSize];
        for (int i = 0; i < boot.Length; i++)
        {
            boot[i] = (byte)((i * 13) ^ (i >> 5));
        }

        var flash = populated ? new byte[SpiFlash.Capacity] : [];
        for (int i = 0; i < flash.Length; i++)
        {
            flash[i] = (byte)((i * 73) ^ (i >> 9));
        }

        return new MemoryBus(boot, flash);
    }

    private static void Compare(uint expected, uint actual, string context)
    {
        if (expected != actual)
        {
            throw new Exception($"Hardware divergence: {context}, C++={expected:x8}, C#={actual:x8}.");
        }
    }
}
