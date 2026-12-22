// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

/// <summary>
/// A session's state copied at one moment, and its encoding into a save
/// container. Hashing and compressing megabytes takes longer than a frame, so
/// a host that saves while the game runs encodes one slice per frame.
/// </summary>
public sealed class SaveCapture
{
    private readonly IEnumerator<byte[]?> _steps;
    private byte[]? _container;

    /// <summary>Wraps encoding steps, of which only the last yields the container.</summary>
    internal SaveCapture(IEnumerable<byte[]?> steps)
    {
        _steps = steps.GetEnumerator();
    }

    /// <summary>Encodes one slice.</summary>
    /// <returns>Whether the container is complete, and <see cref="Finish"/> returns it at once.</returns>
    public bool Advance()
    {
        return Step() is not null;
    }

    /// <summary>Encodes whatever is left and returns the container.</summary>
    public byte[] Finish()
    {
        byte[]? container;
        do
        {
            container = Step();
        }
        while (container is null);
        return container;
    }

    private byte[]? Step()
    {
        if (_container is null)
        {
            if (!_steps.MoveNext())
            {
                throw new InvalidOperationException("Encoding this save failed earlier.");
            }
            _container = _steps.Current;
        }
        return _container;
    }
}
