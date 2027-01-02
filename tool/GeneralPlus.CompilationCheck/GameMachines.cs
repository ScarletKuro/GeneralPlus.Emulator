// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.RuntimeBench;

namespace GeneralPlus.CompilationCheck;

/// <summary>
/// Fresh machines for one game as the desktop builds them: independent boot,
/// board profile applied, and the save's session resumed when there is one.
/// </summary>
internal sealed class GameMachines
{
    private readonly RomImage _game;
    private readonly byte[]? _save;
    private readonly HandheldControls _controls;

    /// <param name="game">The game image.</param>
    /// <param name="save">A save to resume, or null to boot.</param>
    public GameMachines(byte[] game, byte[]? save)
    {
        _game = new RomImage(game);
        _save = save;
        _controls = EmbeddedProfiles.For(_game);
    }

    /// <summary>A fresh machine, running guest code with <paramref name="compiler"/> or interpreting it when null.</summary>
    /// <exception cref="InvalidDataException">The save has no resumable session.</exception>
    public IMachine Create(BlockCompiler? compiler)
    {
        var policy = _save is null ? CheckpointPolicy.ColdBoot : CheckpointPolicy.RequireResume;
        IMachine machine = DeviceSession.Open(_game, _controls, _save, policy).Machine;
        machine.Cpu.BlockCompiler = compiler;
        return machine;
    }
}
