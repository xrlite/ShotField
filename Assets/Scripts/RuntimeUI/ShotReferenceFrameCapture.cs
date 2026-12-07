using ShotField.Core;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>按已保存镜头的机位与场景快照生成真实参考帧，复用既有 URP 静帧导出链。</summary>
    internal static class ShotReferenceFrameCapture
    {
        private const int MaxDimension = 512;

        public static Texture2D Capture(ShotLibrary library, ShotData shot)
        {
            if (library == null || shot?.camera == null || shot.snapshot == null)
                throw new System.InvalidOperationException("镜头参考帧缺少机位或场景快照。");
            using var stage = StageShotPreview.Open(library, shot);
            var source = library.ShotCamera != null ? library.ShotCamera : Camera.main;
            var sceneBackup = library.CaptureSnapshot();
            var cameraGo = new GameObject("ShotReferenceFrameCapture")
            {
                hideFlags = HideFlags.DontSave
            };
            var camera = cameraGo.AddComponent<Camera>();
            camera.enabled = false;
            if (source != null) camera.CopyFrom(source);
            var cameraDataType = System.Type.GetType(
                "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            var sourceData = source != null && cameraDataType != null
                ? source.GetComponent(cameraDataType) : null;
            var captureData = cameraDataType != null
                ? cameraGo.AddComponent(cameraDataType) : null;
            if (sourceData != null && captureData != null)
            {
                CopyCameraDataProperty(sourceData, captureData, "renderType");
                CopyCameraDataProperty(sourceData, captureData, "renderPostProcessing");
                CopyCameraDataProperty(sourceData, captureData, "antialiasing");
                CopyCameraDataProperty(sourceData, captureData, "volumeLayerMask");
                CopyCameraDataProperty(sourceData, captureData, "probeLayerMask");
            }
            shot.camera.ApplyTo(camera);

            float aspect = ShotCameraState.NormalizeAspect(shot.camera.aspect);
            int width = aspect >= 1f ? MaxDimension : Mathf.Clamp(Mathf.RoundToInt(MaxDimension * aspect), 128, MaxDimension);
            int height = aspect >= 1f ? Mathf.Clamp(Mathf.RoundToInt(MaxDimension / aspect), 128, MaxDimension) : MaxDimension;
            var table = Object.FindAnyObjectByType<TabletopDirector>();
            using var scale = table?.ShowFullScaleForCapture();
            var performance = new ActorTakePosePlayback();
            try
            {
                library.ApplySnapshot(shot.snapshot);
                stage?.HideLaterAssets(shot.snapshot);
                var actor = ActorTakePosePlayback.FindActor(shot.take, library.gameObject.scene);
                performance.Apply(actor, shot.take, 0f, evaluateNow: true);
                byte[] png = FrameExportUtility.RenderCameraToPng(camera, width, height, preserveClear: true);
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
                var stats = MeasureTexture(texture);
                if (stats.LitRatio < 0.01f || stats.LumaRange < 6)
                {
                    if (Application.isPlaying) Object.Destroy(texture);
                    else Object.DestroyImmediate(texture);
                    throw new System.InvalidOperationException(
                        $"参考帧无效：lit={stats.LitRatio:F4} range={stats.LumaRange}。");
                }
                Debug.Log($"[ReferenceFrame] {shot.shotId} rev{shot.revision:D3} " +
                          $"{width}x{height} lit={stats.LitRatio:F4} lumaRange={stats.LumaRange}");
                return texture;
            }
            finally
            {
                camera.targetTexture = null;
                performance.Dispose();
                library.ApplySnapshot(sceneBackup);
                if (Application.isPlaying) Object.Destroy(cameraGo);
                else Object.DestroyImmediate(cameraGo);
            }
        }

        private static void CopyCameraDataProperty(Component source, Component target, string propertyName)
        {
            var sourceProperty = source.GetType().GetProperty(propertyName);
            var targetProperty = target.GetType().GetProperty(propertyName);
            if (sourceProperty != null && targetProperty != null && targetProperty.CanWrite)
                targetProperty.SetValue(target, sourceProperty.GetValue(source));
        }

        private readonly struct FrameStats
        {
            public FrameStats(float litRatio, int lumaRange)
            {
                LitRatio = litRatio;
                LumaRange = lumaRange;
            }
            public float LitRatio { get; }
            public int LumaRange { get; }
        }

        private static FrameStats MeasureTexture(Texture2D texture)
        {
            var pixels = texture.GetPixels32();
            int lit = 0;
            int min = 255;
            int max = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                int peak = System.Math.Max(p.r, System.Math.Max(p.g, p.b));
                if (peak > 16) lit++;
                int luma = (p.r * 54 + p.g * 183 + p.b * 19 + 128) >> 8;
                min = System.Math.Min(min, luma);
                max = System.Math.Max(max, luma);
            }
            return new FrameStats(pixels.Length == 0 ? 0f : (float)lit / pixels.Length, max - min);
        }
    }
}
