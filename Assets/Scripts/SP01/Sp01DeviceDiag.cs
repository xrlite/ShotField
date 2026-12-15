// 设备端布局诊断：把卡与审片条的世界矩形、屏幕矩形和后端资源登记数打出来。
// 只在设备上打，且只在审片布局第一次建画面时打一次；用来判断「界面没出来」是摆放问题还是渲染问题。

using System.Text;
using ByteDance.PICO.SpatialAdapter;
using UnityEngine;

namespace ShotField.SP01
{
    internal static class Sp01DeviceDiag
    {
        static int s_NotRegistered, s_Invalid;
        static readonly string[] s_Samples = new string[4];
        static int s_SampleCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            if (!Application.isMobilePlatform) return;
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
        }

        // SDK 的失败都是「打一条 error 就再也不管」，这里只计数 + 留前几条样本，体检时一次打出来。
        static void OnLog(string condition, string stack, LogType type)
        {
            if (string.IsNullOrEmpty(condition)) return;
            bool nr = condition.Contains("not registered");
            bool inv = condition.Contains("INVALID_OBJECT");
            if (!nr && !inv) return;
            if (nr) s_NotRegistered++; else s_Invalid++;
            if (s_SampleCount < s_Samples.Length)
            {
                s_Samples[s_SampleCount++] = (nr ? "NR " : "INV ") + condition;
            }
        }

        /// <summary>冷启动后的登记体检：文字 / 垫片各有多少、其中多少已被 SDK 登记，外加 SDK 侧错误计数。</summary>
        public static void Summary()
        {
            if (!Application.isMobilePlatform) return;
            int labels = 0, natives = 0, labelReg = 0, pads = 0, padReg = 0;
            var all = Object.FindObjectsByType<Sp01NativeLabel>(FindObjectsInactive.Include);
            for (int i = 0; i < all.Length; i++)
            {
                labels++;
                if (all[i].HasNative) natives++;
                if (Sp01DeviceRegister.IsRegistered(all[i].gameObject)) labelReg++;
            }
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
            for (int i = 0; i < renderers.Length; i++)
            {
                var go = renderers[i].gameObject;
                if (!go.name.StartsWith("Hit_")) continue;
                pads++;
                if (Sp01DeviceRegister.IsRegistered(go)) padReg++;
            }
            var sb = new StringBuilder("[SP01DIAG2]");
            sb.Append(" labels=").Append(labels).Append(" native=").Append(natives).Append(" labelReg=").Append(labelReg)
              .Append(" pads=").Append(pads).Append(" padReg=").Append(padReg)
              .Append(" matPending=").Append(Sp01DeviceMaterial.PendingCount)
              .Append(" sdkNotRegistered=").Append(s_NotRegistered).Append(" sdkInvalid=").Append(s_Invalid)
              .Append(" rt=").Append(SpatialAdapterRuntime.Instance != null);
            for (int i = 0; i < s_SampleCount; i++) sb.Append(" | ").Append(s_Samples[i]);
            Debug.Log(sb.ToString());
        }

        /// <summary>镜头前有哪些渲染器（设备端取证用）：用来定位「挡住界面的那块大板」到底是哪个物体。</summary>
        public static void Near(Camera cam, float radius)
        {
            if (!Application.isMobilePlatform || cam == null) return;
            var sb = new StringBuilder("[SP01NEAR] cam=").Append(V(cam.transform.position))
                      .Append(" fwd=").Append(V(cam.transform.forward)).Append(" r=").Append(radius.ToString("F1"));
            var all = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);
            int n = 0;
            for (int i = 0; i < all.Length && n < 24; i++)
            {
                var r = all[i];
                if (r == null || !r.enabled) continue;
                var b = r.bounds;
                float d = Vector3.Distance(b.center, cam.transform.position);
                if (d > radius + b.extents.magnitude) continue;
                var sp = cam.WorldToScreenPoint(b.center);
                if (sp.z <= 0f) continue;
                var mat = r.sharedMaterial;
                sb.Append(" | ").Append(r.name).Append('<').Append(r.transform.parent != null ? r.transform.parent.name : "")
                  .Append("> d=").Append(d.ToString("F2"))
                  .Append(" size=").Append(b.size.x.ToString("F2")).Append('x').Append(b.size.y.ToString("F2")).Append('x').Append(b.size.z.ToString("F2"))
                  .Append(" scr=").Append(Mathf.RoundToInt(sp.x)).Append(',').Append(Mathf.RoundToInt(sp.y))
                  .Append(" mat=").Append(mat != null ? mat.name : "null");
                n++;
            }
            sb.Append(" | total=").Append(all.Length).Append(" shown=").Append(n);
            Debug.Log(sb.ToString());
        }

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
