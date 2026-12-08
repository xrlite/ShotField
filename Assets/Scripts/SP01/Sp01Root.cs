// SP01 唯一入口（一场景一入口）。
//
// 为什么需要：SP01 里任何组件都能自己去 FindAnyObjectByType 抢相机、改 Stage.localScale，
// 一旦有两处同时改，双尺度和录制的对错就说不清。这里把引用和四个动作收在一处，
// 其他组件只调本类，不再自己找。
//
// 约定路径（名字解析，不 Inspector 硬拖；跨场景拖引用必断）：
//   Stage                   ← 本组件的父级
//   Stage/ScaleRig          ← 双尺度控制器
//   Stage/SpatialPanel      ← 世界空间面板
//   Stage/ExhibitShadow     ← 沙盘专有假阴影（可选，缺了只记一次提示）
//   SpatialCamera           ← 场景内唯一的空间体积（根物体）
//   SpatialFlowProbe        ← 空间层探针（可选）
//
// 边界：本类不改 Stage.localScale、不搬 Camera，全部交给 ScaleRig；
//       StartTake / StopTake 只是签名占位，B2 竖切才接真实录制链路。

using ByteDance.PICO.SpatialAdapter;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(-400)]
    [DisallowMultipleComponent]
    public sealed class Sp01Root : MonoBehaviour
    {
        public static Sp01Root Instance { get; private set; }

        public ScaleRig        Scale    { get; private set; }
        public SpatialCamera   Volume   { get; private set; }
        public Transform       Panel    { get; private set; }
        public SpatialFlowProbe Probe   { get; private set; }
        public Transform       Stage    { get; private set; }

        /// <summary>引用是否齐（面板与探针可选，不计入）。</summary>
        public bool IsReady => Stage != null && Scale != null && Volume != null;

        public bool IsOneToOne => Scale != null && Scale.IsOneToOne;

        /// <summary>带原因的就绪说明，供 HUD / 日志直接打。</summary>
        public string Status => IsReady
            ? $"ready stage={Stage.name} scale={(IsOneToOne ? "1:1" : "sandbox")} volume={Volume.Mode}"
            : "not-ready " + string.Join(";", m_Missing);

        readonly System.Collections.Generic.List<string> m_Missing = new System.Collections.Generic.List<string>();

        void Awake()
        {
            if (!SpatialSceneGate.IsSpatialScene())
            {
                // SC01 等老场景里不该出现本组件；静默退出，行为不变。
                enabled = false;
                return;
            }

            Instance = this;
            Resolve();
            Debug.Log("[SP01ROOT] " + Status);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Resolve()
        {
            m_Missing.Clear();

            Stage = transform.parent != null ? transform.parent : transform;
            if (Stage == transform)
                m_Missing.Add("Stage（本组件应挂在 Stage/SP01Root 下）");

            Scale = Stage.GetComponent<ScaleRig>() ?? Stage.GetComponentInChildren<ScaleRig>(true);
            if (Scale == null) m_Missing.Add("Stage/ScaleRig（ScaleRig 组件）");

            Panel = Stage.Find("SpatialPanel");
            if (Panel == null) m_Missing.Add("Stage/SpatialPanel");

            var volumeGo = GameObject.Find("SpatialCamera");
            if (volumeGo != null) Volume = volumeGo.GetComponent<SpatialCamera>();
            if (Volume == null) m_Missing.Add("SpatialCamera（场景根物体 + SpatialCamera 组件）");
            else if (m_Missing.Count == 0 && Object.FindObjectsByType<SpatialCamera>(FindObjectsSortMode.None).Length > 1)
                Debug.LogError("[SP01ROOT] 场景内存在多个 SpatialCamera（官方只允许一个），先报不删。");

            var probeGo = GameObject.Find("SpatialFlowProbe");
            if (probeGo != null) Probe = probeGo.GetComponent<SpatialFlowProbe>();

            if (m_Missing.Count > 0)
                Debug.LogError("[SP01ROOT] 缺件：" + string.Join("；", m_Missing) + "。入口停用，请补齐后再跑。");
        }

        // ——— 四个对外动作（其他组件只调这里）———

        public void EnterSandbox() => Enter(false);

        public void EnterOneToOne() => Enter(true);

        void Enter(bool oneToOne)
        {
            if (Scale == null)
            {
                Debug.LogError("[SP01ROOT] Enter 失败：ScaleRig 缺失。");
                return;
            }
            if (oneToOne) Scale.ApplyInstant(true);
            else Scale.ApplyInstant(false);
            Debug.Log($"[SP01ROOT] enter {(oneToOne ? "1:1" : "sandbox")} stageScale={Stage.lossyScale.x:F3}");
        }

        /// <summary>B2 竖切前只占位：返回 false 表示「还没有录制链路」，不伪造成功。</summary>
        public bool StartTake()
        {
            Debug.LogWarning("[SP01ROOT] StartTake 未接入（B2 竖切任务），本轮不做假成功。");
            return false;
        }

        public bool StopTake()
        {
            Debug.LogWarning("[SP01ROOT] StopTake 未接入（B2 竖切任务），本轮不做假成功。");
            return false;
        }
    }
}
