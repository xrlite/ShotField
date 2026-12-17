using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public sealed partial class Sp01HarnessExecutor
    {
        HarnessReceipt RunActorSetRoute(HarnessRequest req, bool productReview)
        {
            if (m_Perf == null) return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "场景缺少 Sp01Performance");
            var e = Sp01EntityRegistry.Resolve(req.intent.actorId);
            if (e == null || e.Anchor == null || e.Anchor.GetComponentInChildren<Animator>(true) == null)
                return Fail(req, HarnessErrorCode.NOT_FOUND, false, $"找不到带骨骼演员 {req.intent.actorId}");

            Transform actor = e.Anchor;
            Transform space = actor.parent != null ? actor.parent : Sp01EntityRegistry.Stage;
            string targetKey = "route:" + e.id;
            string beforeDigest = ComputeTargetDigest(targetKey);
            if (space == null) return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "演员缺少坐标基准");
            bool wasLead = m_Perf.lead == actor;
            bool hadPrev = TryGetRoute(actor, out Vector3 prevFrom, out Vector3 prevTo);
            if (wasLead && !hadPrev) { prevFrom = m_Perf.leadFrom; prevTo = m_Perf.leadTo; }

            Vector3 localFrom = RouteOnFloor(space, req.intent.from);
            Vector3 localTo = RouteOnFloor(space, req.intent.to);

            if (!m_Perf.SetRoute(actor, localFrom, localTo))
                return Fail(req, HarnessErrorCode.VERIFY_FAILED, false, "写入演员路线失败");
            if (!productReview && m_CastPath != null) m_CastPath.SaveRoutes();

            State.PushUndo(new HarnessUndoStep
            {
                requestId = req.requestId,
                taskId = req.taskId,
                projectId = req.projectId,
                tool = req.intent.tool,
                targetId = targetKey,
                expectedVersionAfterAgent = ComputeTargetDigest(targetKey),
                expectedVersionBeforeAgent = beforeDigest,
                undoAction = () =>
                {
                    if (actor == null || (m_Perf.lead == actor) != wasLead) return false;
                    if (hadPrev && !m_Perf.SetRoute(actor, prevFrom, prevTo)) return false;
                    if (!hadPrev && wasLead)
                    {
                        m_Perf.leadFrom = prevFrom;
                        m_Perf.leadTo = prevTo;
                        m_Perf.leadRouteSet = false;
                    }
                    else if (!hadPrev) m_Perf.routes.RemoveAll(r => r != null && r.actor == actor);
                    if (!productReview && m_CastPath != null) m_CastPath.SaveRoutes();
                    return true;
                }
            });

            return Ok(req, CurrentVersion(), new RouteSummaryDto
            {
                actorId = e.id,
                from = ToDto(ToBaseFromLocal(actor, localFrom)),
                to = ToDto(ToBaseFromLocal(actor, localTo))
            });
        }

        HarnessReceipt RunCameraSetTrajectory(HarnessRequest req, bool productReview)
        {
            if (m_Rig == null || m_Director == null)
                return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "场景缺少摄影机或导演控制器");

            string cam = req.intent.camera;
            var existing = m_Rig.TrajectoryOf(cam);
            string targetKey = "cam:" + cam;
            if (HasRoll(existing))
                return Fail(req, HarnessErrorCode.UNSUPPORTED, false, $"机位 {cam} 含滚转或复杂表演轨道，拒绝覆盖");

            var beforeSnap = m_Director.Snapshot(cam);
            if (beforeSnap?.trajectory == null || beforeSnap.trajectory.Count == 0)
                return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "缺少可恢复的机位轨迹");
            var traj = new CameraTrajectory();
            for (int i = 0; i < req.intent.keys.Count; i++)
            {
                var k = req.intent.keys[i];
                var q = Quaternion.Euler(k.pitchDeg, k.yawDeg, 0f);
                traj.AddPoint(k.seconds, FromDto(k.position), q, k.fovDeg);
            }

            if (!ApplyHarnessTrajectory(cam, traj, productReview))
                return Fail(req, HarnessErrorCode.VERIFY_FAILED, false, "写入摄影机轨迹失败");

            State.PushUndo(new HarnessUndoStep
            {
                requestId = req.requestId,
                taskId = req.taskId,
                projectId = req.projectId,
                tool = req.intent.tool,
                targetId = targetKey,
                expectedVersionAfterAgent = ComputeTargetDigest(targetKey),
                undoAction = () => ApplyHarnessTrajectory(cam, beforeSnap.trajectory, productReview)
            });

            string lookId = m_Rig.lookTarget != null ? HarnessState.TargetIdOf(m_Rig.lookTarget) : null;
            return Ok(req, CurrentVersion(), BuildTrackSummary(cam, lookId, m_Rig.TrajectoryOf(cam)));
        }

        bool ApplyHarnessTrajectory(string cam, CameraTrajectory trajectory, bool productReview)
        {
            if (!productReview) return m_Director.ApplyDirectorTrajectory(cam, trajectory, true);
            string viewed = m_Rig.ActiveCamera;
            float time = m_Rig.Playhead;
            if (!m_Rig.ApplyTrajectory(cam, trajectory, false)) return false;
            // The session owns the inverse, not the director's manual ShotLibrary undo stack.
            // Applying the inactive track does not require moving or replacing the viewed camera.
            if (viewed == cam && m_Rig.filmCamera != null &&
                m_Rig.filmCamera.GetComponent<Sp01CameraItem>() == null)
                m_Rig.PlaceAt(viewed, time);
            m_Director.MarkDirty(cam);
            return true;
        }

        HarnessReceipt RunProjectSave(HarnessRequest req)
        {
            if (m_Director == null) return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "缺少导演控制器");
            var report = m_Director.SaveVerified();
            if (!report.ok)
            {
                var errCode = report.partialSave ? HarnessErrorCode.PARTIAL_SAVE : HarnessErrorCode.VERIFY_FAILED;
                return Fail(req, errCode, true, report.message);
            }
            return Ok(req, CurrentVersion(), new SaveDataDto
            {
                snapshotId = report.snapshotId,
                savedCameras = new List<string>(report.savedCameras)
            });
        }

        HarnessReceipt RunQaVerify(HarnessRequest req, string liveVer)
        {
            if (m_Qa == null) return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "场景缺少 Sp01ShotQa");
            m_Qa.RunIsolatedQa(req.intent.camera, out int passed, out int failed, out int pending, out _);
            return Ok(req, liveVer, new QaDataDto
            {
                camera = req.intent.camera,
                passed = passed,
                failed = failed,
                pending = pending
            });
        }
    }
}
