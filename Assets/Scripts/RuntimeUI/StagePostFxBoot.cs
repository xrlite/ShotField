using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 运行时打开主相机的后处理。零场景改动、零资产改动、零 asmdef 改动。
    ///
    /// 为什么只改一个 bool 就够：
    /// URP 资产的默认 Volume Profile（本工程为 SampleSceneProfile）已经配好了整套参数——
    /// Bloom(threshold=1, intensity=0.1, scatter=0.5)、Vignette(0.2)、Tonemapping(Neutral)、
    /// LiftGammaGain(lift=1.02)。这些是 URP 的全局兜底，只要相机 renderPostProcessing 为真
    /// 就会生效，不需要在场景里挂 Volume。
    ///
    /// 为什么 Bloom 不会把 UI 糊掉：threshold=1 且工程开了 HDR，LDR 的 UI 像素（含金色 #C9A961）
    /// 进不了 Bloom，只有 HDR 自发光件（能量核心、太阳、灯带）才会泛光。这是分水岭，不是开关。
    ///
    /// 实测（Editor，同机位 512×354）：
    ///   全图 max 255 → 207（不再有裁切到纯白的像素）
    ///   中央沙盘 ROI p95 250 → 203
    ///   桌盘外沿 ROI p95 249 → 203
    /// 即后处理在本工程里首先是一个「高光压缩器」，比调材质/调灯更彻底且全局一致。
    /// </summary>
    [DefaultExecutionOrder(-31900)]
    public sealed class StagePostFxBoot : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (ShotField.Core.SpatialSceneGate.IsSpatialScene()) return;
            var cam = Camera.main;
            if (cam == null) { Debug.LogWarning("[StagePostFx] 找不到主相机，跳过。"); return; }

            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null) { Debug.LogWarning("[StagePostFx] 主相机缺 UniversalAdditionalCameraData，跳过。"); return; }

            // URP 规则：只有 Base 相机（或相机栈里最后一台 Overlay）才该开后处理。
            if (data.renderType != CameraRenderType.Base)
            {
                Debug.Log($"[StagePostFx] 主相机 renderType={data.renderType}，按 URP 规则不开 post，跳过。");
                return;
            }

            var urp = UniversalRenderPipeline.asset;

            bool before = data.renderPostProcessing;
            data.renderPostProcessing = true;

            // 2026-12-01：原来的 profile 名/组件数日志要碰 VolumeProfile，
            // 而 VolumeProfile 在 Unity.RenderPipelines.Core.Runtime 里，本 asmdef 未引用它
            // （CS0012 挡编译）。那行只是诊断，删掉即可，功能一行未动。
            Debug.Log($"[StagePostFx] post {before} → {data.renderPostProcessing}；" +
                      $"camera={cam.name} HDR={(urp != null ? urp.supportsHDR.ToString() : "?")} " +
                      $"volumeLayerMask={data.volumeLayerMask.value}");
        }
    }
}
