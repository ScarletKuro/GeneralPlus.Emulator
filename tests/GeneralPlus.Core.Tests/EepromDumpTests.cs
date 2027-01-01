// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Storage;
using GeneralPlus.SaveMigration;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class EepromDumpTests
{
    [Fact]
    public void ADumpBecomesASaveOfItsCartridgeAndSourcesStayUnchanged()
    {
        using var directory = new PersistenceTestDirectory();
        string game = Path.Combine(directory.Path, "board.bin");
        string dump = Path.Combine(directory.Path, "board.dump");
        string output = Path.Combine(directory.Path, "board.sav");
        byte[] image = Image();
        var contents = new byte[1024];
        contents[702] = 9;
        File.WriteAllBytes(game, image);
        File.WriteAllBytes(dump, contents);

        EepromDump.Convert(game, dump, output);

        var session = new Gpl162xxSession(new RomImage(image), CartridgeFormat.Nand, newEeprom: new byte[1024], File.ReadAllBytes(output));
        Assert.NotNull(session.Eeprom);
        Assert.Equal(contents, session.Eeprom.Contents.ToArray());
        Assert.Equal(contents, File.ReadAllBytes(dump));
        Assert.Equal(image, File.ReadAllBytes(game));
        Assert.Throws<IOException>(() => EepromDump.Convert(game, dump, output));
        Assert.Throws<ArgumentException>(() => EepromDump.Convert(game, dump, dump));
    }

    [Fact]
    public void ADumpOfAnotherSizeIsRejectedWithoutOutput()
    {
        using var directory = new PersistenceTestDirectory();
        string game = Path.Combine(directory.Path, "board.bin");
        string dump = Path.Combine(directory.Path, "board.dump");
        string output = Path.Combine(directory.Path, "board.sav");
        File.WriteAllBytes(game, Image());
        File.WriteAllBytes(dump, new byte[1023]);

        Assert.Throws<InvalidDataException>(() => EepromDump.Convert(game, dump, output));
        Assert.False(File.Exists(output));
    }

    private static byte[] Image()
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x400);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
        return image;
    }
}
