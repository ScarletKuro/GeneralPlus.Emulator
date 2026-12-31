// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Inputs;

public sealed class BarcodeInputTests
{
    private const string Board = """
        {
          "id":"reader","name":"Reader","isDefault":true,"cartridge":"nand",
          "portDefaults":{"A":0,"B":256},
          "eeprom":{"clock":3,"data":4},
          "buttons":{"A":[{"port":"A","bit":12,"activeLow":true}]},
          "barcodeReader":{
            "signal":{"port":"B","bit":8,"activeLow":true},
            CARDS
          }
        }
        """;

    // Two sets of two cards.
    private const string Cards = """
        "items":["Helmet","Shoes"],"stats":["Attack","Speed"],
        "kinds":[{"name":"Knight","color":"#0000FF","power":"Stun"},{"name":"Ninja","color":"#FF0000"}],
        "sets":[
          {"name":"the Tortoise","kind":"Knight","age":"Lost","cards":[
            {"number":1,"name":"Sallet","stats":[2,0],"ownAgeStats":[3,1]},{"number":4,"name":"Sabatons","stats":[1,0],"ownAgeStats":[1,2]}]},
          {"name":"Sand","kind":"Ninja","age":"Golden","cards":[
            {"number":2,"name":"Mask","stats":[0,1],"ownAgeStats":[0,2]},{"number":3,"name":"Treads","stats":[0,3],"ownAgeStats":[0,4]}]}]
        """;

    private static HandheldControls Device(string cards)
    {
        return DeviceProfileCatalog.Load([("gpl162xx/reader.json", Board.Replace("CARDS", cards, StringComparison.Ordinal))]).Fallback;
    }

    private static BarcodeReaderProfile Reader(string cards)
    {
        BarcodeReaderProfile? reader = Device(cards).BarcodeReader;
        Assert.NotNull(reader);
        return reader;
    }

    /// <summary>Records the bar widths of a swipe, in modules, as the pin shows them.</summary>
    private static List<int> Swipe(BarcodeReaderProfile reader, int number)
    {
        const ulong ticksPerSecond = 96_000_000;
        const ulong tick = ticksPerSecond / 48000;
        const ulong module = ticksPerSecond / 1000;
        var pins = new PinsMachine();
        pins.Buttons[1] = 0x100;
        var input = new BarcodeInput(reader);
        input.Swipe(number);
        var widths = new List<int>();
        bool dark = false;
        ulong changed = 0;
        for (ulong time = 0; input.Moving; time += tick)
        {
            input.Sample(pins, ticksPerSecond, time);
            bool now = (pins.Buttons[1] & 0x100) == 0;
            if (now != dark)
            {
                widths.Add((int)((time - changed + (module / 2)) / module));
                changed = time;
                dark = now;
            }
        }
        Assert.False(dark, "The card leaves the reader light.");
        return widths;
    }

    [Theory]
    [InlineData(1, "000011")]
    [InlineData(864, "008648")]
    [InlineData(9999, "099996")]
    public void SwipePrintsTheNumberWithItsCheckDigit(int number, string digits)
    {
        // EAN "L" digit patterns: light, dark, light, dark.
        string[] patterns = ["3211", "2221", "2122", "1411", "1132", "1231", "1114", "1312", "1213", "3112"];
        List<int> widths = Swipe(Reader(Cards), number);

        // A light margin, then the start guard. The last digit ends in a dark bar.
        Assert.Equal(1 + 3 + (6 * 4), widths.Count);
        Assert.True(widths[0] >= 10);
        Assert.Equal([1, 1, 1], widths.Skip(1).Take(3));
        string read = string.Concat(widths.Skip(4).Chunk(4).Select(bars => Array.IndexOf(patterns, string.Concat(bars))));
        Assert.Equal(digits, read);
    }

    /// <summary>Reads the bars as the firmware does, from either end of the card.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(21)]
    [InlineData(45)]
    [InlineData(64 + 21)]
    [InlineData(64 + 45)]
    public void AWideNarrowCardReadsTheSameInBothDirections(int number)
    {
        string cards = $$"""
            "symbology":"wideNarrow","kinds":[{"name":"Dress","color":"#0000FF"}],
            "sets":[{"name":"gown","kind":"Dress","cards":[{"number":{{number}}}]}]
            """;
        List<int> widths = Swipe(Reader(cards), number);
        Assert.True(widths[0] >= 10);
        int[] bars = [.. widths.Skip(1)];
        Assert.Equal(number < 64 ? 19 : 17, bars.Length);

        Assert.Equal(number, Decode(bars));
        Array.Reverse(bars);
        Assert.Equal(number, Decode(bars));
    }

    private static int Decode(int[] bars)
    {
        bool isLong = bars.Length == 19;
        bool forward = bars[^2] < bars[1];
        // Behind the first bar and gap, or behind the lead-out in the other direction.
        int first = forward ? 2 : isLong ? 6 : 4;
        int code = 0;
        for (int bit = 0; bit < 6; bit++)
        {
            int bar = bars[first + (2 * bit)];
            // The gap that belongs to a bar comes before it when the card is reversed.
            int gap = bars[first + (2 * bit) + (forward ? 1 : -1)];
            bool besideLeadOut = bit == (forward ? 5 : 0);
            bool set = besideLeadOut ? 2 * bar >= gap : bar >= gap;
            code |= set ? 1 << (forward ? bit : 5 - bit) : 0;
        }
        return code + (isLong ? 0 : 64);
    }

    [Fact]
    public void ACardWithoutItemsStandsAloneUnderItsSetsName()
    {
        const string cards = """
            "kinds":[{"name":"Dress","color":"#0000FF"}],
            "sets":[{"name":"gown","kind":"Dress","cards":[{"number":1}]},{"name":"coat","kind":"Dress","cards":[{"number":2}]}]
            """;
        BarcodeReaderProfile reader = Reader(cards);
        var choice = new BarcodeSelection(reader) { Search = "COA" };
        Assert.Equal("Coat", choice.CardName);
        Assert.Equal(2, choice.Card.Number);
        Assert.Empty(reader.DescribeSet(choice.Set));
        Assert.Throws<InvalidDataException>(() => Reader(cards.Replace("{\"number\":2}", "{\"number\":2},{\"number\":3}", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => Reader(cards.Replace("\"number\":2", "\"number\":2,\"name\":\"Coat\"", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => Reader("\"symbology\":\"wideNarrow\"," + cards.Replace("\"number\":2", "\"number\":128", StringComparison.Ordinal)));
    }

    [Fact]
    public void ACardThatStandsAloneHasNoFullSetToDescribe()
    {
        BarcodeReaderProfile reader = Reader("""
            "stats":["Style"],"kinds":[{"name":"Dress","color":"#0000FF","power":"Glitter"}],
            "sets":[{"name":"gown","kind":"Dress","cards":[{"number":1,"stats":[2]}]}]
            """);
        BarcodeSetProfile gown = reader.Sets[0];
        Assert.Equal("Style 2", reader.DescribeCard(gown, gown.Cards[0]));
        Assert.Empty(reader.DescribeSet(gown));
    }

    [Fact]
    public void SetsAreFoundByAnyOfTheirCardsKindAndAge()
    {
        BarcodeReaderProfile reader = Reader(Cards);
        Assert.Equal(["Lost", "Golden"], reader.Ages);
        Assert.Equal(["The Tortoise", "Sand"], reader.Find(" ", null, null).Select(set => set.Title));
        Assert.Equal("Sand", Assert.Single(reader.Find("treads of s", null, null)).Title);
        Assert.Equal("Sand", Assert.Single(reader.Find("", "Ninja", null)).Title);
        Assert.Equal("The Tortoise", Assert.Single(reader.Find("", null, "Lost")).Title);
        Assert.Empty(reader.Find("tortoise", "Ninja", null));
        Assert.True(reader.HasCard(4));
        Assert.False(reader.HasCard(5));

        BarcodeSetProfile set = reader.Sets[0];
        Assert.Equal("Sallet of the Tortoise", set.FullName(set.Cards[0]));
        Assert.Equal("2 / 0", set.Cards[0].StatLine);
        Assert.Equal("Attack 2, Speed 0 (Lost age: 3, 1)", reader.DescribeCard(set, set.Cards[0]));
        Assert.Equal("Attack 3, Speed 0 (Lost age: 4, 3) · Stun", reader.DescribeSet(set));
        Assert.Equal("Attack 0, Speed 4 (Golden age: 0, 6)", reader.DescribeSet(reader.Sets[1]));
    }

    [Theory]
    [InlineData("sabatons of the tortoise", 4)]
    [InlineData("3", 3)]
    [InlineData(" #3 ", 3)]
    [InlineData("sand", 2)]
    [InlineData("nothing", 1)]
    [InlineData("#", 1)]
    [InlineData("", 1)]
    public void ASearchChoosesTheCardItFinds(string search, int number)
    {
        var choice = new BarcodeSelection(Reader(Cards)) { Search = search };
        Assert.Equal(number, choice.Card.Number);
    }

    [Fact]
    public void TheChoiceStaysAmongTheListedSetsAndKeepsItsItem()
    {
        BarcodeReaderProfile reader = Reader(Cards);
        var choice = new BarcodeSelection(reader) { Item = 1 };
        choice.Kind = "Ninja";
        Assert.Equal("Treads of Sand", choice.CardName);
        choice.Kind = null;
        Assert.Equal("Treads of Sand", choice.CardName);
        choice.Search = "of";
        choice.Choose(reader.Sets[0]);
        Assert.Equal("Sabatons of the Tortoise", choice.CardName);
        choice.Search = "sallet";
        choice.Item = 1;
        choice.Choose(reader.Sets[0]);
        Assert.Equal("Sallet of the Tortoise", choice.CardName);
    }

    [Fact]
    public void ConsoleCardsAreNumberedWithoutGapsAndListedByItem()
    {
        BarcodeReaderProfile? reader = TestMachine.Controls("behero").BarcodeReader;
        Assert.NotNull(reader);
        Assert.Equal(Enumerable.Range(1, 864), reader.Sets.SelectMany(set => set.Cards).Select(card => card.Number).Order());
        // Numbers run through twelve cards of each item within a guild.
        Assert.All(reader.Sets, set => Assert.Equal(Enumerable.Range(0, 6), set.Cards.Select(card => (card.Number - 1) % 72 / 12)));
        Assert.Equal(["Sallet", "Sword", "Shield", "Breastplate", "Sabatons", "Spirit"],
            reader.Sets.Single(set => set.Name == "the Tortoise").Cards.Select(card => card.Name));
    }

    [Theory]
    [InlineData("\"number\":4", "\"number\":1")]
    [InlineData("\"number\":4", "\"number\":0")]
    [InlineData("\"kind\":\"Ninja\"", "\"kind\":\"Wizard\"")]
    [InlineData("\"stats\":[1,0]", "\"stats\":[1]")]
    [InlineData("\"ownAgeStats\":[1,2]", "\"ownAgeStats\":[]")]
    [InlineData("\"name\":\"Mask\"", "\"name\":\"\"")]
    [InlineData("[\"Helmet\",\"Shoes\"]", "[\"Helmet\"]")]
    [InlineData("#FF0000", "red")]
    public void IncompleteCardsAreRejected(string part, string broken)
    {
        Assert.Contains(part, Cards, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => Reader(Cards.Replace(part, broken, StringComparison.Ordinal)));
    }

    /// <summary>A reader that the program has switched off shows no bars, as when a card follows another too soon.</summary>
    [Fact]
    public void AReaderSwitchedOffSeesNoCard()
    {
        const string enable = "\"enable\":{\"port\":\"B\",\"bit\":7,\"activeLow\":true},";
        var machine = new PinsMachine();
        machine.Buttons[1] = 0x100;
        var inputs = new DeviceInputs(machine, Device(enable + Cards));

        bool Bars()
        {
            bool dark = false;
            Assert.True(inputs.TrySwipeBarcode(1));
            for (ulong time = 0; machine.SampleInputs is { } sample; time += 2000)
            {
                sample(time);
                dark |= (machine.Buttons[1] & 0x100) == 0;
            }
            return dark;
        }

        Assert.True(inputs.CardReaderOn);
        Assert.True(Bars());
        machine.Pins[1] = 0x80;
        Assert.False(inputs.CardReaderOn);
        Assert.False(Bars());
    }

    [Fact]
    public void ActionSwipesOneCardAtATimeAndStopsSamplingAfterwards()
    {
        var machine = new PinsMachine();
        machine.Buttons[1] = 0x100;
        var inputs = new DeviceInputs(machine, Device(Cards));
        Assert.Null(machine.SampleInputs);

        inputs.Apply(new InputCommand(InputActions.BarcodeSwipe, 2));
        Assert.False(inputs.TrySwipeBarcode(1));
        Assert.NotNull(machine.SampleInputs);
        for (ulong time = 0; machine.SampleInputs is { } sample; time += 2000)
        {
            Assert.True(time < machine.CyclesPerSecond, "A swipe takes well under a second.");
            sample(time);
        }
        Assert.True(inputs.TrySwipeBarcode(1));
        inputs.Release();
        Assert.Null(machine.SampleInputs);
        Assert.Equal(0x100, machine.Buttons[1] & 0x100);
        Assert.ThrowsAny<Exception>(() => inputs.Apply(new InputCommand(InputActions.BarcodeSwipe, 5)));
    }
}
