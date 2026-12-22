// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices;

/// <summary>
/// An automatic save being encoded while the game runs on. Anything else that
/// saves or changes the session drops it, so an old state never replaces a newer one.
/// </summary>
/// <param name="Card">The inserted card's unsaved contents from the same moment, to store before the session.</param>
/// <param name="Session">The session, to advance once per frame.</param>
public sealed record PendingSave(CardSnapshot? Card, SaveCapture Session);
