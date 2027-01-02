// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

/// <summary>An imported device profile and the host's profiles with it.</summary>
public sealed record ProfileImport(DeviceProfileCatalog Profiles, HandheldControls Imported);
