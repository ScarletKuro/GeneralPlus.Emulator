// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using GeneralPlus.Interface;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

/// <summary>
/// The browser host: the emulator runs in a Web Worker with its own .NET
/// runtime (WorkerEmulator), which wwwroot/js/page.js starts and talks to.
/// </summary>
internal sealed partial class WebEmulatorHost(HttpClient http) : IEmulatorHost
{
    public async Task<HostStart> StartAsync(IEmulatorEvents events, bool compiledCode)
    {
        PageCallbacks.Events = events;
        (string Name, string Json)[] profiles;
        DeviceProfileCatalog catalog;
        try
        {
            profiles = await ProfileLoader.LoadAsync(http);
            catalog = DeviceProfileCatalog.Load(profiles);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException)
        {
            throw new EmulatorHostException($"Device profiles could not be loaded: {exception.Message}", exception);
        }
        try
        {
            // The worker builds the same catalog from the same texts.
            bool compiledCodeAvailable = await PageBridge.Start(IEmulatorHost.ScreenElementId,
                profiles.Select(profile => profile.Name).ToArray(), profiles.Select(profile => profile.Json).ToArray(), compiledCode);
            catalog = catalog.WithStoredImports(StoredImports(), out string? problem);
            await UseAsync(catalog);
            return new HostStart(catalog, compiledCodeAvailable, ProfileProblem: problem);
        }
        catch (JSException exception)
        {
            throw new EmulatorHostException($"The emulation worker could not start: {exception.Message}", exception);
        }
    }

    public Task<string?> OpenGameAsync(string name, RomImage rom, string profile, bool discardUnsaved = false)
    {
        return Translate(PageBridge.OpenGame(rom.Contents, rom.Fingerprint.Sha1, rom.Fingerprint.Sha256, profile, discardUnsaved));
    }

    // The browser hashes many times faster than WebAssembly, and without freezing the page.
    // It offers that only to secure pages, which one opened over plain HTTP from another computer is not.
    public async Task<RomImage> PrepareRomAsync(byte[] contents)
    {
        string hashes = await Translate(PageBridge.Fingerprint(contents));
        return new RomImage(contents, hashes.Split(' ') is [var sha1, var sha256]
            ? new RomFingerprint(sha1, sha256) : RomFingerprint.Of(contents));
    }

    public Task<string> SelectProfileAsync(string profile)
    {
        return Translate(PageBridge.SelectProfile(profile));
    }

    public Task<string> ImportSaveAsync(byte[] container)
    {
        return Translate(PageBridge.ImportSave(container));
    }

    public Task<bool> HasPreviousSaveAsync()
    {
        return Translate(PageBridge.HasPreviousSave());
    }

    public Task<string> RestorePreviousSaveAsync()
    {
        return Translate(PageBridge.RestorePreviousSave());
    }

    public Task<string> ColdBootAsync()
    {
        return Translate(PageBridge.ColdBoot());
    }

    public async Task<Devices.CardSlotState> CardAsync(Devices.CardCommand command)
    {
        byte[] bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(command, Devices.CardJsonContext.Default.CardCommand);
        string result = await Translate(PageBridge.Card(bytes));
        return System.Text.Json.JsonSerializer.Deserialize(result, Devices.CardJsonContext.Default.CardSlotState)
            ?? throw new EmulatorHostException("Invalid card response.");
    }

    public Task ExportSaveAsync() => Translate(PageBridge.ExportSave());

    public void SetInput(int input, bool down)
    {
        PageBridge.SetInput(input, down);
    }

    public void SetTouchRegion(int region)
    {
        PageBridge.SetTouchRegion(region);
    }

    public void SelectAccessory(int index)
    {
        PageBridge.SelectAccessory(index);
    }

    public void SendInput(InputCommand command)
    {
        PageBridge.SendInput(command.Action, command.Value);
    }

    // The infrared port waits inside a frame for the other device's answer, which needs a service worker.
    public LinkMethods LinkMethodsFor(LinkProfile link)
    {
        return link.Infrared is null || PageBridge.CanWaitForLink() ? LinkMethods.Internet : LinkMethods.None;
    }

    public Task<string> InviteAsync() => Translate(PageBridge.InviteLink());

    public Task<string> AnswerInviteAsync(string invite) => Translate(PageBridge.AnswerLink(invite));

    public Task AcceptReplyAsync(string reply) => Translate(PageBridge.AcceptLink(reply));

    public Task<LinkStatus> LinkAsync(LinkMode mode)
    {
        PageBridge.CloseLink();
        return Task.FromResult(mode == LinkMode.Disconnect ? LinkStatus.Off : LinkStatus.Unavailable);
    }

    public async Task<DeviceMotionStatus> SetDeviceMotionAsync(DeviceMotionUse use, bool requestPermission = false)
    {
        return (DeviceMotionStatus)await PageBridge.SetDeviceMotion((int)use, requestPermission);
    }

    public void TurnHandle(int detents)
    {
        PageBridge.TurnHandle(detents);
    }

    public void SetPaused(bool paused)
    {
        PageBridge.SetPaused(paused);
    }

    public void SetMuted(bool muted)
    {
        PageBridge.SetMuted(muted);
    }

    public void SetVolume(float gain)
    {
        PageBridge.SetVolume(gain);
    }

    public void Save()
    {
        PageBridge.Save();
    }

    public void SetCompiledCode(bool enabled)
    {
        PageBridge.SetCompiledCode(enabled);
    }

    // The worker reports failures as errors with a message for the player.
    // A script's error arrives as "Error: " and its message for the player.
    private static string MessageOf(JSException exception)
    {
        const string prefix = "Error: ";
        return exception.Message.StartsWith(prefix, StringComparison.Ordinal) ? exception.Message[prefix.Length..] : exception.Message;
    }

    private static async Task Translate(Task request)
    {
        try
        {
            await request;
        }
        catch (JSException exception)
        {
            throw new EmulatorHostException(MessageOf(exception), exception);
        }
    }

    private static async Task<T> Translate<T>(Task<T> request)
    {
        try
        {
            return await request;
        }
        catch (JSException exception)
        {
            throw new EmulatorHostException(MessageOf(exception), exception);
        }
    }
}
