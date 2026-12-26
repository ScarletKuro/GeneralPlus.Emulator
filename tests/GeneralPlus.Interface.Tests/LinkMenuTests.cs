// SPDX-License-Identifier: GPL-2.0-or-later
using AngleSharp.Dom;
using Bunit;
using GeneralPlus.Core.Storage;
using GeneralPlus.Hosting;
using GeneralPlus.Interface.Components;
using Xunit;

namespace GeneralPlus.Interface.Tests;

/// <summary>The Link menu, in the steps each player goes through.</summary>
public sealed class LinkMenuTests : IDisposable
{
    private readonly BunitContext _context = new();
    private readonly FakeEmulatorHost _host = new();
    private readonly List<string> _copied = [];

    public void Dispose() => _context.Dispose();

    private async Task<IRenderedComponent<LinkMenu>> RenderAsync()
    {
        var client = new EmulatorClient(_host);
        await ((IEmulatorHost)_host).StartAsync(client, false);
        await client.OpenAsync("game.bin", new RomImage([1, 2, 3]), Profiles.Catalog(), "tamagotchi-smart");
        return _context.Render<LinkMenu>(parameters => parameters
            .Add(menu => menu.Client, client)
            .Add(menu => menu.Copy, text =>
            {
                _copied.Add(text);
                return Task.FromResult(true);
            }));
    }

    private static IElement Button(IRenderedComponent<LinkMenu> menu, string text) =>
        menu.FindAll("button").Single(button => button.TextContent.Trim() == text);

    [Theory]
    [InlineData(LinkMethods.Nearby, true, false)]
    [InlineData(LinkMethods.Internet, false, true)]
    [InlineData(LinkMethods.Nearby | LinkMethods.Internet, true, true)]
    public async Task OnlyTheWaysTheHostHasAreOffered(LinkMethods methods, bool nearby, bool internet)
    {
        _host.Methods = methods;

        IRenderedComponent<LinkMenu> menu = await RenderAsync();

        Assert.Equal(nearby, menu.FindAll("[aria-label=Nearby]").Count == 1);
        Assert.Equal(internet, menu.FindAll("#link-invite").Count == 1);
    }

    [Fact]
    public async Task TheInvitingPlayerSendsACodeAndPastesTheReply()
    {
        _host.Methods = LinkMethods.Internet;
        IRenderedComponent<LinkMenu> menu = await RenderAsync();

        await Button(menu, "Invite a player").ClickAsync();
        Assert.Equal("INVITE", menu.Find(".link-code").GetAttribute("value"));
        await Button(menu, "Copy").ClickAsync();
        Assert.Equal(["INVITE"], _copied);
        Assert.NotNull(Button(menu, "Copied"));

        Assert.True(Button(menu, "Connect").HasAttribute("disabled"));
        _host.LinkFailure = "That is an invite code.";
        await menu.Find("#link-reply").InputAsync("wrong");
        await Button(menu, "Connect").ClickAsync();
        Assert.Equal("That is an invite code.", menu.Find("[role=alert]").TextContent);
        Assert.Equal("wrong", menu.Find("#link-reply").GetAttribute("value"));

        _host.LinkFailure = null;
        await menu.Find("#link-reply").InputAsync("their reply");
        await Button(menu, "Connect").ClickAsync();
        Assert.Equal(["their reply"], _host.LinkCodes);
        Assert.Empty(menu.FindAll(".link-code, #link-reply, [role=alert]"));
        Assert.NotNull(Button(menu, "Disconnect"));
    }

    [Fact]
    public async Task TheJoiningPlayerSendsBackAReply()
    {
        _host.Methods = LinkMethods.Internet;
        IRenderedComponent<LinkMenu> menu = await RenderAsync();

        await menu.Find("#link-invite").InputAsync("their invite");
        await Button(menu, "Join").ClickAsync();

        Assert.Equal(["their invite"], _host.LinkCodes);
        Assert.Equal("REPLY", menu.Find(".link-code").GetAttribute("value"));
        Assert.Empty(menu.FindAll("#link-reply"));
        Assert.NotNull(Button(menu, "Cancel"));
    }
}
