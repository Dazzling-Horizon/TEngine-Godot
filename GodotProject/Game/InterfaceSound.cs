using Godot;
using System;
using TEngine;

namespace GameLogic;

// Short non-musical interface click, synthesized once as mono PCM.
internal static class InterfaceSound
{
    private static AudioStreamWav? _click;
    internal static void Clear()
    {
        _click?.Dispose();
        _click = null;
    }
    public static void Play() => GameModule.Audio.Play(_click ??= Create());
    private static AudioStreamWav Create()
    {
        const int rate = 22050;
        byte[] pcm = new byte[rate / 16 * 2];
        for (int i = 0; i < pcm.Length / 2; i++)
        {
            double t = (double)i / rate;
            short value = (short)(8600 * Math.Sin(Math.Tau * (1300 - 7100 * t) * t) * Math.Exp(-110 * t));
            pcm[i * 2] = (byte)value;
            pcm[i * 2 + 1] = (byte)(value >> 8);
        }
        return new AudioStreamWav { MixRate = rate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
    }
}
