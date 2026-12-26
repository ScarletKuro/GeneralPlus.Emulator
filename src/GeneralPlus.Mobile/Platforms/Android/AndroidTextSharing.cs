// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Mobile;

/// <summary>Android's clipboard and share sheet, which a web view keeps from its page.</summary>
internal sealed class AndroidTextSharing : ITextSharing
{
    /// <inheritdoc/>
    public bool CanShare => true;

    /// <inheritdoc/>
    public bool CanPaste => true;

    /// <inheritdoc/>
    public async Task<bool> CopyAsync(string text)
    {
        await MainThread.InvokeOnMainThreadAsync(() => Clipboard.Default.SetTextAsync(text));
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> ShareAsync(string text)
    {
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() => Share.Default.RequestAsync(new ShareTextRequest(text)));
            return true;
        }
        catch (Android.Content.ActivityNotFoundException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public Task<string?> PasteAsync()
    {
        return MainThread.InvokeOnMainThreadAsync(() => Clipboard.Default.GetTextAsync());
    }
}
