// UI 不可见定位取证：打印引导卡/工具列子树每个 Renderer 的完整渲染状态，
// 与场景预存可见物对比，判断是「动态物体未被空间相机同步」还是材质/layer/bounds 异常。
// 只打印，不改任何状态。

using System.Text;
using ByteDance.PICO.SpatialAdapter;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01DiagRunner
    {
        void DumpUi(string tag)
        {
            var sb = new StringBuilder(4096);

            var cams = Object.FindObjectsByType<UnityEngine.Camera>(FindObjectsInactive.Include);
            sb.AppendLine($"[SP01UIDIAG {tag}] cameras={cams.Length}");
            foreach (var c in cams)
                sb.AppendLine($"[SP01UIDIAG {tag}] cam={c.name} mask=0x{c.cullingMask:X8} enabled={c.enabled}"
                    + $" active={c.gameObject.activeInHierarchy} depth={c.depth}"
                    + $" target={(c.targetTexture == null ? "screen" : c.targetTexture.name)} pos={c.transform.position:F3}");

            var volGo = GameObject.Find("SpatialCamera");
            var vol = volGo != null ? volGo.GetComponent<SpatialCamera>() : null;
            if (vol != null)
                sb.AppendLine($"[SP01UIDIAG {tag}] volume pos={vol.transform.position:F3} dim={vol.Dimensions} mode={vol.Mode}");
            else
                sb.AppendLine($"[SP01UIDIAG {tag}] volume=NOT-FOUND");

            DumpSubtree(sb, tag, "guide", GameObject.Find("[Sp01Guide]"), vol);
            DumpSubtree(sb, tag, "rail", GameObject.Find("Sp01ToolRail"), vol);

            // 对比基线：场景预存、确定可见的店面 Renderer。
            var stage = GameObject.Find("Stage");
            var set = stage != null ? stage.transform.Find("Set_FiveMao") : null;
            var refR = set != null ? set.GetComponentInChildren<Renderer>(true) : null;
            if (refR != null)
            {
                var m = refR.sharedMaterial;
                sb.AppendLine($"[SP01UIDIAG {tag}] REF {refR.name} layer={refR.gameObject.layer}"
                    + $" shader={(m == null ? "null" : m.shader.name)} queue={(m == null ? -1 : m.renderQueue)}"
                    + $" enabled={refR.enabled} active={refR.gameObject.activeInHierarchy}"
                    + $" bounds={refR.bounds.center:F2}/{refR.bounds.size:F2} inVol={InVolume(refR.bounds.center, vol)}");
            }
            else sb.AppendLine($"[SP01UIDIAG {tag}] REF=NOT-FOUND");

            Debug.Log(sb.ToString());
        }

        static void DumpSubtree(StringBuilder sb, string tag, string label, GameObject root, SpatialCamera vol)
        {
            if (root == null) { sb.AppendLine($"[SP01UIDIAG {tag}] {label}=NOT-FOUND"); return; }
            var rs = root.GetComponentsInChildren<Renderer>(true);
            sb.AppendLine($"[SP01UIDIAG {tag}] {label} root={root.name} active={root.activeInHierarchy}"
                + $" layer={root.layer} renderers={rs.Length} pos={root.transform.position:F3}");
            int n = 0;
            foreach (var r in rs)
            {
                var m = r.sharedMaterial;
                sb.AppendLine($"[SP01UIDIAG {tag}] {label}#{n} {r.name} en={r.enabled} act={r.gameObject.activeInHierarchy}"
                    + $" layer={r.gameObject.layer} shader={(m == null ? "null" : m.shader.name)}"
                    + $" queue={(m == null ? -1 : m.renderQueue)} sortL={r.sortingLayerName} sortO={r.sortingOrder}"
                    + $" bounds={r.bounds.center:F2}/{r.bounds.size:F2} inVol={InVolume(r.bounds.center, vol)}");
                if (++n >= 24) break;
            }
        }

        static bool InVolume(Vector3 p, SpatialCamera vol)
        {
            if (vol == null) return true;
            var c = vol.transform.position;
            var half = vol.Dimensions * 0.5f;
            return Mathf.Abs(p.x - c.x) <= half.x
                && Mathf.Abs(p.y - c.y) <= half.y
                && Mathf.Abs(p.z - c.z) <= half.z;
        }
    }
}
