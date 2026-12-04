// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

public sealed record MemoryWatchpoint(uint Address, uint Length = 1, string Access = "w")
{
    public void Validate()
    {
        if (Length == 0 || Address > 0x3fffff || Length > 0x400000 - Address || Access is not ("r" or "w" or "rw"))
        {
            throw new ArgumentException("Watchpoints need a CPU word range and access r, w or rw.");
        }
    }

    public bool Matches(uint address, bool write) => address >= Address && address - Address < Length
        && (Access == "rw" || Access == (write ? "w" : "r"));
}
