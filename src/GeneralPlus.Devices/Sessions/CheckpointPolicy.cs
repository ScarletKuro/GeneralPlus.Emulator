// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>How to start once the save's flash and clock have been applied.</summary>
public enum CheckpointPolicy
{
    /// <summary>Resume compatible state, otherwise restart firmware with the saved flash and clock.</summary>
    ResumeIfCompatible,

    /// <summary>Ignore any running checkpoint.</summary>
    ColdBoot,

    /// <summary>Allow a flash-only save but reject a broken or incompatible checkpoint.</summary>
    Strict,

    /// <summary>Require a compatible running checkpoint for a repeatable workload.</summary>
    RequireResume
}
