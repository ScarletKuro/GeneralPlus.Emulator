// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Traces.Divergence;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>Compares full per-frame observations and rejects both truncated and longer baselines.</summary>
public sealed class FrameVerifier : IDisposable
{
    private readonly FrameTraceReader _baseline;
    private readonly string _output;

    public FrameVerifier(string baseline, TraceMetadata metadata, string output)
    {
        _baseline = new FrameTraceReader(baseline);
        _output = output;
        if (_baseline.Metadata != metadata)
        {
            _baseline.Dispose();
            throw new InvalidDataException("Trace ROM, BIOS, save, profile or script metadata differs from this run.");
        }
    }

    public void Check(FrameSnapshot actual)
    {
        FrameSnapshot? expected = _baseline.Read();
        if (expected?.Fingerprint != actual.Fingerprint)
        {
            string reason = expected is null ? "Baseline ended before this frame." : "Machine state or frame outputs differ.";
            DivergenceReport.Write(_output, expected, actual, reason);
            throw new VerificationException($"First divergence after frame {actual.Fingerprint.Frame}: {reason} See {_output}.");
        }
    }

    public void Complete()
    {
        if (_baseline.Read() is not null)
        {
            throw new VerificationException("Run ended before the baseline; frame counts differ.");
        }
    }

    public void Dispose() => _baseline.Dispose();
}
