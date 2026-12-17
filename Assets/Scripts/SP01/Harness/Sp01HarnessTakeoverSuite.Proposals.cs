using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public static partial class Sp01HarnessTakeoverSuite
    {
        public static void RunProposalProtocolChecks()
        {
            var quote = new ProposedStep { rationale = "把道具移到「雨棚」旁，导演说：\"停\"",
                intent = new HarnessIntent { tool = HarnessToolNames.ObjectMove, entityId = "user.prop.bus",
                    position = new Point3Dto { x = 0.2f }, yawDeg = 15 } };
            var json = JsonConvert.SerializeObject(new { steps = new[] { new { rationale = quote.rationale,
                intent = new { tool = quote.intent.tool, entityId = quote.intent.entityId,
                    position = quote.intent.position, yawDeg = quote.intent.yawDeg } } } });
            var wrapped = JsonConvert.SerializeObject(new { choices = new[] { new { message = new { content = "```json\n" + json + "\n```" } } } });
            foreach (string value in new[] { json, wrapped })
            {
                var plan = OpenAiCompatibleToolAdapter.ParseToolPlanResponse(value);
                Require(plan.Count == 1 && plan[0].rationale == quote.rationale && plan[0].intent.yawDeg == 15, "响应解包/转义");
            }
            foreach (string value in new[] { "{", "{}", "{\"choices\":[]}", json.Replace("15", "181"),
                json.Replace("\"yawDeg\":15", "\"unexpected\":15"), json.Replace("user.prop.bus", "../bus"),
                json.Replace("\"yawDeg\":15", "\"yawDeg\":15,\"yawDeg\":90"),
                "{\"steps\":[{\"rationale\":\"镜头\",\"intent\":{\"tool\":\"camera.set_trajectory\",\"camera\":\"B\",\"keys\":[null,null]}}]}",
                "{\"steps\":[{\"rationale\":\"镜头\",\"intent\":{\"tool\":\"camera.set_trajectory\",\"camera\":\"B\",\"keys\":[{\"seconds\":0,\"position\":{\"x\":0,\"y\":0,\"z\":0},\"yawDeg\":0,\"pitchDeg\":0,\"fovDeg\":91},{\"seconds\":1,\"position\":{\"x\":0,\"y\":0,\"z\":0},\"yawDeg\":0,\"pitchDeg\":0,\"fovDeg\":52}]}}]}" })
                Require(OpenAiCompatibleToolAdapter.ParseToolPlanResponse(value).Count == 0, "非法响应应拒绝");
        }

        sealed class FailingProposalAdapter : IHarnessModelAdapter
        {
            readonly Exception m_Error;
            public FailingProposalAdapter(Exception error) => m_Error = error;
            public string AdapterId => "test-adapter";
            public AdapterCapabilities Capabilities => new AdapterCapabilities();
            public Task<List<ProposedStep>> ProposeAsync(string userInstruction, SceneReadDataDto scene, CancellationToken ct) =>
                Task.FromException<List<ProposedStep>>(m_Error);
        }

        public static IEnumerator RunBusProposalReviewCoroutine()
        {
            var preset = Array.Find(Sp01Projects.StoryPresets, x => x.key == "bus");
            Require(preset.title == "雨夜末班车", "公交站预设已变");
            // Materialize a deterministic bus-story fixture in the live SP01 test scene.
            // Do not use the existing project's automatic online idea-seeding path.
            string previous = SceneEditStateStore.ProjectFolderOverride;
            string folder = Path.Combine(Path.GetTempPath(), "ShotFieldBusProposal_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            Sp01WorldItem actor = null, umbrella = null;
            var perf = UnityEngine.Object.FindAnyObjectByType<Sp01Performance>();
            var rig = UnityEngine.Object.FindAnyObjectByType<Sp01ShotRig>();
            bool previousReplay = Sp01Session.Replaying;
            try
            {
                SceneEditStateStore.ProjectFolderOverride = folder;
                Require(perf != null && rig != null, "SP01 没有摄影机或表演组件");
                const string actorId = "user.actor.bus_fixture";
                const string umbrellaId = "user.prop.bus_fixture";
                actor = Sp01WorldItem.Spawn("actor", actorId, "站台年轻人");
                umbrella = Sp01WorldItem.Spawn("umbrella", umbrellaId, "站台雨伞");
                Require(actor != null && umbrella != null, "公交站测试道具创建失败");
                Sp01EntityRegistry.ApplyBasePose(actorId, new Vector3(-0.14f, 0.02f, 0f), 0);
                Sp01EntityRegistry.ApplyBasePose(umbrellaId, new Vector3(0.23f, 0.02f, 0.12f), 0);
                perf.SetLead(actor.transform);
                perf.SetRoute(actor.transform, new Vector3(-0.14f, 0f, 0f), new Vector3(-0.04f, 0f, 0.12f));
                yield return null;

                var exec = new Sp01HarnessExecutor(perf, rig);
                var session = new HarnessProposalSession(exec);
                string version = exec.CurrentVersion();
                var failures = new (IHarnessModelAdapter, HarnessErrorCode)[]
                {
                    (new FailingProposalAdapter(new TimeoutException()), HarnessErrorCode.TIMEOUT),
                    (new FailingProposalAdapter(new WebException("offline test")), HarnessErrorCode.VERIFY_FAILED),
                    (new OpenAiCompatibleToolAdapter(null, null, () => ""), HarnessErrorCode.VERIFY_FAILED)
                };
                foreach (var pair in failures)
                {
                    var result = session.ProposeAsync(preset.script, pair.Item1);
                    while (!result.IsCompleted) yield return null;
                    Require(result.Result.phase == HarnessProposalPhase.Failed &&
                        result.Result.error.code == pair.Item2.ToString() && exec.CurrentVersion() == version, "在线失败不能改变场景");
                }

                var adapter = new OfflineRuleHarnessAdapter();
                var pending = session.ProposeAsync(preset.script, adapter);
                while (!pending.IsCompleted) yield return null;
                var ready = pending.Result;
                Require(ready.phase == HarnessProposalPhase.ReadyForReview && ready.adapterId == adapter.AdapterId &&
                    ready.steps.Count >= 3 && exec.CurrentVersion() == version, "离线未产生至少三项只读提案");
                foreach (var item in ready.steps)
                    Require(!string.IsNullOrEmpty(item.before.summary) && !string.IsNullOrEmpty(item.after.summary) &&
                        item.before.summary != item.after.summary && item.risk == HarnessRisk.L2, "缺少改前/改后提案");
                var route = ready.steps.Find(p => p.tool == HarnessToolNames.ActorSetRoute);
                var spawn = ready.steps.Find(p => p.tool == HarnessToolNames.ObjectSpawn);
                Require(route != null && route.targetId == actorId && spawn != null && route.before.from != null && route.after.to != null, "缺少可读路线或道具");

                var lockedCandidate = ready.steps.Find(p => p.tool == HarnessToolNames.CameraSetTrajectory || p.tool == HarnessToolNames.ObjectMove);
                Require(lockedCandidate != null, "无独立可锁目标");
                if (lockedCandidate.tool == HarnessToolNames.CameraSetTrajectory) exec.State.SetCameraLock(lockedCandidate.targetId, true);
                else exec.State.SetEntityLock(lockedCandidate.targetId, true);
                var lockedView = session.GetReview();
                Require(lockedView.steps[lockedCandidate.stepIndex].IsLocked, "预览没有反映实时锁");
                // Lock changes invalidate reviewed writes. Re-create a review against the new locked version.
                session = new HarnessProposalSession(exec);
                pending = session.ProposeAsync(preset.script, adapter);
                while (!pending.IsCompleted) yield return null;
                ready = pending.Result;
                Require(ready.steps[lockedCandidate.stepIndex].status == ProposalStepStatus.Locked, "重读锁丢失");
                Require(session.AcceptStep(lockedCandidate.stepIndex).error.code == "LOCKED", "已锁步骤可被写入");
                Sp01Session.Replaying = true;
                var busyBatch = session.AcceptAllUnlocked();
                Require(busyBatch.Count == ready.steps.Count &&
                    busyBatch[route.stepIndex].error.code == "BUSY" &&
                    busyBatch[lockedCandidate.stepIndex].error.code == "LOCKED" && exec.State.UndoCount == 0,
                    "批次必须分别报告 BUSY 与 LOCKED，不能写入");
                Sp01Session.Replaying = false;
                Require(session.SkipStep(lockedCandidate.stepIndex), "锁项应可跳过");
                var accepted = session.AcceptStep(route.stepIndex);
                Require(accepted.ok && session.AcceptStep(route.stepIndex).requestId == accepted.requestId && exec.State.UndoCount == 1, "单项采纳或幂等失败");
                // Keep a pending step to explicitly exercise the takeover gate before skipping it in UI.
                var manual = new Vector3(-0.32f, 0.02f, 0.18f);
                Require(Sp01EntityRegistry.ApplyBasePose(umbrellaId, manual, -20), "人工挪道具失败");
                session.NotifyDirectorTakeover(umbrellaId);
                Require(session.AcceptStep(spawn.stepIndex).error.code == "STALE", "接管后仍可写");
                var reread = exec.ReadProposalScene(exec.ActiveProjectId(), "bus_read", exec.CurrentVersion());
                Require(reread.ok && reread.observedVersion != accepted.observedVersion, "接管后未读到新版本");
                Require(session.UndoLastAiAction().ok && session.GetReview().phase == HarnessProposalPhase.RolledBack, "本会话路线撤销失败");
                Require(Vector3.Distance(Sp01EntityRegistry.ToBase(umbrella.transform.position), manual) < 0.02f, "撤销误伤人工道具");
                var after = (SceneReadDataDto)exec.ReadProposalScene(exec.ActiveProjectId(), "bus_done", exec.CurrentVersion()).resultData;
                var restored = after.routes.Find(r => r.actorId == route.targetId);
                Require(restored != null && Mathf.Abs(restored.to.x - route.before.to.x) < 0.01f &&
                    Mathf.Abs(restored.to.z - route.before.to.z) < 0.01f, "没有恢复原走位");

                var sameTarget = new HarnessProposalSession(exec);
                pending = sameTarget.ProposeAsync(preset.script, adapter);
                while (!pending.IsCompleted) yield return null;
                int sameRoute = pending.Result.steps.Find(p => p.tool == HarnessToolNames.ActorSetRoute).stepIndex;
                Require(sameTarget.AcceptStep(sameRoute).ok, "同目标冲突场景未完成采纳");
                perf.SetRoute(actor.transform, Vector3.zero, new Vector3(0.13f, 0f, 0.19f));
                sameTarget.NotifyDirectorTakeover();
                var conflict = sameTarget.UndoSessionAiChanges();
                Require(conflict.Count == 1 && conflict[0].error.code == "STALE" &&
                    Mathf.Abs(perf.leadTo.z - 0.19f) < 0.001f, "同目标人工路线被撤销覆盖");

                if (lockedCandidate.tool == HarnessToolNames.CameraSetTrajectory)
                {
                    exec.State.SetCameraLock("B", false);
                    var director = UnityEngine.Object.FindAnyObjectByType<Sp01TakeDirector>();
                    int manualHistory = director.UndoDepth;
                    var lens = new HarnessProposalSession(exec);
                    pending = lens.ProposeAsync(preset.script, adapter);
                    while (!pending.IsCompleted) yield return null;
                    int b = pending.Result.steps.Find(p => p.tool == HarnessToolNames.CameraSetTrajectory).stepIndex;
                    Require(lens.AcceptStep(b).ok && director.UndoDepth == manualHistory, "采纳镜头污染人工撤销栈");
                    Require(lens.UndoLastAiAction().ok && director.UndoDepth == manualHistory, "撤销镜头污染人工撤销栈");
                }
            }
            finally
            {
                Sp01Session.Replaying = previousReplay;
                if (actor != null) actor.gameObject.SetActive(false);
                if (umbrella != null) umbrella.gameObject.SetActive(false);
                SceneEditStateStore.ProjectFolderOverride = previous;
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        static void Require(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }
    }
}
