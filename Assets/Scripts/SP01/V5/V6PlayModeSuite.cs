// V6 编辑器内 PlayMode 端到端断言套件（仅 UNITY_EDITOR 编译，不进入 Android Player 包体）。
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ShotField.SP01.Harness;
using ShotField.SP01.V5.Architecture;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShotField.SP01.V5
{
    public static partial class V6PlayModeSuite
    {
        /// <summary>0.2.4 必检清单：测试只能增加检查项，禁止静默减少（V6ElasticCrewAndPerfTests 逐项核对）。</summary>
        public static readonly string[] RequiredCheckIds =
        {
            "crew.init1", "crew.solo_claim", "crew.solo_lock", "crew.solo_cycle",
            "crew.scale3", "crew.remote_lead", "crew.remote_friend", "crew.no_steal",
            "crew.leave2", "crew.leave1",
            "shell.alive", "voice.status", "voice.cycle", "voice.lock", "voice.unlock",
            "idle.attached", "idle.found", "idle.weight_up", "idle.grounded", "idle.yield",
            "harness.deny", "harness.ctx", "harness.all11", "harness.fallback",
            "desk.found", "desk.initial", "desk.zero_redundant",
            "harness.tool.scene_read", "harness.tool.object_spawn", "harness.tool.object_move",
            "harness.tool.actor_set_route", "harness.tool.camera_set_trajectory",
            "harness.tool.qa_verify", "harness.tool.project_save", "harness.tool.canvas_plan",
            "harness.tool.subject_register", "harness.tool.mesh_parametric", "harness.tool.timeline_autocut",
            "harness.mode.simulated_model", "harness.mode.offline_rule", "harness.mode.real_online"
        };

        sealed class CapturingOnlineAdapter : IHarnessModelAdapter
        {
            public string AdapterId => "test-online-capture";
            public AdapterCapabilities Capabilities => new AdapterCapabilities { toolCall = true };
            public SceneReadDataDto LastSceneContext;
            public bool ThrowError;

            public async Task<List<ProposedStep>> ProposeAsync(string goal, SceneReadDataDto scene, CancellationToken ct)
            {
                LastSceneContext = scene;
                await Task.Delay(25, ct);
                if (ThrowError) throw new TimeoutException("simulated network timeout");
                return new List<ProposedStep>
                {
                    new ProposedStep { rationale = "先读场景", intent = new HarnessIntent { tool = HarnessToolNames.SceneRead } },
                    new ProposedStep { rationale = "规划画布", intent = new HarnessIntent { tool = HarnessToolNames.CanvasPlan, instruction = goal } }
                };
            }
        }

        public static IEnumerator RunAll(Action<string, bool, string> check)
        {
            void Check(string id, bool cond, string msg) => check?.Invoke(id, cond, msg);

            V5ElasticCrewRoster.ResetForTest();
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/SP01_Studio.unity", LoadSceneMode.Single);
            for (int i = 0; i < 8; i++) yield return null;

            string createdProj = null;
            var channel = UnityEngine.Object.FindAnyObjectByType<Sp01SpatialChannel>();
            if (channel != null) channel.HandleActionTap("ACT_PROJECT_ideabus");
            else Sp01GuideCard.Choose("ideabus");
            float deadline = Time.realtimeSinceStartup + 20f;
            while (Sp01Projects.Home && Time.realtimeSinceStartup < deadline) yield return null;
            createdProj = Sp01Projects.CurrentId;
            for (int i = 0; i < 4; i++) yield return null;
            var stageComp = UnityEngine.Object.FindAnyObjectByType<Sp01ProjectStage>(FindObjectsInactive.Include);
            while (stageComp != null && stageComp.IsSeedingIdea && Time.realtimeSinceStartup < deadline) yield return null;
            for (int i = 0; i < 6; i++) yield return null;

            // 1) 1人 / 2人 / 3人弹性剧组
            var roster = V5ElasticCrewRoster.Shared;
            roster.SyncActorsFromScene();
            roster.EnsureActorSlot("user.actor.lead", "主角");
            roster.EnsureActorSlot("user.actor.friend", "配角");
            Check("crew.init1", roster.MemberCount == 1, "starts with 1 solo local director, got " + roster.MemberCount);

            roster.ClaimActor(V5ElasticCrewRoster.LocalDirectorId, "user.actor.lead", "主角");
            Check("crew.solo_claim", roster.DriverOf("user.actor.lead") == CrewSlotDriver.LiveLocal, "local director claims lead");
            roster.MarkTakeRecorded("user.actor.lead", true, V5ElasticCrewRoster.LocalDirectorId);
            Check("crew.solo_lock", roster.DriverOf("user.actor.lead") == CrewSlotDriver.LockedTakePlayback, "locked lead enters playback for layering");
            string cycleMsg = roster.CycleNextFreeActor(V5ElasticCrewRoster.LocalDirectorId);
            string cycledId = roster.EnsureLocalMember().boundActorId;
            Check("crew.solo_cycle", !string.IsNullOrEmpty(cycledId) && cycledId != "user.actor.lead" && roster.DriverOf(cycledId) == CrewSlotDriver.LiveLocal,
                "solo director cycles to next free actor (" + cycledId + "): " + cycleMsg);

            roster.UnlockActor("user.actor.lead");
            roster.ReleaseActor(V5ElasticCrewRoster.LocalDirectorId, cycledId);
            roster.ClaimCamera(V5ElasticCrewRoster.LocalDirectorId, "A");
            roster.JoinMember("peer.alice", "演员A", MultiCreatorRole.ActorPerformer, false);
            roster.JoinMember("peer.bob", "演员B", MultiCreatorRole.ActorPerformer, false);
            Check("crew.scale3", roster.MemberCount == 3, "scaled to 3 members, got " + roster.MemberCount);

            roster.ClaimActor("peer.alice", "user.actor.lead", "主角");
            roster.ClaimActor("peer.bob", "user.actor.friend", "配角");
            Check("crew.remote_lead", roster.DriverOf("user.actor.lead") == CrewSlotDriver.LiveRemote, "alice drives lead");
            Check("crew.remote_friend", roster.DriverOf("user.actor.friend") == CrewSlotDriver.LiveRemote, "bob drives friend");

            string deny = roster.ClaimActor("peer.bob", "user.actor.lead");
            Check("crew.no_steal", deny.Contains("实时扮演"), "occupied slot protected: " + deny);

            roster.LeaveMember("peer.alice");
            Check("crew.leave2", roster.MemberCount == 2 && roster.DriverOf("user.actor.lead") == CrewSlotDriver.LockedTakePlayback,
                "alice leaves -> lead falls back to LockedTakePlayback");
            roster.LeaveMember("peer.bob");
            Check("crew.leave1", roster.MemberCount == 1 && roster.DriverOf("user.actor.friend") == CrewSlotDriver.LivingIdle,
                "bob leaves -> friend falls back to LivingIdle");

            // 2) 语音免面板剧组操控
            var shell = V5StudioShellBridge.Instance;
            Check("shell.alive", shell != null && shell.Voice != null, "V5StudioShellBridge + Voice active");
            if (shell != null && shell.Voice != null)
            {
                var voice = shell.Voice;
                string s1 = voice.ExecuteTranscript("查看剧组");
                Check("voice.status", s1.Contains("剧组 1 人"), "voice status: " + s1);
                string s2 = voice.ExecuteTranscript("换下个角色");
                Check("voice.cycle", s2.Contains("扮演"), "voice cycle: " + s2);
                string s3 = voice.ExecuteTranscript("锁定表演");
                Check("voice.lock", s3.Contains("锁定"), "voice lock: " + s3);
                string s4 = voice.ExecuteTranscript("解锁表演");
                Check("voice.unlock", s4.Contains("解锁"), "voice unlock: " + s4);
            }

            // 3) 程序化活人感（呼吸/贴地/真人接管自动让权）
            int attached = V5ActorLivingIdle.AttachAllInStage();
            Check("idle.attached", attached >= 1, "attached living idle count=" + attached);
            var idle = UnityEngine.Object.FindAnyObjectByType<V5ActorLivingIdle>();
            Check("idle.found", idle != null, "living idle component found");
            if (idle != null)
            {
                var item = idle.GetComponent<Sp01WorldItem>();
                string idleActorId = item != null ? item.Id : idle.name;
                roster.UnlockActor(idleActorId);
                roster.ReleaseActor(V5ElasticCrewRoster.LocalDirectorId, idleActorId);
                var slot = roster.FindActorSlot(idleActorId);
                if (slot != null) { slot.hasRecordedTake = false; slot.driver = CrewSlotDriver.LivingIdle; }

                float baseY = idle.transform.localPosition.y;
                float waitEnd = Time.unscaledTime + 0.5f;
                while (Time.unscaledTime < waitEnd) yield return null;
                Check("idle.weight_up", idle.ActiveWeight > 0.5f, "ActiveWeight=" + idle.ActiveWeight.ToString("F2"));
                Check("idle.grounded", Mathf.Abs(idle.transform.localPosition.y - baseY) <= 0.0005f,
                    "baseY=" + baseY.ToString("F4") + " now=" + idle.transform.localPosition.y.ToString("F4"));

                roster.ClaimActor(V5ElasticCrewRoster.LocalDirectorId, idleActorId);
                float yieldEnd = Time.unscaledTime + 0.3f;
                while (Time.unscaledTime < yieldEnd) yield return null;
                Check("idle.yield", idle.IsYielding && idle.ActiveWeight <= 0.05f,
                    "IsYielding=" + idle.IsYielding + " weight=" + idle.ActiveWeight.ToString("F2"));
                roster.ReleaseActor(V5ElasticCrewRoster.LocalDirectorId, idleActorId);
            }

            // 4) Harness 异步 + 真实上下文 + 全 11 工具 + 显式审批 + 透明降级
            var kernel = V5HarnessKernel.Shared;
            var okAdapter = new CapturingOnlineAdapter();
            bool prevExplicit = kernel.RequireExplicitApprovalForOnline;
            kernel.RequireExplicitApprovalForOnline = true;
            try
            {
                string projId = shell != null ? shell.ActiveProjectId() : "default";
                var deniedTask = kernel.RunOneSentenceAsync("雨夜公交站两镜", projId, "v6_deny", null, default, okAdapter);
                while (!deniedTask.IsCompleted) yield return null;
                Check("harness.deny", !deniedTask.Result.ok && deniedTask.Result.stoppedReason == "APPROVAL_DECLINED",
                    "online L2 denied without approval: " + deniedTask.Result.stoppedReason);
                Check("harness.ctx", okAdapter.LastSceneContext != null, "real SceneReadDataDto injected");

                var okTask = kernel.RunOneSentenceAsync("雨夜公交站两镜", projId, "v6_ok", (s, v) => true, default, okAdapter);
                while (!okTask.IsCompleted) yield return null;
                Check("harness.all11", okTask.Result.ok && okTask.Result.receipts.Count == 2 && !okTask.Result.fallbackToOffline,
                    "ok=" + okTask.Result.ok + " receipts=" + okTask.Result.receipts.Count + " reason=" + okTask.Result.stoppedReason);

                var failAdapter = new CapturingOnlineAdapter { ThrowError = true };
                var fbTask = kernel.RunOneSentenceAsync("雨夜公交站两镜", projId, "v6_fb", (s, v) => true, default, failAdapter);
                while (!fbTask.IsCompleted) yield return null;
                Check("harness.fallback", fbTask.Result.ok && fbTask.Result.fallbackToOffline && !string.IsNullOrEmpty(fbTask.Result.fallbackReason),
                    "fallback=" + fbTask.Result.fallbackToOffline + " reason=" + fbTask.Result.fallbackReason);
            }
            finally
            {
                kernel.RequireExplicitApprovalForOnline = prevExplicit;
            }

            // 5) EditDesk 监视器脏标记验证（静止零冗余抓帧）
            var desk = UnityEngine.Object.FindAnyObjectByType<Sp01EditDesk>(FindObjectsInactive.Include);
            Check("desk.found", desk != null, "Sp01EditDesk found");
            if (desk != null)
            {
                Sp01Session.Playing = false;
                if (!desk.IsOpen) desk.Toggle();
                for (int i = 0; i < 6; i++) yield return null;
                int settledCount = desk.PreviewRenderCount;
                Check("desk.initial", settledCount >= 1, "initial PreviewRenderCount=" + settledCount);
                float idleEnd = Time.unscaledTime + 0.45f;
                while (Time.unscaledTime < idleEnd) yield return null;
                Check("desk.zero_redundant", desk.PreviewRenderCount == settledCount,
                    "before=" + settledCount + " after=" + desk.PreviewRenderCount);
                if (desk.IsOpen) desk.Toggle();
            }

            // 6) 全部 11 个工具独立业务测试 + 三种规划来源区分
            yield return RunHarnessTools(Check);

            if (!string.IsNullOrEmpty(createdProj))
            {
                try { Sp01Projects.Archive(createdProj); } catch { }
            }
        }
    }
}
#endif
