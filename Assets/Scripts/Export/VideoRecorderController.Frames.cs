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
                        // 语义色只影响这一帧：换 → 渲染 → 还原，导出结束后现场材质原样。
                        SemanticCapture.Begin();
                        try { PrevisCameraRender.RenderScene(sourceCamera); }
                        finally { SemanticCapture.End(); }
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
                // Windows MediaEncoder receives camera ReadPixels in the expected order.
                // Keep the previous orientation for Android and supplied source textures.
#if UNITY_EDITOR_WIN
                if (temporary == null) FlipVertically(_readBuffer);
#else
                FlipVertically(_readBuffer);
#endif
                // ReadPixels 读回的是线性值（实测线性 0.5 → 128，sRGB 应为 188）：
                // 不编码直接喂编码器，成片整体偏暗且改灯救不回来。
#if UNITY_EDITOR_WIN
                if (temporary == null || !rt.sRGB)
#endif
                    PrevisCameraRender.EncodeLinearToSrgb(_readBuffer);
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
            // 缓冲保持 sRGB 标记（默认）。实测口径：默认标记 + 上面的线性→sRGB 编码，
            // 成片末帧与 Play 态直接渲染一致（2026-12-13 逐像素比对）。
            // linear:true 变体未验证出更好效果，不采用。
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
