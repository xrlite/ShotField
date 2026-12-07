using System;
using ShotField.Core;
using UnityEngine;

namespace ShotField.Export
{
    public sealed partial class VideoRecorderController
    {
        private void CaptureAndPush(long timestampUs)
        {
            Texture2D frame;
            try { frame = ReadRgba(); }
            catch (Exception ex) { Fail("抓帧失败：" + ex.Message); return; }

            if (frame == null) { Fail("抓帧为空"); return; }

            try { _session.PushFrame(frame, timestampUs); }
            catch (Exception ex) { Fail("喂帧失败：" + ex.Message); }
        }

        private Texture2D ReadRgba()
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = null;
            var rt = _seekFrame == null ? sourceTexture : null;
            try
            {
                if (rt == null && sourceCamera != null)
                {
                    rt = temporary = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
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
                if (rt == null || rt.width != width || rt.height != height)
                    throw new InvalidOperationException("摄影机画幅与导出分辨率不一致");
                RenderTexture.active = rt;
                EnsureReadBuffer(rt.width, rt.height);
                _readBuffer.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                _readBuffer.Apply(false);
                // RenderTexture 原点在左下、Texture2D 在左上：ReadPixels 出来的行序是反的，
                // 直接编码会让整段成片上下颠倒（12-04 的 SC01_Demo 抽帧已实证）。
                FlipVertically(_readBuffer);
                return _readBuffer;
            }
            finally
            {
                RenderTexture.active = previous;
                if (temporary != null) RenderTexture.ReleaseTemporary(temporary);
            }
        }

        private void EnsureReadBuffer(int w, int h)
        {
            if (_readBuffer != null && _readBuffer.width == w && _readBuffer.height == h) return;
            if (_readBuffer != null) Destroy(_readBuffer);
            _readBuffer = new Texture2D(w, h, TextureFormat.RGBA32, false);
        }

        /// <summary>就地翻转像素行。只拍一行高的临时缓冲，避免每帧再开一块整帧内存。</summary>
        private static void FlipVertically(Texture2D tex)
        {
            int w = tex.width, h = tex.height;
            if (w <= 0 || h <= 1) return;
            var pixels = tex.GetPixels32();
            var row = new Color32[w];
            for (int y = 0; y < h / 2; y++)
            {
                int top = y * w, bottom = (h - 1 - y) * w;
                Array.Copy(pixels, top, row, 0, w);
                Array.Copy(pixels, bottom, pixels, top, w);
                Array.Copy(row, 0, pixels, bottom, w);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
        }

    }
}
