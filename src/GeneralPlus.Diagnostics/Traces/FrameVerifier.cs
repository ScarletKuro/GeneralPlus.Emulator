// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Traces.Divergence;

namespace GeneralPlus.Diagnostics.Traces;

/// <summary>Compares full per-frame observations and rejects both truncated and longer baselines.</summary>
public sealed class FrameVerifier : IDisposable
{
    private readonly FrameTraceReader _baseline;
    private readonly string _output;

    /// <summary>Opens <paramref name="baseline"/>, which must come from a run with the same <paramref name="metadata"/>.</summary>
    /// <param name="baseline">The baseline frame archive.</param>
    /// <param name="metadata">This run's identity.</param>
    /// <param name="output">The directory a divergence report is written to.</param>
    /// <exception cref="InvalidDataException">The baseline comes from a different ROM, BIOS, save, profile or script.</exception>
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

    /// <summary>Compares the next baseline frame with <paramref name="actual"/>, writing a divergence report when they differ.</summary>
    /// <exception cref="VerificationException">The frames differ, or the baseline has ended.</exception>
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

    /// <summary>Confirms the baseline has no frames left once the run ends.</summary>
    /// <exception cref="VerificationException">The baseline is longer than the run.</exception>
    public void Complete()
    {
        if (_baseline.Read() is not null)
        {
            throw new VerificationException("Run ended before the baseline; frame counts differ.");
        }
    }

    /// <summary>Closes the baseline.</summary>
    public void Dispose() => _baseline.Dispose();
}
