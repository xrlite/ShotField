#if UNITY_EDITOR
using System.IO;
using ShotField.RuntimeUI;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotField.EditorTools
{
    /// <summary>
    /// 编辑器内成片渲染器：把一个相机按当前位姿渲染成 PNG 或直接喂给 MP4 编码器。
    ///
    /// 为什么需要它：产品自带的 Export/VideoRecorderController 只在 Android 平台判定支持，
    /// 编辑器守卫会直接拒绝（VideoExportSelfTest 亦断言"编辑器内不应判定为支持编码"）。
    /// 所以在 Unity 编辑器里自查成片，必须走 UnityEditor.Media，而不是产品编码器。
    ///
    /// 只读场景，不改任何材质与对象；调用方负责摆好机位与演员。
    /// </summary>
    public static class FilmCaptureRig
    {
        public static bool TryCreateTarget(Camera source, int width, int height, out RenderTexture target, out string error)
        {
            target = null;
            error = null;
            if (source == null) { error = "机位为空"; return false; }
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "FilmCaptureTarget" };
            target.Create();
            var request = new RenderPipeline.StandardRequest { destination = target };
            if (!RenderPipeline.SupportsRenderRequest(source, request))
            {
                target.Release();
                Object.DestroyImmediate(target);
                target = null;
                error = "当前渲染管线不支持离屏提交（非 URP 或相机已禁用渲染）";
                return false;
            }
            return true;
        }

        public static void RenderInto(Camera source, RenderTexture target)
        {
            // 逐帧离屏渲染必须自己清屏：否则同一张 RT 上颜色会一帧帧累加，
            // 长片渲到中后段会整体泛白过曝（短片只渲几帧时看不出来）。
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = previous;

            var request = new RenderPipeline.StandardRequest { destination = target };
            RenderPipeline.SubmitRenderRequest(source, request);
        }

        /// <summary>渲染一帧并写成彩色 PNG，返回文件字节数。</summary>
        public static long RenderStill(Camera source, RenderTexture target, string path)
        {
            RenderInto(source, target);
            var png = FrameExportUtility.ReadPng(target, false);
            using (var file = new FileStream(path, FileMode.Create))
                file.Write(png, 0, png.Length);
            return png.Length;
        }

        /// <summary>把任意 RenderTexture（含 VideoPlayer 解码结果）存成 PNG，返回字节数。</summary>
        public static long SaveRenderTexture(RenderTexture rt, string path)
        {
            var png = FrameExportUtility.ReadPng(rt, false);
            using (var file = new FileStream(path, FileMode.Create))
                file.Write(png, 0, png.Length);
            return png.Length;
        }

        public static Texture2D ReadTexture(RenderTexture target, Texture2D reuse)
        {
            int w = target.width, h = target.height;
            if (reuse == null || reuse.width != w || reuse.height != h)
            {
                if (reuse != null) Object.DestroyImmediate(reuse);
                reuse = new Texture2D(w, h, TextureFormat.RGBA32, false);
            }
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            reuse.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            reuse.Apply(false);
            RenderTexture.active = previous;
            return reuse;
        }
    }
}
#endif
