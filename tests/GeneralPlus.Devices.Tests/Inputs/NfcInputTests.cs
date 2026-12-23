// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests;

public sealed class NfcInputTests
{
    private const string Board = """
        {
          "id": "reader", "name": "Reader", "isDefault": true, "buttons": { "A": [{ "port": "A", "bit": 1, "activeLow": true }] },
          "nfcReader": {
            "chipSelect": { "port": "C", "bit": 12, "activeLow": true },
            "contact": { "port": "B", "bit": 2, "activeLow": true },
            "cards": [CARDS]
          }
        }
        """;
    private const string Cards = """
        {"number":7,"name":"Sword","printedName":"剣","kind":"Item"},
        {"number":2,"name":"Dragon","kind":"Beast"},
        {"number":9,"name":"Shield","kind":"Item","included":true}
        """;

    private static HandheldControls Controls(string cards = Cards)
    {
        return DeviceProfileCatalog.Load([("gpl951xx/reader.json", Board.Replace("CARDS", cards, StringComparison.Ordinal))]).Fallback;
    }

    [Fact]
    public void ACardClosesTheContactForAWhileAndLeaves()
    {
        Gpl951xx machine = SyntheticMachine.Create();
        HandheldControls controls = Controls();
        controls.ConfigureHardware(machine);
        var inputs = new DeviceInputs(machine, controls);
        Assert.NotNull(machine.NfcReader);
        Assert.Null(machine.SampleInputs);

        inputs.Apply(new InputCommand(InputActions.NfcSlash, 7));
        Assert.Equal(0, machine.Buttons[1] & 4);
        Assert.False(inputs.TrySlashCard(2));
        ulong second = ((ITimedInputMachine)machine).CyclesPerSecond;
        ulong time = 0;
        for (; machine.SampleInputs is { } sample; time += 20000)
        {
            Assert.True(time < second, "A slash takes under a second.");
            sample(time);
        }
        Assert.True(time > second / 4);
        Assert.Equal(4, machine.Buttons[1] & 4);

        Assert.True(inputs.TrySlashCard(2));
        inputs.Release();
        Assert.Null(machine.SampleInputs);
        Assert.Equal(4, machine.Buttons[1] & 4);
        Assert.ThrowsAny<Exception>(() => inputs.Apply(new InputCommand(InputActions.NfcSlash, 1)));
    }

    [Fact]
    public void CardsAreFoundByEitherNameAndByKind()
    {
        NfcReaderProfile? reader = Controls().NfcReader;
        Assert.NotNull(reader);
        Assert.Equal(["Item", "Beast"], reader.Kinds);
        Assert.Equal([9, 7, 2], reader.Find(" ", null).Select(card => card.Number));
        Assert.Equal([9, 7], reader.Find("", "Item").Select(card => card.Number));
        Assert.Equal([7], reader.Find("剣", null).Select(card => card.Number));
        Assert.Equal([2], reader.Find("DRAG", null).Select(card => card.Number));
        Assert.Empty(reader.Find("drag", "Item"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("""{"number":0,"name":"A","kind":"B"}""")]
    [InlineData("""{"number":1,"name":"A"}""")]
    [InlineData("""{"number":1,"name":"A","kind":"B"},{"number":1,"name":"C","kind":"B"}""")]
    public void CardsNeedNamesKindsAndTheirOwnNumbers(string cards)
    {
        InvalidDataException error = Assert.Throws<InvalidDataException>(() => Controls(cards));
        Assert.Contains("An NFC reader needs", error.Message, StringComparison.Ordinal);
    }

    // Adding the reader must not make the board's existing saves start over.
    [Fact]
    public void TheReaderIsNotPartOfTheBoardsIdentity()
    {
        HandheldControls plain = DeviceProfileCatalog.Load([("gpl951xx/reader.json", """{ "id": "reader", "name": "Reader", "isDefault": true, "buttons": { "A": [{ "port": "A", "bit": 1, "activeLow": true }] } }""")]).Fallback;
        Assert.Equal(plain.Definition.HardwareIdentity, Controls().Definition.HardwareIdentity);
    }
}
