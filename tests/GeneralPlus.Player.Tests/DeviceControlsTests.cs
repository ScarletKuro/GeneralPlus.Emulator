// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>The device's buttons on screen, for every device.</summary>
public sealed class DeviceControlsTests : WindowTest
{
    [Fact]
    public Task AButtonIsHeldWhileThePointerIsDownOnIt()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await Task.Delay(50);
            GameButton button = window.Buttons.GetVisualDescendants().OfType<GameButton>().First();
            Point center = Center(button, window);

            window.MouseDown(center, MouseButton.Left);
            Assert.Contains("down", button.Classes);
            // Leaving the button keeps it held: the pointer is captured.
            window.MouseMove(new Point(5, 5));
            Assert.Contains("down", button.Classes);
            window.MouseUp(new Point(5, 5), MouseButton.Left);
            Assert.DoesNotContain("down", button.Classes);

            window.MouseDown(center, MouseButton.Right);
            Assert.DoesNotContain("down", button.Classes);
            window.MouseUp(center, MouseButton.Right);
            window.Close();
        });
    }

    [Fact]
    public Task KeysShowOnTheirButtons()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            GameButton button = window.Buttons.GetVisualDescendants().OfType<GameButton>().First(key => key.KeyCode == "KeyX");
            window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
            Assert.Contains("down", button.Classes);
            window.KeyReleaseQwerty(PhysicalKey.X, RawInputModifiers.None);
            Assert.DoesNotContain("down", button.Classes);
            window.Close();
        });
    }

    [Fact]
    public Task EveryDevicesButtonsFitTheSmallestWindow()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            await window.Player.OpenRomAsync("game.bin", Rom());
            foreach (string id in window.Player.Client.CompatibleProfiles.Select(profile => profile.Id).ToArray())
            {
                await window.Player.Client.SelectProfileAsync(id);
                await Task.Delay(20);
                GameButton[] buttons = [.. window.Buttons.GetVisualDescendants().OfType<GameButton>()];
                Assert.NotEmpty(buttons);
                Rect[] places = [.. buttons.Select(button => Place(button, window))];
                Rect screen = Place(window.Screen, window);
                Assert.True(screen.Height > 150, $"{id} leaves {screen} for the picture.");
                for (int index = 0; index < places.Length; index++)
                {
                    Assert.True(new Rect(window.ClientSize).Contains(places[index]), $"{id}: {places[index]} is outside.");
                    Assert.False(places[index].Intersects(screen), $"{id}: {places[index]} covers the picture.");
                    Assert.DoesNotContain(places.Skip(index + 1), other => other.Intersects(places[index]));
                }
                if (Environment.GetEnvironmentVariable("GENERALPLUS_SCREENSHOTS") is { } directory)
                {
                    Directory.CreateDirectory(Path.Combine(directory, "devices"));
                    using Avalonia.Media.Imaging.WriteableBitmap? picture = window.CaptureRenderedFrame();
                    Assert.NotNull(picture);
                    picture.Save(Path.Combine(directory, "devices", id + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                }
            }
            window.Close();
        });
    }

    private static Point Center(Visual visual, MainWindow window) => Place(visual, window).Center;

    private static Rect Place(Visual visual, MainWindow window)
    {
        Matrix? transform = visual.TransformToVisual(window);
        Assert.NotNull(transform);
        return new Rect(visual.Bounds.Size).TransformToAABB(transform.Value);
    }
}
