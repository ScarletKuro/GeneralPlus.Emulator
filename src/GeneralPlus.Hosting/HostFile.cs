// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>A file the player picked, from <see cref="IEmulatorHost.PickFileAsync"/>.</summary>
/// <param name="Name">The file's name, without a path.</param>
/// <param name="Size">Its length in bytes, or null when the provider does not say.</param>
/// <param name="Contents">Its contents, from the start; the receiver disposes it.</param>
public sealed record HostFile(string Name, long? Size, Stream Contents);
