// SPDX-License-Identifier: GPL-2.0-or-later
using AngleSharp.Dom;
using Bunit;
using GeneralPlus.Core.Storage;
using GeneralPlus.Hosting;
using GeneralPlus.Interface.Components;
using Xunit;

namespace GeneralPlus.Interface.Tests;

/// <summary>The link dialog, in the steps each player goes through.</summary>
public sealed class LinkDialogTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeEmulatorHost _host = new();
    private readonly FakeTextSharing _texts = new();

    public void Dispose() => _context.Dispose();

    private async Task<IRenderedComponent<LinkDialog>> RenderAsync(LinkMethods methods)
    {
        _host.Methods = methods;
        var client = new EmulatorClient(_host);
        await ((IEmulatorHost)_host).StartAsync(client, false);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "tamagotchi-smart");
        return _context.Render<LinkDialog>(parameters => parameters
            .Add(dialog => dialog.Client, client)
            .Add(dialog => dialog.Texts, _texts));
    }

    private static string Title(IRenderedComponent<LinkDialog> dialog) => dialog.Find("#link-title").TextContent;

    private static IElement Button(IRenderedComponent<LinkDialog> dialog, string text) => dialog.FindAll("button").Single(button =>
        (button.QuerySelector("strong") ?? button).TextContent.Trim() == text || button.GetAttribute("aria-label") == text);

    [Fact]
    public async Task AHostWithTwoWaysAsksWhereTheOtherPlayerIs()
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Nearby | LinkMethods.Internet);
        Assert.Equal("Where is the other player?", Title(dialog));

        await Button(dialog, "Somewhere else").ClickAsync();
        Assert.Equal("Who invites?", Title(dialog));
        await Button(dialog, "Join a player").ClickAsync();
        Assert.NotNull(dialog.Find("#link-invite"));

        await Button(dialog, "Back").ClickAsync();
        Assert.Equal("Who invites?", Title(dialog));
        await Button(dialog, "Back").ClickAsync();
        Assert.Equal("Where is the other player?", Title(dialog));
    }

    [Theory]
    [InlineData(LinkMethods.Nearby)]
    [InlineData(LinkMethods.Internet)]
    public async Task AHostWithOneWayBeginsWithWhoInvites(LinkMethods methods)
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(methods);

        Assert.Equal("Who invites?", Title(dialog));
        Assert.Empty(dialog.FindAll("[aria-label=Back]"));
    }

    [Theory]
    [InlineData("Invite a player", LinkState.Hosting, LinkMode.Host, "Join a player")]
    [InlineData("Join a player", LinkState.Searching, LinkMode.Join, "Invite a player")]
    public async Task NearbyPlayersOnlyWaitForEachOther(string choice, LinkState state, LinkMode mode, string other)
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Nearby);
        _host.LinkResult = new LinkStatus(state, "Looking around");

        await Button(dialog, choice).ClickAsync();
        Assert.Equal([mode], _host.LinkModes);
        Assert.Contains("Looking around", dialog.Find("[role=status]").TextContent, StringComparison.Ordinal);
        Assert.Equal(other, dialog.Find(".link-hint strong").TextContent);

        _host.LinkResult = LinkStatus.Off;
        await Button(dialog, "Cancel").ClickAsync();
        Assert.Equal([mode, LinkMode.Disconnect], _host.LinkModes);
        Assert.Equal("Who invites?", Title(dialog));
    }

    [Fact]
    public async Task TheInvitingPlayerSendsACodeAndPastesTheReply()
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Internet);

        await Button(dialog, "Invite a player").ClickAsync();
        Assert.Equal("INVITE", dialog.Find("[aria-label='Invite code']").GetAttribute("value"));
        await Button(dialog, "Copy").ClickAsync();
        Assert.Equal("INVITE", _texts.Clipboard);
        Assert.NotNull(Button(dialog, "Copied"));
        await Button(dialog, "Share the code").ClickAsync();
        Assert.Equal(["INVITE"], _texts.Shared);

        Assert.True(Button(dialog, "Connect").HasAttribute("disabled"));
        _host.LinkFailure = "That is an invite code.";
        await Button(dialog, "Paste").ClickAsync();
        await Button(dialog, "Connect").ClickAsync();
        Assert.Equal("That is an invite code.", dialog.Find("[role=alert]").TextContent);
        Assert.Equal("INVITE", dialog.Find("#link-reply").GetAttribute("value"));

        _host.LinkFailure = null;
        await dialog.Find("#link-reply").InputAsync("their reply");
        await Button(dialog, "Connect").ClickAsync();
        Assert.Equal(["their reply"], _host.LinkCodes);
        Assert.Equal("Linked", Title(dialog));
        Assert.Contains("Connect", dialog.Find(".link-next").TextContent, StringComparison.Ordinal);
        Assert.Empty(dialog.FindAll("[role=alert]"));

        _host.LinkResult = LinkStatus.Off;
        await Button(dialog, "Disconnect").ClickAsync();
        Assert.Equal("Who invites?", Title(dialog));
    }

    [Fact]
    public async Task AReplyOnItsWayShowsThatTheDevicesConnect()
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Internet);
        _host.AcceptResult = new LinkStatus(LinkState.Hosting, "Connecting…");

        await Button(dialog, "Invite a player").ClickAsync();
        await dialog.Find("#link-reply").InputAsync("their reply");
        await dialog.Find("form:has(#link-reply)").SubmitAsync();

        Assert.Contains("Connecting…", dialog.Find("[role=status]").TextContent, StringComparison.Ordinal);
        Assert.Empty(dialog.FindAll(".link-hint"));
    }

    [Fact]
    public async Task TheJoiningPlayerSendsBackAReply()
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Internet);

        await Button(dialog, "Join a player").ClickAsync();
        await dialog.Find("#link-invite").InputAsync("their invite");
        await Button(dialog, "Continue").ClickAsync();

        Assert.Equal(["their invite"], _host.LinkCodes);
        Assert.Equal("REPLY", dialog.Find("[aria-label='Reply code']").GetAttribute("value"));
        Assert.NotNull(Button(dialog, "Cancel"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancelledAnswerLeavesTheNextOneAlone(bool fails)
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Internet);
        var first = new TaskCompletionSource<string>();
        _host.PendingReply = first;
        await Button(dialog, "Join a player").ClickAsync();
        await dialog.Find("#link-invite").InputAsync("first invite");
        Task answering = Button(dialog, "Continue").ClickAsync();
        _host.LinkResult = LinkStatus.Off;
        await Button(dialog, "Cancel").ClickAsync();

        await Button(dialog, "Join a player").ClickAsync();
        await dialog.Find("#link-invite").InputAsync("second invite");
        var second = new TaskCompletionSource<string>();
        _host.PendingReply = second;
        Finish(first, fails);
        await answering;
        Assert.Equal("second invite", dialog.Find("#link-invite").GetAttribute("value"));
        Assert.Empty(dialog.FindAll("[role=alert]"));

        answering = Button(dialog, "Continue").ClickAsync();
        Assert.Equal(["first invite", "second invite"], _host.LinkCodes);
        second.SetResult("REPLY");
        await answering;
        Assert.Equal("Send your reply", Title(dialog));
    }

    private static void Finish(TaskCompletionSource<string> answer, bool fails)
    {
        if (fails)
        {
            answer.SetException(new EmulatorHostException("The link was cancelled."));
            return;
        }
        answer.SetResult("REPLY");
    }

    [Fact]
    public async Task TheDialogBeginsAgainOnlyWithoutALink()
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Nearby | LinkMethods.Internet);
        await Button(dialog, "Somewhere else").ClickAsync();
        await dialog.InvokeAsync(dialog.Instance.Restart);
        Assert.Equal("Where is the other player?", Title(dialog));

        await Button(dialog, "Somewhere else").ClickAsync();
        await Button(dialog, "Invite a player").ClickAsync();
        await dialog.InvokeAsync(dialog.Instance.Restart);
        Assert.Equal("Invite a player", Title(dialog));
    }

    [Fact]
    public async Task ALostLinkSaysWhy()
    {
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Internet);

        ((IEmulatorEvents)dialog.Instance.Client).OnLinkStatus(new LinkStatus(LinkState.Failed, "The other player disconnected."));
        await dialog.InvokeAsync(dialog.Instance.Restart);

        Assert.Equal("The other player disconnected.", dialog.Find("[role=alert]").TextContent);
        Assert.Equal("Who invites?", Title(dialog));
    }

    [Fact]
    public async Task ATextThatCannotBePassedOnIsExplained()
    {
        _texts.Works = false;
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Internet);
        await Button(dialog, "Invite a player").ClickAsync();

        foreach (string action in new[] { "Copy", "Share the code", "Paste" })
        {
            await Button(dialog, action).ClickAsync();
            Assert.Contains("could", dialog.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task OnlyWhatTheDeviceCanDoIsOffered()
    {
        _texts.CanShare = false;
        _texts.CanPaste = false;
        IRenderedComponent<LinkDialog> dialog = await RenderAsync(LinkMethods.Internet);

        await Button(dialog, "Invite a player").ClickAsync();

        Assert.Empty(dialog.FindAll("[aria-label='Share the code']"));
        Assert.DoesNotContain(dialog.FindAll("button"), button => button.TextContent.Trim() == "Paste");
    }
}
