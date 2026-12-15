// 语义色抓帧：拍摄机抓帧 / 导出期间，把「谁是谁」用高饱和纯色标出来，抓完原样还原。
//
// 为什么单独放在 Core：导出程序集（ShotField.Export）看不到 SP01，SP01 也要用同一套；
// 真正「哪个渲染器涂什么色」的策略由上层通过 Classifier 注册，这里只负责换与还原。
//
// 边界：只在 Begin()/End() 之间改 sharedMaterials，不写任何业务状态、不进护照、不改现场观感
//（现场看到的永远是原材质；只有相机抓到的画面才是语义色）。
// 换材质期间不能抛异常给调用方：调用方必须 try/finally 调 End()。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    public static class SemanticCapture
    {
        /// <summary>总开关。默认关：成片要好看时不开，给模型/自动化看时开。</summary>
        public static bool Enabled;

        /// <summary>分类策略：返回 null 表示这个渲染器保持原样。</summary>
        public static Func<Renderer, Color?> Classifier;

        /// <summary>最近一次 Begin() 实际换色的渲染器数（取证用：确认导出/抓帧确实走了语义色）。</summary>
        public static int LastSwapped { get; private set; }

        static readonly List<Renderer> s_Targets = new List<Renderer>();
        static readonly List<Material[]> s_Prev = new List<Material[]>();
        static readonly Dictionary<int, Material> s_Mats = new Dictionary<int, Material>();
        static Shader s_Shader;
        static bool s_Active;

        /// <summary>换上语义色；返回是否真的换了至少一个渲染器。</summary>
        public static bool Begin()
        {
            if (!Enabled || Classifier == null || s_Active) return false;
            s_Active = true;
            s_Targets.Clear();
            s_Prev.Clear();
            LastSwapped = 0;
            var all = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                var r = all[i];
                if (r == null || !r.enabled || r.forceRenderingOff) continue;
                Color? c;
                try { c = Classifier(r); }
                catch { continue; }
                if (c == null) continue;
                var m = MaterialFor(c.Value);
                if (m == null) continue;
                var prev = r.sharedMaterials;
                var next = new Material[Mathf.Max(1, prev.Length)];
                for (int k = 0; k < next.Length; k++) next[k] = m;
                s_Targets.Add(r);
                s_Prev.Add(prev);
                r.sharedMaterials = next;
                LastSwapped++;
            }
            return s_Targets.Count > 0;
        }

        /// <summary>还原现场材质。幂等，未 Begin 过时什么也不做。</summary>
        public static void End()
        {
            if (!s_Active) return;
            s_Active = false;
            for (int i = s_Targets.Count - 1; i >= 0; i--)
            {
                var r = s_Targets[i];
                if (r != null) r.sharedMaterials = s_Prev[i];
            }
            s_Targets.Clear();
            s_Prev.Clear();
        }

        static Material MaterialFor(Color c)
        {
            if (s_Shader == null)
                s_Shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (s_Shader == null) return null;
            int key = ((Color32)c).GetHashCode();
            if (s_Mats.TryGetValue(key, out var cached) && cached != null) return cached;
            var m = new Material(s_Shader)
            {
                name = "Semantic_" + ColorUtility.ToHtmlStringRGB(c),
                hideFlags = HideFlags.HideAndDontSave
            };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            s_Mats[key] = m;
            return m;
        }
    }
}
