// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Interface;

/// <summary>What a host knows once its emulator is ready.</summary>
/// <param name="Profiles">The device profiles games are matched against, as the host's emulator loaded them.</param>
/// <param name="CompiledCodeAvailable">Whether this host can run game code compiled.</param>
public sealed record HostStart(DeviceProfileCatalog Profiles, bool CompiledCodeAvailable);
