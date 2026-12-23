// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Interface;

/// <summary>What to do about a running game that could not be saved before opening another.</summary>
internal enum UnsavedAnswer
{
    /// <summary>Leave it open.</summary>
    KeepPlaying,

    /// <summary>Try to save it again.</summary>
    Retry,

    /// <summary>Go on without its progress since the last save.</summary>
    Discard
}
