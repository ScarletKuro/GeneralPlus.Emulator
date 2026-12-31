// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>
/// The one special control a board has besides its buttons; profiles allow at
/// most one. The microphone, motion contact, link and card slot are add-ons a
/// board may have with any of these.
/// </summary>
public enum ControlKind
{
    /// <summary>Buttons only.</summary>
    Buttons,
    /// <summary>A four-way joystick wired to GPIO.</summary>
    Joystick,
    /// <summary>A capacitive touch screen.</summary>
    TouchScreen,
    /// <summary>A spring-return lever, turned left or right.</summary>
    Lever,
    /// <summary>A straw, swung left or right and pushed down.</summary>
    Straw,
    /// <summary>A finger joystick with a contact.</summary>
    Finger,
    /// <summary>A sword accessory inserted into the device.</summary>
    Sword,
    /// <summary>A six-axis motion sensor.</summary>
    Motion,
    /// <summary>A rotating handle read through a quadrature encoder.</summary>
    Rotary,
    /// <summary>Interchangeable accessories reported through identity contacts.</summary>
    Selector,
    /// <summary>Independent brake and power levers.</summary>
    TrainLevers,
    /// <summary>A mat to stand, run and jump on.</summary>
    FootMat
}
