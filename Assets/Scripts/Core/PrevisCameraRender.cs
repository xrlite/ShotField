using UnityEngine;

namespace ShotField.Core
{
    public static class PrevisCameraRender
    {
        public static void RenderScene(Camera camera)
        {
            // 离屏相机不应拍到 UI 与调试辅助线；统一走抓帧护栏，异常时也会恢复。
            using (CaptureVisibilityGuard.Begin(camera))
            {
                camera.Render();
            }
        }

        static byte[] s_SrgbLut;

        /// <summary>
        /// 就地把线性域像素编码成 sRGB（256 级查表，RGB 三通道，Alpha 不动）。
        ///
        /// 为什么必须做：抓帧链是「相机 → RenderTexture → ReadPixels」，ReadPixels 读回的是线性值。
        /// 2026-12-13 实测：清屏色线性 0.5 读回 128，而 sRGB 应为 188。直接把读回值喂编码器或写 PNG，
        /// 成片与参考帧会整体偏暗（暗部被压、中间调掉一档），且这不是灯光问题，改灯救不回来。
        /// </summary>
        public static void EncodeLinearToSrgb(Texture2D tex)
        {
            if (tex == null) return;
            if (s_SrgbLut == null) s_SrgbLut = BuildSrgbLut();
            var lut = s_SrgbLut;
            var pixels = tex.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                p.r = lut[p.r];
                p.g = lut[p.g];
                p.b = lut[p.b];
                pixels[i] = p;
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
        }

        static byte[] BuildSrgbLut()
        {
            var lut = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                float c = i / 255f;
                float s = c <= 0.0031308f ? c * 12.92f : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f;
                lut[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(s * 255f), 0, 255);
            }
            return lut;
        }
    }
}
