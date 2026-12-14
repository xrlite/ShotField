// 1:1 接地阴影预算：按物件尺寸关掉小物件的 SpatialAdapterGroundingShadow。
//
// 为什么需要（2026-12-12 实测）：
//   场景里一共 276 个 SpatialAdapterGroundingShadow，沙盘态只有 1 个在用（Stage/Floor），
//   另有 266 个挂在 Stage/EnvStore 上——1:1 一开就全部注册到 SpatialAdapterRuntime（实测 257 个活动）。
//   官方口径是「尽量用接地阴影代替实时阴影」，但没有给数量上限；257 个 marker 同步本身就是负载。
//   小物件（瓶、罐、硬币级）的接地阴影在 1:1 真人尺度下几乎看不见，属于可以省掉的部分。
//
// 边界：只改接地阴影 marker 的 enabled（官方语义：禁用即反注册），不改渲染器、不改材质、不动场景资产。
//   退出 1:1 时全部还原。阈值是 public 字段，导演要更省的就把 minSize 调大。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01GroundingBudget : MonoBehaviour
    {
        [Tooltip("1:1 里包围盒最大边小于这个值（米）的物件不挂接地阴影")]
        public float minSize = 0.35f;

        [Tooltip("沙盘态只有 1 个接地阴影在用，默认不处理")]
        public bool applyInSandbox = false;

        [Tooltip("每次切换把实际关掉的数量打进 Console")]
        public bool logResult = true;

        ScaleRig m_Rig;
        bool m_Init;
        bool m_LastOne;
        readonly List<Behaviour> m_Disabled = new List<Behaviour>();

        /// <summary>自挂载：不改任何既有文件的 Awake，避免把 Sp01World 顶过 200 行红线。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (FindAnyObjectByType<Sp01GroundingBudget>() != null) return;
            new GameObject("[Sp01GroundingBudget]").AddComponent<Sp01GroundingBudget>();
        }

        void Update()
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<ScaleRig>();
            if (m_Rig == null) return;
            bool one = m_Rig.IsOneToOne;
            if (m_Init && one == m_LastOne) return;
            m_Init = true;
            m_LastOne = one;

            Restore();
            if (one || applyInSandbox) Apply();
        }

        void Apply()
        {
            var all = FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
            int total = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var go = all[i].gameObject;
                var comps = go.GetComponents<Component>();
                for (int c = 0; c < comps.Length; c++)
                {
                    if (comps[c] == null || comps[c].GetType().Name != "SpatialAdapterGroundingShadow") continue;
                    var marker = comps[c] as Behaviour;
                    if (marker == null) continue;
                    total++;
                    if (!marker.enabled) continue;
                    var r = go.GetComponentInChildren<Renderer>();
                    float max = 0f;
                    if (r != null) max = Mathf.Max(r.bounds.size.x, Mathf.Max(r.bounds.size.y, r.bounds.size.z));
                    if (max < minSize) { marker.enabled = false; m_Disabled.Add(marker); }
                }
            }
            if (logResult)
                Debug.Log("[SP01GS] 接地阴影：活动 " + total + "，按 minSize=" + minSize.ToString("F2") + "m 关掉 " + m_Disabled.Count);
        }

        void Restore()
        {
            for (int i = 0; i < m_Disabled.Count; i++)
                if (m_Disabled[i] != null) m_Disabled[i].enabled = true;
            m_Disabled.Clear();
        }

        void OnDestroy() { Restore(); }
    }
}
