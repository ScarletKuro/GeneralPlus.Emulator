// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

/// <summary>Machine timing services the bus calls around register accesses, as each register's <see cref="RegisterTiming"/> requires.</summary>
internal interface IRegisterClock
{
    /// <summary>Bring machine time up to date, processing any edge reached.</summary>
    void UpdateTime();

    /// <summary>Bring machine time and all continuous peripheral state up to date.</summary>
    void CompleteElapsedTime();

    /// <summary>Re-evaluate interrupt lines and the next peripheral edge after a write.</summary>
    void ReevaluateEdges();
}
