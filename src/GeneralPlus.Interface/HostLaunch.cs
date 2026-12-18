// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>
/// A game the host asks the interface to open as soon as it starts, as an automated
/// test does: the ROM, optionally a save to resume and a link to set up.
/// </summary>
public sealed record HostLaunch(string Name, byte[] Rom, byte[]? Save, LinkMode? Link);
