// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.RuntimeBench;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

/// <summary>The board a developer tool runs a ROM on that no profile lists.</summary>
public sealed class DefaultBoardTests
{
    [Theory]
    [InlineData("direct", ChipFamily.Gpl951xx, CartridgeFormat.Spi)]
    [InlineData("nand", ChipFamily.Gpl162xx, CartridgeFormat.Nand)]
    [InlineData("rom", ChipFamily.Gpl162xx, CartridgeFormat.Rom)]
    [InlineData("serial", ChipFamily.Gpl162xx, CartridgeFormat.Spi)]
    public void AnUnknownRomRunsOnAShippedBoardOfItsKindWithAWarning(string kind, ChipFamily family, CartridgeFormat format)
    {
        using var directory = new TemporaryDirectory();
        string game = Game(directory, kind);
        var session = new DiagnosticSession(game, boot: null, save: null);

        Assert.Equal((family, format), (session.Controls.Family, session.Controls.Cartridge));
        Assert.NotNull(session.BoardWarning);
        Assert.Contains(session.Controls.Name, session.BoardWarning, StringComparison.Ordinal);
        // The benchmark and the compilation check choose it on their own.
        Assert.Equal(session.Controls.Id, EmbeddedProfiles.For(new RomImage(File.ReadAllBytes(game))).Id);
    }

    [Fact]
    public void AChosenBoardNeedsNoWarning()
    {
        using var directory = new TemporaryDirectory();
        var session = new DiagnosticSession(ToolTests.Game(directory), boot: null, save: null, "punirunes");

        Assert.Equal("punirunes", session.Controls.Id);
        Assert.Null(session.BoardWarning);
    }

    [Fact]
    public void ACustomFolderWithoutTheDefaultBoardAsksForAProfile()
    {
        using var directory = new TemporaryDirectory();
        string game = ToolTests.Game(directory);
        string profiles = Directory.CreateDirectory(directory.File("profiles")).FullName;
        File.WriteAllText(Path.Combine(profiles, "mine.json"),
            """{"id":"mine","name":"Mine","buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}""");

        InvalidDataException refused = Assert.Throws<InvalidDataException>(() => new DiagnosticSession(game, null, null, "auto", profiles));
        Assert.Contains("--profile", refused.Message, StringComparison.Ordinal);
        Assert.Equal("mine", new DiagnosticSession(game, null, null, "mine", profiles).Controls.Id);
    }

    private static string Game(TemporaryDirectory directory, string kind)
    {
        if (kind == "direct")
        {
            return ToolTests.Game(directory);
        }
        if (kind == "nand")
        {
            return ToolTests.NandGame(directory, 0xee41);
        }
        var image = new byte[0x100000];
        if (kind == "serial")
        {
            "PGpssiipps"u8.CopyTo(image);
            BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x30000);
            image[24] = 1;
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
            image[1024] = 0xff;
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        }
        string path = directory.File("game.bin");
        File.WriteAllBytes(path, image);
        return path;
    }
}
