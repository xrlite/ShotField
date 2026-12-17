using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public static partial class Sp01HarnessTakeoverSuite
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

        static void CheckReplay(Sp01HarnessExecutor exec, string projId, WorkflowOutcome outcome, IHarnessModelAdapter phase1Adapter)
        {
            // 幂等重放 + KEY_CONFLICT 检查
            string reuseReq = outcome.receipts[1].requestId;
            var proposedSpawn = phase1Adapter.ProposeAsync("", (SceneReadDataDto)outcome.receipts[0].resultData, default).Result[0].intent;
            var replaySame = exec.Execute(new HarnessRequest
            {
                projectId = projId, taskId = "t1", requestId = reuseReq,
                baseVersion = outcome.receipts[1].baseVersion,
                intent = proposedSpawn
            });
            if (!replaySame.ok || replaySame.observedVersion != outcome.receipts[1].observedVersion)
                throw new Exception("同 requestId 同参数未返回原回执");
            var replayConflict = exec.Execute(new HarnessRequest
            {
                projectId = projId, taskId = "t1", requestId = reuseReq,
                baseVersion = outcome.receipts[1].baseVersion,
                intent = new HarnessIntent { tool = HarnessToolNames.ObjectSpawn, assetId = "phone", title = "冲突", position = new Point3Dto(), yawDeg = 0f }
            });
            if (replayConflict.ok || replayConflict.error?.code != "KEY_CONFLICT")
                throw new Exception("同 requestId 异参数应返回 KEY_CONFLICT");

        }

        static void CheckFollowLock(Sp01HarnessExecutor exec, string projId)
        {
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

        }
        static void CheckManualProp(string umbrellaId, Vector3 manualPosition)
        {
            var position = Sp01EntityRegistry.ToBase(Sp01EntityRegistry.Resolve(umbrellaId).Anchor.position);
            if (Vector2.Distance(new Vector2(position.x, position.z), new Vector2(manualPosition.x, manualPosition.z)) > 0.03f)
                throw new Exception("撤销 AI 走位时破坏了人类手动挪伞");
        }
    }
}
