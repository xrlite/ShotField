using System;
using System.Threading;
using System.Threading.Tasks;

namespace ShotField.SP01.Harness
{
    /// <summary>工作流编排器：只读取证 -> 适配器提案 -> 人类逐批/逐项确认 -> 宿主校验与执行。</summary>
    public static class Sp01HarnessWorkflow
    {
        public static async Task<WorkflowOutcome> RunPlanAsync(
            Sp01HarnessExecutor exec,
            IHarnessModelAdapter adapter,
            string taskId,
            string instruction,
            Func<ProposedStep, string, bool> approvalCallback,
            CancellationToken ct = default)
        {
            var outcome = new WorkflowOutcome();
            if (exec == null || adapter == null) { outcome.stoppedReason = "INVALID"; return outcome; }
            if (exec.State.Mode == HarnessMode.Director)
            {
                outcome.stoppedReason = "专业导演模式下禁用自动执行";
                return outcome;
            }

            string projId = exec.ActiveProjectId();
            string ver = exec.CurrentVersion();
            var readRec = exec.Execute(new HarnessRequest
            {
                projectId = projId,
                taskId = taskId,
                requestId = taskId + "_read0",
                baseVersion = ver,
                intent = new HarnessIntent { tool = HarnessToolNames.SceneRead, offset = 0 }
            });
            outcome.receipts.Add(readRec);
            if (!readRec.ok || !(readRec.resultData is SceneReadDataDto scene))
            {
                outcome.stoppedReason = readRec.error?.code ?? "READ_FAILED";
                return outcome;
            }

            var plan = await adapter.ProposeAsync(instruction, scene, ct);
            if (exec.ActiveProjectId() != projId || exec.CurrentVersion() != ver)
            { outcome.stoppedReason = "STALE"; return outcome; }
            for (int i = 0; i < plan.Count; i++)
            {
                if (ct.IsCancellationRequested) { outcome.stoppedReason = "CANCELLED"; return outcome; }
                var step = plan[i];
                if (step?.intent == null) continue;
                string curVer = exec.CurrentVersion();
                var risk = HarnessToolNames.RiskOf(step.intent.tool);
                if (risk == HarnessRisk.L2 || risk == HarnessRisk.L3)
                {
                    bool approved = approvalCallback != null && approvalCallback(step, curVer);
                    if (!approved) { outcome.stoppedReason = "APPROVAL_DECLINED"; return outcome; }
                    exec.State.IssueApproval(projId, curVer, step.intent, 1);
                }

                var rec = exec.Execute(new HarnessRequest
                {
                    projectId = projId,
                    taskId = taskId,
                    requestId = taskId + "_s" + i,
                    baseVersion = curVer,
                    intent = step.intent
                });
                outcome.receipts.Add(rec);
                if (!rec.ok)
                {
                    outcome.stoppedReason = rec.error?.code ?? "STEP_FAILED";
                    return outcome;
                }
            }
            outcome.ok = true;
            return outcome;
        }
    }
}
