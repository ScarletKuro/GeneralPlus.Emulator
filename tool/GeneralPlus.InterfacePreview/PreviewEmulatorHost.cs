// SPDX-License-Identifier: GPL-2.0-or-later
using System.Web;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace GeneralPlus.InterfacePreview;

/// <summary>
/// A host without a machine: it opens the device of the page's address
/// (<c>/?profile=ID</c>, with <c>&amp;app=android</c> as the Android app does) and answers
/// what the interface asks, so that every control and dialog can be seen without a game.
/// </summary>
internal sealed class PreviewEmulatorHost(PreviewOptions options, NavigationManager navigation, IJSRuntime js) : IEmulatorHost
{
    private IEmulatorEvents? _events;
    private DeviceProfileCatalog _catalog = PreviewCatalog.Load(options.Profiles);

    private string? Profile => Query("profile");

    private bool Android => Query("app") == "android";

    public bool FillsScreen => Android;

    public LinkMethods LinkMethodsFor(LinkProfile link)
    {
        return Android ? LinkMethods.Nearby | LinkMethods.Internet : LinkMethods.Internet;
    }

    public Task<string> InviteAsync()
    {
        _events?.OnLinkStatus(new LinkStatus(LinkState.Hosting, "Send the invite code, then paste the reply."));
        return Task.FromResult("GPI1" + new string('x', 196));
    }

    public async Task<HostStart> StartAsync(IEmulatorEvents events, bool compiledCode)
    {
        _events = events;
        if (Profile is not { } profile)
        {
            return new HostStart(_catalog, true);
        }
        try
        {
            await using IJSObjectReference script = await js.InvokeAsync<IJSObjectReference>("import", "/preview.js");
            int[] size = await script.InvokeAsync<int[]>("show", IEmulatorHost.ScreenElementId,
                options.PictureOf(profile) is null ? null : $"/pictures/{Uri.EscapeDataString(profile)}");
            events.OnScreenSize(size[0], size[1]);
        }
        catch (JSException exception)
        {
            throw new EmulatorHostException($"The picture could not be shown: {exception.Message}", exception);
        }
        return new HostStart(_catalog, true, new HostLaunch(profile, PreviewCatalog.GameFor(profile), null, null));
    }

    public Task<string?> OpenGameAsync(string name, RomImage rom, string profile, bool discardUnsaved = false)
    {
        _events?.OnCardReader(true);
        return Task.FromResult<string?>("A preview: no game is running.");
    }

    public Task<string> SelectProfileAsync(string profile) => Task.FromResult("Device profile changed.");

    // Until the page is loaded again.
    public Task<ProfileImport> ImportProfileAsync(string json, ChipFamily? game)
    {
        try
        {
            _catalog = _catalog.WithImport(json, game, out HandheldControls imported);
            return Task.FromResult(new ProfileImport(_catalog, imported));
        }
        catch (InvalidDataException exception)
        {
            throw new EmulatorHostException(exception.Message, exception);
        }
    }

    public Task<DeviceProfileCatalog> RemoveProfileAsync(string id) => Task.FromResult(_catalog = _catalog.WithoutImport(id));

    public Task ExportProfileAsync(string fileName, string json) => Task.CompletedTask;

    public Task<string> ImportSaveAsync(byte[] container) => Task.FromResult("Save imported.");

    public Task<bool> HasPreviousSaveAsync() => Task.FromResult(true);

    public Task<string> RestorePreviousSaveAsync() => Task.FromResult("Previous save restored.");

    public Task<string> ColdBootAsync() => Task.FromResult("Device restarted.");

    public Task ExportSaveAsync() => Task.CompletedTask;

    public Task<CardSlotState> CardAsync(CardCommand command) => Task.FromResult(new CardSlotState([], null, null));

    public Task<string> AnswerInviteAsync(string invite)
    {
        _events?.OnLinkStatus(new LinkStatus(LinkState.Searching, "Send the reply code back."));
        return Task.FromResult("GPR1" + new string('x', 196));
    }

    public Task AcceptReplyAsync(string reply)
    {
        _events?.OnLinkStatus(new LinkStatus(LinkState.Connected, "Linked."));
        return Task.CompletedTask;
    }

    public Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        return Task.FromResult(mode switch
        {
            LinkMode.Host => new LinkStatus(LinkState.Hosting, "Waiting for the other player to join…"),
            LinkMode.Join => new LinkStatus(LinkState.Searching, "Looking for the player who invites…"),
            _ => LinkStatus.Off
        });
    }

    // A phone that asks first, as browsers and Android do.
    public Task<DeviceMotionStatus> SetDeviceMotionAsync(DeviceMotionUse use, bool requestPermission = false)
    {
        return Task.FromResult(use == DeviceMotionUse.None ? DeviceMotionStatus.PermissionRequired : DeviceMotionStatus.Enabled);
    }

    public void SetInput(int input, bool down)
    {
    }

    public void SetTouchRegion(int region)
    {
    }

    public void SelectAccessory(int index)
    {
    }

    public void SendInput(InputCommand command)
    {
    }

    public void TurnHandle(int detents)
    {
    }

    public void SetPaused(bool paused)
    {
    }

    public void SetMuted(bool muted)
    {
    }

    public void SetVolume(float gain)
    {
    }

    public void Save()
    {
    }

    public void SetCompiledCode(bool enabled)
    {
    }

    private string? Query(string name)
    {
        return HttpUtility.ParseQueryString(new Uri(navigation.Uri).Query)[name];
    }
}
