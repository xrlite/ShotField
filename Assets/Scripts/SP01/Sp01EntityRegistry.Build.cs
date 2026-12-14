// 实体身份注册表的构建层（partial）：只负责把场景扫成一张表，不做位姿运算。
//
// 构建顺序有讲究：先标记（真身）→ 再桌面件（沙盘）→ 再克隆体（镜像）→ 最后机位。
// 后一步只补视图或别名，不会覆盖前一步已经确认的 authority。
using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;
namespace ShotField.SP01
{
    public static partial class Sp01EntityRegistry
    {
        /// <summary>重建全表。运行期物件会增删，每次发布或查询前重建，成本只在拖放/日志频率。</summary>
        public static void Rebuild()
        {
            _all.Clear();
            _byId.Clear();
            _duplicates = 0;
            _stage = FindStage();
            BuildFromMarkers();
            BuildFromPieces();
            LinkProxyViews();
            BuildFromCameras();
        }
        static void BuildFromMarkers()
        {
            var markers = UnityEngine.Object.FindObjectsByType<SemanticMarker>(
                FindObjectsInactive.Include);
            for (int i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                if (m == null || string.IsNullOrEmpty(m.markerId)) continue;
                if (UnderLegacyCast(m.transform)) continue; // 停用旧演员容器（含其子节点标记）不算实体
                var kind = m.kind == SemanticMarker.Kind.ActorPrimary || m.kind == SemanticMarker.Kind.ActorSecondary
                    ? Sp01EntityKind.Actor
                    : Sp01EntityKind.Prop;
                var e = Ensure(IdForMarker(m), kind);
                e.markerBacked = true;
                AddAlias(e, m.markerId);
                AddView(e, m.transform, authority: true);
            }
        }
        static void BuildFromPieces()
        {
            var pieces = UnityEngine.Object.FindObjectsByType<Sp01Piece>(
                FindObjectsInactive.Include);
            for (int i = 0; i < pieces.Length; i++)
            {
                var p = pieces[i];
                if (p == null || string.IsNullOrEmpty(p.pieceId)) continue;
                if (p.pieceId.StartsWith("ACT_") || p.pieceId.StartsWith("TRK_")) continue;
                if (p.pieceId.StartsWith("WIN_")) continue;
                if (p.pieceId.StartsWith("user.", StringComparison.Ordinal))
                {
                    var kind = p.pieceId.StartsWith("user.actor.", StringComparison.Ordinal)
                        ? Sp01EntityKind.Actor : Sp01EntityKind.Prop;
                    AddView(Ensure(p.pieceId, kind), p.transform, authority: true);
                    continue;
                }
                if (p.pieceId.StartsWith("CAM_SP01")) continue;
                if (p.pieceId.StartsWith("LIGHT_")) continue; // 工作台给灯补的命中体，不是道具实体
                var e = Ensure("prop." + Suffix(p.pieceId), Sp01EntityKind.Prop);
                AddAlias(e, p.pieceId);
                bool asAuthority = e.authority == null && !e.markerBacked;
                AddView(e, p.transform, asAuthority);
            }
        }
        static void LinkProxyViews()
        {
            var all = UnityEngine.Object.FindObjectsByType<Transform>(
                FindObjectsInactive.Include);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null) continue;
                string raw = null; const string mp = "PropMirror_", tp = "TabletopProxy_";
                if (t.name.StartsWith(mp, StringComparison.Ordinal)) raw = t.name.Substring(mp.Length);
                else if (t.name.StartsWith(tp, StringComparison.Ordinal)) raw = t.name.Substring(tp.Length);
                if (string.IsNullOrEmpty(raw)) continue;
                var e = FindByAlias(raw);
                if (e == null)
                {
                    e = Ensure("prop." + Suffix(raw), Sp01EntityKind.Prop);
                    AddAlias(e, raw);
                }
                AddView(e, t, authority: false);
            }
        }
        static void BuildFromCameras()
        {
            var cams = UnityEngine.Object.FindObjectsByType<UnityEngine.Camera>(
                FindObjectsInactive.Include);
            for (int i = 0; i < cams.Length; i++)
            {
                var c = cams[i];
                if (c == null || c.name != "SP01ShotCam") continue; // 观察者相机与别的片场相机不算机位实体
                var e = Ensure("cam.shot", Sp01EntityKind.Camera);
                AddAlias(e, c.name);
                AddView(e, c.transform, authority: true);
            }
        }
        // ── 小工具 ──────────────────────────────────────────────
        static Sp01Entity Ensure(string id, Sp01EntityKind kind)
        {
            if (_byId.TryGetValue(id, out var e)) return e;
            e = new Sp01Entity { id = id, kind = kind };
            _byId[id] = e;
            _all.Add(e);
            return e;
        }
        static void AddAlias(Sp01Entity e, string alias)
        {
            if (string.IsNullOrEmpty(alias)) return;
            for (int i = 0; i < e.aliases.Count; i++)
                if (string.Equals(e.aliases[i], alias, StringComparison.OrdinalIgnoreCase)) return;
            e.aliases.Add(alias);
        }
        static void AddView(Sp01Entity e, Transform t, bool authority)
        {
            if (t == null) return;
            for (int i = 0; i < e.views.Count; i++)
            {
                if (e.views[i] != t) continue;
                if (authority && e.authority == null) e.authority = t;
                return;
            }
            e.views.Add(t);
            if (authority)
            {
                if (e.authority == null) e.authority = t;
                else if (e.authority != t) _duplicates++; // 两个不同对象都自称真身，才算重名事故
            }
            else if (e.mirror == null) e.mirror = t;
        }
        static Sp01Entity FindByAlias(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            for (int i = 0; i < _all.Count; i++)
            {
                var list = _all[i].aliases;
                for (int j = 0; j < list.Count; j++)
                    if (string.Equals(list[j], raw, StringComparison.OrdinalIgnoreCase)) return _all[i];
            }
            return null;
        }
        static bool AnyActive(Sp01Entity e)
        {
            for (int i = 0; i < e.views.Count; i++)
                if (e.views[i] != null && e.views[i].gameObject.activeInHierarchy) return true;
            return false;
        }
        /// <summary>旧塑料小人演员容器（阶段1 已停用）下的标记一律跳过，否则与写实演员重名。</summary>
        static bool UnderLegacyCast(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name == "SP01Cast" || p.name == "Cast_Red_Protagonist") return true;
            return false;
        }
        static string KindName(Sp01EntityKind k) => k == Sp01EntityKind.Actor ? "actor" : k == Sp01EntityKind.Camera ? "camera" : k == Sp01EntityKind.Tool ? "tool" : "prop";
        static string IdForMarker(SemanticMarker m)
        {
            switch (m.kind)
            {
                case SemanticMarker.Kind.ActorPrimary: return "actor.lead";
                case SemanticMarker.Kind.ActorSecondary: return "actor." + Suffix(m.markerId);
                case SemanticMarker.Kind.Environment: return "env." + Suffix(m.markerId);
                default: return "prop." + Suffix(m.markerId);
            }
        }
        /// <summary>取最后一段并转 snake：convenience-store.RainFoodBag → rain_food_bag。</summary>
        static string Suffix(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "unknown";
            int dot = raw.LastIndexOf('.');
            if (dot >= 0 && dot < raw.Length - 1) raw = raw.Substring(dot + 1);
            if (raw.StartsWith("Cast_", StringComparison.OrdinalIgnoreCase)) raw = raw.Substring(5);
            var sb = new System.Text.StringBuilder(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsUpper(c) && i > 0 && char.IsLower(raw[i - 1])) sb.Append('_');
                if (c == '-' || c == ' ' || c == '.') sb.Append('_');
                else sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }
        static Transform FindStage()
        {
            var go = GameObject.Find("Stage");
            return go != null ? go.transform : null;
        }
    }
}
