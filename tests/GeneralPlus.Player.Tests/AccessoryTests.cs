// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json.Nodes;
using System.Buffers.Binary;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>The accessories: touch screen, card slot, jewel slot, barcode cards, lever and wheel.</summary>
public sealed class AccessoryTests : WindowTest
{
    [Fact]
    public Task TheTouchScreenTellsQuadrantsApart()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("tamagotchi-smart");
            await Task.Delay(100);
            Assert.True(window.Screen.AcceptsTouch);
            var regions = new List<int>();
            window.Screen.Touched += regions.Add;
            Point center = Center(window.Screen, window);

            window.MouseDown(center + new Point(-40, -40), MouseButton.Left);
            window.MouseMove(center + new Point(40, -40));
            window.MouseMove(center + new Point(-40, 40));
            window.MouseMove(center + new Point(40, 40));
            window.MouseMove(new Point(1, 1));
            window.MouseMove(center + new Point(40, 40));
            window.MouseUp(center + new Point(40, 40), MouseButton.Left);

            Assert.Equal([1, 2, 3, 4, 0, 4, 0], regions);
            window.Close();
        });
    }

    [Fact]
    public Task ACardIsInsertedChosenAgainAndEjected()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.False(window.Card.IsVisible);
            await window.Player.Client.SelectProfileAsync("tamagotchi-smart");
            Assert.True(window.Card.IsVisible);

            await window.Player.InsertCardAsync("broken.bin", new byte[100]);
            Assert.NotNull(window.Player.CardError);
            Assert.False(window.Player.CardInserted);

            await window.Player.InsertCardAsync("first.bin", Card());
            Assert.Null(window.Player.CardError);
            Assert.True(window.Player.CardInserted);
            window.Card.Flyout?.ShowAt(window.Card);
            await CaptureAsync(window, "card");
            window.Card.Flyout?.Hide();
            window.WindowState = WindowState.FullScreen;
            window.Player.ToggleToolbar();
            await CaptureAsync(window, "fullscreen");
            window.WindowState = WindowState.Normal;
            await window.Player.EjectCardAsync();
            Assert.False(window.Player.CardInserted);

            window.Player.SelectedCard = Assert.Single(window.Player.SavedCards);
            await Until(() => window.Player.CardInserted);
            window.Close();
        });
    }

    [Fact]
    public Task ANarrowWindowGroupsTheCardAndLinkButtonsToKeepTheName()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("tamagotchi-smart");
            await Task.Delay(50);
            Assert.True(window.Accessories.IsVisible);
            Assert.False(window.More.IsVisible);
            Assert.True(window.OpenRomText.IsVisible);

            window.Width = window.MinWidth;
            await CaptureAsync(window, "narrow");
            Assert.False(window.Accessories.IsVisible);
            Assert.True(window.More.IsVisible);
            Assert.All(window.Brand.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible),
                text => Assert.All(text.TextLayout.TextLines, line => Assert.False(line.HasCollapsed)));

            window.More.Flyout?.ShowAt(window.More);
            await CaptureAsync(window, "group");
            AccessoryMenu menu = window.GetVisualDescendants().OfType<AccessoryMenu>().Single();
            menu.ChooseCard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await CaptureAsync(window, "group-card");
            Assert.False(menu.Choices.IsVisible);
            menu.Back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(menu.Choices.IsVisible);
            menu.ChooseLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await CaptureAsync(window, "group-link");
            Assert.True(window.Player.LinkOpen);
            Assert.False(window.More.Flyout?.IsOpen);
            window.Player.CloseDialog();
            Assert.True(menu.Choices.IsVisible);

            // One button gains nothing from a group.
            await window.Player.Client.SelectProfileAsync("design-palette");
            await Task.Delay(50);
            Assert.False(window.More.IsVisible);
            window.Width = 960;
            await window.Player.Client.SelectProfileAsync("tamagotchi-smart");
            await Task.Delay(50);
            Assert.True(window.Accessories.IsVisible);
            Assert.True(window.OpenRomText.IsVisible);
            window.Close();
        });
    }

    [Fact]
    public Task AnAccessoryIsSetAndRemoved()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("design-palette");
            await Task.Delay(50);
            AccessorySlot slot = window.Buttons.GetVisualDescendants().OfType<AccessorySlot>().Single();
            slot.Flyout?.ShowAt(slot);
            await CaptureAsync(window, "slot");
            ListBox tiles = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Classes.Contains("tiles"));

            tiles.SelectedIndex = 1;
            Assert.Equal(2, window.Player.Client.SelectedAccessory);
            await CaptureAsync(window, "slot-set");
            Button remove = window.GetVisualDescendants().OfType<Button>().Single(button => button.Content is string text && text.StartsWith("Remove"));
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(0, window.Player.Client.SelectedAccessory);
            window.Close();
        });
    }

    [Fact]
    public Task ALeanedDeviceWearsACoverAndTurnsOver()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("sumikko-friend");
            await Task.Delay(50);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text is { Text: "Tilt", IsEffectivelyVisible: true });
            await CaptureAsync(window, "lean");
            AccessorySlot slot = window.Buttons.GetVisualDescendants().OfType<AccessorySlot>().Single();
            slot.Flyout?.ShowAt(slot);
            ListBox tiles = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Classes.Contains("tiles"));
            tiles.SelectedIndex = 1;
            Assert.Equal(2, window.Player.Client.SelectedAccessory);
            await CaptureAsync(window, "cover");
            // The arrows move among the tiles.
            tiles.ContainerFromIndex(1)?.Focus();
            window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            Assert.Equal(1, window.Player.Client.SelectedAccessory);
            tiles.SelectedIndex = 1;
            slot.Flyout?.Hide();
            window.KeyPress(Key.F, RawInputModifiers.None, PhysicalKey.F, "f");
            Assert.True(window.Player.Client.Flipped);
            Assert.Equal(2, window.Player.Client.SelectedAccessory);
            window.Close();
        });
    }

    [Fact]
    public Task AnNfcCardIsFoundByNameAndSlashed()
    {
        return OnInterfaceThread(async () =>
        {
            var reader = new NfcReaderProfile
            {
                Cards = [.. Enumerable.Range(1, 30).Select(number => new NfcCardProfile
                {
                    Number = number,
                    Name = $"Card number {number}",
                    PrintedName = $"カード{number}",
                    Kind = new[] { "Evolution", "Items", "Digimon", "Plug-ins" }[number % 4],
                    Included = number > 24
                })]
            };
            var slashed = new List<int>();
            var cards = new NfcCards(reader, slashed.Add);
            var anchor = new Button { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
            var window = new Window { Width = 640, Height = 640, Content = anchor };
            window.Show();
            cards.Open(anchor);
            await Task.Delay(50);
            await CaptureAsync(window, "nfc");
            // The kinds stand apart, each as wide as its name needs, within the panel.
            ListBox kinds = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Classes.Contains("choices"));
            Avalonia.Rect[] places = [.. kinds.GetVisualDescendants().OfType<ListBoxItem>().Select(item => item.Bounds)];
            Assert.Equal(5, places.Length);
            Assert.All(places, place => Assert.True(place.X >= 0 && place.Right <= kinds.Bounds.Width));
            for (int index = 1; index < places.Length; index++)
            {
                Assert.True(places[index].Y > places[index - 1].Y || places[index].X >= places[index - 1].Right + 4);
            }
            Button slash = window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("primary"));
            window.GetVisualDescendants().OfType<TextBox>().Single().Text = "12";
            await Task.Delay(50);
            ListBox found = window.GetVisualDescendants().OfType<ListBox>().Single(list => !list.Classes.Contains("choices"));
            Assert.Equal(1, found.ItemCount);
            found.SelectedIndex = 0;
            slash.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            slash.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal([12, 12], slashed);
            window.Close();
        });
    }

    [Fact]
    public Task ABarcodeCardIsFoundByItsSetAndSwiped()
    {
        return OnInterfaceThread(async () =>
        {
            string[] items = ["Helmet", "Weapon", "Shield", "Armor", "Shoes", "Sidekick"];
            var reader = new BarcodeReaderProfile
            {
                Note = "Open the equipment page to swipe.",
                Items = items,
                Stats = ["Attack", "Defence", "Speed"],
                Kinds = [new BarcodeKindProfile { Name = "Knight", Color = "#5AA9FF", Power = "Stun" }, new BarcodeKindProfile { Name = "Adventurer", Color = "#5BD6A0" }],
                Sets = [.. Enumerable.Range(0, 12).Select(set => new BarcodeSetProfile
                {
                    Name = $"the number {set}",
                    Kind = set % 2 == 0 ? "Knight" : "Adventurer",
                    Age = set < 6 ? "Lost" : "Enchanted",
                    Cards = [.. items.Select((item, index) => new BarcodeCardProfile
                    {
                        Number = 1 + (set * 6) + index, Name = item, Stats = [index, 3, 1], OwnAgeStats = [index + 1, 3, 2]
                    })]
                })]
            };
            var swiped = new List<int>();
            var window = new Window { Width = 700, Height = 620, Content = new BarcodeCards(reader, swiped.Add) { ReaderOn = true } };
            window.Show();
            await Task.Delay(50);
            window.GetVisualDescendants().OfType<ComboBox>().Single().SelectedIndex = 2;
            TextBox search = window.GetVisualDescendants().OfType<TextBox>().Single(box => box.PlaceholderText == "Name or number");
            search.Text = "shield of the number 9";
            await Task.Delay(50);
            ListBox[] lists = [.. window.GetVisualDescendants().OfType<ListBox>().Where(list => !list.Classes.Contains("choices"))];
            Assert.Equal([1, 6], lists.Select(list => list.ItemCount));
            Assert.Equal([0, 2], lists.Select(list => list.SelectedIndex));
            search.Text = "";
            await Task.Delay(50);
            await CaptureAsync(window, "barcode");
            window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("primary")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal([57], swiped);
            window.Close();
        });
    }

    [Fact]
    public Task ACardThatStandsAloneIsChosenWithoutPieces()
    {
        return OnInterfaceThread(async () =>
        {
            string[] names = ["rose gown", "blue gown", "white coat"];
            var reader = new BarcodeReaderProfile
            {
                Note = "Swipe while the game asks for a card.",
                Kinds = [new BarcodeKindProfile { Name = "Dress", Color = "#FF8FC0" }],
                Sets = [.. names.Select((name, index) => new BarcodeSetProfile
                {
                    Name = name, Kind = "Dress", Cards = [new BarcodeCardProfile { Number = index + 1 }]
                })]
            };
            var swiped = new List<int>();
            var window = new Window { Width = 700, Height = 620, Content = new BarcodeCards(reader, swiped.Add) { ReaderOn = true } };
            window.Show();
            await Task.Delay(50);
            ListBox[] lists = [.. window.GetVisualDescendants().OfType<ListBox>()
                .Where(list => !list.Classes.Contains("choices") && list.IsEffectivelyVisible)];
            Assert.Equal(3, Assert.Single(lists).ItemCount);
            lists[0].SelectedIndex = 1;
            await CaptureAsync(window, "barcode-alone");
            window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("primary")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal([2], swiped);
            window.Close();
        });
    }

    [Fact]
    public Task TheGameRunsOnWhileACardIsChosenAndTheReaderAllowsASwipe()
    {
        return OnInterfaceThread(async () =>
        {
            // The console's own profile needs its cartridge; its reader fits any device.
            string profiles = Path.Combine(DataDirectory, "profiles");
            Directory.CreateDirectory(Path.Combine(profiles, "gpl951xx"));
            JsonNode? profile = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "profiles", "gpl162xx", "behero.json")));
            Assert.NotNull(profile);
            foreach (string board in (string[])["cartridge", "eeprom", "help", "link", "portDefaults", "romSha1"])
            {
                profile.AsObject().Remove(board);
            }
            // Holds the reader's enable pin low, as the game does while it takes cards.
            profile["portDefaults"] = new JsonObject { ["B"] = 0xff7f };
            await File.WriteAllTextAsync(Path.Combine(profiles, "gpl951xx", "cards.json"), profile.ToJsonString());
            MainWindow window = await OpenWindowAsync(profiles);
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("behero");
            await Task.Delay(50);
            GameButton open = window.Buttons.GetVisualDescendants().OfType<GameButton>().Single(button =>
                button.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Card"));

            void Open()
            {
                window.MouseDown(Center(open, window), MouseButton.Left);
                window.MouseUp(Center(open, window), MouseButton.Left);
            }

            Open();
            Assert.True(window.Player.CardsOpen);
            // The game shows the last card's effect while the next one is chosen.
            Assert.False(window.Player.Client.Paused);
            await CaptureAsync(window, "cards");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(window.Player.CardsOpen);
            Assert.False(window.Player.Client.Paused);

            // A paused game stays paused until a card is swiped.
            window.Player.Client.SetPaused(true);
            Open();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.True(window.Player.Client.Paused);
            Open();
            Button swipe = window.CardChoice.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("primary"));
            // The running machine's report has reached the button.
            Assert.True(swipe.IsEnabled);
            ((IEmulatorEvents)window.Player.Client).OnCardReader(false);
            Assert.False(swipe.IsEnabled);
            swipe.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(window.Player.DialogOpen);
            Assert.False(window.Player.Client.Paused);
            window.Close();
        });
    }

    [Fact]
    public Task TheLeverHoldsASideAndSpringsBack()
    {
        return OnInterfaceThread(() =>
        {
            var sides = new List<(int Side, bool Down)>();
            var lever = new SpringLever(35, (side, down) => sides.Add((side, down)));
            var shown = new List<int>();
            lever.SideShown += shown.Add;
            var window = new Window { Width = 300, Height = 300, Content = lever };
            window.Show();
            Point pivot = Place(lever, window).TopLeft + new Point(60, 47);
            window.MouseDown(pivot + new Point(0, 50), MouseButton.Left);
            window.MouseMove(pivot + new Point(-40, 40));
            window.MouseMove(pivot + new Point(40, 40));
            window.MouseUp(pivot + new Point(40, 40), MouseButton.Left);
            Assert.Equal([(0, true), (0, false), (1, true), (1, false)], sides);
            Assert.Equal([0, 1, -1], shown);
            lever.ShowKey(0, true);
            lever.ShowKey(0, false);
            Assert.Equal([0, 1, -1, 0, -1], shown);
            Assert.Equal(4, sides.Count);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task TheLeverLightsTheSideItHolds()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("fuwatcho-uncho");
            await Until(() => window.Buttons.GetVisualDescendants().OfType<SpringLever>().Any());
            await Task.Delay(100);
            SpringLever lever = window.Buttons.GetVisualDescendants().OfType<SpringLever>().Single();
            Point pivot = Place(lever, window).TopLeft + new Point(60, 47);
            window.MouseDown(pivot + new Point(-60, 40), MouseButton.Left);
            Assert.Equal(-35, lever.Angle);
            Assert.Single(window.Buttons.GetVisualDescendants().OfType<TextBlock>(), label => label.Classes.Contains("held"));
            await CaptureAsync(window, "lever");
            window.MouseUp(pivot + new Point(-60, 40), MouseButton.Left);
            await Until(() => lever.Angle == 0);
            Assert.DoesNotContain(window.Buttons.GetVisualDescendants().OfType<TextBlock>(), label => label.Classes.Contains("held"));
            window.Close();
        });
    }

    [Fact]
    public Task TheStrawStirsSidewaysAndPushesDown()
    {
        return OnInterfaceThread(async () =>
        {
            var held = new List<(int Direction, bool Down)>();
            var loose = new Straw((direction, down) => held.Add((direction, down)));
            var plain = new Window { Width = 300, Height = 300, Content = loose };
            plain.Show();
            Point start = Place(loose, plain).Center;
            plain.MouseDown(start, MouseButton.Left);
            plain.MouseMove(start + new Point(-30, 5));
            plain.MouseMove(start + new Point(30, 28));
            plain.MouseMove(start + new Point(2, 30));
            plain.MouseUp(start + new Point(2, 30), MouseButton.Left);
            Assert.Equal([(0, true), (0, false), (1, true), (1, false), (Straw.Push, true), (Straw.Push, false)], held);
            plain.Close();

            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("puni-tapi-chan");
            await Until(() => window.Buttons.GetVisualDescendants().OfType<Straw>().Any());
            await Task.Delay(100);
            Straw straw = window.Buttons.GetVisualDescendants().OfType<Straw>().Single();
            Point middle = Place(straw, window).Center;
            window.MouseDown(middle, MouseButton.Left);
            window.MouseMove(middle + new Point(-40, 0));
            Assert.Equal(-1, straw.Lean);
            Assert.Single(window.Buttons.GetVisualDescendants().OfType<TextBlock>(), label => label.Classes.Contains("held"));
            await CaptureAsync(window, "straw");
            window.MouseUp(middle, MouseButton.Left);
            await Until(() => straw.Lean == 0);
            window.Close();
        });
    }

    [Fact]
    public Task TheTouchpadPressesAndLeansTheWayItIsRubbed()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("punirunes");
            await Until(() => window.Buttons.GetVisualDescendants().OfType<FingerPad>().Any());
            await Task.Delay(100);
            FingerPad shown = window.Buttons.GetVisualDescendants().OfType<FingerPad>().Single();
            Point middle = Center(shown, window);
            window.MouseDown(middle + new Point(0, 30), MouseButton.Left);
            window.MouseMove(middle + new Point(12, 10));
            await CaptureAsync(window, "touchpad");
            window.MouseUp(middle, MouseButton.Left);
            window.Close();

            var inputs = new List<int>();
            var pad = new FingerPad((input, down) => inputs.Add(down ? input : -input));
            var plain = new Window { Width = 300, Height = 300, Content = pad };
            plain.Show();
            middle = Center(pad, plain);
            plain.MouseDown(middle, MouseButton.Left);
            Assert.Equal([3, 4, 5, 6, 7], inputs);
            inputs.Clear();
            plain.MouseMove(middle + new Point(0, -14));
            Assert.Equal([-4, -5, -7], inputs);
            inputs.Clear();
            plain.MouseMove(middle);
            Assert.Equal([-6, 7], inputs);
            inputs.Clear();
            plain.MouseUp(middle, MouseButton.Left);
            Assert.Equal([-7], inputs);
            await Until(() => inputs.Count == 2);
            Assert.Equal([-7, -3], inputs);
            plain.Close();
        });
    }

    [Fact]
    public Task TurnedOverTheDeviceShowsAHardButtonAndStillLeans()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("punirunes-punistarz");
            await Until(() => Shown<FingerPad>().Any());
            await Task.Delay(100);
            await CaptureAsync(window, "upright");
            TiltBar bar = Shown<TiltBar>().Single();
            Point middle = Center(bar, window);
            window.MouseDown(middle, MouseButton.Left);
            window.MouseMove(middle + new Point(20, 0));
            Assert.InRange(window.Player.Client.Tilt, 40, 70);
            window.Player.Client.Flip(true);
            await Until(() => !Shown<FingerPad>().Any());
            await CaptureAsync(window, "upside-down");
            Assert.Single(Shown<GameButton>(), button => button.Classes.Contains("hard"));
            window.MouseUp(middle, MouseButton.Left);
            Assert.Equal(0, window.Player.Client.Tilt);
            GameButton hard = Shown<GameButton>().Single(button => button.Classes.Contains("hard"));
            GameButton side = Shown<GameButton>().First(button => button.KeyCode == "KeyZ");
            window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.None);
            window.MouseDown(Center(side, window), MouseButton.Left);
            Assert.True(hard.Classes.Contains("down") && side.Classes.Contains("down"));
            window.Player.Client.Flip(false);
            await Until(() => !hard.Classes.Contains("down") && !side.Classes.Contains("down"));
            window.MouseUp(Center(side, window), MouseButton.Left);
            window.KeyReleaseQwerty(PhysicalKey.V, RawInputModifiers.None);
            window.Player.Client.Flip(true);
            await Until(() => !Shown<FingerPad>().Any());
            window.Player.Client.Flip(false);
            await Until(() => Shown<FingerPad>().Any());
            window.Close();

            IEnumerable<T> Shown<T>() => window.Buttons.GetVisualDescendants().OfType<T>();
        });
    }

    [Fact]
    public Task ASteeringWheelIsDraggedToTurnAndPulledDown()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            DeviceProfileCatalog catalog = DeviceProfileCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles"));
            Assert.True(await window.Player.Client.OpenAsync("game.bin", new RomImage(ParallelRom()), catalog, "bikini-bottom-500"));
            await Until(() => window.Buttons.GetVisualDescendants().OfType<TiltBar>().Any());
            await Task.Delay(100);
            Point middle = Center(window.Buttons.GetVisualDescendants().OfType<TiltBar>().Single(), window);
            window.MouseDown(middle, MouseButton.Left);
            window.MouseMove(middle + new Point(20, 0));
            Assert.InRange(window.Player.Client.Tilt, 40, 70);
            await CaptureAsync(window, "steering");
            window.MouseUp(middle, MouseButton.Left);
            Assert.Equal(0, window.Player.Client.Tilt);
            window.Close();

            int pulls = 0;
            var wheel = new TiltBar(_ => { }, wheel: true, () => pulls++);
            var plain = new Window { Width = 300, Height = 300, Content = wheel };
            plain.Show();
            Point start = Center(wheel, plain);
            plain.MouseDown(start, MouseButton.Left);
            plain.MouseMove(start + new Point(60, 45));
            Assert.Equal(0, pulls);
            plain.MouseMove(start + new Point(5, 45));
            plain.MouseMove(start + new Point(5, 60));
            Assert.Equal(1, pulls);
            plain.MouseMove(start);
            plain.MouseMove(start + new Point(0, 45));
            Assert.Equal(2, pulls);
            plain.MouseUp(start, MouseButton.Left);
            plain.Close();
        });
    }

    [Fact]
    public Task ACarIsSteeredAndPutIntoGear()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            DeviceProfileCatalog catalog = DeviceProfileCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles"));
            var rom = new byte[32 * 1024 * 1024];
            ParallelRom().CopyTo(rom, 0);
            Assert.True(await window.Player.Client.OpenAsync("game.bin", new RomImage(rom), catalog, "boku-wa-tomica-driver"));
            await Until(() => window.Buttons.GetVisualDescendants().OfType<NotchLever>().Any());
            await Task.Delay(100);
            NotchLever lever = window.Buttons.GetVisualDescendants().OfType<NotchLever>().Single();
            Point middle = Center(lever.GetVisualDescendants().OfType<Grid>().Single(), window);
            window.MouseDown(middle + new Point(0, -32), MouseButton.Left);
            window.MouseUp(middle + new Point(0, -32), MouseButton.Left);
            Assert.Equal(0, window.Player.Client.Gear);

            TiltBar wheel = window.Buttons.GetVisualDescendants().OfType<TiltBar>().Single();
            Point hub = Center(wheel, window);
            window.MouseDown(hub, MouseButton.Left);
            window.MouseMove(hub + new Point(60, 50));
            Assert.Equal(100, window.Player.Client.Tilt);
            await CaptureAsync(window, "car");
            window.MouseUp(hub, MouseButton.Left);
            Assert.Equal(0, window.Player.Client.Tilt);
            window.Close();
        });
    }

    [Fact]
    public Task AHandleCanBeTappedAndDraggedBackOneNotch()
    {
        return OnInterfaceThread(async () =>
        {
            var moves = new List<int>();
            var lever = new NotchLever("Brake", "W S", ["Off", "Light", "Full"], Avalonia.Media.Colors.Red, moves.Add) { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            var window = new Window { Width = 300, Height = 300, Content = lever };
            window.Show();
            await Until(() => lever.Bounds.Height > 0);
            Point middle = Center(lever.GetVisualDescendants().OfType<Grid>().Single(), window);
            window.MouseDown(middle + new Point(0, 32), MouseButton.Left);
            window.MouseMove(middle);
            window.MouseUp(middle, MouseButton.Left);
            Assert.Equal([2, 1], moves);
            window.Close();
        });
    }

    [Fact]
    public Task ASwordIsFlickedToSwingAndCircledToSpin()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            DeviceProfileCatalog catalog = DeviceProfileCatalog.LoadDirectory(Path.Combine(AppContext.BaseDirectory, "profiles"));
            Assert.True(await window.Player.Client.OpenAsync("game.bin", new RomImage(ParallelRom()), catalog, "power-rangers-force-in-time"));
            await Until(() => window.Buttons.GetVisualDescendants().OfType<SwingPad>().Any());
            await Task.Delay(100);
            await CaptureAsync(window, "sword-swing");
            window.Close();

            var moves = new List<SwordMove>();
            var pad = new SwingPad(moves.Add);
            var plain = new Window { Width = 300, Height = 300, Content = pad };
            plain.Show();
            Point middle = Center(pad, plain);
            plain.MouseDown(middle, MouseButton.Left);
            plain.MouseMove(middle + new Point(4, 3));
            Assert.Empty(moves);
            plain.MouseMove(middle + new Point(-40, 5));
            plain.MouseMove(middle + new Point(40, 0));
            plain.MouseUp(middle + new Point(40, 0), MouseButton.Left);
            plain.MouseDown(middle, MouseButton.Left);
            plain.MouseMove(middle + new Point(3, -40));
            plain.MouseMove(middle + new Point(0, 40));
            plain.MouseUp(middle + new Point(0, 40), MouseButton.Left);
            Assert.Equal([SwordMove.Left, SwordMove.Right, SwordMove.Up, SwordMove.Down], moves);

            // The way counts as a whole, also when its last step is short or comes with the release.
            moves.Clear();
            plain.MouseDown(middle, MouseButton.Left);
            plain.MouseMove(middle + new Point(19, 0));
            plain.MouseMove(middle + new Point(23, 0));
            Assert.Equal([SwordMove.Right], moves);
            plain.MouseUp(middle + new Point(26, 0), MouseButton.Left);
            plain.MouseDown(middle, MouseButton.Left);
            plain.MouseUp(middle + new Point(0, -26), MouseButton.Left);
            Assert.Equal([SwordMove.Right, SwordMove.Up], moves);

            moves.Clear();
            plain.MouseDown(middle + new Point(0, -40), MouseButton.Left);
            for (int step = 1; step <= 40; step++)
            {
                double angle = step * Math.PI / 10;
                plain.MouseMove(middle + new Point(40 * Math.Sin(angle), -40 * Math.Cos(angle)));
            }
            plain.MouseUp(middle + new Point(0, -40), MouseButton.Left);
            Assert.Equal([SwordMove.Right, SwordMove.Spin, SwordMove.Spin, SwordMove.Spin], moves);
            plain.Close();
        });
    }

    [Fact]
    public Task TheWheelMovesTheGameOnlyByWholeClicks()
    {
        return OnInterfaceThread(() =>
        {
            var clicks = new List<int>();
            var wheel = new RotaryWheel(5, 4, clicks.Add);
            var window = new Window { Width = 300, Height = 300, Content = wheel };
            window.Show();
            Point center = Center(wheel, window) + new Point(0, 140 * 2.0 / 120);
            window.MouseDown(center + At(0), MouseButton.Left);
            Turn(0, 43);
            Assert.Empty(clicks);
            Turn(43, 72);
            Assert.Equal([1], clicks);
            // Trembling where it clicked does not click it back.
            Turn(72, 45);
            Turn(45, 72);
            Assert.Equal([1], clicks);
            Turn(72, 360);
            Assert.Equal(5, clicks.Sum());
            Turn(360, 320);
            window.MouseUp(center + At(320), MouseButton.Left);
            Assert.Equal(4, clicks.Sum());
            window.MouseMove(center + At(90));
            Assert.Equal(4, clicks.Sum());
            window.Close();
            return Task.CompletedTask;

            void Turn(int from, int to)
            {
                for (int degrees = from; degrees != to; degrees += Math.Sign(to - from))
                {
                    window.MouseMove(center + At(degrees + Math.Sign(to - from)));
                }
            }
        });

        static Point At(double degrees)
        {
            return new Point(50 * Math.Cos(degrees * Math.PI / 180), 50 * Math.Sin(degrees * Math.PI / 180));
        }
    }

    [Fact]
    public void TheWheelHoldsToADotWhenSlowRunsFreeWhenFastAndRestsOnADot()
    {
        var slow = new RotaryGear();
        slow.Grab();
        Assert.Equal(0, slow.Turn(0.2, 0));
        Settle(slow, 1000);
        Assert.InRange(slow.Shown, 0.01, 0.1);

        var fast = new RotaryGear();
        fast.Grab();
        for (int time = 10; time <= 200; time += 10)
        {
            fast.Turn(0.11, time);
        }
        Settle(fast, 200);
        Assert.Equal(2.2, fast.Shown, 3);
        fast.Release();
        Settle(fast, 1000);
        Assert.Equal(2, fast.Shown);

        static void Settle(RotaryGear gear, double time)
        {
            for (int frame = 0; frame < 60; frame++)
            {
                gear.Advance(16, time);
            }
        }
    }

    [Fact]
    public Task ASwordIsChosenAndDraggedInAndOut()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("kenshi-no-michi");
            await Task.Delay(50);
            EmulatorClient client = window.Player.Client;
            ListBox swords = window.Buttons.GetVisualDescendants().OfType<ListBox>().Single();
            SwordSlider slider = window.Buttons.GetVisualDescendants().OfType<SwordSlider>().Single();
            await CaptureAsync(window, "sword-out");

            swords.SelectedIndex = 1;
            Assert.Equal(2, client.Sword);
            // The handle, dragged to the left, goes in by a step for every 4.3 pixels.
            Point handle = Center(slider, window) + new Point(100, 0);
            window.MouseDown(handle, MouseButton.Left);
            window.MouseMove(handle + new Point(-78, 30));
            Assert.Equal(18, client.SwordDepth);
            await CaptureAsync(window, "sword-half");
            window.MouseMove(handle + new Point(-65, -30));
            window.MouseUp(handle + new Point(-65, -30), MouseButton.Left);
            Assert.Equal(15, client.SwordDepth);

            window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.None);
            Assert.Equal((3, 0), (client.Sword, client.SwordDepth));
            Assert.Equal(2, swords.SelectedIndex);
            window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.None);
            Assert.Equal(36, client.SwordDepth);
            await CaptureAsync(window, "sword-in");
            window.KeyReleaseQwerty(PhysicalKey.V, RawInputModifiers.None);
            Assert.Equal(0, client.SwordDepth);
            window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            await Task.Delay(200);
            window.KeyReleaseQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
            Assert.InRange(client.SwordDepth, 2, 30);
            window.Close();
        });
    }

    [Fact]
    public Task AStickIsChosenAndDraggedInAndOut()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("sumikko-catch");
            await Task.Delay(50);
            ListBox sticks = window.Buttons.GetVisualDescendants().OfType<ListBox>().Single();
            StickSlider slider = window.Buttons.GetVisualDescendants().OfType<StickSlider>().Single();
            EmulatorClient client = window.Player.Client;
            Point head = Center(slider, window) + new Point(0, -48);
            window.MouseDown(head, MouseButton.Left);
            window.MouseMove(head + new Point(0, 78));
            window.MouseUp(head + new Point(0, 78), MouseButton.Left);
            Assert.Equal(0, client.AccessoryDepth);

            sticks.SelectedIndex = 2;
            Assert.Equal(3, client.SelectedAccessory);
            window.MouseDown(head, MouseButton.Left);
            window.MouseMove(head + new Point(0, 40));
            Assert.Equal(10, client.AccessoryDepth);
            await CaptureAsync(window, "stick");
            window.MouseMove(head + new Point(0, 300));
            window.MouseUp(head + new Point(0, 300), MouseButton.Left);
            Assert.Equal(20, client.AccessoryDepth);

            window.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.None);
            Assert.Equal(0, sticks.SelectedIndex);
            Assert.Equal(0, client.AccessoryDepth);
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            await Task.Delay(200);
            window.KeyReleaseQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            int reached = client.AccessoryDepth;
            Assert.InRange(reached, 2, 19);
            await Task.Delay(100);
            Assert.Equal(reached, client.AccessoryDepth);
            await CaptureAsync(window, "stick-key");
            sticks.SelectedIndex = -1;
            Assert.Equal(0, client.SelectedAccessory);
            window.Close();
        });
    }

    private static byte[] Card()
    {
        var image = new byte[0x20000];
        BinaryPrimitives.WriteUInt16LittleEndian(image, 31);
        "BANDAINTPD_0_0_0"u8.CopyTo(image.AsSpan(16));
        "TAMASUMA_TIM0000"u8.CopyTo(image.AsSpan(32));
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(4096), 0x3232);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(4098), 1);
        // The data words so far are the whole checksum; the package itself is empty.
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2), 0x3233);
        MD5.HashData(image.AsSpan(0, 64)).CopyTo(image.AsSpan(64));
        return image;
    }
}
