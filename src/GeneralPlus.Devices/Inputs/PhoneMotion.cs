// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// One reading of the phone's motion sensors, along the sides of its screen as the picture
/// is shown: right, top, and out of the screen towards the player.
/// </summary>
/// <param name="Right">Acceleration to the right in milli-g, including gravity: a phone at rest reads 1000 upwards.</param>
/// <param name="Top">Acceleration towards the top.</param>
/// <param name="Front">Acceleration out of the screen.</param>
/// <param name="AroundRight">Rotation around the axis to the right in degrees per second, by the right-hand rule; zero without a gyroscope.</param>
/// <param name="AroundTop">Rotation around the axis to the top.</param>
/// <param name="AroundFront">Rotation around the axis out of the screen.</param>
/// <param name="Milliseconds">Time since the reading before it.</param>
public readonly record struct PhoneMotion(int Right, int Top, int Front, int AroundRight, int AroundTop, int AroundFront, int Milliseconds);
