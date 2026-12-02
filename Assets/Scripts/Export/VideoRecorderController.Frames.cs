using System;
using ShotField.Core;
using UnityEngine;

namespace ShotField.Export
{
    public sealed partial class VideoRecorderController
    {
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
                return _readBuffer.GetRawTextureData<byte>().ToArray();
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

    }
}
