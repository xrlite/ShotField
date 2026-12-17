// 可替换模型适配器与工作流调度：模型只提出 HarnessIntent 列表，宿主审批并串行执行。
// 不在任何代码或资源中硬编码密钥；在线适配器仅在运行时读取 DeepSeekConfig（外置配置）。

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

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
    public sealed partial class OpenAiCompatibleToolAdapter : IHarnessModelAdapter
    {
        static readonly HttpClient s_Http = new HttpClient();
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
            ct.ThrowIfCancellationRequested();
            string key = m_KeyProvider != null ? m_KeyProvider() : "";
            if (string.IsNullOrWhiteSpace(key))
                throw new InvalidOperationException("未配置在线模型密钥，未发送场景");

            if (!Uri.TryCreate(m_Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("在线模型端点必须使用 HTTPS");
            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            request.Content = new StringContent(BuildChatRequestJson(userInstruction, scene), Encoding.UTF8, "application/json");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Trim());
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                using var response = await s_Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                response.EnsureSuccessStatusCode();
                using var stream = await response.Content.ReadAsStreamAsync();
                using var sr = new StreamReader(stream, Encoding.UTF8);
                var body = new StringBuilder();
                var buffer = new char[4096];
                int n;
                while ((n = await sr.ReadAsync(buffer.AsMemory(), timeout.Token)) != 0)
                {
                    if (body.Length + n > 262144) throw new InvalidDataException("在线响应超过提案大小限制");
                    body.Append(buffer, 0, n);
                }
                timeout.Token.ThrowIfCancellationRequested();
                return ParseToolPlanResponse(body.ToString());
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested && timeout.IsCancellationRequested)
            {
                throw new TimeoutException("在线提案超时。");
            }
        }

        string BuildChatRequestJson(string instruction, SceneReadDataDto scene)
        {
            string sys = "你是镜场空间制片助手。仅输出 JSON：{steps:[{rationale,intent:{tool,...参数}}]}。四个工具：object.spawn(assetId,title,position,yawDeg), object.move(entityId,position,yawDeg), actor.set_route(actorId,from,to), camera.set_trajectory(camera,keys)。坐标对象含 x,y,z；轨迹点含 seconds,position,yawDeg,pitchDeg,fovDeg。保留现有镜头，建议为可独立采纳的选项，不保存、不执行。";
            string user = "指令：" + (instruction ?? "") + "\n当前场景：" + Newtonsoft.Json.JsonConvert.SerializeObject(scene);
            return "{\"model\":\"" + Escape(m_Model) + "\",\"response_format\":{\"type\":\"json_object\"},\"messages\":["
                 + "{\"role\":\"system\",\"content\":\"" + Escape(sys) + "\"},"
                 + "{\"role\":\"user\",\"content\":\"" + Escape(user) + "\"}]}";
        }

        static string Escape(string s)
        {
            var quoted = Newtonsoft.Json.JsonConvert.ToString(s ?? "");
            return quoted.Substring(1, quoted.Length - 2);
        }

    }
}
