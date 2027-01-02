// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>What a host knows once its emulator is ready.</summary>
/// <param name="Profiles">The device profiles games are matched against, as the host's emulator loaded them.</param>
/// <param name="CompiledCodeAvailable">Whether this host can run game code compiled.</param>
/// <param name="ProfileProblem">What is wrong with the player's own profiles, or null.</param>
/// <param name="Launch">A game to open straight away, when the host was started for one.</param>
public sealed record HostStart(DeviceProfileCatalog Profiles, bool CompiledCodeAvailable, HostLaunch? Launch = null, string? ProfileProblem = null);
