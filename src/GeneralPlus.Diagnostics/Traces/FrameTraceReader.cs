// SPDX-License-Identifier: GPL-2.0-or-later
using System.IO.Compression;

namespace GeneralPlus.Diagnostics.Traces;

public sealed class FrameTraceReader : IDisposable
{
    private readonly StreamReader _reader;
    private int _last;
    public TraceMetadata Metadata { get; }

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

    public void Dispose() => _reader.Dispose();
}
