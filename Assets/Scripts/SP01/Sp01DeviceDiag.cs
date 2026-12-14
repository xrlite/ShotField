// 设备端布局诊断：把卡与审片条的世界矩形、屏幕矩形和后端资源登记数打出来。
// 只在设备上打，且只在审片布局第一次建画面时打一次；用来判断「界面没出来」是摆放问题还是渲染问题。

using System.Text;
using ByteDance.PICO.SpatialAdapter;
using UnityEngine;

namespace ShotField.SP01
{
    internal static class Sp01DeviceDiag
    {
        public static void Dump(RectTransform cardRoot, Transform still)
        {
            if (!Application.isMobilePlatform) return;
            var cam = Camera.main;
            if (cam == null) return;
            var sb = new StringBuilder("[SP01DIAG]");
            var rt = SpatialAdapterRuntime.Instance;
            if (rt != null && rt.resourceData != null)
                sb.Append(" prefabs=").Append(rt.resourceData.PrefabLookUps.Count)
                  .Append(" mats=").Append(rt.resourceData.MaterialLookUps.Count);
            sb.Append(" head=").Append(V(cam.transform.position));
            var proxy = Sp01UiAnchor.Of(cam);
            if (proxy != null) sb.Append(" proxy=").Append(V(proxy.position));
            if (cardRoot != null) Rect(sb, cam, "card", cardRoot);
            var bar = Object.FindAnyObjectByType<Sp01ReviewBar>();
            if (bar != null && bar.Root != null) sb.Append(" bar=").Append(V(bar.Root.position));
            if (still != null) sb.Append(" still=").Append(V(still.position));
            Debug.Log(sb.ToString());
        }

        static void Rect(StringBuilder sb, Camera cam, string tag, RectTransform rt)
        {
            var r = rt.rect;
            sb.Append(' ').Append(tag).Append("=w").Append((r.width * rt.lossyScale.x).ToString("F2"))
              .Append("x").Append((r.height * rt.lossyScale.y).ToString("F2"));
            float[] xs = { r.xMin, r.xMax };
            float[] ys = { r.yMin, r.yMax };
            for (int i = 0; i < 2; i++)
            {
                var sp = cam.WorldToScreenPoint(rt.TransformPoint(new Vector3(xs[i], ys[i], 0f)));
                sb.Append(" s").Append(i).Append('=').Append(Mathf.RoundToInt(sp.x)).Append(',').Append(Mathf.RoundToInt(sp.y));
            }
        }

        static string V(Vector3 p) => p.x.ToString("F2") + "," + p.y.ToString("F2") + "," + p.z.ToString("F2");
    }
}
