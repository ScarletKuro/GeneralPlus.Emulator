// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Hosting;
using Bunit;
using GeneralPlus.Devices;
using GeneralPlus.Interface.Components;
using Xunit;

namespace GeneralPlus.Interface.Tests;

public sealed class TouchControlsTests
{
    // An up/down rocker between face buttons shows as its two labelled ends, not a
    // joystick, and only the vertical arrow keys drive it.
    [Fact]
    public void AnUpDownRockerShowsItsLabelledEndsInsteadOfAJoystick()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "scsa-d-ark");
        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));

        Assert.Empty(view.FindAll("[data-joystick], .direction-pad"));
        var ends = view.FindAll(".rocker.vertical .rocker-end");
        Assert.Equal(["Previous", "Next"], ends.Select(end => end.GetAttribute("aria-label")));
        Assert.Equal(["6", "7"], ends.Select(end => end.GetAttribute("data-input")));
        Assert.Equal(["ArrowUp", "ArrowDown"], ends.Select(end => end.GetAttribute("data-key")));
        Assert.Equal(["Home", "Back", "Confirm"], view.FindAll(".action-button[data-input]").Select(button => button.GetAttribute("aria-label")));
        Assert.Equal(6, KeyboardMap.InputFor("ArrowUp", controls));
        Assert.Equal(-1, KeyboardMap.InputFor("ArrowLeft", controls));
    }

    // The swords to choose from, the chosen one at its depth, and a button that thrusts it in.
    [Fact]
    public void ASwordIsChosenAndShownAtItsDepth()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "kenshi-no-michi");
        int selected = 0;
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.SelectSword, sword => selected = sword)
            .Add(component => component.SwordDepth, 9));

        var slider = view.Find("[data-slider='36'][data-axis='x']");
        Assert.Equal("9", slider.GetAttribute("aria-valuenow"));
        Assert.Contains("--depth: 9; --travel: 36; --handle: #2B2F45", slider.GetAttribute("style"));
        Assert.Single(view.FindAll(".sword-guard"));
        Assert.Equal("KeyV", view.Find("[data-input='3']").GetAttribute("data-key"));
        view.FindAll(".sword-choice")[2].Click();
        Assert.Equal(3, selected);
        view.Render(parameters => parameters.Add(component => component.SelectedSword, 3));
        Assert.Empty(view.FindAll(".sword-guard"));
        Assert.Contains("Inosuke", view.Find(".sword-choice[aria-pressed='true']").TextContent);
    }

    // Sticks in their own colours beside the slot; the chosen one is put away by choosing it again.
    [Fact]
    public void SticksAreChosenByColourAndShownAtTheirDepth()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "sumikko-catch");
        int selected = -1;
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.SelectAccessory, index => selected = index));

        Assert.Empty(view.FindAll("[data-joystick], .direction-pad, .rocker, .accessory-menu"));
        Assert.True(view.Find("[data-slider='20']").HasAttribute("data-empty"));
        Assert.Equal(3, view.FindAll(".stick-choice").Select(stick => stick.GetAttribute("style")).Distinct().Count());
        view.FindAll(".stick-choice")[1].Click();
        Assert.Equal(2, selected);

        view.Render(parameters => parameters.Add(component => component.SelectedAccessory, 2).Add(component => component.AccessoryDepth, 7));
        var slider = view.Find("[data-slider]");
        Assert.False(slider.HasAttribute("data-empty"));
        Assert.Equal("7", slider.GetAttribute("aria-valuenow"));
        Assert.Contains("--depth: 7;", slider.GetAttribute("style"));
        view.Find(".stick-choice[aria-pressed='true']").Click();
        Assert.Equal(0, selected);
    }

    [Fact]
    public void CoverSwitchOffersPersistentPositionsAlongsideFourButtons()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "pixel-stars-dreamhouse");
        int selected = -1;
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.SelectedAccessory, 1)
            .Add(component => component.SelectAccessory, index => selected = index));

        var cover = view.Find("button[aria-label='Cover: Closed']");
        Assert.Empty(view.FindAll("select"));
        Assert.Equal("true", cover.GetAttribute("aria-pressed"));
        cover.Click();
        Assert.Equal(0, selected);
        view.Render(parameters => parameters.Add(component => component.SelectedAccessory, 0));
        cover = view.Find("button[aria-label='Cover: Open']");
        Assert.Equal("false", cover.GetAttribute("aria-pressed"));
        cover.Click();
        Assert.Equal(1, selected);
        Assert.Contains("action-button", cover.ClassList);
        Assert.NotNull(cover.ParentElement);
        Assert.Contains("action-buttons", cover.ParentElement.ClassList);
        Assert.Equal(5, view.FindAll(".action-button").Count);
        Assert.Equal(["Left", "Right", "Back", "Action"], view.FindAll(".action-button[data-input]").Select(button => button.GetAttribute("aria-label")));
        Assert.Equal(["◀", "▶", "✕", "○"], view.FindAll(".action-button[data-input] .button-id").Select(marking => marking.TextContent));
        Assert.Empty(view.FindAll("[data-joystick]"));
    }

    // The finger a device senses has one touchpad, in place of directions and a contact button.
    [Fact]
    public void AFingerDeviceHasATouchpad()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "punirunes");
        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));

        Assert.Single(view.FindAll("[data-finger-pad]"));
        Assert.Empty(view.FindAll("[data-joystick], .direction-pad"));
        Assert.Equal(["0", "1", "2"], view.FindAll("[data-input]").Select(button => button.GetAttribute("data-input")));
    }

    [Fact]
    public void ASteeringWheelIsDraggedInsteadOfPressingArrows()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "bikini-bottom-500");
        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));

        Assert.Single(view.FindAll("[data-tilt][data-pull]"));
        Assert.Empty(view.FindAll(".rocker, .direction-pad, [data-joystick]"));
        // The thumb on the accelerator can slide onto Fire, and from no other button onto another.
        Assert.Equal("Go", view.Find("[data-slide-to]").GetAttribute("aria-label"));
        Assert.Equal("Fire", view.Find($"[data-input='{view.Find("[data-slide-to]").GetAttribute("data-slide-to")}']").GetAttribute("aria-label"));
        Assert.Single(view.FindAll("[data-slide-to]"));
        // Acts for a second finger too, except while the browser needs a whole tap to ask for the sensor.
        Assert.True(view.Find("button[aria-label=Shake]").HasAttribute("data-press"));
        view.Render(parameters => parameters.Add(component => component.MotionStatus, DeviceMotionStatus.PermissionRequired));
        Assert.False(view.Find("button[aria-label=Shake]").HasAttribute("data-press"));
    }

    [Fact]
    public void EachHandleShowsItsOwnNotchAndSendsAbsolutePositions()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "plarail-shinkansen-plus");
        var commands = new List<InputCommand>();
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.Brake, 1)
            .Add(component => component.Power, 2)
            .Add(component => component.Send, commands.Add));
        Assert.Equal("Light", view.Find(".brake .selected").TextContent);
        Assert.Equal("Fast", view.Find(".notch-lever:not(.brake) .selected").TextContent);
        view.Find(".brake input").Input("2");
        view.Find(".notch-lever:not(.brake) input").Input("0");
        Assert.Equal([new InputCommand(InputActions.Brake, 2), new InputCommand(InputActions.Power, 0)], commands);
    }

    [Fact]
    public void ACarHasAWheelThatIsNotPulledAndAGearLever()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "boku-wa-tomica-driver");
        var commands = new List<InputCommand>();
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.Gear, 1)
            .Add(component => component.Send, commands.Add));

        Assert.Single(view.FindAll("[data-tilt]"));
        Assert.Empty(view.FindAll("[data-pull], .tilt-arrow.down, [data-slide-to], [data-joystick], .direction-pad"));
        Assert.Equal(["D2", "D1", "B"], view.FindAll(".lever-track span").Select(stop => stop.TextContent));
        Assert.Equal("D1", view.Find(".lever-track .selected").TextContent);
        view.Find(".lever-track input").Input("2");
        Assert.Equal([new InputCommand(InputActions.Gear, 2)], commands);
    }

    /// <summary>One thumb holds the special move while the other swings, so their controls are on different sides.</summary>
    [Fact]
    public void ASwordIsSwungOppositeTheSpecialMove()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "power-rangers-force-in-time");
        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));

        var sides = view.FindAll(".blade-side");
        Assert.Equal(2, sides.Count);
        Assert.Equal(["Power", "Menu"], Labels(sides[0]));
        Assert.Equal(["Aim", "Hold to spin"], Labels(sides[1]));
        Assert.NotNull(sides[0].QuerySelector("[data-joystick]"));
        Assert.NotNull(sides[1].QuerySelector("[data-swing]"));
        Assert.Empty(view.FindAll("button[aria-label=Shake], button[aria-label='Upside down']"));

        static IEnumerable<string?> Labels(AngleSharp.Dom.IElement side)
        {
            return side.QuerySelectorAll(".action-button").Select(button => button.GetAttribute("aria-label"));
        }
    }

    [Fact]
    public void UpsideDownAHardButtonTakesTheTouchpadsPlace()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "punirunes-punistarz");
        var sent = new List<InputCommand>();
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.Send, sent.Add));

        Assert.Single(view.FindAll("[data-finger-pad]"));
        Assert.Single(view.FindAll("[data-tilt]"));
        Assert.Empty(view.FindAll("button[aria-label=Throw]"));
        view.Find("button[aria-label=Shake]").Click();
        view.Find("button[aria-label='Upside down']").Click();
        view.Render(parameters => parameters.Add(component => component.Flipped, true).Add(component => component.UpsideDown, true));
        Assert.Empty(view.FindAll("[data-finger-pad]"));
        Assert.Equal("3", view.Find(".hard-button").GetAttribute("data-input"));
        Assert.Equal("true", view.Find("button[aria-label='Upside down']").GetAttribute("aria-pressed"));
        view.Find("button[aria-label='Upside down']").Click();
        Assert.Equal([new("motion.shake"), new("motion.flip", 1), new("motion.flip", 0)], sent);
    }

    [Fact]
    public void NfcPanelFindsACardAndSlashesIt()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "scsa-d-ark");
        var sent = new List<InputCommand>();
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.Send, sent.Add));

        Assert.Equal(40, view.FindAll(".nfc-card").Count);
        Assert.Equal(["All", "Evolution", "Items", "Digimon", "Plug-ins"], view.FindAll(".nfc-kind").Select(kind => kind.TextContent));
        view.Find(".barcode-swipe").Click();
        view.FindAll(".nfc-kind")[3].Click();
        Assert.Equal(8, view.FindAll(".nfc-card").Count);
        view.Find(".nfc-search").Input("アンドロ");
        view.Find(".nfc-card").Click();
        view.Find(".nfc-search").Input("nothing");
        Assert.Contains("No card matches", view.Find(".nfc-cards").TextContent);
        // The choice outlives the filters and a slash.
        view.Find(".barcode-swipe").Click();
        view.Find(".barcode-swipe").Click();
        Assert.Equal([new("nfc.slash", 1), new("nfc.slash", 34), new("nfc.slash", 34)], sent);
    }

    // A barcode reader adds one button beside the four of the board; its dialog finds a card by
    // name, number, guild or age.
    [Fact]
    public void CardDialogChoosesTheCardItNames()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "behero");
        int opened = 0;
        var buttons = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.ChooseCard, () => opened++));
        Assert.Equal(["A", "B", "C", "Book"], buttons.FindAll(".action-button[data-input]").Select(button => button.GetAttribute("aria-label")));
        buttons.Find(".card-trigger").Click();
        Assert.Equal(1, opened);

        Assert.NotNull(controls.BarcodeReader);
        var view = context.Render<CardDialog>(parameters => parameters.Add(component => component.Reader, controls.BarcodeReader));
        Assert.Equal(144, view.FindAll(".nfc-card").Count);
        Assert.Equal(1, view.Instance.CardNumber);
        view.FindAll(".nfc-kind").Single(kind => kind.TextContent == "Knight").Click();
        Assert.Equal(24, view.FindAll(".nfc-card").Count);
        view.Find(".barcode-age").Change("Lost");
        Assert.Equal(4, view.FindAll(".nfc-card").Count);
        view.Find(".nfc-search").Input("spirit of the tortoise");
        view.Find(".nfc-card").Click();
        Assert.Equal("Spirit of the Tortoise", view.Find(".barcode-info strong").TextContent);
        Assert.Contains("No. 134", view.Find(".barcode-info").TextContent);
        Assert.Contains("Full set of 6: Attack 20, Defence 15, Speed 0 ", view.Find(".barcode-info").TextContent);
        Assert.Equal("Swipe Spirit of the Tortoise", view.Find(".barcode-action span").TextContent);
        // The button follows the reader, which the game switches on and off.
        Assert.True(view.Find(".barcode-swipe").HasAttribute("disabled"));
        Assert.Equal("Reader off", view.Find(".barcode-action small").TextContent);
        view.Render(parameters => parameters.Add(component => component.ReaderOn, true));
        Assert.False(view.Find(".barcode-swipe").HasAttribute("disabled"));
        Assert.Equal("Reader on", view.Find(".barcode-action small").TextContent);
        // One Tab stop for the kinds, one for the sets and one for the pieces.
        Assert.Equal(["Knight", "The TortoiseKnight, Lost", "Spirit4 / 1 / 0"], view.FindAll("[role=radio][tabindex='0']")
            .Select(choice => string.Concat(choice.Children.Length == 0 ? choice.TextContent : string.Concat(choice.Children.Select(part => part.TextContent)))));
        Assert.Equal("swipe", view.Find(".barcode-swipe").GetAttribute("value"));
        view.Find(".nfc-search").Input("nothing");
        Assert.Contains("No card matches", view.Find(".nfc-cards").TextContent);
        Assert.Equal(134, view.Instance.CardNumber);
    }

    [Fact]
    public void CardsThatStandAloneAreChosenWithoutPieces()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "disney-princess-dress-mania-tv");
        Assert.NotNull(controls.BarcodeReader);
        var view = context.Render<CardDialog>(parameters => parameters.Add(component => component.Reader, controls.BarcodeReader));
        Assert.Equal(51, view.FindAll(".nfc-card").Count);
        Assert.Empty(view.FindAll(".barcode-pieces"));
        Assert.Equal("Cards", view.Find(".nfc-cards").GetAttribute("aria-label"));
        view.FindAll(".nfc-kind").Single(kind => kind.TextContent == "Outing").Click();
        view.FindAll(".nfc-card")[1].Click();
        Assert.Equal(41, view.Instance.CardNumber);
        Assert.Equal("Swipe Tea Terrace", view.Find(".barcode-action span").TextContent);
    }

    // An accessory with many identities gets a slot showing what is set and a panel of
    // tiles, each with its colour, name and detail; a tile or Remove changes it.
    [Fact]
    public void JewelSlotShowsTheSetJewelAndOffersEveryJewelAsATile()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "design-palette");
        int selected = -1;
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, controls)
            .Add(component => component.SelectedAccessory, 0)
            .Add(component => component.SelectAccessory, index => selected = index));

        // The slot sits on the left like a direction pad, with the buttons as a grid on the
        // right: a centred buttons-only row is too wide for a portrait phone.
        Assert.DoesNotContain("buttons-only", view.Find(".touch-controls").ClassList);
        Assert.Empty(view.FindAll("select"));
        var slot = view.Find("summary.accessory-slot");
        Assert.Contains("is-empty", slot.ClassList);
        Assert.Contains("None set", slot.TextContent);
        var tiles = view.FindAll(".accessory-tile");
        Assert.Equal(15, tiles.Count);
        Assert.Equal("Mirai, Rosette Venus tops", tiles[0].GetAttribute("aria-label"));
        Assert.Contains("--gem: #FF78B4", tiles[0].QuerySelector(".accessory-gem")?.GetAttribute("style"));
        Assert.Equal("Suzu", tiles[1].GetAttribute("aria-label"));
        Assert.True(view.Find(".accessory-remove").HasAttribute("disabled"));

        tiles[5].Click();
        Assert.Equal(6, selected);
        view.Render(parameters => parameters.Add(component => component.SelectedAccessory, 6));
        slot = view.Find("summary.accessory-slot");
        Assert.DoesNotContain("is-empty", slot.ClassList);
        Assert.Contains("Anna", slot.TextContent);
        Assert.Contains("Red colours +15", slot.TextContent);
        Assert.Equal("true", view.FindAll(".accessory-tile")[5].GetAttribute("aria-checked"));
        view.Find(".accessory-remove").Click();
        Assert.Equal(0, selected);
        Assert.Equal(["OK", "Back", "Left", "Right"], view.FindAll(".action-button[data-input]")
            .Select(button => button.GetAttribute("aria-label")));
    }

    [Fact]
    public void AHandleHasItsPieceAboveTheDirectionsAndEachPieceItsShape()
    {
        using var context = new BunitContext();
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, Profiles.Catalog().Resolve(new RomImage([]), "3-in-1-smart-sports"))
            .Add(component => component.SelectedAccessory, 2));
        Assert.Contains("slot-above-pad", view.Find(".touch-controls").ClassList);
        Assert.NotNull(view.Find("[data-joystick]"));
        Assert.Contains("Racket", view.Find(".accessory-slot").TextContent);
        Assert.Equal(["Bat", "Racket", "Golf club"], view.FindAll(".accessory-tile").Select(tile => tile.GetAttribute("aria-label")));
        Assert.Equal(3, view.FindAll(".accessory-tile .gem-body").Select(shape => shape.GetAttribute("d")).Distinct().Count());
        Assert.Equal(["Swing", "Yellow", "Green", "Blue"], view.FindAll(".action-button").Select(button => button.GetAttribute("aria-label")));
    }

    [Fact]
    public void AMatHasItsShapesAndButtonsToJumpAndGoHome()
    {
        using var context = new BunitContext();
        var sent = new List<InputCommand>();
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, Profiles.Catalog().Resolve(new RomImage([]), "fun-2-learn-smart-fit-park"))
            .Add(component => component.Send, sent.Add));
        Assert.NotNull(view.Find("[data-joystick]"));
        Assert.Equal(["●", "■", "▲", "★"], view.FindAll(".action-button[data-input] .button-id").Select(symbol => symbol.TextContent));
        view.Find("button[aria-label=Jump]").Click();
        view.Find("button[aria-label=Home]").Click();
        Assert.Equal([new InputCommand("mat.jump"), new InputCommand("mat.home")], sent);
    }

    // Such a device is tilted and turned over, not thrown, and wears a cover besides.
    [Fact]
    public void ALeanedDeviceIsTiltedTurnedOverAndCovered()
    {
        using var context = new BunitContext();
        var view = context.Render<TouchControls>(parameters => parameters
            .Add(component => component.Controls, Profiles.Catalog().Resolve(new RomImage([]), "sumikko-friend")));
        Assert.Contains("slot-above-pad", view.Find(".touch-controls").ClassList);
        Assert.Equal("Tilt the device", view.Find(".joystick").GetAttribute("aria-label"));
        Assert.Equal("Tilt", view.Find(".pad-center").TextContent);
        Assert.Contains("Turn over", view.Markup);
        Assert.Contains("Shake", view.Markup);
        Assert.DoesNotContain("Throw", view.Markup);
        Assert.Equal(["Polar bear, Shirokuma", "Lizard, Tokage", "Cat, Neko"], view.FindAll(".accessory-tile")
            .Select(tile => tile.GetAttribute("aria-label")));
        Assert.Equal(4, view.FindAll(".cover-window").Count);
        Assert.Empty(view.FindAll(".gem-facets"));
    }

    [Fact]
    public void MicrophoneHasItsOwnHeldInputAlongsideTheLever()
    {
        using var context = new BunitContext();
        const string definition = """
            {
              "id":"audio-board", "name":"Audio board", "isDefault":true,
              "buttons":{"A":[{"port":"B","bit":5,"activeLow":true}]},
              "microphone":{"level":30000},
              "lever":{
                "left":[{"port":"B","bit":4,"activeLow":true}],
                "right":[{"port":"B","bit":3,"activeLow":true}]
              }
            }
            """;
        var catalog = Devices.Profiles.DeviceProfileCatalog.Load([("gpl951xx/board.json", definition)]);
        HandheldControls controls = catalog.ResolveOrDefault(new RomImage([]), "auto");
        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));
        var microphone = view.Find("button[aria-label='Microphone']");
        Assert.Equal("8", microphone.GetAttribute("data-input"));
        Assert.Equal("KeyB", microphone.GetAttribute("data-key"));
        Assert.NotNull(view.Find("[data-lever]"));
    }

    [Fact]
    public void MicrophoneBadgeIsAnIconSoNoTwoButtonsShowTheSameLetter()
    {
        using var context = new BunitContext();
        // This board has buttons A to D and a microphone on the B key.
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "monster-ball");
        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));

        string[] badges = [.. view.FindAll(".button-id").Select(badge => badge.TextContent.Trim()).Where(text => text.Length != 0)];

        Assert.Equal(badges.Length, badges.Distinct(StringComparer.Ordinal).Count());
        Assert.NotNull(view.Find("button[aria-label='Microphone'] .button-id svg"));
    }

    [Fact]
    public void TheRotatingHandleShowsADotForEveryClick()
    {
        using var context = new BunitContext();
        HandheldControls controls = Profiles.Catalog().Resolve(new RomImage([]), "sumikko-gacha");

        var view = context.Render<TouchControls>(parameters => parameters.Add(component => component.Controls, controls));

        Assert.Empty(view.FindAll("[data-joystick], .direction-pad"));
        Assert.Equal("4", view.Find("button[aria-label='Turn left']").GetAttribute("data-input"));
        Assert.Equal("5", view.Find("button[aria-label='Turn right']").GetAttribute("data-input"));
        Assert.Equal(3, view.FindAll(".action-button").Count);
        Assert.NotNull(view.Find("button[aria-label='Confirm / Power']"));
        Assert.Equal("5", view.Find("[data-rotary]").GetAttribute("data-sectors"));
        Assert.Equal(5, view.FindAll(".rotary-dots circle").Count);
        Assert.Equal(["ArrowLeft", "ArrowRight", "KeyZ", "KeyX", "KeyC"], KeyboardMap.GameKeys(controls));
    }
}
