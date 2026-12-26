// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Storage;

public sealed class RomFingerprintTests
{
    // The published test vectors for "abc": profiles and saves depend on this exact form.
    [Fact]
    public void HashesAreUpperCaseHexadecimal()
    {
        RomFingerprint fingerprint = RomFingerprint.Of("abc"u8);

        Assert.Equal("A9993E364706816ABA3E25717850C26C9CD0D89D", fingerprint.Sha1);
        Assert.Equal("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", fingerprint.Sha256);
    }

    [Fact]
    public void ASaveMadeWithAKnownFingerprintOpensWithoutOne()
    {
        using var files = new SaveTestFiles();
        byte[] rom = File.ReadAllBytes(files.RomPath);
        byte[] save = SpiSession.LoadIndependent(rom, null, RomFingerprint.Of(rom)).CreateSaveContainer(1000);

        Assert.True(SpiSession.LoadIndependent(rom, save).HasSave);
    }
}
