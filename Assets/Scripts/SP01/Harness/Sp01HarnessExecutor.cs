// ShotField Harness 运行时执行器：串行校验、权限/锁/版本/幂等门禁、事务执行与撤销保护。
// 模型与人类 UI 共用统一业务实体、路线、双机位与 ProjectDoc/ShotLibrary。

using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public sealed partial class Sp01HarnessExecutor
    {
        public readonly HarnessState State = new HarnessState();
        readonly Sp01Performance m_Perf;
        readonly Sp01ShotRig m_Rig;
        readonly Sp01TakeDirector m_Director;
        readonly Sp01CastPath m_CastPath;
        readonly Sp01ShotQa m_Qa;
        readonly int m_SceneHandle = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;

        public Sp01HarnessExecutor(
            Sp01Performance perf = null,
            Sp01ShotRig rig = null,
            Sp01TakeDirector director = null,
            Sp01CastPath castPath = null,
            Sp01ShotQa qa = null)
        {
            m_Perf = perf != null ? perf : UnityEngine.Object.FindAnyObjectByType<Sp01Performance>();
            m_Rig = rig != null ? rig : UnityEngine.Object.FindAnyObjectByType<Sp01ShotRig>();
            m_Director = director != null ? director : UnityEngine.Object.FindAnyObjectByType<Sp01TakeDirector>();
            m_CastPath = castPath != null ? castPath : Sp01CastPath.Ensure();
            m_Qa = qa != null ? qa : UnityEngine.Object.FindAnyObjectByType<Sp01ShotQa>();
        }

        static Sp01HarnessExecutor s_Shared;

        /// <summary>
        /// 人类 UI 与外部网关共用的执行器：撤销栈、锁与版本账本必须只有一份，
        /// 否则「撤销最后一笔 AI 修改」会撤到另一个实例的空栈上。场景重载后引用失效时自动重建。
        /// </summary>
        public static Sp01HarnessExecutor Shared
        {
            get
            {
                if (s_Shared == null || !s_Shared.ProposalAlive) s_Shared = new Sp01HarnessExecutor();
                return s_Shared;
            }
        }

        // Unity 的 == null 对已销毁对象成立：场景重载后三个引用都失效，这里返回 false 触发重建。
        bool Alive => m_Rig != null || m_Perf != null || m_Director != null;

        public string ActiveProjectId() => !string.IsNullOrEmpty(Sp01Projects.CurrentId) ? Sp01Projects.CurrentId : "legacy";
        public string CurrentVersion() => State.ComputeVersionHash(ActiveProjectId(), m_Perf, m_Rig);

        public HarnessReceipt Execute(HarnessRequest req) => ExecuteCore(req, false);
        internal HarnessReceipt ExecuteProposal(HarnessRequest req) => ExecuteCore(req, true);

        HarnessReceipt ExecuteCore(HarnessRequest req, bool productReview)
        {
            if (req == null)
                return Fail(null, HarnessErrorCode.INVALID, false, "请求不能为空");

            if (!HarnessValidator.ValidateEnvelope(req, out var valCode, out var valMsg))
                return Fail(req, valCode, false, valMsg);

            string activeProj = ActiveProjectId();
            if (!string.Equals(req.projectId, activeProj, StringComparison.Ordinal))
                return Fail(req, HarnessErrorCode.DENIED, false, $"跨项目访问被拒绝：当前={activeProj} 请求={req.projectId}");

            if (State.TryLookupJournal(req.projectId, req.requestId, req.intent, out var cached, out bool conflict))
            {
                if (conflict) return Fail(req, HarnessErrorCode.KEY_CONFLICT, false, "同 requestId 参数不一致");
                return cached;
            }

            if (ProposalBusy)
                return Fail(req, HarnessErrorCode.BUSY, true, "正在拍摄、回看或导出中");

            string liveVer = CurrentVersion();
            if (!string.Equals(req.baseVersion, liveVer, StringComparison.Ordinal))
                return Fail(req, HarnessErrorCode.STALE, true, "场景版本已变化，请先用 scene.read 刷新版本");

            var risk = HarnessToolNames.RiskOf(req.intent.tool);
            if (State.Mode == HarnessMode.Director && (risk == HarnessRisk.L2 || risk == HarnessRisk.L3))
                return Fail(req, HarnessErrorCode.DENIED, false, "专业导演模式下禁止 AI 写入或保存");

            if (State.IsBlockedByLock(req.intent, m_Rig, out string lockWhy))
                return Fail(req, HarnessErrorCode.LOCKED, false, lockWhy);

            if (risk == HarnessRisk.L2 || risk == HarnessRisk.L3)
            {
                if (!State.ConsumeApproval(req.projectId, req.baseVersion, req.intent))
                    return Fail(req, HarnessErrorCode.APPROVAL_REQUIRED, true, "需要人类导演明确确认本次修改或保存");
            }

            HarnessReceipt receipt = DispatchTool(req, liveVer, productReview);
            if (receipt.ok || receipt.error == null || !receipt.error.retryable)
                State.RecordJournal(req.projectId, req.requestId, req.intent, receipt);
            return receipt;
        }

        HarnessReceipt DispatchTool(HarnessRequest req, string beforeVer, bool productReview)
        {
            switch (req.intent.tool)
            {
                case HarnessToolNames.SceneRead: return RunSceneRead(req, beforeVer);
                case HarnessToolNames.ObjectSpawn: return RunObjectSpawn(req, productReview);
                case HarnessToolNames.ObjectMove: return RunObjectMove(req, productReview);
                case HarnessToolNames.ActorSetRoute: return RunActorSetRoute(req, productReview);
                case HarnessToolNames.CameraSetTrajectory: return RunCameraSetTrajectory(req, productReview);
                case HarnessToolNames.ProjectSave: return RunProjectSave(req);
                case HarnessToolNames.QaVerify: return RunQaVerify(req, beforeVer);
                default: return Fail(req, HarnessErrorCode.INVALID, false, "未知工具");
            }
        }

        HarnessReceipt Ok(HarnessRequest req, string observedVer, object data) => new HarnessReceipt
        {
            protocol = "sf.draft.1",
            projectId = req.projectId,
            taskId = req.taskId,
            requestId = req.requestId,
            baseVersion = req.baseVersion,
            ok = true,
            observedVersion = observedVer,
            resultData = data
        };

        static HarnessReceipt Fail(HarnessRequest req, HarnessErrorCode code, bool retryable, string msg) => new HarnessReceipt
        {
            protocol = "sf.draft.1",
            projectId = req?.projectId ?? "",
            taskId = req?.taskId ?? "",
            requestId = req?.requestId ?? "",
            baseVersion = req?.baseVersion ?? "",
            ok = false,
            error = new HarnessErrorDto
            {
                tool = req?.intent?.tool ?? "",
                code = code.ToString(),
                retryable = retryable,
                message = msg ?? ""
            }
        };

        public bool UndoLastAgentStep(out string detail)
        {
            if (ProposalBusy) { detail = "拍摄、回看或导出中"; return false; }
            return State.UndoOwnedStep(null, null, ComputeTargetDigest,
                step => step.projectId != ActiveProjectId() ? "不能跨项目撤销" : UndoLockReason(step),
                out detail) == null;
        }

        string ComputeTargetDigest(string targetId)
        {
            if (string.IsNullOrEmpty(targetId)) return "";
            if (targetId.StartsWith("route:", StringComparison.Ordinal))
            {
                string id = targetId.Substring(6);
                var ent = Sp01EntityRegistry.Resolve(id);
                if (ent == null || ent.Anchor == null || m_Perf == null) return "missing";
                if (!TryGetRoute(ent.Anchor, out var f, out var t)) return "none";
                var bf = ToBaseFromLocal(ent.Anchor, f);
                var bt = ToBaseFromLocal(ent.Anchor, t);
                return HarnessValidator.Sha256Hex($"{ent.Anchor.GetInstanceID()}|{ent.Anchor.parent?.GetInstanceID()}|{m_Perf.lead == ent.Anchor}|{Exact(bf)}->{Exact(bt)}");
            }
            if (targetId.StartsWith("cam:", StringComparison.Ordinal))
            {
                string cam = targetId.Substring(4);
                var traj = m_Rig != null ? m_Rig.TrajectoryOf(cam) : null;
                if (traj == null) return "none";
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < traj.Count; i++)
                {
                    var p = traj.points[i];
                    sb.Append(FormattableString.Invariant($"{p.time:R},{Exact(p.position)},{p.rotation.x:R},{p.rotation.y:R},{p.rotation.z:R},{p.rotation.w:R},{p.fieldOfView:R};"));
                }
                return HarnessValidator.Sha256Hex(sb.ToString());
            }
            var e = Sp01EntityRegistry.Resolve(targetId);
            if (e == null || e.Anchor == null) return "missing";
            var anchor = e.Anchor;
            var pos = Sp01EntityRegistry.ToBase(anchor.position);
            var rot = Sp01EntityRegistry.BaseRotation(anchor);
            return HarnessValidator.Sha256Hex(FormattableString.Invariant(
                $"{anchor.GetInstanceID()}|{anchor.parent?.GetInstanceID()}|{anchor.name}|{anchor.childCount}|{anchor.gameObject.activeSelf}|{Exact(pos)}|{Exact(anchor.localScale)}|{rot.x:R},{rot.y:R},{rot.z:R},{rot.w:R}"));
        }

        static string Exact(Vector3 v) => FormattableString.Invariant($"{v.x:R},{v.y:R},{v.z:R}");
    }
}
