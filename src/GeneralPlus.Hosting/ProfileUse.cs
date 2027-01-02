// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>When the open game can run with a device profile.</summary>
public enum ProfileUse
{
    /// <summary>At once; the device restarts.</summary>
    Now,

    /// <summary>Once its ROM is opened again: the board has other circuits than the running one.</summary>
    AfterReopening,

    /// <summary>Never: the profile is for another kind of cartridge.</summary>
    OtherGames
}
