// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;
using Microsoft.JSInterop;

namespace GeneralPlus.Interface;

// The browser's clipboard and sharing.
internal sealed partial class InterfaceScript : ITextSharing
{
    /// <inheritdoc/>
    public bool CanShare { get; private set; }

    /// <inheritdoc/>
    public bool CanPaste { get; private set; }

    /// <inheritdoc/>
    public Task<bool> CopyAsync(string text) => TryAsync("copyText", text);

    /// <inheritdoc/>
    public Task<bool> ShareAsync(string text) => TryAsync("shareText", text);

    /// <inheritdoc/>
    public async Task<string?> PasteAsync()
    {
        try
        {
            return _module is null ? null : await _module.InvokeAsync<string?>("pasteText");
        }
        catch (JSException)
        {
            return null;
        }
    }

    private async Task<bool> TryAsync(string identifier, string text)
    {
        try
        {
            return _module is not null && await _module.InvokeAsync<bool>(identifier, text);
        }
        catch (JSException)
        {
            return false;
        }
    }
}
