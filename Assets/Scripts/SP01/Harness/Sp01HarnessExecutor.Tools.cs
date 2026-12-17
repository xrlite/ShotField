// Sp01HarnessExecutor 领域执行器分片：7 个核心业务工具的落地执行、回读校验与撤销记录。

using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public sealed partial class Sp01HarnessExecutor
    {
        static readonly string[] kBuiltinSources = { "umbrella", "phone", "bag", "block", "block1", "block2", "shop", "actor", "extra", "ground", "camera" };

        HarnessReceipt RunSceneRead(HarnessRequest req, string liveVer)
        {
            var data = new SceneReadDataDto { offset = req.intent.offset };
            var all = new List<Sp01Entity>(Sp01EntityRegistry.All);
            var stageOrItems = new List<Sp01Entity>();
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (e.Anchor == null) continue;
                if (e.kind == Sp01EntityKind.Tool) continue;
                stageOrItems.Add(e);
            }
            stageOrItems.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            data.total = stageOrItems.Count;

            int start = Mathf.Min(req.intent.offset, stageOrItems.Count);
            int end = Mathf.Min(start + 32, stageOrItems.Count);
            var pageActorIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = start; i < end; i++)
            {
                var e = stageOrItems[i];
                var a = e.Anchor;
                var item = a.GetComponent<Sp01WorldItem>();
                string asset = item != null && !string.IsNullOrEmpty(item.Source) ? item.Source : e.kind.ToString().ToLowerInvariant();
                var bp = Sp01EntityRegistry.ToBase(a.position);
                data.entities.Add(new EntitySummaryDto
                {
                    entityId = e.id,
                    kind = e.kind == Sp01EntityKind.Actor ? "actor" : "prop",
                    title = a.name,
                    assetId = SanitizeId(asset),
                    locked = State.IsEntityLocked(e.id),
                    position = ToDto(bp),
                    yawDeg = HarnessState.NormalizeYaw(Sp01EntityRegistry.BaseRotation(a).eulerAngles.y)
                });
                if (e.kind == Sp01EntityKind.Actor) pageActorIds.Add(e.id);
            }

            if (m_Perf != null)
            {
                AppendRouteIfMatch(data.routes, pageActorIds, m_Perf.leadRouteSet ? m_Perf.lead : null, m_Perf.leadFrom, m_Perf.leadTo);
                for (int i = 0; i < m_Perf.routes.Count; i++)
                {
                    var r = m_Perf.routes[i];
                    if (r != null) AppendRouteIfMatch(data.routes, pageActorIds, r.actor, r.from, r.to);
                }
            }

            if (m_Rig != null)
            {
                string lookId = m_Rig.lookTarget != null ? HarnessState.TargetIdOf(m_Rig.lookTarget) : null;
                AddTrackSummary(data.tracks, "A", lookId, m_Rig.TrajectoryOf("A"));
                AddTrackSummary(data.tracks, "B", lookId, m_Rig.TrajectoryOf("B"));
            }
            return Ok(req, liveVer, data);
        }

        HarnessReceipt RunObjectSpawn(HarnessRequest req, bool productReview)
        {
            if (!ResolveCatalogSource(req.intent.assetId, out string source, out bool isActor))
                return Fail(req, HarnessErrorCode.NOT_FOUND, false, $"目录中找不到资产 {req.intent.assetId}");

            if (productReview && (isActor || source == "ground" || source == "camera"))
                return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "共驾新增仅支持可撤销普通道具");

            string hostId = "user." + (isActor ? "actor." : "prop.") + Guid.NewGuid().ToString("N").Substring(0, 12);
            var spawned = Sp01WorldItem.Spawn(source, hostId, req.intent.title);
            if (spawned == null) return Fail(req, HarnessErrorCode.UNSUPPORTED, false, $"资产 {req.intent.assetId} 无法实例化");

            Vector3 targetBase = FromDto(req.intent.position);
            Sp01EntityRegistry.ApplyBasePose(hostId, targetBase, req.intent.yawDeg);
            Sp01WorldPlacement.Land(spawned, UnityEngine.Object.FindObjectsByType<Sp01WorldItem>());
            Vector3 actualBase = Sp01EntityRegistry.ToBase(spawned.transform.position);
            float actualYaw = HarnessState.NormalizeYaw(Sp01EntityRegistry.BaseRotation(spawned.transform).eulerAngles.y);
            if (Vector2.Distance(new Vector2(actualBase.x, actualBase.z), new Vector2(targetBase.x, targetBase.z)) > 0.02f
                || Mathf.Abs(Mathf.DeltaAngle(actualYaw, req.intent.yawDeg)) > 1.0f)
            {
                spawned.gameObject.SetActive(false);
                spawned.GetComponent<Sp01Piece>().pieceId = "";
                return Fail(req, HarnessErrorCode.VERIFY_FAILED, false, "生成对象后位姿回读超出容差，已隔离回滚");
            }

            string afterDigest = ComputeTargetDigest(hostId);
            State.PushUndo(new HarnessUndoStep
            {
                requestId = req.requestId,
                taskId = req.taskId,
                projectId = req.projectId,
                tool = req.intent.tool,
                targetId = hostId,
                expectedVersionAfterAgent = afterDigest,
                expectedVersionBeforeAgent = "missing",
                undoAction = () =>
                {
                    if (spawned == null) return false;
                    spawned.gameObject.SetActive(false);
                    if (spawned.TryGetComponent<Sp01Piece>(out var p)) p.pieceId = "";
                    return !spawned.gameObject.activeSelf;
                }
            });

            return Ok(req, CurrentVersion(), new EntitySummaryDto
            {
                entityId = hostId,
                kind = isActor ? "actor" : "prop",
                title = spawned.name,
                assetId = req.intent.assetId,
                locked = State.IsEntityLocked(hostId),
                position = ToDto(actualBase),
                yawDeg = actualYaw
            });
        }

        HarnessReceipt RunObjectMove(HarnessRequest req, bool productReview)
        {
            var e = Sp01EntityRegistry.Resolve(req.intent.entityId);
            if (e == null || e.Anchor == null || !string.Equals(e.id, req.intent.entityId, StringComparison.OrdinalIgnoreCase))
                return Fail(req, HarnessErrorCode.NOT_FOUND, false, $"找不到规范实体 {req.intent.entityId}");

            var item = e.Anchor.GetComponent<Sp01WorldItem>();
            if (item == null && e.kind == Sp01EntityKind.Camera)
                return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "摄影机轨迹请使用 camera.set_trajectory");

            if (productReview)
            {
                var orientation = Sp01EntityRegistry.BaseRotation(e.Anchor);
                var yawOnly = Quaternion.Euler(0f, orientation.eulerAngles.y, 0f);
                if (Quaternion.Angle(orientation, yawOnly) > 0.05f)
                    return Fail(req, HarnessErrorCode.UNSUPPORTED, false, "道具含俯仰或滚转，此预览不能无损回退");
            }
            Vector3 prevBase = Sp01EntityRegistry.ToBase(e.Anchor.position);
            float prevYaw = HarnessState.NormalizeYaw(Sp01EntityRegistry.BaseRotation(e.Anchor).eulerAngles.y);
            Vector3 targetBase = FromDto(req.intent.position);
            if (!Sp01EntityRegistry.ApplyBasePose(e.id, targetBase, req.intent.yawDeg))
                return Fail(req, HarnessErrorCode.VERIFY_FAILED, false, "应用基准位姿失败");

            Vector3 actualBase = Sp01EntityRegistry.ToBase(e.Anchor.position);
            float actualYaw = HarnessState.NormalizeYaw(Sp01EntityRegistry.BaseRotation(e.Anchor).eulerAngles.y);
            if (Vector3.Distance(actualBase, targetBase) > 0.02f || Mathf.Abs(Mathf.DeltaAngle(actualYaw, req.intent.yawDeg)) > 1.0f)
            {
                Sp01EntityRegistry.ApplyBasePose(e.id, prevBase, prevYaw);
                return Fail(req, HarnessErrorCode.VERIFY_FAILED, false, "移动回读验证未通过，已回滚原位姿");
            }

            State.PushUndo(new HarnessUndoStep
            {
                requestId = req.requestId,
                taskId = req.taskId,
                projectId = req.projectId,
                tool = req.intent.tool,
                targetId = e.id,
                expectedVersionAfterAgent = ComputeTargetDigest(e.id),
                undoAction = () => Sp01EntityRegistry.ApplyBasePose(e.id, prevBase, prevYaw) &&
                    Vector3.Distance(Sp01EntityRegistry.ToBase(e.Anchor.position), prevBase) < 0.002f &&
                    Mathf.Abs(Mathf.DeltaAngle(HarnessState.NormalizeYaw(Sp01EntityRegistry.BaseRotation(e.Anchor).eulerAngles.y), prevYaw)) < 0.1f
            });

            return Ok(req, CurrentVersion(), new EntitySummaryDto
            {
                entityId = e.id,
                kind = e.kind == Sp01EntityKind.Actor ? "actor" : "prop",
                title = e.Anchor.name,
                assetId = item != null ? SanitizeId(item.Source) : e.kind.ToString().ToLowerInvariant(),
                locked = State.IsEntityLocked(e.id),
                position = ToDto(actualBase),
                yawDeg = actualYaw
            });
        }

    }
}
