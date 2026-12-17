// Sp01HarnessExecutor 坐标与数据结构映射辅助（partial）：保持工具主逻辑文件精简可读。

using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public sealed partial class Sp01HarnessExecutor
    {
        static bool ResolveCatalogSource(string assetId, out string source, out bool isActor)
        {
            source = "";
            isActor = false;
            var entry = Sp01AssetCatalog.Find(assetId) ?? Sp01AssetCatalog.FindBySource(assetId);
            if (entry != null)
            {
                source = entry.sourceKind == "prefab" ? entry.id : entry.sourceKey;
                isActor = entry.rigged;
                return !string.IsNullOrEmpty(source);
            }
            for (int i = 0; i < kBuiltinSources.Length; i++)
            {
                if (string.Equals(kBuiltinSources[i], assetId, StringComparison.OrdinalIgnoreCase))
                {
                    source = kBuiltinSources[i];
                    isActor = source == "actor" || source == "extra";
                    return true;
                }
            }
            return false;
        }

        static string SanitizeId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "unknown";
            var sb = new System.Text.StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length && sb.Length < 96; i++)
            {
                char c = raw[i];
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-';
                sb.Append(ok ? c : '_');
            }
            string s = sb.ToString();
            if (s.Length == 0 || !char.IsLetterOrDigit(s[0])) s = "a_" + s;
            return s.Length > 96 ? s.Substring(0, 96) : s;
        }

        static Point3Dto ToDto(Vector3 v) => new Point3Dto { x = v.x, y = v.y, z = v.z };
        static Vector3 FromDto(Point3Dto p) => p == null ? Vector3.zero : new Vector3(p.x, p.y, p.z);

        bool TryGetRoute(Transform actor, out Vector3 from, out Vector3 to)
        {
            from = Vector3.zero;
            to = Vector3.zero;
            if (m_Perf == null || actor == null) return false;
            if (m_Perf.lead == actor && m_Perf.leadRouteSet) { from = m_Perf.leadFrom; to = m_Perf.leadTo; return true; }
            for (int i = 0; i < m_Perf.routes.Count; i++)
            {
                var r = m_Perf.routes[i];
                if (r != null && r.actor == actor) { from = r.from; to = r.to; return true; }
            }
            return false;
        }

        static Vector3 ToBaseFromLocal(Transform actor, Vector3 localInParent)
        {
            var space = actor.parent;
            Vector3 world = space != null ? space.TransformPoint(localInParent) : localInParent;
            return Sp01EntityRegistry.ToBase(world);
        }

        static void AppendRouteIfMatch(List<RouteSummaryDto> dst, HashSet<string> pageActorIds, Transform actor, Vector3 localFrom, Vector3 localTo)
        {
            if (actor == null) return;
            string actorId = HarnessState.TargetIdOf(actor);
            if (string.IsNullOrEmpty(actorId) || !pageActorIds.Contains(actorId)) return;
            dst.Add(new RouteSummaryDto
            {
                actorId = actorId,
                from = ToDto(ToBaseFromLocal(actor, localFrom)),
                to = ToDto(ToBaseFromLocal(actor, localTo))
            });
        }

        void AddTrackSummary(List<TrackSummaryDto> list, string cam, string lookId, CameraTrajectory traj)
        {
            if (traj == null || traj.Count == 0) return;
            list.Add(BuildTrackSummary(cam, lookId, traj));
        }

        TrackSummaryDto BuildTrackSummary(string cam, string lookId, CameraTrajectory traj)
        {
            var dto = new TrackSummaryDto
            {
                camera = cam,
                locked = State.IsCameraLocked(cam),
                lookTargetId = lookId
            };
            if (traj == null) return dto;
            dto.CanReplaceFromSummary = traj.Count >= 2 && traj.Count <= 64 && !HasRoll(traj);
            int step = Mathf.Max(1, Mathf.CeilToInt(traj.Count / 64f));
            for (int i = 0; i < traj.Count; i += step)
            {
                var pt = traj.points[i];
                var e = pt.rotation.eulerAngles;
                float pitch = HarnessState.NormalizeYaw(e.x);
                if (Mathf.Abs(pitch) > 89f || pt.fieldOfView < 12f || pt.fieldOfView > 90f)
                    dto.CanReplaceFromSummary = false;
                dto.keys.Add(new TrajKeyDto
                {
                    seconds = pt.time,
                    position = ToDto(pt.position),
                    yawDeg = HarnessState.NormalizeYaw(e.y),
                    pitchDeg = Mathf.Clamp(pitch, -89f, 89f),
                    fovDeg = Mathf.Clamp(pt.fieldOfView, 12f, 90f)
                });
                if (dto.keys.Count >= 64) break;
            }
            return dto;
        }

        static bool HasRoll(CameraTrajectory traj)
        {
            if (traj == null) return false;
            for (int i = 0; i < traj.Count; i++)
            {
                float z = Mathf.Abs(HarnessState.NormalizeYaw(traj.points[i].rotation.eulerAngles.z));
                if (z > 2.0f) return true;
            }
            return false;
        }
    }
}
