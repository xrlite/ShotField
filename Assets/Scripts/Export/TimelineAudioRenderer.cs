using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.Export
{
    /// <summary>
    /// 纯 C# 时间轴音频混音与 48kHz 立体声重采样器：
    /// 加载 Bgm（含 preloadAudioData:0 的 LoadAudioData 显式解码与 44.1kHz -> 48kHz 线性重采样），
    /// 叠加 TimelineAudioCue 与切镜提示音并软限幅至 [-0.98f, 0.98f]。
    /// </summary>
    public static class TimelineAudioRenderer
    {
        public const int SampleRate = 48000;
        public const int Channels = 2;
        public const float BgmGain = 0.55f;
        public const float DefaultCueGain = 0.25f;

        public static float[] RenderStereo48k(float durationSeconds, TimelineAudioCue[] audioCues = null)
        {
            float safeSeconds = Mathf.Max(0.1f, float.IsFinite(durationSeconds) ? durationSeconds : 0.1f);
            int totalFrames = Mathf.Max(1, Mathf.CeilToInt(safeSeconds * SampleRate));
            float[] mix = new float[totalFrames * Channels];

            var bgm = Resources.Load<AudioClip>("ShotFieldAudio/Bgm");
            if (TryResampleClipToStereo48k(bgm, out float[] bgmStereo) && bgmStereo.Length >= Channels)
            {
                int bgmFrames = bgmStereo.Length / Channels;
                for (int i = 0; i < totalFrames; i++)
                {
                    int src = (i % bgmFrames) * Channels;
                    int dst = i * Channels;
                    mix[dst] += bgmStereo[src] * BgmGain;
                    mix[dst + 1] += bgmStereo[src + 1] * BgmGain;
                }
            }
            else
            {
                FillFallbackRoomTone(mix, totalFrames);
            }

            if (audioCues != null && audioCues.Length > 0)
                MixCues(mix, totalFrames, audioCues);

            for (int i = 0; i < mix.Length; i++)
                mix[i] = SoftClip(mix[i]);
            return mix;
        }

        public static byte[] RenderPcm16Stereo48k(float durationSeconds, TimelineAudioCue[] audioCues = null) =>
            ToPcm16Bytes(RenderStereo48k(durationSeconds, audioCues));

        public static byte[] ToPcm16Bytes(float[] stereoSamples)
        {
            if (stereoSamples == null || stereoSamples.Length == 0) return Array.Empty<byte>();
            byte[] pcm = new byte[stereoSamples.Length * 2];
            for (int i = 0; i < stereoSamples.Length; i++)
            {
                int v = Mathf.RoundToInt(Mathf.Clamp(stereoSamples[i], -1f, 1f) * 32767f);
                short s = (short)Mathf.Clamp(v, short.MinValue, short.MaxValue);
                pcm[i * 2] = (byte)(s & 0xff);
                pcm[i * 2 + 1] = (byte)((s >> 8) & 0xff);
            }
            return pcm;
        }

        public static bool TryResampleClipToStereo48k(AudioClip clip, out float[] stereoSamples)
        {
            stereoSamples = null;
            if (clip == null) return false;
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            if (clip.loadState != AudioDataLoadState.Loaded || clip.samples <= 0 || clip.channels <= 0 || clip.frequency <= 0)
                return false;

            float[] raw = new float[clip.samples * clip.channels];
            if (!clip.GetData(raw, 0)) return false;

            int inFrames = clip.samples;
            int inCh = clip.channels;
            int outFrames = clip.frequency == SampleRate
                ? inFrames
                : Math.Max(1, (int)Math.Round((double)inFrames * SampleRate / clip.frequency));
            stereoSamples = new float[outFrames * Channels];

            if (clip.frequency == SampleRate)
            {
                for (int i = 0; i < outFrames; i++)
                {
                    int src = i * inCh;
                    int dst = i * Channels;
                    stereoSamples[dst] = raw[src];
                    stereoSamples[dst + 1] = inCh > 1 ? raw[src + 1] : raw[src];
                }
                return true;
            }

            double step = (double)clip.frequency / SampleRate;
            for (int i = 0; i < outFrames; i++)
            {
                double srcPos = i * step;
                int idx0 = Math.Min((int)srcPos, inFrames - 1);
                int idx1 = Math.Min(idx0 + 1, inFrames - 1);
                float frac = (float)(srcPos - idx0);
                int s0 = idx0 * inCh;
                int s1 = idx1 * inCh;
                float l0 = raw[s0];
                float l1 = raw[s1];
                float r0 = inCh > 1 ? raw[s0 + 1] : l0;
                float r1 = inCh > 1 ? raw[s1 + 1] : l1;
                int dst = i * Channels;
                stereoSamples[dst] = l0 + (l1 - l0) * frac;
                stereoSamples[dst + 1] = r0 + (r1 - r0) * frac;
            }
            return true;
        }

        private static void MixCues(float[] mix, int totalFrames, TimelineAudioCue[] audioCues)
        {
            var cache = new Dictionary<string, float[]>(StringComparer.Ordinal);
            for (int i = 0; i < audioCues.Length; i++)
            {
                var cue = audioCues[i];
                if (string.IsNullOrWhiteSpace(cue.clipKey)) continue;
                if (!cache.TryGetValue(cue.clipKey, out float[] cueStereo))
                {
                    var clip = Resources.Load<AudioClip>("ShotFieldAudio/" + cue.clipKey);
                    TryResampleClipToStereo48k(clip, out cueStereo);
                    cache[cue.clipKey] = cueStereo;
                }
                if (cueStereo == null || cueStereo.Length < Channels) continue;

                int startFrame = Mathf.Clamp(Mathf.RoundToInt(cue.startTime * SampleRate), 0, totalFrames - 1);
                int cueFrames = cueStereo.Length / Channels;
                int maxFrames = cue.duration > 0f
                    ? Mathf.Min(cueFrames, Mathf.RoundToInt(cue.duration * SampleRate))
                    : cueFrames;
                int count = Mathf.Min(maxFrames, totalFrames - startFrame);
                float gain = cue.gain > 0f ? cue.gain : DefaultCueGain;

                for (int f = 0; f < count; f++)
                {
                    int src = f * Channels;
                    int dst = (startFrame + f) * Channels;
                    mix[dst] += cueStereo[src] * gain;
                    mix[dst + 1] += cueStereo[src + 1] * gain;
                }
            }
        }

        private static void FillFallbackRoomTone(float[] mix, int totalFrames)
        {
            const float amp = 0.004f;
            const double twoPi = Math.PI * 2.0;
            for (int i = 0; i < totalFrames; i++)
            {
                double t = (double)i / SampleRate;
                int dst = i * Channels;
                mix[dst] = (float)(amp * Math.Sin(twoPi * 220.0 * t));
                mix[dst + 1] = (float)(amp * Math.Sin(twoPi * 330.0 * t));
            }
        }

        private static float SoftClip(float sample)
        {
            float abs = Mathf.Abs(sample);
            if (abs <= 0.85f) return sample;
            float shaped = 0.85f + 0.13f * (float)Math.Tanh((abs - 0.85f) / 0.13f);
            return Mathf.Clamp(Mathf.Sign(sample) * shaped, -0.98f, 0.98f);
        }
    }
}
