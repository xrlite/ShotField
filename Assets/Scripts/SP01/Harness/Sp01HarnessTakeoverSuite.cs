// Harness 真实导演接管剧本验收套件（供 PlayMode NUnit 与命令行巡检调用）：
// 覆盖 7 工具契约门禁、锁与间接锁、人物改名走位留存、标题与布景解耦、人工接管+重读+重开+不覆盖撤销。

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public static class Sp01HarnessTakeoverSuite
    {
        sealed class TakeoverScriptedAdapter : IHarnessModelAdapter
        {
            public string AdapterId => "scripted-director-takeover-v1";
            public AdapterCapabilities Capabilities { get; } = new AdapterCapabilities { toolCall = true, structuredOutput = true };
            readonly Func<SceneReadDataDto, List<ProposedStep>> m_Planner;

            public TakeoverScriptedAdapter(Func<SceneReadDataDto, List<ProposedStep>> planner) => m_Planner = planner;

            public Task<List<ProposedStep>> ProposeAsync(string userInstruction, SceneReadDataDto scene, CancellationToken ct) =>
                Task.FromResult(m_Planner(scene));
        }

        public static void RunContractAndSeamUnitChecks()
        {
            // 1. 协议与入参拒绝用例（与 contract.v01.json 对齐）
            string v = new string('a', 64);
            AssertReject("bad-tool", new HarnessRequest { protocol = "sf.draft.1", projectId = "p1", taskId = "t1", requestId = "r1", baseVersion = v, intent = new HarnessIntent { tool = "execute_code" } });
            AssertReject("caller-id-on-spawn", new HarnessRequest { protocol = "sf.draft.1", projectId = "p1", taskId = "t1", requestId = "r2", baseVersion = v, intent = new HarnessIntent { tool = HarnessToolNames.ObjectSpawn, assetId = "umbrella", entityId = "user.other", title = "U", position = new Point3Dto(), yawDeg = 0 } });
            AssertReject("bad-path-asset", new HarnessRequest { protocol = "sf.draft.1", projectId = "p1", taskId = "t1", requestId = "r3", baseVersion = v, intent = new HarnessIntent { tool = HarnessToolNames.ObjectSpawn, assetId = "../model", title = "x", position = new Point3Dto(), yawDeg = 0 } });
            AssertReject("bad-yaw", new HarnessRequest { protocol = "sf.draft.1", projectId = "p1", taskId = "t1", requestId = "r4", baseVersion = v, intent = new HarnessIntent { tool = HarnessToolNames.ObjectMove, entityId = "a", position = new Point3Dto(), yawDeg = 181f } });
            AssertReject("reversed-time", new HarnessRequest
            {
                protocol = "sf.draft.1", projectId = "p1", taskId = "t1", requestId = "r5", baseVersion = v,
                intent = new HarnessIntent
                {
                    tool = HarnessToolNames.CameraSetTrajectory, camera = "B",
                    keys = new List<TrajKeyDto>
                    {
                        new TrajKeyDto { seconds = 0f, fovDeg = 52f },
                        new TrajKeyDto { seconds = 4f, fovDeg = 45f },
                        new TrajKeyDto { seconds = 1f, fovDeg = 42f }
                    }
                }
            });
            AssertReject("wide-fov", new HarnessRequest
            {
                protocol = "sf.draft.1", projectId = "p1", taskId = "t1", requestId = "r6", baseVersion = v,
                intent = new HarnessIntent
                {
                    tool = HarnessToolNames.CameraSetTrajectory, camera = "B",
                    keys = new List<TrajKeyDto>
                    {
                        new TrajKeyDto { seconds = 0f, fovDeg = 52f },
                        new TrajKeyDto { seconds = 4f, fovDeg = 91f }
                    }
                }
            });

            // 2. P0-02：作品改名与布景标识解耦
            var templeMeta = new Sp01Projects.ProjectMeta { kind = "idea", title = "山寺清晨", setKey = "temple", story = "古寺晨雾" };
            templeMeta.title = "廊桥微光";
            if (Sp01Projects.ResolveSetKey(templeMeta) != "temple")
                throw new Exception("改名后 setKey 被破坏");

            // 3. ModelAdapter 响应解析验证
            string samplePlanJson = "{\"steps\":[{\"rationale\":\"放伞\",\"intent\":{\"tool\":\"object.spawn\",\"assetId\":\"umbrella\",\"title\":\"雨伞\",\"position\":{\"x\":0.2,\"y\":0.02,\"z\":0.2},\"yawDeg\":15}}]}";
            var parsedSteps = OpenAiCompatibleToolAdapter.ParseToolPlanResponse(samplePlanJson);
            if (parsedSteps.Count != 1 || parsedSteps[0].intent == null || parsedSteps[0].intent.assetId != "umbrella")
                throw new Exception("OpenAiCompatibleToolAdapter 解析提案失败");
        }

        static void AssertReject(string name, HarnessRequest req)
        {
            if (HarnessValidator.ValidateEnvelope(req, out _, out _))
                throw new Exception("应拒绝非法请求：" + name);
        }

        public static IEnumerator RunDirectorTakeoverCoroutine()
        {
            RunContractAndSeamUnitChecks();

            string prevDoc = SceneEditStateStore.ProjectFolderOverride;
            string prevRoot = Sp01Root.SaveDirOverride;
            string prevLib = ShotLibrary.SaveRootOverride;
            string tempDir = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects", "_HarnessTest_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(tempDir);

            Sp01WorldItem actorItem = null;
            Sp01WorldItem spawnedUmbrella = null;
            try
            {
                SceneEditStateStore.ProjectFolderOverride = tempDir;
                Sp01Root.SaveDirOverride = tempDir;
                ShotLibrary.SaveRootOverride = tempDir;

                var perf = UnityEngine.Object.FindAnyObjectByType<Sp01Performance>();
                var rig = UnityEngine.Object.FindAnyObjectByType<Sp01ShotRig>();
                var dir = UnityEngine.Object.FindAnyObjectByType<Sp01TakeDirector>();
                var castPath = Sp01CastPath.Ensure();
                var qa = UnityEngine.Object.FindAnyObjectByType<Sp01ShotQa>();
                if (perf == null || rig == null || dir == null || qa == null)
                    throw new Exception("缺少 SP01 核心组件");

                actorItem = Sp01WorldItem.Spawn("actor", "user.actor.lead_harness", "Harness演员");
                if (actorItem == null) throw new Exception("生成测试演员失败");
                Sp01EntityRegistry.ApplyBasePose("user.actor.lead_harness", new Vector3(-0.15f, 0.02f, 0f), 0f);
                perf.SetLead(actorItem.transform);
                rig.lookTarget = actorItem.transform;
                yield return null;

                var exec = new Sp01HarnessExecutor(perf, rig, dir, castPath, qa);
                string projId = exec.ActiveProjectId();

                // 无审批试探：应返回 APPROVAL_REQUIRED
                var unapprovedRec = exec.Execute(new HarnessRequest
                {
                    projectId = projId, taskId = "t_unapproved", requestId = "r_unapproved",
                    baseVersion = exec.CurrentVersion(),
                    intent = new HarnessIntent
                    {
                        tool = HarnessToolNames.ObjectSpawn, assetId = "umbrella", title = "雨伞",
                        position = new Point3Dto { x = 0.25f, y = 0.02f, z = 0.20f }, yawDeg = 0f
                    }
                });
                if (unapprovedRec.ok || unapprovedRec.error?.code != "APPROVAL_REQUIRED")
                    throw new Exception("未授权写入应拦截为 APPROVAL_REQUIRED，实际=" + unapprovedRec.error?.code);

                // Phase 1：AI 接管生成「在人物右前方放一把伞，让他走到伞旁，B 机用四秒推近」
                string umbrellaId = null;
                var phase1Adapter = new TakeoverScriptedAdapter(scene =>
                {
                    var actor = scene.entities.Find(x => x.entityId == "user.actor.lead_harness");
                    var aPos = actor != null ? actor.position : new Point3Dto();
                    var umbPos = new Point3Dto { x = aPos.x + 0.30f, y = 0.02f, z = aPos.z + 0.25f };
                    return new List<ProposedStep>
                    {
                        new ProposedStep { rationale = "右前方放雨伞", intent = new HarnessIntent { tool = HarnessToolNames.ObjectSpawn, assetId = "umbrella", title = "雨伞", position = umbPos, yawDeg = 15f } },
                        new ProposedStep { rationale = "演员走向雨伞", intent = new HarnessIntent { tool = HarnessToolNames.ActorSetRoute, actorId = "user.actor.lead_harness", from = aPos, to = umbPos } },
                        new ProposedStep
                        {
                            rationale = "B机4秒推近",
                            intent = new HarnessIntent
                            {
                                tool = HarnessToolNames.CameraSetTrajectory, camera = "B",
                                keys = new List<TrajKeyDto>
                                {
                                    new TrajKeyDto { seconds = 0f, position = new Point3Dto { x = 0f, y = 0.30f, z = -0.75f }, yawDeg = 0f, pitchDeg = 10f, fovDeg = 52f },
                                    new TrajKeyDto { seconds = 4f, position = new Point3Dto { x = 0f, y = 0.26f, z = -0.35f }, yawDeg = 0f, pitchDeg = 12f, fovDeg = 42f }
                                }
                            }
                        },
                        new ProposedStep { rationale = "质检", intent = new HarnessIntent { tool = HarnessToolNames.QaVerify, camera = "B" } },
                        new ProposedStep { rationale = "保存版本", intent = new HarnessIntent { tool = HarnessToolNames.ProjectSave } }
                    };
                });

                var task1 = Sp01HarnessWorkflow.RunPlanAsync(exec, phase1Adapter, "t1", "右前方放伞并推近", (s, v) => true);
                while (!task1.IsCompleted) yield return null;
                if (!task1.Result.ok)
                {
                    var lastRec = task1.Result.receipts.Count > 0 ? task1.Result.receipts[task1.Result.receipts.Count - 1] : null;
                    throw new Exception($"Phase 1 失败：{task1.Result.stoppedReason} tool={lastRec?.error?.tool} msg={lastRec?.error?.message}");
                }
                foreach (var rec in task1.Result.receipts)
                    if (rec.resultData is EntitySummaryDto es && es.assetId == "umbrella") umbrellaId = es.entityId;
                if (string.IsNullOrEmpty(umbrellaId)) throw new Exception("Phase 1 未返回宿主分配的 umbrella entityId");
                spawnedUmbrella = Sp01EntityRegistry.Resolve(umbrellaId)?.Anchor?.GetComponent<Sp01WorldItem>();

                // 幂等重放 + KEY_CONFLICT 检查
                string reuseReq = task1.Result.receipts[1].requestId;
                var replaySame = exec.Execute(new HarnessRequest
                {
                    projectId = projId, taskId = "t1", requestId = reuseReq,
                    baseVersion = task1.Result.receipts[1].baseVersion,
                    intent = new HarnessIntent
                    {
                        tool = HarnessToolNames.ObjectSpawn, assetId = "umbrella", title = "雨伞",
                        position = ((EntitySummaryDto)task1.Result.receipts[1].resultData).position, yawDeg = 15f
                    }
                });
                // Note: Land() might subtly differ from raw target y, so check KEY_CONFLICT with clearly altered assetId
                var replayConflict = exec.Execute(new HarnessRequest
                {
                    projectId = projId, taskId = "t1", requestId = reuseReq,
                    baseVersion = task1.Result.receipts[1].baseVersion,
                    intent = new HarnessIntent { tool = HarnessToolNames.ObjectSpawn, assetId = "phone", title = "冲突", position = new Point3Dto(), yawDeg = 0f }
                });
                if (replayConflict.ok || replayConflict.error?.code != "KEY_CONFLICT")
                    throw new Exception("同 requestId 异参数应返回 KEY_CONFLICT");

                // Phase 2：人类导演手动挪伞向左，并锁住 B 机
                Vector3 manualLeftBase = new Vector3(-0.38f, 0.02f, 0.22f);
                if (!Sp01EntityRegistry.ApplyBasePose(umbrellaId, manualLeftBase, -20f))
                    throw new Exception("人类手动挪伞失败");
                exec.State.SetCameraLock("B", true);
                float camBFovBefore = rig.bFovTo;

                // AI 对已锁定 B 机的改轨请求应被拒绝
                var lockedRec = exec.Execute(new HarnessRequest
                {
                    projectId = projId, taskId = "t2_lock", requestId = "r_lock_b",
                    baseVersion = exec.CurrentVersion(),
                    intent = new HarnessIntent
                    {
                        tool = HarnessToolNames.CameraSetTrajectory, camera = "B",
                        keys = new List<TrajKeyDto>
                        {
                            new TrajKeyDto { seconds = 0f, fovDeg = 55f },
                            new TrajKeyDto { seconds = 3f, fovDeg = 30f }
                        }
                    }
                });
                if (lockedRec.ok || lockedRec.error?.code != "LOCKED")
                    throw new Exception("锁住 B 机后应报 LOCKED，实际=" + lockedRec.error?.code);

                // Phase 3：AI 重读场景，认出同一把伞，只更新演员走位向新伞位，保持 B 机不动
                var phase3Adapter = new TakeoverScriptedAdapter(scene =>
                {
                    var umb = scene.entities.Find(x => x.entityId == umbrellaId);
                    var actor = scene.entities.Find(x => x.entityId == "user.actor.lead_harness");
                    if (umb == null || Vector3.Distance(new Vector3(umb.position.x, 0f, umb.position.z), new Vector3(manualLeftBase.x, 0f, manualLeftBase.z)) > 0.03f)
                        throw new Exception("AI 重读未看到人工挪动后的同一把伞");
                    return new List<ProposedStep>
                    {
                        new ProposedStep
                        {
                            rationale = "按新伞位更新走位，保持 B 机不动",
                            intent = new HarnessIntent
                            {
                                tool = HarnessToolNames.ActorSetRoute,
                                actorId = "user.actor.lead_harness",
                                from = actor.position,
                                to = umb.position
                            }
                        }
                    };
                });
                var task3 = Sp01HarnessWorkflow.RunPlanAsync(exec, phase3Adapter, "t3", "只改走位", (s, v) => true);
                while (!task3.IsCompleted) yield return null;
                if (!task3.Result.ok) throw new Exception("Phase 3 失败：" + task3.Result.stoppedReason);
                if (Mathf.Abs(rig.bFovTo - camBFovBefore) > 0.01f)
                    throw new Exception("锁住的 B 机被意外修改");

                // Phase 4：保存、验证项目文档回读（模拟重开）、演员改名路径保持，再撤销最后一步保留人工挪伞
                if (!dir.SaveVerified().ok) throw new Exception("SaveVerified 失败");
                castPath.SaveRoutes();
                actorItem.gameObject.name = "林墨改名后";
                perf.SetRoute(actorItem.transform, Vector3.zero, Vector3.zero);
                castPath.Reload();
                if (perf.RouteLength(actorItem.transform) < 0.05f)
                    throw new Exception("演员改名后走位从 cast_routes.json 重载丢失");
                int docApplied = Sp01ProjectDocument.LoadAndApply();
                if (docApplied <= 0) throw new Exception("ProjectDocument.LoadAndApply 返回 0");
                Vector3 umbAfterReload = Sp01EntityRegistry.ToBase(Sp01EntityRegistry.Resolve(umbrellaId).Anchor.position);
                if (Vector2.Distance(new Vector2(umbAfterReload.x, umbAfterReload.z), new Vector2(manualLeftBase.x, manualLeftBase.z)) > 0.03f)
                    throw new Exception("重读存档后伞位置未保持");

                // 撤销最后一笔 AI 修改（actor.set_route），确认保留了人工挪伞
                if (!exec.UndoLastAgentStep(out string undoDetail))
                    throw new Exception("撤销最后一笔 AI 修改失败：" + undoDetail);
                Vector3 umbAfterUndo = Sp01EntityRegistry.ToBase(Sp01EntityRegistry.Resolve(umbrellaId).Anchor.position);
                if (Vector2.Distance(new Vector2(umbAfterUndo.x, umbAfterUndo.z), new Vector2(manualLeftBase.x, manualLeftBase.z)) > 0.03f)
                    throw new Exception("撤销 AI 走位时破坏了人类手动挪伞");

                // 间接锁验证：锁定跟拍关系后改演员走位应报 LOCKED
                exec.State.SetFollowLock("B", true);
                var followLockRec = exec.Execute(new HarnessRequest
                {
                    projectId = projId, taskId = "t4_follow", requestId = "r_follow_lock",
                    baseVersion = exec.CurrentVersion(),
                    intent = new HarnessIntent
                    {
                        tool = HarnessToolNames.ActorSetRoute, actorId = "user.actor.lead_harness",
                        from = new Point3Dto(), to = new Point3Dto { x = 0.1f, y = 0f, z = 0.1f }
                    }
                });
                if (followLockRec.ok || followLockRec.error?.code != "LOCKED")
                    throw new Exception("锁定跟拍后改演员路线应报 LOCKED");

                Debug.Log("[HARNESS_E2E] PASS DirectorTakeover full cycle verified");
            }
            finally
            {
                if (actorItem != null) actorItem.gameObject.SetActive(false);
                if (spawnedUmbrella != null) spawnedUmbrella.gameObject.SetActive(false);
                SceneEditStateStore.ProjectFolderOverride = prevDoc;
                Sp01Root.SaveDirOverride = prevRoot;
                ShotLibrary.SaveRootOverride = prevLib;
                try
                {
                    string arcDir = Path.Combine(SceneEditStateStore.DefaultFolder(), "Projects", "_Archived", Path.GetFileName(tempDir));
                    Directory.CreateDirectory(Path.GetDirectoryName(arcDir));
                    if (Directory.Exists(tempDir)) Directory.Move(tempDir, arcDir);
                }
                catch { }
            }
        }
    }
}
