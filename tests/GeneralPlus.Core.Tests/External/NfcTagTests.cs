// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class NfcTagTests
{
    private static readonly byte[] Uid = [4, 1, 2, 3, 4, 5, 6];

    private static NfcTag Create()
    {
        return new NfcTag(Uid, [.. Enumerable.Range(0, 32).Select(value => (byte)value)], [9, 8, 7, 6], [0xbe, 0xef], 6);
    }

    private static NfcTag Selected()
    {
        NfcTag tag = Create();
        Assert.Equal([0x44, 0x00], tag.Answer([0x26], shortFrame: true));
        Assert.Equal([0x88, 4, 1, 2, 0x88 ^ 4 ^ 1 ^ 2], tag.Answer([0x93, 0x20], shortFrame: false));
        Assert.Equal([0x04], tag.Answer([0x93, 0x70, 0x88, 4, 1, 2, 0x88 ^ 4 ^ 1 ^ 2], shortFrame: false));
        Assert.Equal([3, 4, 5, 6, 3 ^ 4 ^ 5 ^ 6], tag.Answer([0x95, 0x20], shortFrame: false));
        Assert.Equal([0x00], tag.Answer([0x95, 0x70, 3, 4, 5, 6, 3 ^ 4 ^ 5 ^ 6], shortFrame: false));
        return tag;
    }

    [Fact]
    public void ProtectedPagesNeedThePassword()
    {
        NfcTag tag = Selected();
        Assert.Equal([16, 17, 18, 19], tag.Answer([0x30, 4], shortFrame: false)[..4]);
        Assert.Empty(tag.Answer([0x30, 6], shortFrame: false));

        tag = Selected();
        Assert.Empty(tag.Answer([0x1b, 9, 8, 7, 5], shortFrame: false));

        tag = Selected();
        Assert.Equal([0xbe, 0xef], tag.Answer([0x1b, 9, 8, 7, 6], shortFrame: false));
        // The last pages are followed by the first.
        Assert.Equal([24, 25, 26, 27, 28, 29, 30, 31, 0, 1, 2, 3, 4, 5, 6, 7], tag.Answer([0x30, 6], shortFrame: false));
        Assert.Equal([0x0a], tag.Answer([0xa2, 7, 1, 1, 1, 1], shortFrame: false));
        Assert.Equal([1, 1, 1, 1], tag.Answer([0x30, 7], shortFrame: false)[..4]);
        // Leaving the field ends the login.
        tag.LeaveField();
        Assert.Empty(tag.Answer([0x30, 4], shortFrame: false));
    }

    [Fact]
    public void AHaltedTagAnswersOnlyAWakeUp()
    {
        NfcTag tag = Selected();
        Assert.Empty(tag.Answer([0x50, 0], shortFrame: false));
        Assert.Empty(tag.Answer([0x26], shortFrame: true));
        Assert.Equal([0x44, 0x00], tag.Answer([0x52], shortFrame: true));
    }
}
