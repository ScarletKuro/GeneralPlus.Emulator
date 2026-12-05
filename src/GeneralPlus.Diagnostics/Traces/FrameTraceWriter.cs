// SPDX-License-Identifier: GPL-2.0-or-later
using System.IO.Compression;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>Versioned, streaming gzip JSONL: one identity header followed by complete frame observations.</summary>
public sealed class FrameTraceWriter : IDisposable
{
    private readonly StreamWriter _writer;
    private int _last;

    /// <summary>Creates the archive at <paramref name="path"/>, with its directory, and writes the identity header.</summary>
    public FrameTraceWriter(string path, TraceMetadata metadata)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _writer = new StreamWriter(new GZipStream(File.Create(path), CompressionLevel.Fastest));
        _writer.WriteLine(DiagnosticJson.Serialize(metadata, DiagnosticJsonContext.Default.TraceMetadata));
    }

    /// <summary>Appends a frame; frames must be consecutive, starting at 1.</summary>
    /// <exception cref="InvalidDataException">The frame does not follow the previous one.</exception>
    public void Write(FrameSnapshot snapshot)
    {
        if (snapshot.Fingerprint.Frame != _last + 1)
        {
            throw new InvalidDataException("Frame traces must contain consecutive completed frames starting at 1.");
        }
        _writer.WriteLine(DiagnosticJson.Serialize(snapshot, DiagnosticJsonContext.Default.FrameSnapshot));
        _last++;
    }

    /// <summary>Flushes and closes the archive.</summary>
    public void Dispose() => _writer.Dispose();
}
