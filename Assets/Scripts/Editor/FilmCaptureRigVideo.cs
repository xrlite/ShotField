#if UNITY_EDITOR
using System;
using UnityEditor.Media;
using UnityEngine;

namespace ShotField.EditorTools
{
    /// <summary>
    /// 编辑器内 MP4 编码：逐帧回调摆位 → 离屏渲染 → UnityEditor.Media 编码。
    /// 与产品端 VideoRecorderController（仅 Android）分离，避免改平台守卫。
    /// </summary>
    public static class FilmCaptureRigVideo
    {
        /// <summary>
        /// 渲染一段 MP4。seek 收到的是秒数，负责把机位与演员摆到该时刻。
        /// 返回回执字符串；失败抛异常由调用方转成文字。
        /// </summary>
        public static string RenderMovie(Camera source, int width, int height, int fps,
            float seconds, Action<float> seek, string path, Action<float> onProgress = null)
            => RenderMovie(source, width, height, fps, seconds, seek, path, onProgress, null, null);

        /// <summary>同上，并把这几个秒数对应的帧原地存成 PNG，保证静帧与视频像素同源。</summary>
        public static string RenderMovie(Camera source, int width, int height, int fps,
            float seconds, Action<float> seek, string path, Action<float> onProgress,
            float[] stillAt, string stillDir)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (seek == null) throw new ArgumentNullException(nameof(seek));

            int totalFrames = Mathf.Max(1, Mathf.RoundToInt(seconds * fps));
            if (!FilmCaptureRig.TryCreateTarget(source, width, height, out var target, out var error))
                throw new InvalidOperationException(error);

            var attributes = new VideoTrackAttributes
            {
                frameRate = new MediaRational(fps),
                width = (uint)width,
                height = (uint)height,
                includeAlpha = false,
                bitRateMode = UnityEditor.VideoBitrateMode.High
            };

            Texture2D buffer = null;
            int accepted = 0;
            try
            {
                using (var encoder = new MediaEncoder(path, attributes))
                {
                    for (int frame = 0; frame < totalFrames; frame++)
                    {
                        float t = frame / (float)fps;
                        seek(t);
                        FilmCaptureRig.RenderInto(source, target);
                        buffer = FilmCaptureRig.ReadTexture(target, buffer);
                        if (encoder.AddFrame(buffer)) accepted++;
                        if (stillAt != null && stillDir != null)
                        {
                            for (int k = 0; k < stillAt.Length; k++)
                            {
                                if (frame == Mathf.RoundToInt(stillAt[k] * fps))
                                {
                                    FilmCaptureRig.SaveRenderTexture(target, System.IO.Path.Combine(stillDir, "F" + k + "_" + stillAt[k].ToString("00.0") + ".png"));
                                    break;
                                }
                            }
                        }
                        if (onProgress != null && (frame % Mathf.Max(1, fps) == 0))
                            onProgress(frame / (float)totalFrames);
                    }
                }
                var info = new System.IO.FileInfo(path);
                return "OK accepted=" + accepted + "/" + totalFrames + " frames=" + totalFrames + " " + width + "x" + height + " @" + fps + "fps bytes=" + info.Length;
            }
            finally
            {
                if (buffer != null) UnityEngine.Object.DestroyImmediate(buffer);
                if (target != null)
                {
                    target.Release();
                    UnityEngine.Object.DestroyImmediate(target);
                }
            }
        }
    }
}
#endif
