using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public sealed partial class HarnessState
    {
        /// <summary>计算覆盖项目代次、实体、路线、双机轨道、锁与目录的 64 个十六进制字符的版本标识（只读无副作用）。</summary>
        public string ComputeVersionHash(string projectId, Sp01Performance perf, Sp01ShotRig rig)
        {
            var sb = new StringBuilder();
            sb.Append(projectId).Append('|').Append(UnifiedProjectState.Current.SceneRevision).Append('|')
              .Append(Sp01AssetCatalog.Count).Append('|');

            var sortedEntities = new List<Sp01Entity>(Sp01EntityRegistry.All);
            sortedEntities.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            for (int i = 0; i < sortedEntities.Count; i++)
            {
                var e = sortedEntities[i];
                var a = e.Anchor;
                if (a == null) continue;
                var bp = Sp01EntityRegistry.ToBase(a.position);
                float yaw = NormalizeYaw(Sp01EntityRegistry.BaseRotation(a).eulerAngles.y);
                sb.Append(e.id).Append(':').Append(e.kind).Append(':')
                  .Append(IsEntityLocked(e.id) ? '1' : '0').Append(':')
                  .Append(a.gameObject.activeSelf ? '1' : '0').Append(':')
                  .Append(a.GetInstanceID()).Append(':').Append(a.name.Length).Append(':').Append(a.name).Append(':')
                  .Append(ExactVector(bp)).Append(',').Append(ExactVector(a.localScale)).Append(',')
                  .Append(yaw.ToString("R", CultureInfo.InvariantCulture)).Append(';');
            }
            sb.Append('|');
            if (perf != null)
            {
                if (perf.lead != null && perf.leadRouteSet) AppendRoute(sb, TargetIdOf(perf.lead), perf.lead, perf.leadFrom, perf.leadTo);
                for (int i = 0; i < perf.routes.Count; i++)
                {
                    var r = perf.routes[i];
                    if (r != null && r.actor != null) AppendRoute(sb, TargetIdOf(r.actor), r.actor, r.from, r.to);
                }
            }
            sb.Append('|');
            if (rig != null)
            {
                sb.Append(TargetIdOf(rig.lookTarget)).Append('|')
                    .Append(IsFollowLocked("A")).Append('|').Append(IsFollowLocked("B")).Append('|');
                AppendTraj(sb, "A", IsCameraLocked("A"), rig.TrajectoryOf("A"));
                AppendTraj(sb, "B", IsCameraLocked("B"), rig.TrajectoryOf("B"));
            }
            return HarnessValidator.Sha256Hex(sb.ToString());
        }

        public static float NormalizeYaw(float y) => Mathf.Repeat(y + 180f, 360f) - 180f;

        static string ExactVector(Vector3 v) => FormattableString.Invariant($"{v.x:R},{v.y:R},{v.z:R}");

        static void AppendRoute(StringBuilder sb, string id, Transform actor, Vector3 localFrom, Vector3 localTo)
        {
            var space = actor.parent;
            Vector3 wf = space != null ? space.TransformPoint(localFrom) : localFrom;
            Vector3 wt = space != null ? space.TransformPoint(localTo) : localTo;
            Vector3 bf = Sp01EntityRegistry.ToBase(wf);
            Vector3 bt = Sp01EntityRegistry.ToBase(wt);
            sb.Append(id).Append(':').Append(ExactVector(bf)).Append("->").Append(ExactVector(bt)).Append(';');
        }

        static void AppendTraj(StringBuilder sb, string cam, bool locked, CameraTrajectory traj)
        {
            sb.Append(cam).Append(':').Append(locked ? '1' : '0').Append(':');
            if (traj == null) { sb.Append("0;"); return; }
            sb.Append(traj.Count).Append(':').Append(traj.totalDuration.ToString("R", CultureInfo.InvariantCulture)).Append(':');
            for (int i = 0; i < traj.Count; i++)
            {
                var p = traj.points[i];
                sb.Append(p.time.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(ExactVector(p.position)).Append(',')
                  .Append(FormattableString.Invariant($"{p.rotation.x:R},{p.rotation.y:R},{p.rotation.z:R},{p.rotation.w:R}")).Append(',')
                  .Append(p.fieldOfView.ToString("R", CultureInfo.InvariantCulture)).Append('/');
            }
            sb.Append(';');
        }
    }
}
