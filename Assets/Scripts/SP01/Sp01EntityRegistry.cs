// 实体身份注册表（门面）：把演员 / 道具 / 机位收口成「一个实体一个 id、一个基准」。
//
// 为什么必须在这一层收口：
//   现状同一件东西在四条链上各有名字——SemanticMarker.markerId、Sp01Piece.pieceId、
//   克隆体的 PropMirror_ / TabletopProxy_ 前缀、护照里的 shotId。名字之间靠字符串猜，
//   于是沙盘与 1:1 是两份互不相认的物体，落盘也各写各的。
//
// 口径（2026-12-11 人拍板）：
//   主键 = 语义 id（actor.lead / prop.rain_food_bag / cam.shot）；
//   旧名（markerId / pieceId / 克隆体名）一律作别名，保留兼容，不再新增命名规则。
//   基准 = 沙盘米（Stage.localScale = BaseScale 时的世界坐标）。相机轨迹本来就按这个基准存，
//   道具此前存 Stage 本地坐标，两者语义不同——现在统一从这里换算。
//
// 边界：只读场景、只写 UnifiedProjectState，不移动任何物体（移动仍由各输入层负责）。
// 构建规则在 Sp01EntityRegistry.Build.cs。

using System;
using System.Collections.Generic;
using System.Text;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public enum Sp01EntityKind { Actor, Prop, Camera, Tool }

    public sealed class Sp01Entity
    {
        public string id;
        public Sp01EntityKind kind;
        public readonly List<string> aliases = new List<string>();
        public readonly List<Transform> views = new List<Transform>();
        public Transform authority;
        public Transform mirror;
        public bool markerBacked;

        public string Alias => aliases.Count > 0 ? aliases[0] : id;
        public bool HasAuthority => authority != null;
        public bool HasMirror => mirror != null;
        public Transform Anchor => authority != null ? authority : (mirror != null ? mirror : (views.Count > 0 ? views[0] : null));
    }

    public static partial class Sp01EntityRegistry
    {
        public const float BaseScale = 1.25f;

        static readonly List<Sp01Entity> _all = new List<Sp01Entity>();
        static readonly Dictionary<string, Sp01Entity> _byId =
            new Dictionary<string, Sp01Entity>(StringComparer.OrdinalIgnoreCase);
        static Transform _stage;
        static int _duplicates;

        public static IReadOnlyList<Sp01Entity> All { get { Rebuild(); return _all; } }
        public static Transform Stage { get { if (_stage == null) _stage = FindStage(); return _stage; } }
        public static int Count { get { Rebuild(); return _all.Count; } }
        public static int DuplicateCount { get { Rebuild(); return _duplicates; } }

        public static Sp01Entity Resolve(string anyId)
        {
            if (string.IsNullOrEmpty(anyId)) return null;
            Rebuild();
            if (_byId.TryGetValue(anyId, out var e)) return e;
            for (int i = 0; i < _all.Count; i++)
            {
                var list = _all[i].aliases;
                for (int j = 0; j < list.Count; j++)
                    if (string.Equals(list[j], anyId, StringComparison.OrdinalIgnoreCase)) return _all[i];
            }
            return null;
        }

        /// <summary>沙盘基准（米）：Stage 缩放到 BaseScale 时的世界坐标。</summary>
        public static Vector3 ToBase(Vector3 world)
        {
            var stage = Stage;
            if (stage == null) return world;
            float s = Mathf.Max(0.0001f, stage.localScale.x);
            return stage.InverseTransformPoint(world) * (s / BaseScale);
        }

        public static Vector3 FromBase(Vector3 basePos)
        {
            var stage = Stage;
            if (stage == null) return basePos;
            float s = Mathf.Max(0.0001f, stage.localScale.x);
            return stage.TransformPoint(basePos * (BaseScale / s));
        }

        public static Quaternion BaseRotation(Transform t)
        {
            var stage = Stage;
            return stage == null ? t.rotation : Quaternion.Inverse(stage.rotation) * t.rotation;
        }

        /// <summary>把同一实体的全部视图摆到基准位姿。source 视图自身跳过（避免抓取回弹）。</summary>
        public static bool ApplyBasePose(string anyId, Vector3 basePos, float yawDeg, Transform source = null)
        {
            var e = Resolve(anyId);
            if (e == null) return false;
            var stage = Stage;
            Vector3 world = FromBase(basePos);
            Quaternion rot = (stage != null ? stage.rotation : Quaternion.identity) * Quaternion.Euler(0f, yawDeg, 0f);
            for (int i = 0; i < e.views.Count; i++)
            {
                var v = e.views[i];
                if (v == null || v == source) continue;
                v.SetPositionAndRotation(world, rot);
            }
            return true;
        }

        /// <summary>把所有实体推进权威项目状态；返回写入条数。</summary>
        public static int Publish(UnifiedProjectState state, string reason = "entity-publish")
        {
            Rebuild();
            if (state == null) return 0;
            int n = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                var e = _all[i];
                var t = e.Anchor;
                if (t == null) continue;
                state.UpsertEntity(e.id, KindName(e.kind), ToBase(t.position), BaseRotation(t),
                    Vector3.one, AnyActive(e));
                n++;
            }
            if (n > 0) state.BumpSceneRevision(null, reason);
            return n;
        }

        /// <summary>人可读体检：总数、重名、只有单侧身体的实体。用于 Play Mode 取证。</summary>
        public static string Report()
        {
            Rebuild();
            var sb = new StringBuilder();
            int onlyAuthority = 0, onlyMirror = 0, both = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                var e = _all[i];
                if (e.HasAuthority && e.HasMirror) both++;
                else if (e.HasAuthority) onlyAuthority++;
                else if (e.HasMirror) onlyMirror++;
            }
            sb.AppendLine(string.Format("entities={0} duplicates={1} both={2} authorityOnly={3} mirrorOnly={4}",
                _all.Count, _duplicates, both, onlyAuthority, onlyMirror));
            for (int i = 0; i < _all.Count; i++)
            {
                var e = _all[i];
                sb.AppendLine(string.Format("{0} | kind={1} | alias={2} | authority={3} | mirror={4} | views={5}",
                    e.id, e.kind, string.Join(",", e.aliases.ToArray()),
                    e.HasAuthority ? e.authority.name : "-",
                    e.HasMirror ? e.mirror.name : "-", e.views.Count));
            }
            return sb.ToString();
        }

        /// <summary>统一解析主演：先走注册表 actor.lead，再依次兜底片场唯一演员与旧沙盘演员。</summary>
        public static Transform FindLeadActor(Transform stage = null)
        {
            var e = Resolve("actor.lead");
            if (e != null && e.Anchor != null && e.Anchor.gameObject.activeInHierarchy) return e.Anchor;
            var root = stage != null ? stage : Stage;
            var unified = root != null ? root.Find("Set_FiveMao/Cast/LinMo") : GameObject.Find("Stage/Set_FiveMao/Cast/LinMo")?.transform;
            if (unified != null && unified.gameObject.activeInHierarchy) return unified;
            var legacy = root != null ? root.Find("SP01Cast/Cast_Red_Protagonist") : GameObject.Find("Stage/SP01Cast/Cast_Red_Protagonist")?.transform;
            // 老副本一律要求「在场」才算数：1:1 里 Set_FiveMao 整棵是关的，
            // 旧版会把停用的 Cast_Red_Protagonist 当主演返回，机位就按一个看不见的幽灵算，
            // 实测 1:1 画面钉在空墙 + 三根黑框上（不是取景问题，是锚点指错了人）。
            if (legacy != null && legacy.gameObject.activeInHierarchy) return legacy;
            return unified != null && unified.gameObject.activeInHierarchy ? unified : null;
        }
    }
}
