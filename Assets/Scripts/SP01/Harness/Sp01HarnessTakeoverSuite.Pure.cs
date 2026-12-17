using System;
using System.Collections.Generic;

namespace ShotField.SP01.Harness
{
    public static partial class Sp01HarnessTakeoverSuite
    {
        public static int RunPureProposalChecks()
        {
            int count = 0;
            void Check(bool ok, string name) { Require(ok, name); count++; }
            var scene = new SceneReadDataDto();
            var p = new Point3Dto { x = 0.1f, y = 0.02f };
            scene.entities.Add(new EntitySummaryDto { entityId = "user.actor.bus", title = "站台年轻人", kind = "actor", position = p });
            scene.entities.Add(new EntitySummaryDto { entityId = "user.prop.bus", title = "雨伞", kind = "prop", position = new Point3Dto { x = 0.4f, z = 0.2f } });
            scene.routes.Add(new RouteSummaryDto { actorId = "user.actor.bus", from = p, to = new Point3Dto { z = 0.2f } });
            scene.tracks.Add(new TrackSummaryDto { camera = "B", CanReplaceFromSummary = true, keys = new List<TrajKeyDto> {
                new TrajKeyDto { seconds = 0, fovDeg = 52 }, new TrajKeyDto { seconds = 4, fovDeg = 52 } } });
            var adapter = new OfflineRuleHarnessAdapter();
            var plan = adapter.ProposeAsync("雨夜末班车", scene, default).GetAwaiter().GetResult();
            Check(plan.Count == 3 && adapter.AdapterId.StartsWith("offline-rules:"), "offline deterministic three-option bus fixture");
            var move = HarnessProposalPreview.Build(1, plan[1], scene);
            Check(move.action == "调整演员走位" && move.before.from.x == 0.1f && move.after.from.x == 0.1f && move.before.to.z != move.after.to.z, "route before/after and Chinese summary");
            var lens = HarnessProposalPreview.Build(2, plan[2], scene);
            Check(lens.before.keys[1].fovDeg == 52 && lens.after.keys[1].fovDeg == 47 &&
                scene.tracks[0].keys[1].fovDeg == 52, "FOV diff does not mutate source");
            scene.tracks[0].CanReplaceFromSummary = false;
            Check(adapter.ProposeAsync("", scene, default).Result.Find(s => s.intent.tool == HarnessToolNames.CameraSetTrajectory) == null, "lossy track not rewritten");
            using (var stop = new System.Threading.CancellationTokenSource())
            {
                stop.Cancel();
                try { adapter.ProposeAsync("", scene, stop.Token); throw new Exception("cancellation failed"); }
                catch (OperationCanceledException) { Check(true, "offline cancellation"); }
            }
            try { new OpenAiCompatibleToolAdapter(null, null, () => "").ProposeAsync("", scene, default).GetAwaiter().GetResult(); throw new Exception("blank key started"); }
            catch (InvalidOperationException e) { Check(e.Message.Contains("未发送"), "blank key rejected before sending"); }

            var state = new HarnessState();
            string target = "post", other = "manualNew", version = new string('a', 64);
            var request = new HarnessIntent { tool = HarnessToolNames.ObjectMove, entityId = "user.prop.bus", position = p };
            var receipt = new HarnessReceipt { ok = true };
            state.RecordJournal("p", "r", request, receipt);
            Check(state.TryLookupJournal("p", "r", request, out var observed, out bool conflict) && !conflict &&
                ReferenceEquals(receipt, observed), "same request returns original receipt");
            var different = new HarnessIntent { tool = HarnessToolNames.ObjectMove, entityId = "user.prop.bus", position = p, yawDeg = 30 };
            Check(state.TryLookupJournal("p", "r", different, out _, out conflict) && conflict, "different request intent conflicts");
            var g = state.IssueApproval("p", version, request);
            state.RevokeApproval(g);
            Check(!state.ConsumeApproval("p", version, request), "revoked unused grant cannot be reused");
            state.IssueApproval("p", version, request);
            Check(state.ConsumeApproval("p", version, request) && !state.ConsumeApproval("p", version, request), "approval consumed once");
            state.PushUndo(new HarnessUndoStep { taskId = "A", requestId = "r", targetId = "route:bus",
                expectedVersionAfterAgent = "post", expectedVersionBeforeAgent = "before", undoAction = () => { target = "before"; return true; } });
            Check(state.UndoOwnedStep("B", "r", _ => target, null, out _) == HarnessErrorCode.KEY_CONFLICT, "another session cannot undo");
            target = "human";
            Check(state.UndoOwnedStep("A", "r", _ => target, null, out _) == HarnessErrorCode.STALE && target == "human", "manual edit on same target protected");
            target = "post";
            Check(state.UndoOwnedStep("A", "r", _ => target, null, out _) == null && target == "before" && other == "manualNew", "inverse restores target, not separate manual edit");
            state.PushUndo(new HarnessUndoStep { taskId = "A", requestId = "r2", targetId = "route:bus",
                expectedVersionAfterAgent = "before", undoAction = () => false });
            Check(state.UndoOwnedStep("A", "r2", _ => target, null, out _) == HarnessErrorCode.RECOVERY_REQUIRED &&
                state.UndoCount == 1, "failed inverse retained for recovery");
            return count;
        }
    }
}
