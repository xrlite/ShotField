using System;
using ShotField.Core;
using UnityEngine;

namespace ShotField.Export
{
    public sealed partial class VideoRecorderController
    {
        private RenderTexture _exportRt;
        private byte[] _rgbaScratch;
        private void PrepareOptionalAudio()
        {
            float seconds = _seekFrame == null ? durationSeconds : _exportFrameCount / (float)targetFps;
            try
            {
                if (!TryMixAudioPcm16(seconds, out var pcm, out int sampleRate, out int channels)) return;
                _session.ConfigureAudio(sampleRate, channels);
                _session.PushAudioPcm(pcm);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MP4] audio=fallback phase=prepare reason={ex.GetType().Name}");
            }
        }

        private void CaptureAndPush(long timestampUs)
        {
            byte[] rgba;
            try { rgba = ReadRgba(); }
            catch (Exception ex) { Fail("抓帧失败：" + ex.Message); return; }

            if (rgba == null || rgba.Length == 0) { Fail("抓帧为空"); return; }

            try { _session.PushFrame(rgba, timestampUs); }
            catch (Exception ex) { Fail("喂帧失败：" + ex.Message); }
        }

        private byte[] ReadRgba()
        {
            RenderTexture previous = RenderTexture.active;
            var rt = _seekFrame == null ? sourceTexture : null;
            try
            {
                if (rt == null && sourceCamera != null)
                {
                    if (_exportRt == null || _exportRt.width != width || _exportRt.height != height)
                    {
                        if (_exportRt != null) _exportRt.Release();
                        _exportRt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                    }
                    rt = _exportRt;
                    if (!rt.IsCreated() && !rt.Create())
                        throw new InvalidOperationException("无法创建摄影机导出画面");
                    var previousTarget = sourceCamera.targetTexture;
                    float previousAspect = sourceCamera.aspect;
                    int previousMask = sourceCamera.cullingMask;
                    try
                    {
                        sourceCamera.targetTexture = rt;
                        sourceCamera.aspect = width / (float)height;
                        sourceCamera.cullingMask &= ~LayerMask.GetMask("UI");
                        PrevisCameraRender.RenderScene(sourceCamera);
                    }
                    finally
                    {
                        sourceCamera.targetTexture = previousTarget;
                        sourceCamera.aspect = previousAspect;
                        sourceCamera.cullingMask = previousMask;
                    }
                }
                if (rt == null || !rt.IsCreated() || rt.width != width || rt.height != height)
                    throw new InvalidOperationException("摄影机画幅与导出分辨率不一致");
                RenderTexture.active = rt;
                EnsureReadBuffer(rt.width, rt.height);
                _readBuffer.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
                var raw = _readBuffer.GetRawTextureData<byte>();
                if (raw.Length != width * height * 4)
                    throw new InvalidOperationException("摄影机抓帧格式不正确");
                if (_rgbaScratch == null || _rgbaScratch.Length != raw.Length)
                    _rgbaScratch = new byte[raw.Length];
                raw.CopyTo(_rgbaScratch);
                return _rgbaScratch;
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        private void EnsureReadBuffer(int w, int h)
        {
            if (_readBuffer != null && _readBuffer.width == w && _readBuffer.height == h) return;
            if (_readBuffer != null) Destroy(_readBuffer);
            _readBuffer = new Texture2D(w, h, TextureFormat.RGBA32, false);
        }

        private static bool TryMixAudioPcm16(float durationSec, out byte[] pcm16, out int sampleRate, out int channels)
        {
            pcm16 = null;
            sampleRate = 44100;
            channels = 1;
            var clip = Resources.Load<AudioClip>("ShotFieldAudio/Bgm");
            if (clip == null || clip.samples <= 0 || clip.channels <= 0) return false;
            sampleRate = clip.frequency;
            channels = clip.channels;
            int totalFrames = Mathf.Max(1, Mathf.RoundToInt(durationSec * sampleRate));
            int clipFrames = clip.samples;
            var clipData = new float[clipFrames * channels];
            if (!clip.GetData(clipData, 0)) return false;

            pcm16 = new byte[totalFrames * channels * 2];
            for (int f = 0; f < totalFrames; f++)
            {
                int srcBase = (f % clipFrames) * channels;
                int dstBase = f * channels * 2;
                for (int c = 0; c < channels; c++)
                {
                    float s = Mathf.Clamp(clipData[srcBase + c] * 0.75f, -1f, 1f);
                    short v = (short)Mathf.RoundToInt(s * short.MaxValue);
                    pcm16[dstBase + c * 2] = (byte)(v & 0xff);
                    pcm16[dstBase + c * 2 + 1] = (byte)((v >> 8) & 0xff);
                }
            }
            return true;
        }

    }
}
