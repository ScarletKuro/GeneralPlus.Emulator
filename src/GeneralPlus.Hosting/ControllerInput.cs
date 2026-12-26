// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

/// <summary>One thing a player holds: a button, or a stick towards a direction. Several can stand for the same key.</summary>
internal readonly record struct ControllerInput(ControllerPart Part, ControllerButton Button);
