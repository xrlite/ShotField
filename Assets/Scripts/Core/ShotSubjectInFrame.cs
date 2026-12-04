using System.Collections.Generic;
using UnityEngine;

namespace ShotField.Core
{
    /// <summary>
    /// 主体入画分类判据（RC.6 A2）。
    /// 按镜头声明的主体类型判定：演员镜要求演员入画、道具镜要求道具入画、
    /// 纯环境空镜无主体声明则合法放行。主体世界坐标优先取场景实体当前 transform，
    /// 找不到才回退护照 snapshot 历史位置；投影复用 ShotCameraState.TryProjectToViewport。
    /// </summary>
    public static class ShotSubjectInFrame
    {
        private const float SafeMin = 0.05f;
        private const float SafeMax = 0.95f;
        private const float SubjectEyeOffset = 1.2f;

        /// <summary>
        /// 该镜头是否有主体入画。返回 true 表示允许导出（含无主体的纯环境空镜）。
        /// </summary>
        public static bool Evaluate(ShotData shot)
        {
            if (shot?.camera == null || shot.savedRevision <= 0) return false;

            var subjects = ResolveSubjects(shot);
            // 无主体声明：纯环境空镜，分类判据视为合法，不要求任何演员/道具入画。
            if (subjects.Count == 0) return true;

            foreach (var s in subjects)
            {
                if (string.IsNullOrEmpty(s.id)) continue;
                Vector3 world;
                if (!TryWorldPosition(s, out world)) continue;
                var eye = world + Vector3.up * (s.isActor ? SubjectEyeOffset : 0f);
                if (!shot.camera.TryProjectToViewport(eye, out var vp)) continue;
                if (vp.x < SafeMin || vp.x > SafeMax || vp.y < SafeMin || vp.y > SafeMax) continue;
                // 用户自定义构图约束（framing 的 minX/maxX）优先：主体还须落在声明的水平区间。
                if (s.hasHorizontalBand && (vp.x < s.minX || vp.x > s.maxX)) continue;
                return true;
            }
            return false;
        }

        private struct Subject
        {
            public string id;
            public bool isActor;
            public bool hasHorizontalBand;
            public float minX, maxX;
            public Vector3 snapshotPos;
            public bool hasSnapshot;
        }

        /// <summary>
        /// 解析镜头声明的主体。优先 recordedConstraints 的 framing/axis/道具主体，
        /// 回退 snapshot.actors。prop_hidden 是"必须藏起来"的道具，不算入画主体。
        /// </summary>
        private static List<Subject> ResolveSubjects(ShotData shot)
        {
            var result = new List<Subject>();
            var specs = shot.recordedConstraints;
            if (specs != null)
            {
                foreach (var c in specs)
                {
                    if (c == null) continue;
                    string type = c.type ?? string.Empty;
                    if (type == "prop_hidden") continue; // 隐藏约束不是入画主体
                    if (type == "framing" && !string.IsNullOrEmpty(c.targetId))
                    {
                        var s = MakeSubject(c.targetId);
                        s.hasHorizontalBand = true;
                        s.minX = c.minX;
                        s.maxX = c.maxX;
                        AddUnique(result, s);
                    }
                    else if (type == "axis")
                    {
                        if (!string.IsNullOrEmpty(c.actorA)) AddUnique(result, MakeSubject(c.actorA));
                        if (!string.IsNullOrEmpty(c.actorB)) AddUnique(result, MakeSubject(c.actorB));
                    }
                    else if (!string.IsNullOrEmpty(c.targetId) && type != "visibility")
                    {
                        AddUnique(result, MakeSubject(c.targetId));
                    }
                }
            }

            // 回退：护照里记录的演员主体。
            if (shot.snapshot?.actors != null)
            {
                foreach (var actor in shot.snapshot.actors)
                {
                    if (actor == null || !actor.active || string.IsNullOrEmpty(actor.actorId)) continue;
                    var s = MakeSubject(actor.actorId);
                    s.snapshotPos = actor.position;
                    s.hasSnapshot = true;
                    AddUnique(result, s);
                }
            }
            return result;
        }

        private static Subject MakeSubject(string id)
        {
            var s = new Subject { id = id };
            // 默认 Exclude：失活主体不参与入画判据，且走 Registry 快路径不触发全量场景扫描。
            var marker = SemanticMarker.Find(id);
            if (marker != null)
                s.isActor = marker.kind == SemanticMarker.Kind.ActorPrimary ||
                            marker.kind == SemanticMarker.Kind.ActorSecondary;
            return s;
        }

        private static void AddUnique(List<Subject> list, Subject s)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].id == s.id) return;
            list.Add(s);
        }

        /// <summary>优先取场景实体当前位置，回退护照快照历史位置。</summary>
        private static bool TryWorldPosition(Subject s, out Vector3 world)
        {
            var marker = SemanticMarker.Find(s.id);
            if (marker != null && marker.transform != null)
            {
                world = marker.transform.position;
                return true;
            }
            if (s.hasSnapshot)
            {
                world = s.snapshotPos;
                return true;
            }
            world = default;
            return false;
        }
    }
}
