// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using GeneralPlus.Core.External;
using GeneralPlus.Devices.Cards;
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class NfcCardMakerTests
{
    private const string Signature = "SIGNATURE-1";
    private const string FirstKey = "first key.";
    private const string SecondKey = "second key";

    /// <summary>A flash image with made-up secrets at an arbitrary place.</summary>
    internal static byte[] Image()
    {
        // The substitution swaps the halves of the nibble range.
        byte[] secrets = [.. Encoding.ASCII.GetBytes(Signature), .. Enumerable.Range(0, 16).Select(value => (byte)(value ^ 8)),
            .. Encoding.ASCII.GetBytes(FirstKey + "\n\0?" + SecondKey + "\n\0")];
        var image = new byte[0x2000];
        for (int index = 0; index < secrets.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(0x1236 + (index * 2)), secrets[index]);
        }
        return image;
    }

    [Fact]
    public void AnImageWithoutSecretsMakesNoCards()
    {
        Assert.Null(NfcCardMaker.Find(new byte[0x2000]));
    }

    // Reads a card as a game does, with the platform's own AES.
    [Fact]
    public void ACardOpensWithItsPasswordAndHoldsItsNumber()
    {
        NfcCardMaker? maker = NfcCardMaker.Find(Image());
        Assert.NotNull(maker);
        NfcTag tag = maker.Make(22);
        tag.Answer([0x26], shortFrame: true);
        byte[] first = tag.Answer([0x93, 0x20], shortFrame: false);
        tag.Answer([0x93, 0x70, .. first], shortFrame: false);
        byte[] second = tag.Answer([0x95, 0x20], shortFrame: false);
        tag.Answer([0x95, 0x70, .. second], shortFrame: false);
        byte[] uid = [.. first[1..4], .. second[..4]];

        byte[] mixed = [.. HMACSHA256.HashData(Encoding.ASCII.GetBytes(FirstKey), uid).Select(value => (byte)(value ^ 0x88))];
        byte[] derived = HMACSHA256.HashData(Encoding.ASCII.GetBytes(SecondKey), mixed);
        Assert.Equal([0xbe, 0xef], tag.Answer([0x1b, .. derived[28..]], shortFrame: false));
        Assert.Equal("BANT"u8, tag.Answer([0x30, 4], shortFrame: false).AsSpan(0, 4));
        byte[] sealedBlock = tag.Answer([0x30, 6], shortFrame: false);

        byte[] counter = [.. derived[24..], .. uid, 0];
        for (int index = 0; index < 15; index++)
        {
            counter[index] ^= derived[index];
        }
        using var aes = Aes.Create();
        aes.Key = derived[..16];
        byte[] block = [.. aes.EncryptEcb(counter, PaddingMode.None).Zip(sealedBlock, (left, right) => (byte)(left ^ right))];
        Assert.Equal(22, block[0]);
        Assert.Equal(Signature, Encoding.ASCII.GetString(block, 4, 11));
    }
}
