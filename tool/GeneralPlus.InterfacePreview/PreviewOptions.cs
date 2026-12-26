// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.InterfacePreview;

/// <summary>Where the preview takes the device profiles and, when there are any, pictures of their games.</summary>
internal sealed record PreviewOptions(string Profiles, string? Pictures)
{
    /// <summary>The picture of a profile's game, or null.</summary>
    public string? PictureOf(string profile)
    {
        string? path = Pictures is null ? null : Path.Combine(Pictures, profile + ".png");
        return File.Exists(path) ? path : null;
    }
}
