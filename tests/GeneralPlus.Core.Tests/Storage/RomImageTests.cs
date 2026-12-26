// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Storage;

public sealed class RomImageTests
{
    // The published test vectors for "abc": profiles and saves depend on this exact form.
    [Fact]
    public void HashesAreUpperCaseHexadecimal()
    {
        RomFingerprint fingerprint = new RomImage("abc"u8.ToArray()).Fingerprint;

        Assert.Equal("A9993E364706816ABA3E25717850C26C9CD0D89D", fingerprint.Sha1);
        Assert.Equal("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", fingerprint.Sha256);
    }

    // A host that hashes faster supplies the fingerprint, and nothing makes it again.
    [Fact]
    public void ASuppliedFingerprintIsWhatSavesName()
    {
        using var files = new SaveTestFiles();
        byte[] contents = File.ReadAllBytes(files.RomPath);
        var supplied = new RomFingerprint(new string('A', 40), new string('B', 64));

        byte[] save = SpiSession.LoadIndependent(new RomImage(contents, supplied), null).CreateSaveContainer(1000);

        Assert.True(SpiSession.LoadIndependent(new RomImage(contents, supplied), save).HasSave);
        Assert.Throws<InvalidDataException>(() => SpiSession.LoadIndependent(new RomImage(contents), save));
    }
}
