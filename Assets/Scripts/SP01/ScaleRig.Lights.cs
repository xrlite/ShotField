// ScaleRig 的灯强上限（partial）：微型实景里的点光在近距离会被反平方打爆。
//
// 为什么必须有（2026-12-13 模拟器实测）：店面 Set_FiveMao 缩到 0.12 倍摆进沙盘，
// 但灯的距离也跟着缩了 4–6 倍，强度只按线性减半（A fluorescent 4.2→0.6，range 5.5→0.9）。
// 反平方下 I/d² 会放大到几十倍，于是整间店被裁成纯白——用户看到的「死白」不是材质白，
// 是这两盏灯把 0.53 的灰面打到了 1.0 以上。
//
// 口径：单盏灯在最靠近它的景物表面上最多给到 maxLightAtNearestSurface（默认 0.8 线性），
// 超过就压到上限。只降不升，所以永远不会比现在更暗；方向光不参与（没有反平方）。

using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class ScaleRig
    {
        [Header("微型实景灯强上限（反平方近距离打爆防护）")]
        [Tooltip("单盏灯能投到最近景物表面的最大线性亮度；超过 1.0 就会被裁成纯白")]
        public bool clampMiniatureLights = true;
        public float maxLightAtNearestSurface = 0.8f;

        float[] m_LightCap;
        bool m_CapsLogged;

        /// <summary>按「灯到店面包围盒的最近距离」推算每盏灯的亮度上限，并压到上限。</summary>
        void ApplyLightCaps()
        {
            if (!clampMiniatureLights || m_Lights == null || m_Lights.Length == 0) return;
            if (m_LightCap == null || m_LightCap.Length != m_Lights.Length) BuildLightCaps();
            int clamped = 0;
            for (int i = 0; i < m_Lights.Length; i++)
            {
                var l = m_Lights[i];
                if (l == null || l.intensity <= m_LightCap[i]) continue;
                l.intensity = m_LightCap[i];
                clamped++;
            }
            if (clamped > 0 && !m_CapsLogged)
            {
                m_CapsLogged = true;
                Debug.Log($"[SP01] 微型实景灯强压上限 clamped={clamped}/{m_Lights.Length} cap={maxLightAtNearestSurface}");
            }
        }

        void BuildLightCaps()
        {
            m_LightCap = new float[m_Lights.Length];
            var set = stage != null ? stage.Find("Set_FiveMao") : null;
            bool has = false;
            Bounds b = default;
            if (set != null)
                foreach (var r in set.GetComponentsInChildren<Renderer>())
                {
                    if (r == null || !r.enabled) continue;
                    if (!has) { b = r.bounds; has = true; }
                    else b.Encapsulate(r.bounds);
                }
            for (int i = 0; i < m_Lights.Length; i++)
            {
                var l = m_Lights[i];
                if (l == null || l.type == LightType.Directional)
                {
                    m_LightCap[i] = float.MaxValue;
                    continue;
                }
                // 灯在模型内部时 SqrDistance=0，会算出 0 上限把灯直接熄掉；
                // 0.20 m 是这套微缩实景里最小的有意义的照明距离。
                float d = has ? Mathf.Sqrt(b.SqrDistance(l.transform.position)) : 0.25f;
                d = Mathf.Max(0.20f, d);
                m_LightCap[i] = maxLightAtNearestSurface * d * d;
            }
        }
    }
}
