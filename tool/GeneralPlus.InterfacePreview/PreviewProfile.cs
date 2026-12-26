// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.InterfacePreview;

/// <summary>What a script needs to know about a profile it is going to show.</summary>
internal sealed record PreviewProfile(string Id, string Name, string Family, bool Picture);
