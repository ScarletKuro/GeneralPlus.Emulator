// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices;

/// <summary>Operations on a removable card slot.</summary>
public enum CardOperation
{
    /// <summary>Read the library and inserted-card identity.</summary>
    List,
    /// <summary>Import a source image and insert its persistent copy.</summary>
    Import,
    /// <summary>Insert a card already in the library.</summary>
    Insert,
    /// <summary>Remove the inserted card.</summary>
    Eject
}
