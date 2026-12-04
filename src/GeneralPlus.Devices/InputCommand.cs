// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>A device action and its integer value, independent of host keys and mouse bindings.</summary>
public sealed record InputCommand(string Action, int Value = 1);
