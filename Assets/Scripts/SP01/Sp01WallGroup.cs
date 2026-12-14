// 导演剖视（Dollhouse / Cutaway）的最小单位：一面遮挡墙的分组与外法线。
//
// 三类可见性分离（审批口径）：
//   Physical —— 墙体 GameObject 永远保持 active，碰撞、导航、阴影、历史镜头一律不动；
//   Observer —— 只改「观察相机」的 culling mask：外侧遮挡墙隐藏，后墙保留；
//   Shot     —— 正式摄影机默认拍完整墙；镜头可显式打开「导演墙面隐藏」。
//
// 为什么用 layer + culling mask 而不是 SetActive(false)：
//   URP 的阴影通道按灯光剔除，墙从观察相机里剔除后仍然照常投影，室内光照不变；
//   而失活会同时打到导航、碰撞、阴影、历史镜头恢复与正式成片输出。

using UnityEngine;

namespace ShotField.SP01
{
    /// <summary>墙面分组槽位：与 ProjectSettings/TagManager.asset 里的 SP01Wall_* layer 一一对应。</summary>
    public enum Sp01WallSlot
    {
        Front = 0,
        Back = 1,
        Left = 2,
        Right = 3,
        Ceiling = 4,
        Awning = 5,
        Other = 6
    }

    [DisallowMultipleComponent]
    public sealed class Sp01WallGroup : MonoBehaviour
    {
        [Tooltip("分组槽位：同槽位的墙一起隐藏")]
        public Sp01WallSlot slot = Sp01WallSlot.Front;

        [Tooltip("外法线（本地空间）：只有朝向观察者一侧才算「挡住视线」")]
        public Vector3 outwardNormal = Vector3.forward;

        [Tooltip("顶面：只在观察者高于它时隐藏（俯视看进去）")]
        public bool isCeiling;

        /// <summary>外法线的世界方向（已归一化）。</summary>
        public Vector3 OutwardWorld
        {
            get
            {
                var n = transform.TransformDirection(outwardNormal);
                return n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.forward;
            }
        }

        /// <summary>本组的可见中心（优先取渲染器包围盒中心，退回自身位置）。</summary>
        public Vector3 CenterWorld
        {
            get
            {
                var r = GetComponentInChildren<Renderer>();
                return r != null ? r.bounds.center : transform.position;
            }
        }

        /// <summary>该槽位对应的 layer 名（TagManager 里已登记，索引 20–26）。</summary>
        public static string LayerNameOf(Sp01WallSlot s)
        {
            switch (s)
            {
                case Sp01WallSlot.Front: return "SP01Wall_Front";
                case Sp01WallSlot.Back: return "SP01Wall_Back";
                case Sp01WallSlot.Left: return "SP01Wall_Left";
                case Sp01WallSlot.Right: return "SP01Wall_Right";
                case Sp01WallSlot.Ceiling: return "SP01Wall_Ceiling";
                case Sp01WallSlot.Awning: return "SP01Wall_Awning";
                default: return "SP01Wall_Other";
            }
        }

        /// <summary>把本物体（含子物体）整体放到本槽位的 layer 上。只改渲染归属，不改物理状态。</summary>
        public void ApplyLayer()
        {
            int layer = LayerMask.NameToLayer(LayerNameOf(slot));
            if (layer < 0) return;
            var all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++) all[i].gameObject.layer = layer;
        }
    }
}
