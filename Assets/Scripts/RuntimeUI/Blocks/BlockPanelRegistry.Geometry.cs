using System.Text;
using UnityEngine;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// B4 判据回读：把「卡相对头显的仰角」算成度数，供 MCP execute_code 直接取数。
    /// 单独成文件是为了让 BlockPanelRegistry.cs 守住 200 行预算；不参与布局计算。
    /// 口径：水平距离 d 取 xz 平面距离；角度 = atan(dy / d)，向上为正。
    /// </summary>
    public sealed partial class BlockPanelRegistry
    {
        /// <summary>逐卡输出：距离、卡顶/卡心/卡底、机位行（卡内 +78 px）、标题栏中心仰角。</summary>
        public string GeometryReport()
        {
            if (headAnchor == null || _slots.Count == 0) return "no-slots";
            var sb = new StringBuilder();
            Vector3 eye = headAnchor.position;
            foreach (var slot in _slots)
            {
                var rt = slot.transform as RectTransform;
                float sy = slot.transform.lossyScale.y;
                float halfH = rt != null ? rt.rect.height * sy * 0.5f : 0.28f;
                Vector3 p = slot.transform.position;
                float d = Vector2.Distance(new Vector2(eye.x, eye.z), new Vector2(p.x, p.z));
                if (d < 0.01f) { sb.Append(slot.Id).Append(":d<0.01; "); continue; }
                float top = Mathf.Atan2(p.y + halfH - eye.y, d) * Mathf.Rad2Deg;
                float mid = Mathf.Atan2(p.y - eye.y, d) * Mathf.Rad2Deg;
                float bottom = Mathf.Atan2(p.y - halfH - eye.y, d) * Mathf.Rad2Deg;
                float row0 = Mathf.Atan2(p.y + 78f * sy - eye.y, d) * Mathf.Rad2Deg;
                float title = Mathf.Atan2(p.y + halfH - 30f * sy - eye.y, d) * Mathf.Rad2Deg;
                sb.Append($"{slot.Id}:d={d:F3} top={top:F1} mid={mid:F1} bottom={bottom:F1} row0={row0:F1} title={title:F1}; ");
            }
            return sb.ToString();
        }

        /// <summary>
        /// 垂直舒适带的**双向**反解（判据不改，只是保证实现永远落在带内）：
        ///   下沿 bottom = atan((drop + halfH)/d) ≥ −maxDownDeg ⇒ drop ≤ tan(maxDownDeg)·d − halfH
        ///   上沿 top    = atan((halfH − drop)/d) ≤ +maxUpDeg   ⇒ drop ≥ halfH − tan(maxUpDeg)·d
        /// 三卡各给一条区间，取交集（ceil 取最小、floor 取最大）→ 一次钳制同时守住三张卡。
        /// 若某段时间卡离眼过近导致 floor &gt; ceil，退化为 ceil（先保证不撞下沿，上沿随之失真，
        /// 那是几何本身不成立，不是钳制失效）。
        /// </summary>
        public void ComfortDropBand(out float floor, out float ceil, float maxDownDeg = 20f, float maxUpDeg = 10f)
        {
            float tanDown = Mathf.Tan(maxDownDeg * Mathf.Deg2Rad);
            float tanUp = Mathf.Tan(maxUpDeg * Mathf.Deg2Rad);
            float lo = 0f, hi = float.MaxValue;
            if (headAnchor != null && _slots.Count > 0)
            {
                foreach (var slot in _slots)
                {
                    var rt = slot.transform as RectTransform;
                    float halfH = rt != null ? rt.rect.height * slot.transform.lossyScale.y * 0.5f : 0.28f;
                    Vector3 p = slot.transform.position;
                    float d = Vector2.Distance(new Vector2(headAnchor.position.x, headAnchor.position.z),
                                               new Vector2(p.x, p.z));
                    if (d < 0.01f) continue;
                    hi = Mathf.Min(hi, tanDown * d - halfH);
                    lo = Mathf.Max(lo, halfH - tanUp * d);
                }
            }
            if (hi == float.MaxValue) { hi = tanDown * 1.05f - 0.28f; lo = 0.28f - tanUp * 1.05f; }
            ceil = Mathf.Max(0f, hi);
            floor = Mathf.Clamp(lo, 0f, ceil);
        }

        /// <summary>把下沉量钳进舒适带；三卡未开时按 timeline 默认档（d=1.05 / halfH=0.28）兜底。</summary>
        public float ClampDropToComfortBand(float desiredDrop, float maxDownDeg = 20f, float maxUpDeg = 10f)
        {
            ComfortDropBand(out float floor, out float ceil, maxDownDeg, maxUpDeg);
            return Mathf.Clamp(desiredDrop, floor, ceil);
        }
    }
}
