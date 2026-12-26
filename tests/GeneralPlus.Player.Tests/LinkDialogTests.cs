// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Interactivity;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>The dialog that links the device with another player's.</summary>
public sealed class LinkDialogTests : WindowTest
{
    [Fact]
    public Task TheDialogFollowsTheLinkAndClosingItKeepsTheLink()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            await window.Player.Client.SelectProfileAsync("tamagotchi-smart");
            await Until(() => window.Link.IsVisible);
            PlayerViewModel player = window.Player;
            var events = (IEmulatorEvents)player.Client;

            window.Link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await CaptureAsync(window, "link");
            Assert.True(player.LinkOpen);
            Assert.False(player.Client.Paused);
            Assert.True(window.LinkSteps.Invite.IsEffectivelyVisible);
            Assert.False(window.LinkSteps.Cancel.IsEffectivelyVisible);

            events.OnLinkStatus(new LinkStatus(LinkState.Hosting, "Waiting for the other player to join…"));
            await CaptureAsync(window, "link-waiting");
            Assert.False(window.LinkSteps.Invite.IsEffectivelyVisible);
            Assert.True(window.LinkSteps.Cancel.IsEffectivelyVisible);
            Assert.Contains("Join a player", player.LinkHint, StringComparison.Ordinal);

            events.OnLinkStatus(new LinkStatus(LinkState.Connected, "Linked"));
            await CaptureAsync(window, "link-linked");
            Assert.True(window.LinkSteps.Play.IsEffectivelyVisible);
            player.CloseDialog();
            Assert.False(player.LinkOpen);
            Assert.True(player.Linked);

            events.OnLinkStatus(new LinkStatus(LinkState.Failed, "The other player disconnected."));
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            player.ShowLink();
            await CaptureAsync(window, "link-lost");
            Assert.Equal("The other player disconnected.", player.LinkProblem);
            Assert.True(window.LinkSteps.Join.IsEffectivelyVisible);
            Assert.True(Place(window.LinkDialog, window).Bottom <= window.Height);
            window.Close();
        });
    }
}
