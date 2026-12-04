// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Debug;

/// <summary>The unwatch result: how many watchpoints were removed.</summary>
public sealed record DebugWatchpointRemoval(int Removed);
