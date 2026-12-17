// 可替换模型适配器与工作流调度：模型只提出 HarnessIntent 列表，宿主审批并串行执行。
// 不在任何代码或资源中硬编码密钥；在线适配器仅在运行时读取 DeepSeekConfig（外置配置）。

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.Harness
{
    public sealed class AdapterCapabilities
    {
        public bool toolCall = true;
        public bool strictSchema;
        public bool streaming;
        public bool structuredOutput = true;
    }

    [Serializable]
    public sealed class ProposedStep
    {
        public string rationale = "";
        public HarnessIntent intent;
    }

    public sealed class WorkflowOutcome
    {
        public bool ok;
        public string stoppedReason = "";
        public readonly List<HarnessReceipt> receipts = new List<HarnessReceipt>();
    }

    public interface IHarnessModelAdapter
    {
        string AdapterId { get; }
        AdapterCapabilities Capabilities { get; }
        Task<List<ProposedStep>> ProposeAsync(
            string userInstruction,
            SceneReadDataDto scene,
            CancellationToken ct);
    }

    /// <summary>DeepSeek / OpenAI-compatible 工具调用适配器（需在运行时显式提供 Endpoint 与 Key，绝不落盘）。</summary>
    public sealed class OpenAiCompatibleToolAdapter : IHarnessModelAdapter
    {
        readonly string m_Endpoint;
        readonly string m_Model;
        readonly Func<string> m_KeyProvider;

        public string AdapterId => "openai-compatible:" + m_Model;
        public AdapterCapabilities Capabilities { get; } = new AdapterCapabilities
        {
            toolCall = true,
            strictSchema = false,
            streaming = false,
            structuredOutput = true
        };

        public OpenAiCompatibleToolAdapter(string endpoint, string model, Func<string> keyProvider)
        {
            m_Endpoint = string.IsNullOrEmpty(endpoint) ? "https://api.deepseek.com/chat/completions" : endpoint;
            m_Model = string.IsNullOrEmpty(model) ? "deepseek-chat" : model;
            m_KeyProvider = keyProvider;
        }

        public async Task<List<ProposedStep>> ProposeAsync(string userInstruction, SceneReadDataDto scene, CancellationToken ct)
        {
            string key = m_KeyProvider != null ? m_KeyProvider() : "";
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidOperationException("未配置在线模型密钥，已拒绝发起网络请求");

            string payload = BuildChatRequestJson(userInstruction, scene);
            var req = (HttpWebRequest)WebRequest.Create(m_Endpoint);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Timeout = 20000;
            req.Headers["Authorization"] = "Bearer " + key.Trim();

            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            using (var rs = await req.GetRequestStreamAsync()) await rs.WriteAsync(bytes, 0, bytes.Length, ct);
            using (var resp = (HttpWebResponse)await req.GetResponseAsync())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string raw = await sr.ReadToEndAsync();
                return ParseToolPlanResponse(raw);
            }
        }

        string BuildChatRequestJson(string instruction, SceneReadDataDto scene)
        {
            string sys = "你是镜场空间制片助手。仅输出 JSON：{steps:[{rationale,intent:{tool,arguments}}]}。可用工具：canvas.plan, subject.register, mesh.parametric, timeline.autocut, object.spawn, object.move, actor.set_route, camera.set_trajectory, project.save, qa.verify。V5 扩展字段：instruction, nodeId, subjectId, subjectKind, assetId, paletteHex, rhythm, targetDurationSeconds, payloadJson。";
            string user = "指令：" + (instruction ?? "") + "\n当前场景：" + JsonUtility.ToJson(scene);
            return "{\"model\":\"" + Escape(m_Model) + "\",\"response_format\":{\"type\":\"json_object\"},\"messages\":["
                 + "{\"role\":\"system\",\"content\":\"" + Escape(sys) + "\"},"
                 + "{\"role\":\"user\",\"content\":\"" + Escape(user) + "\"}]}";
        }

        [Serializable]
        sealed class WirePlan { public List<ProposedStep> steps = new List<ProposedStep>(); }

        public static List<ProposedStep> ParseToolPlanResponse(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new List<ProposedStep>();
            var plan = JsonUtility.FromJson<WirePlan>(raw);
            return plan?.steps ?? new List<ProposedStep>();
        }

        static string Escape(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
    }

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
