// 语义色策略（SP01 侧）：演员按人分色、道具按件分色、布景与灯光一律不动。
//
// 为什么需要：现场看的材质要好看（暖光写实），但拍摄机抓到的画面还要能被模型/自动化读懂——
// 两个灰人形在画面里分不出谁是谁。参考主流预演做法：演员用高饱和纯色区分（主演红、对手蓝）。
//
// 边界：只回答「这个渲染器涂什么色」，不做换材质本身（那是 SemanticCapture 的事）；
// 不改现场材质、不写业务状态、不进护照。编号按 pieceId 字典序，保证同一项目每次抓帧颜色一致。

using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    internal static class Sp01SemanticPalette
    {
        static readonly Color[] k_Actors =
        {
            new Color(0.90f, 0.12f, 0.12f),   // 主演：红
            new Color(0.12f, 0.25f, 0.92f),   // 第二位：蓝
            new Color(0.95f, 0.80f, 0.10f),   // 黄
            new Color(0.10f, 0.70f, 0.35f),   // 绿
            new Color(0.60f, 0.25f, 0.85f),   // 紫
        };

        static readonly Color[] k_Props =
        {
            new Color(0.95f, 0.50f, 0.10f),   // 橙
            new Color(0.10f, 0.75f, 0.80f),   // 青
            new Color(0.85f, 0.35f, 0.60f),   // 洋红
            new Color(0.55f, 0.65f, 0.20f),   // 橄榄
        };

        static Dictionary<string, int> s_ActorIndex;
        static Dictionary<string, int> s_PropIndex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Register() { SemanticCapture.Classifier = Classify; }

        static Color? Classify(Renderer r)
        {
            var item = r.GetComponentInParent<Sp01WorldItem>();
            if (item == null) return null;
            string id = item.Id;
            if (string.IsNullOrEmpty(id)) return null;
            if (id.StartsWith("user.actor.")) return k_Actors[Index(ref s_ActorIndex, id, true) % k_Actors.Length];
            if (id.StartsWith("user.prop.")) return k_Props[Index(ref s_PropIndex, id, false) % k_Props.Length];
            return null;
        }

        /// <summary>按 id 字典序稳定编号；集合变了（新增/换人）就整体重建，避免颜色跳号。</summary>
        static int Index(ref Dictionary<string, int> map, string id, bool actor)
        {
            if (map == null || !map.ContainsKey(id)) map = Rebuild(actor);
            return map.TryGetValue(id, out int i) ? i : 0;
        }

        static Dictionary<string, int> Rebuild(bool actor)
        {
            var ids = new List<string>();
            foreach (var w in Object.FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Include))
            {
                if (w == null) continue;
                string id = w.Id;
                if (string.IsNullOrEmpty(id)) continue;
                if (actor ? id.StartsWith("user.actor.") : id.StartsWith("user.prop.")) ids.Add(id);
            }
            ids.Sort(System.StringComparer.Ordinal);
            var map = new Dictionary<string, int>();
            for (int i = 0; i < ids.Count; i++) map[ids[i]] = i;
            return map;
        }
    }
}
