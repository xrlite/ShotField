// Harness 宿主权限与状态账本：创作模式、实体/机位锁、审批许可、64 位版本哈希、幂等重放与批量撤销。
// 锁定与审批只由宿主/人类导演签发，模型无权解锁或自签许可。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public sealed class HarnessUndoStep
    {
        public string requestId = "";
        public string tool = "";
        public string targetId = "";
        public string expectedVersionAfterAgent = "";
        public Action undoAction;
    }

    public sealed class HarnessState
    {
        public HarnessMode Mode = HarnessMode.Assist;

        readonly HashSet<string> m_LockedEntities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> m_LockedCameras = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> m_LockedFollowCameras = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 宿主锁（人类导演在 UI 上亲手锁的）：与实例无关，任何执行器都要认。
        // 为什么单独一份：执行器是 new 出来的普通对象，UI 拿不到 AI 那一次调用的实例；
        // 而「导演确认过的东西 AI 不许动」这条不能因为换了个执行器就失效。模型无权解锁。
        static readonly HashSet<string> s_HostLockedEntities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> s_HostLockedCameras = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void SetHostEntityLock(string id, bool locked)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (locked) s_HostLockedEntities.Add(id); else s_HostLockedEntities.Remove(id);
        }

        public static void SetHostCameraLock(string cam, bool locked)
        {
            if (string.IsNullOrEmpty(cam)) return;
            if (locked) s_HostLockedCameras.Add(cam); else s_HostLockedCameras.Remove(cam);
        }

        public static bool IsHostEntityLocked(string id) => !string.IsNullOrEmpty(id) && s_HostLockedEntities.Contains(id);
        public static bool IsHostCameraLocked(string cam) => !string.IsNullOrEmpty(cam) && s_HostLockedCameras.Contains(cam);
        readonly Dictionary<string, (string digest, HarnessReceipt receipt)> m_Journal =
            new Dictionary<string, (string, HarnessReceipt)>(StringComparer.Ordinal);
        readonly List<ApprovalGrant> m_Approvals = new List<ApprovalGrant>();
        readonly List<HarnessUndoStep> m_UndoSteps = new List<HarnessUndoStep>();
        readonly Dictionary<string, string> m_LastAgentTouchedDigest =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public int UndoCount => m_UndoSteps.Count;
        public void SetMode(HarnessMode mode) => Mode = mode;
        public void SetEntityLock(string id, bool locked) { if (locked) m_LockedEntities.Add(id); else m_LockedEntities.Remove(id); }
        public void SetCameraLock(string cam, bool locked) { if (locked) m_LockedCameras.Add(cam); else m_LockedCameras.Remove(cam); }
        public void SetFollowLock(string cam, bool locked) { if (locked) m_LockedFollowCameras.Add(cam); else m_LockedFollowCameras.Remove(cam); }
        public bool IsEntityLocked(string id) => !string.IsNullOrEmpty(id) &&
            (m_LockedEntities.Contains(id) || s_HostLockedEntities.Contains(id));
        public bool IsCameraLocked(string cam) => !string.IsNullOrEmpty(cam) &&
            (m_LockedCameras.Contains(cam) || s_HostLockedCameras.Contains(cam));
        public bool IsFollowLocked(string cam) => !string.IsNullOrEmpty(cam) && m_LockedFollowCameras.Contains(cam);

        public void InvalidateApprovals() => m_Approvals.Clear();

        public ApprovalGrant IssueApproval(string projectId, string baseVersion, HarnessIntent intent, int uses = 1, int ttlSeconds = 300)
        {
            var g = new ApprovalGrant
            {
                projectId = projectId ?? "",
                baseVersion = baseVersion ?? "",
                intentDigest = HarnessValidator.IntentDigest(intent),
                remainingUses = Math.Max(1, uses),
                expiresUtcTicks = DateTime.UtcNow.AddSeconds(ttlSeconds).Ticks,
                issuedByHuman = true
            };
            m_Approvals.Add(g);
            return g;
        }

        public bool ConsumeApproval(string projectId, string baseVersion, HarnessIntent intent)
        {
            string digest = HarnessValidator.IntentDigest(intent);
            long now = DateTime.UtcNow.Ticks;
            for (int i = m_Approvals.Count - 1; i >= 0; i--)
            {
                var g = m_Approvals[i];
                if (!g.issuedByHuman || g.remainingUses <= 0 || g.expiresUtcTicks < now) { m_Approvals.RemoveAt(i); continue; }
                if (g.projectId == projectId && g.baseVersion == baseVersion && g.intentDigest == digest)
                {
                    g.remainingUses--;
                    if (g.remainingUses <= 0) m_Approvals.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public bool TryLookupJournal(string projectId, string requestId, HarnessIntent intent, out HarnessReceipt cached, out bool conflict)
        {
            cached = null;
            conflict = false;
            string key = projectId + "|" + requestId;
            if (!m_Journal.TryGetValue(key, out var hit)) return false;
            string digest = HarnessValidator.IntentDigest(intent);
            if (hit.digest != digest) { conflict = true; return true; }
            cached = hit.receipt;
            return true;
        }

        public void RecordJournal(string projectId, string requestId, HarnessIntent intent, HarnessReceipt receipt)
        {
            m_Journal[projectId + "|" + requestId] = (HarnessValidator.IntentDigest(intent), receipt);
        }

        public void PushUndo(HarnessUndoStep step)
        {
            if (step != null && step.undoAction != null) m_UndoSteps.Add(step);
        }

        public void RecordAgentTouch(string targetId, string stateDigest)
        {
            if (!string.IsNullOrEmpty(targetId)) m_LastAgentTouchedDigest[targetId] = stateDigest ?? "";
        }

        public bool TryGetAgentTouchDigest(string targetId, out string digest) =>
            m_LastAgentTouchedDigest.TryGetValue(targetId ?? "", out digest);

        public void ClearUndo() => m_UndoSteps.Clear();

        public bool UndoLastStep(Func<string, string> currentTargetDigest, out string detail)
        {
            if (m_UndoSteps.Count == 0) { detail = "无 AI 修改可撤销"; return false; }
            var step = m_UndoSteps[m_UndoSteps.Count - 1];
            string cur = currentTargetDigest != null ? currentTargetDigest(step.targetId) : "";
            if (!string.IsNullOrEmpty(step.expectedVersionAfterAgent) && cur != step.expectedVersionAfterAgent)
            {
                detail = $"目标 {step.targetId} 已被人类导演手动修改，拒绝覆盖并保留人工编辑";
                return false;
            }
            m_UndoSteps.RemoveAt(m_UndoSteps.Count - 1);
            step.undoAction();
            detail = $"已撤销 {step.tool} ({step.targetId})";
            return true;
        }

        public bool IsBlockedByLock(HarnessIntent intent, Sp01ShotRig rig, out string why)
        {
            why = "";
            if (intent == null) return false;
            if (intent.tool == HarnessToolNames.ObjectMove && IsEntityLocked(intent.entityId))
            {
                why = $"对象 {intent.entityId} 已锁定";
                return true;
            }
            if (intent.tool == HarnessToolNames.CameraSetTrajectory && IsCameraLocked(intent.camera))
            {
                why = $"机位 {intent.camera} 已锁定";
                return true;
            }
            if (intent.tool == HarnessToolNames.ActorSetRoute)
            {
                if (IsEntityLocked(intent.actorId)) { why = $"演员 {intent.actorId} 已锁定"; return true; }
                // 间接锁：显式锁住跟拍关系时，禁止通过改走位破坏跟拍主体的镜头。
                if (rig != null && rig.lookTarget != null)
                {
                    string lookId = TargetIdOf(rig.lookTarget);
                    if (string.Equals(lookId, intent.actorId, StringComparison.OrdinalIgnoreCase)
                        && (IsFollowLocked("A") || IsFollowLocked("B")))
                    {
                        why = $"跟拍镜头已锁定主体 {intent.actorId}";
                        return true;
                    }
                }
            }
            return false;
        }

        public static string TargetIdOf(Transform t)
        {
            if (t == null) return null;
            if (t.TryGetComponent<Sp01Piece>(out var p) && !string.IsNullOrEmpty(p.pieceId)) return p.pieceId;
            return Sp01EntityRegistry.Resolve(t.name)?.id;
        }

        /// <summary>计算覆盖项目代次、实体、路线、双机轨道、锁与目录的 64 位十六进制版本标识（只读无副作用）。</summary>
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
                  .Append(bp.x.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                  .Append(bp.y.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                  .Append(bp.z.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                  .Append(yaw.ToString("F2", CultureInfo.InvariantCulture)).Append(';');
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
                AppendTraj(sb, "A", IsCameraLocked("A"), rig.TrajectoryOf("A"));
                AppendTraj(sb, "B", IsCameraLocked("B"), rig.TrajectoryOf("B"));
            }
            return HarnessValidator.Sha256Hex(sb.ToString());
        }

        public static float NormalizeYaw(float y) => Mathf.Repeat(y + 180f, 360f) - 180f;

        static void AppendRoute(StringBuilder sb, string id, Transform actor, Vector3 localFrom, Vector3 localTo)
        {
            var space = actor.parent;
            Vector3 wf = space != null ? space.TransformPoint(localFrom) : localFrom;
            Vector3 wt = space != null ? space.TransformPoint(localTo) : localTo;
            Vector3 bf = Sp01EntityRegistry.ToBase(wf);
            Vector3 bt = Sp01EntityRegistry.ToBase(wt);
            sb.Append(id).Append(':').Append(bf.ToString("F4")).Append("->").Append(bt.ToString("F4")).Append(';');
        }

        static void AppendTraj(StringBuilder sb, string cam, bool locked, CameraTrajectory traj)
        {
            sb.Append(cam).Append(':').Append(locked ? '1' : '0').Append(':');
            if (traj == null) { sb.Append("0;"); return; }
            sb.Append(traj.Count).Append(':').Append(traj.totalDuration.ToString("F3", CultureInfo.InvariantCulture)).Append(':');
            for (int i = 0; i < traj.Count; i++)
            {
                var p = traj.points[i];
                sb.Append(p.time.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                  .Append(p.position.ToString("F4")).Append(',')
                  .Append(p.rotation.eulerAngles.ToString("F2")).Append(',')
                  .Append(p.fieldOfView.ToString("F2", CultureInfo.InvariantCulture)).Append('/');
            }
            sb.Append(';');
        }
    }
}
