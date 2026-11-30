using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>按已保存镜头的机位与场景快照生成真实参考帧，复用既有 PNG 回读链。</summary>
    internal static class ShotReferenceFrameCapture
    {
        private const int MaxDimension = 512;

        public static Texture2D Capture(ShotLibrary library, ShotData shot)
        {
            if (library == null || shot?.camera == null || shot.snapshot == null)
                throw new System.InvalidOperationException("镜头参考帧缺少机位或场景快照。");
            var source = library.ShotCamera != null ? library.ShotCamera : Camera.main;
            var sceneBackup = library.CaptureSnapshot();
            var cameraGo = new GameObject("ShotReferenceFrameCapture")
            {
                hideFlags = HideFlags.DontSave
            };
            var camera = cameraGo.AddComponent<Camera>();
            camera.enabled = false;
            camera.cullingMask = source != null ? source.cullingMask : -1;
            camera.clearFlags = source != null ? source.clearFlags : CameraClearFlags.SolidColor;
            camera.backgroundColor = source != null ? source.backgroundColor : new Color(0.12f, 0.14f, 0.18f);
            shot.camera.ApplyTo(camera);

            float aspect = ShotCameraState.NormalizeAspect(shot.camera.aspect);
            int width = aspect >= 1f ? MaxDimension : Mathf.Clamp(Mathf.RoundToInt(MaxDimension * aspect), 128, MaxDimension);
            int height = aspect >= 1f ? Mathf.Clamp(Mathf.RoundToInt(MaxDimension / aspect), 128, MaxDimension) : MaxDimension;
            RenderTexture target = null;
            try
            {
                library.ApplySnapshot(shot.snapshot);
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32,
                    RenderTextureReadWrite.Default, 4);
                camera.targetTexture = target;
                camera.Render();
                byte[] png = FrameExportUtility.ReadPng(target, false);
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    name = $"ShotReference_{shot.shotId}_rev{shot.revision:D3}",
                    hideFlags = HideFlags.DontSave
                };
                if (!texture.LoadImage(png, false))
                {
                    if (Application.isPlaying) Object.Destroy(texture);
                    else Object.DestroyImmediate(texture);
                    throw new System.InvalidOperationException("参考帧解码失败。");
                }
                return texture;
            }
            finally
            {
                camera.targetTexture = null;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                library.ApplySnapshot(sceneBackup);
                if (Application.isPlaying) Object.Destroy(cameraGo);
                else Object.DestroyImmediate(cameraGo);
            }
        }
    }
}
