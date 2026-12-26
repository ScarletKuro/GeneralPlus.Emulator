// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Interface.Tests;

/// <summary>Links over the internet, by codes the players exchange.</summary>
public sealed class InternetLinkTests
{
    private readonly FakeEmulatorHost _host = new();

    private async Task<EmulatorClient> OpenAsync(string profile)
    {
        var client = new EmulatorClient(_host);
        await ((IEmulatorHost)_host).StartAsync(client, false);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), profile);
        return client;
    }

    [Fact]
    public async Task AnInviteLastsUntilTheLinkOpens()
    {
        EmulatorClient client = await OpenAsync("tamagotchi-smart");

        await client.InviteAsync();
        Assert.Equal("INVITE", client.InviteCode);
        _host.LinkFailure = "Not a reply";
        await Assert.ThrowsAsync<EmulatorHostException>(() => client.AcceptReplyAsync("nonsense"));
        Assert.Equal("INVITE", client.InviteCode); // the player can paste again

        _host.LinkFailure = null;
        await client.AcceptReplyAsync("their reply");
        Assert.Equal(["their reply"], _host.LinkCodes);
        Assert.Equal(LinkState.Connected, client.Link.State);
        Assert.Null(client.InviteCode);
    }

    [Fact]
    public async Task AnInviteIsDoneWithOnceItsReplyIsTaken()
    {
        EmulatorClient client = await OpenAsync("tamagotchi-smart");
        _host.AcceptResult = new LinkStatus(LinkState.Hosting, "Connecting");

        await client.InviteAsync();
        await client.AcceptReplyAsync("their reply");

        Assert.Equal(LinkState.Hosting, client.Link.State);
        Assert.Null(client.InviteCode);
    }

    [Theory]
    [InlineData("tamagotchi-smart", "Tamagotchi Smart")]
    [InlineData("behero", "Versus")]
    public async Task ALinkedGameSaysWhereItsOwnLinkIs(string profile, string place)
    {
        EmulatorClient client = await OpenAsync(profile);

        Assert.Contains(place, client.LinkedAdvice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReplyIsForgottenWhenTheLinkFailsOrIsCancelled()
    {
        EmulatorClient client = await OpenAsync("tamagotchi-smart");

        await client.AnswerInviteAsync("their invite");
        Assert.Equal("REPLY", client.ReplyCode);
        ((IEmulatorEvents)client).OnLinkStatus(new LinkStatus(LinkState.Failed, "Gone"));
        Assert.Null(client.ReplyCode);

        await client.AnswerInviteAsync("their invite");
        _host.LinkResult = LinkStatus.Off;
        await client.LinkAsync(LinkMode.Disconnect);
        Assert.Null(client.ReplyCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancelledLinkShowsNeitherItsLateCodeNorItsError(bool fails)
    {
        EmulatorClient client = await OpenAsync("tamagotchi-smart");
        var pending = new TaskCompletionSource<string>();
        _host.PendingReply = pending;
        Task answer = client.AnswerInviteAsync("their invite");

        _host.LinkResult = LinkStatus.Off;
        await client.LinkAsync(LinkMode.Disconnect);
        await client.InviteAsync();
        if (fails)
        {
            pending.SetException(new EmulatorHostException("The link was cancelled."));
        }
        else
        {
            pending.SetResult("REPLY");
        }
        await answer;

        Assert.Null(client.ReplyCode);
        Assert.Equal("INVITE", client.InviteCode);
    }

    [Fact]
    public async Task ADeviceWithoutALinkHasNoWayToLink()
    {
        EmulatorClient client = await OpenAsync("pixel-stars-dreamhouse");

        Assert.False(client.CanLink);
        await Assert.ThrowsAsync<EmulatorHostException>(client.InviteAsync);
    }
}
