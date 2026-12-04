// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Replay;

/// <summary>One script line: inputs held for a number of frames.</summary>
/// <param name="Line">The script line number, for error messages.</param>
/// <param name="Frames">Frames to run with the inputs held.</param>
/// <param name="Inputs">Input names: directions and the profile's button ids; empty for none.</param>
internal sealed record InputStep(int Line, int Frames, IReadOnlyList<string> Inputs)
{
    public string Description => Inputs.Count == 0 ? "-" : string.Join("+", Inputs);
}
