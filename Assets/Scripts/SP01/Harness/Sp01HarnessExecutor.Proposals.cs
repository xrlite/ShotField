using System;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public sealed partial class Sp01HarnessExecutor
    {
        internal bool ProposalBusy => Sp01ToolRail.Recording || Sp01Session.Replaying ||
            Sp01ExportBridge.FilmBusy || (m_Director != null && m_Director.IsReplaying);
        internal bool ProposalAlive => Alive &&
            m_SceneHandle == UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;

        internal string ProposalLockReason(HarnessIntent intent) =>
            State.IsBlockedByLock(intent, m_Rig, out string reason) ? reason : "";

        internal ProposalValues ProjectRoutePreview(HarnessIntent intent)
        {
            var actor = Sp01EntityRegistry.Resolve(intent.actorId)?.Anchor;
            if (actor == null) return null;
            var space = actor.parent != null ? actor.parent : Sp01EntityRegistry.Stage;
            if (space == null) return null;
            return HarnessProposalPreview.Route(ToDto(Sp01EntityRegistry.ToBase(space.TransformPoint(RouteOnFloor(space, intent.from)))),
                ToDto(Sp01EntityRegistry.ToBase(space.TransformPoint(RouteOnFloor(space, intent.to)))));
        }

        static Vector3 RouteOnFloor(Transform space, Point3Dto point)
        {
            var local = space.InverseTransformPoint(Sp01EntityRegistry.FromBase(FromDto(point)));
            local.y = 0f;
            return local;
        }

        internal HarnessReceipt ReadProposalScene(string project, string task, string version)
        {
            if (!ProposalAlive || project != ActiveProjectId()) return Fail(null, HarnessErrorCode.STALE, true, "项目已切换");
            if (ProposalBusy) return Fail(null, HarnessErrorCode.BUSY, true, "正在拍摄、回看或导出");
            if (CurrentVersion() != version) return Fail(null, HarnessErrorCode.STALE, true, "场景已变化");
            var scene = new SceneReadDataDto();
            var req = new HarnessRequest { projectId = project, taskId = task, requestId = task + "_read",
                baseVersion = version, intent = new HarnessIntent { tool = HarnessToolNames.SceneRead } };
            do
            {
                var page = (SceneReadDataDto)RunSceneRead(req, version).resultData;
                scene.total = page.total;
                if (scene.total > 512) return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "当前场次超过 512 个实体");
                if (scene.entities.Count == 0) scene.tracks.AddRange(page.tracks);
                scene.entities.AddRange(page.entities);
                scene.routes.AddRange(page.routes);
                if (page.entities.Count == 0 && scene.entities.Count < scene.total)
                    return Fail(req, HarnessErrorCode.STALE, true, "场景分页已变化");
                req.intent.offset = scene.entities.Count;
            } while (scene.entities.Count < scene.total);
            if (CurrentVersion() != version) return Fail(req, HarnessErrorCode.STALE, true, "场景读取期间发生变化");
            return Ok(req, version, scene);
        }

        internal HarnessReceipt UndoProposalStep(string project, string task, string request, Func<string, bool> manualTouch)
        {
            var req = new HarnessRequest { projectId = project, taskId = task, requestId = request };
            if (!ProposalAlive || project != ActiveProjectId()) return Fail(req, HarnessErrorCode.STALE, false, "不能跨项目撤销");
            if (ProposalBusy) return Fail(req, HarnessErrorCode.BUSY, true, "正在拍摄、回看或导出");
            var code = State.UndoOwnedStep(task, request, ComputeTargetDigest, step =>
            {
                if (step.projectId != ActiveProjectId()) return "撤销记录属于另一个项目";
                if (manualTouch != null && manualTouch(step.targetId)) return "导演已接管同一目标，保留人工成果";
                return UndoLockReason(step);
            }, out var message);
            return code.HasValue ? Fail(req, code.Value, code.Value == HarnessErrorCode.BUSY, message)
                : Ok(req, CurrentVersion(), message);
        }

        string UndoLockReason(HarnessUndoStep step)
        {
            string key = step.targetId;
            if (key.StartsWith("cam:", StringComparison.Ordinal))
                return ProposalLockReason(new HarnessIntent { tool = HarnessToolNames.CameraSetTrajectory, camera = key.Substring(4) });
            if (key.StartsWith("route:", StringComparison.Ordinal))
                return ProposalLockReason(new HarnessIntent { tool = HarnessToolNames.ActorSetRoute, actorId = key.Substring(6) });
            if (step.tool == HarnessToolNames.ObjectSpawn)
            {
                if (key.StartsWith("user.actor.", StringComparison.Ordinal))
                    return "新增演员可能已被人工编入表演，请由导演确认删除";
                if (m_Rig != null && m_Rig.lookTarget != null && HarnessState.TargetIdOf(m_Rig.lookTarget) == key)
                    return "道具已成为跟拍目标，请先人工解除关联";
            }
            return ProposalLockReason(new HarnessIntent { tool = HarnessToolNames.ObjectMove, entityId = key });
        }
    }
}
