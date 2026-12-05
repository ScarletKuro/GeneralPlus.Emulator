// SPDX-License-Identifier: GPL-2.0-or-later
using System.IO.Compression;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>Reads a frame archive written by <see cref="FrameTraceWriter"/>, frame by frame.</summary>
public sealed class FrameTraceReader : IDisposable
{
    private readonly StreamReader _reader;
    private int _last;

    /// <summary>The identity of the run that wrote the archive.</summary>
    public TraceMetadata Metadata { get; }

    /// <summary>Opens the archive at <paramref name="path"/> and reads its header.</summary>
    /// <exception cref="InvalidDataException">The archive is empty or of an unsupported version.</exception>
    public FrameTraceReader(string path)
    {
        _reader = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
        try
        {
            Metadata = DiagnosticJson.Deserialize(_reader.ReadLine() ?? throw new InvalidDataException("Empty frame trace."), DiagnosticJsonContext.Default.TraceMetadata);
            if (Metadata.Version != 1)
            {
                throw new InvalidDataException("Unsupported frame trace version.");
            }
        }
        catch
        {
            _reader.Dispose();
            throw;
        }
    }

    /// <summary>Reads the next frame; null at the end of the archive.</summary>
    /// <exception cref="InvalidDataException">A frame is missing or out of order.</exception>
    public FrameSnapshot? Read()
    {
        string? line = _reader.ReadLine();
        if (line is null)
        {
            return null;
        }
        FrameSnapshot snapshot = DiagnosticJson.Deserialize(line, DiagnosticJsonContext.Default.FrameSnapshot);
        if (snapshot.Fingerprint.Frame != ++_last)
        {
            throw new InvalidDataException("Frame trace contains a missing or reordered frame.");
        }
        return snapshot;
    }

    /// <summary>Closes the archive.</summary>
    public void Dispose() => _reader.Dispose();
}
