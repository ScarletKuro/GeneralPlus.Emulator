// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GeneralPlus.Core.Machine;
using GeneralPlus.Hosting;
using SDL;
using static SDL.SDL3;

namespace GeneralPlus.Player;

/// <summary>Plays the machine's sound through SDL on the system's default device, following it when it changes.</summary>
internal sealed unsafe class SdlAudioOutput : IAudioOutput
{
    private readonly AudioStreamBuffer _buffer = new();
    private short[] _chunk = [];
    private GCHandle _self;
    private SDL_AudioStream* _stream;

    private SdlAudioOutput()
    {
    }

    /// <summary>How often the device ran out of sound while playing.</summary>
    public long Underruns => _buffer.Underruns;

    /// <summary>Start SDL's audio; call once on the main thread. False when the system has no usable sound.</summary>
    public static bool Initialize()
    {
        // The window belongs to Avalonia: SDL must not take over Ctrl+C and termination.
        SDL_SetHint(SDL_HINT_NO_SIGNAL_HANDLERS, "1");
        return SDL_Init(SDL_InitFlags.SDL_INIT_AUDIO);
    }

    /// <summary>Open the default device, or null when there is none.</summary>
    public static SdlAudioOutput? Open()
    {
        var output = new SdlAudioOutput();
        output._self = GCHandle.Alloc(output);
        var format = new SDL_AudioSpec
        {
            format = SDL_AUDIO_S16,
            // SDL plays a single channel on every speaker.
            channels = 1,
            freq = PcmFormat.SampleRate,
        };
        output._stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &format, &Fill,
            GCHandle.ToIntPtr(output._self));
        if (output._stream is null)
        {
            output._self.Free();
            return null;
        }
        return output;
    }

    /// <inheritdoc/>
    public void Play() => SDL_ResumeAudioStreamDevice(_stream);

    /// <inheritdoc/>
    public void Pause() => SDL_PauseAudioStreamDevice(_stream);

    /// <inheritdoc/>
    public void Discard()
    {
        _buffer.Clear();
        SDL_ClearAudioStream(_stream);
    }

    /// <inheritdoc/>
    public void Write(ReadOnlySpan<short> samples) => _buffer.Write(samples);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_stream is null)
        {
            return;
        }
        // Closes the device too, after which SDL makes no further callbacks.
        SDL_DestroyAudioStream(_stream);
        _stream = null;
        _self.Free();
    }

    // SDL's audio thread: the device needs this many more bytes now.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Fill(IntPtr self, SDL_AudioStream* stream, int needed, int total)
    {
        if (needed <= 0 || GCHandle.FromIntPtr(self).Target is not SdlAudioOutput output)
        {
            return;
        }
        int samples = (needed + sizeof(short) - 1) / sizeof(short);
        if (output._chunk.Length < samples)
        {
            output._chunk = new short[samples];
        }
        output._buffer.Read(output._chunk.AsSpan(0, samples));
        fixed (short* data = output._chunk)
        {
            SDL_PutAudioStreamData(stream, (IntPtr)data, samples * sizeof(short));
        }
    }
}
