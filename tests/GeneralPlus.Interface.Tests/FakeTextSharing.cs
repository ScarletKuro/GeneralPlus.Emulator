// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Interface.Tests;

/// <summary>A clipboard and share sheet that keep what they get.</summary>
internal sealed class FakeTextSharing : ITextSharing
{
    public bool CanShare { get; set; } = true;

    public bool CanPaste { get; set; } = true;

    public bool Works { get; set; } = true;

    public List<string> Shared { get; } = [];

    public string? Clipboard { get; set; }

    public Task<bool> CopyAsync(string text)
    {
        Clipboard = Works ? text : Clipboard;
        return Task.FromResult(Works);
    }

    public Task<bool> ShareAsync(string text)
    {
        Shared.Add(text);
        return Task.FromResult(Works);
    }

    public Task<string?> PasteAsync() => Task.FromResult(Clipboard);
}
