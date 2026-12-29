// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>The output stage: the high volume selection, the compressor and the main volume.</summary>
/// <remarks>
/// The vendor's GPL951xx sound library switches the compressor with bit 11 of
/// the control flags, selects the volume with bits 7-6 and writes the control
/// register its header calls a dummy. The SPG290 programming guide describes
/// the same registers field by field. Its compressor lowers the main volume
/// while the mix, before that volume, exceeds a threshold. Attack and release
/// times are taken as the time of a sweep over the whole volume range, and the
/// averaging time of the RMS mode is assumed; the guide gives neither.
/// </remarks>
public sealed partial class SpgSoundProcessor
{
    private const int CompressorEnabled = 0x0800;
    // Set by hardware, cleared by writing one: saturation and FIFO overflow.
    private const int ControlEventFlags = 0x8020;
    private const int Saturated = 0x8000;

    private const int PeakDetection = 0x8000;
    private const int IgnoreZeroCrossing = 0x0008;
    private const int LimiterRatio = 7;

    // All sixteen channels at full scale, over the 128 threshold steps.
    private const int ThresholdUnit = 16 * 32768 / 128;
    // Sound frames in the 1.5 ms unit of the attack and release times.
    private const double FramesPerTimeUnit = 70312.5 * 0.0015;
    private const double MeanSquareWeight = 1 / (10 * FramesPerTimeUnit);

    // The volume the detector asks for, and the one in use.
    private double _compressorGain = 1;
    private double _appliedGain = 1;
    private double _meanSquare;
    private int _previousMix;

    /// <summary>Scales the mix of all channels to the output range.</summary>
    /// <param name="left">Sum of the left channels, each of sixteen bits.</param>
    /// <param name="right">Sum of the right channels.</param>
    private void ApplyOutputVolume(int left, int right)
    {
        int control = m_audio_ctrl_regs[AUDIO_CONTROL];
        double gain = 1;
        if ((control & CompressorEnabled) != 0)
        {
            if (left == 0 && right == 0 && _compressorGain == 1 && _appliedGain == 1 && _meanSquare == 0)
            {
                LeftSample = 0;
                RightSample = 0;
                _previousMix = 0;
                return;
            }
            gain = Compress(left, right);
        }

        int mainVolume = m_audio_ctrl_regs[AUDIO_MAIN_VOLUME];
        LeftSample = Scale(left, gain, mainVolume);
        RightSample = Scale(right, gain, mainVolume);
    }

    private short Scale(int mix, double gain, int mainVolume)
    {
        // One channel is 1/16, 1/4, 1 or 2 times the output range.
        int selected = get_vol_sel() switch
        {
            0 => mix >> 4,
            1 => mix >> 2,
            2 => mix,
            _ => mix << 1
        };
        if (gain < 1)
        {
            selected = (int)(selected * gain);
        }
        int scaled = (selected * mainVolume) >> 7;
        int sample = Math.Clamp(scaled, short.MinValue, short.MaxValue);
        if (sample != scaled)
        {
            m_audio_ctrl_regs[AUDIO_CONTROL] |= Saturated;
        }
        return (short)sample;
    }

    /// <summary>Follows the level of the mix and returns the volume to apply to it.</summary>
    private double Compress(int left, int right)
    {
        int settings = m_audio_ctrl_regs[AUDIO_COMPRESS_CTRL];
        int times = m_audio_ctrl_regs[AUDIO_ATTACK_RELEASE];
        double level = Math.Max(Math.Abs(left), Math.Abs(right));
        if ((settings & PeakDetection) == 0)
        {
            _meanSquare += ((level * level) - _meanSquare) * MeanSquareWeight;
            level = Math.Sqrt(_meanSquare);
        }

        double target = 1;
        double threshold = ((settings >> 8) & 0x7f) * ThresholdUnit;
        if (level > threshold)
        {
            int ratio = settings & 7;
            double compressed = ratio == LimiterRatio
                ? threshold
                : threshold + ((level - threshold) / (ratio + 2));
            target = compressed / level;
        }

        if (target < _compressorGain)
        {
            _compressorGain = Math.Max(target, _compressorGain - SweepStep(times >> 8, settings >> 6));
        }
        else if (target > _compressorGain)
        {
            _compressorGain = Math.Min(target, _compressorGain + SweepStep(times & 0xff, settings >> 4));
        }

        int mix = left + right;
        if ((settings & IgnoreZeroCrossing) != 0 || mix == 0 || (mix ^ _previousMix) < 0)
        {
            _appliedGain = _compressorGain;
        }
        _previousMix = mix;
        return _appliedGain;
    }

    /// <summary>Volume change per sound frame for an eight-bit time and its scale of 1, 4, 16 or 64.</summary>
    private static double SweepStep(int time, int scale)
    {
        int units = time << (2 * (scale & 3));
        return units == 0 ? 1 : 1 / (units * FramesPerTimeUnit);
    }

    private void ResetCompressor()
    {
        _compressorGain = 1;
        _appliedGain = 1;
        _meanSquare = 0;
        _previousMix = 0;
    }

    /// <summary>Writes or reads the compressor's state, or starts it afresh for a layout that lacks it.</summary>
    internal void ArchiveCompressor(SessionArchive archive, bool stored)
    {
        if (!stored)
        {
            ResetCompressor();
            return;
        }
        _compressorGain = archive.Real(_compressorGain);
        _appliedGain = archive.Real(_appliedGain);
        _meanSquare = archive.Real(_meanSquare);
        _previousMix = archive.I32(_previousMix);
    }

    private bool ValidCompressorState()
    {
        return _compressorGain is >= 0 and <= 1
            && _appliedGain is >= 0 and <= 1
            && _meanSquare is >= 0 and <= 1e12;
    }
}
