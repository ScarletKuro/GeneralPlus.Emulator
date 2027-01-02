// SPDX-License-Identifier: GPL-2.0-or-later
using Microsoft.JSInterop;

namespace GeneralPlus.Interface;

/// <summary>
/// The interface's page script (wwwroot/js/interface.js). A failing call
/// leaves the interface usable: settings fall back to their defaults and
/// fullscreen reports that it is unavailable.
/// </summary>
internal sealed partial class InterfaceScript(IJSRuntime js) : IAsyncDisposable
{
    private const string Path = "./_content/GeneralPlus.Interface/js/interface.js";
    private IJSObjectReference? _module;

    /// <summary>Loads the script and starts its page behaviour; false when the page could not load it.</summary>
    public async Task<bool> StartAsync(DotNetObjectReference<InterfaceCallbacks> callbacks)
    {
        try
        {
            _module = await js.InvokeAsync<IJSObjectReference>("import", Path);
            await _module.InvokeVoidAsync("start", callbacks);
            CanShare = await _module.InvokeAsync<bool>("canShareText");
            CanPaste = await _module.InvokeAsync<bool>("canPasteText");
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task<string?> LoadSettingAsync(string name)
    {
        try
        {
            return _module is null ? null : await _module.InvokeAsync<string?>("loadSetting", name);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public Task StoreSettingAsync(string name, string value)
    {
        return InvokeAsync("storeSetting", name, value);
    }

    public async Task<bool> FullscreenAvailableAsync()
    {
        try
        {
            return _module is not null && await _module.InvokeAsync<bool>("fullscreenAvailable");
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>Enters or leaves fullscreen; false when the page refused.</summary>
    public async Task<bool> ToggleFullscreenAsync()
    {
        try
        {
            if (_module is not null)
            {
                await _module.InvokeVoidAsync("toggleFullscreen");
            }
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>Shows the modal restart confirmation; script failures safely cancel.</summary>
    public async Task<bool> ConfirmColdBootAsync()
    {
        try
        {
            return _module is not null && await _module.InvokeAsync<bool>("confirmColdBoot");
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>Asks about a running game that could not be saved; script failures keep it open.</summary>
    public async Task<UnsavedAnswer> AskUnsavedAsync()
    {
        try
        {
            string? answer = _module is null ? null : await _module.InvokeAsync<string>("showDialog", "unsaved-dialog",
                ".options-menu:not(.card-menu) > summary");
            return answer switch
            {
                "retry" => UnsavedAnswer.Retry,
                "discard" => UnsavedAnswer.Discard,
                _ => UnsavedAnswer.KeepPlaying
            };
        }
        catch (JSException)
        {
            return UnsavedAnswer.KeepPlaying;
        }
    }

    public Task SetJoystickRepeatAsync(bool enabled)
    {
        return InvokeAsync("setJoystickRepeat", enabled);
    }

    /// <summary>Show the device profile dialog with <paramref name="selection"/> chosen, or nothing, and wait until it closes.</summary>
    public async Task ShowProfilePickerAsync(bool fromHeader, string? selection)
    {
        try
        {
            if (_module is not null)
            {
                await _module.InvokeAsync<string>("showDialog", "profile-dialog",
                    fromHeader ? ".profile-trigger" : ".options-menu:not(.card-menu) > summary", selection ?? "");
            }
        }
        catch (JSException)
        {
            // A dialog that cannot open leaves the device and profile unchanged.
        }
    }

    /// <summary>Scroll the profile list to its start, where the imported ones are.</summary>
    public Task ShowImportedProfilesAsync()
    {
        return InvokeAsync("scrollToStart", ".profile-list");
    }

    public Task CloseProfilePickerAsync()
    {
        return InvokeAsync("closeDialog", "profile-dialog");
    }

    /// <summary>Show the card dialog, wait until it closes and tell whether to swipe the chosen card.</summary>
    public async Task<bool> ShowCardsAsync()
    {
        try
        {
            return _module is not null && await _module.InvokeAsync<string>("showDialog", "card-dialog", ".card-trigger") == "swipe";
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>Show the help dialog and wait until it closes.</summary>
    public async Task ShowLinkAsync()
    {
        try
        {
            if (_module is not null)
            {
                await _module.InvokeAsync<string>("showDialog", "link-dialog", ".link-trigger");
            }
        }
        catch (JSException)
        {
            // The device stays as it is, linked or not.
        }
    }

    public async Task ShowHelpAsync()
    {
        try
        {
            if (_module is not null)
            {
                await _module.InvokeAsync<string>("showDialog", "help-dialog", ".help-trigger");
            }
        }
        catch (JSException)
        {
            // The game goes on without its help.
        }
    }

    /// <summary>The open game's key codes, which the page keeps from scrolling or activating buttons.</summary>
    public Task SetGameKeysAsync(string[] codes)
    {
        return InvokeAsync("setGameKeys", (object)codes);
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is null)
        {
            return;
        }
        try
        {
            await _module.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // The page is already gone.
        }
    }

    private async Task InvokeAsync(string identifier, params object?[] arguments)
    {
        try
        {
            if (_module is not null)
            {
                await _module.InvokeVoidAsync(identifier, arguments);
            }
        }
        catch (JSException)
        {
            // Page behaviour only: the emulator is unaffected.
        }
    }
}
