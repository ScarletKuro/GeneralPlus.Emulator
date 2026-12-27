// SPDX-License-Identifier: GPL-2.0-or-later
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed partial class ToolTests
{
    [Fact]
    public void TheDebuggerNamesRegistersAndFindsReferences()
    {
        using var directory = new TemporaryDirectory();
        string game = NandGame(directory,
            0xee41, // jump to self, at 0320
            0x9311, 0x78f0, // r1 = [78f0]
            0xd319, 0x78f1, // [78f1] = r1
            0x9709, 0x7860, // r3 = 7860
            0x9a90); // retf

        var result = ToolProcess.Run("GeneralPlus.Debug", ["--rom", game], """
            disasm 0x321 4
            label 0x321 play
            label 0x78f1 sample
            xref P_CHA_Ctrl
            xref sample
            xref 0x7860
            xref nothing
            quit
            """);

        string output = result.Output.ReplaceLineEndings("\n");
        Assert.Contains("r1 = [78f0]  ; P_CHA_Ctrl\n", output);
        Assert.Contains("[78f1] = r1  ; P_CHA_Data\n", output);
        Assert.Contains("r3 = 7860  ; P_IOA_Data?\n", output);
        Assert.Contains("possible references to 0078f0 P_CHA_Ctrl: 1\n  read   000321 play  r1 = [78f0]\n", output);
        Assert.Contains("possible references to 0078f1 sample: 1\n  write  000323 play+0x2  [78f1] = r1\n", output);
        Assert.Contains("possible references to 007860 P_IOA_Data: 1\n  number 000325 play+0x4  r3 = 7860\n", output);
        Assert.Contains("> xref nothing\nerror: ", output);
    }
}
