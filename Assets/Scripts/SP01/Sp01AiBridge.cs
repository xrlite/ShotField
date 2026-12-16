// SP01 的 Core AI 管线接入层（第 1 段：剧本解析 + 提案 + 五幕管线）。
//
// 只做「把 Core 已有的 AI 能力接到 SP01 上」，不新建第二套数据结构：
//   剧本拆解 = AiScriptParser（BuildProposalAsync / BuildOfflineContract / ParseOfflineStructured）
//   提案契约 = ProposalContractDto（Core 既有）
//   链提案   = ProposalModel.BuildFromAnalysis（Core 既有）
//   五幕管线 = FiveActsProductionPipeline（Core 既有，见 Sp01AiBridge.Gen.cs）
//   凭据     = LocalAiConfig / DeepSeekConfig.Load（Core 既有单一口径，本文件不落任何 Key）
//
// 离线可用性：无 Key / 断网时 RequestProposal 直接走 BuildOfflineContract，
// 标 source=offline-template，不冒充在线结论；在线失败也降级到同一路径，不抛未捕获异常。
// Awake 只读配置、不做网络与磁盘写入，因此断网不影响 SP01 启动。

using System;
using System.Collections.Generic;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01AiBridge : MonoBehaviour
    {
        [Tooltip("留空自动取同物体上的 Sp01ShotRig")]
        public Sp01ShotRig rig;
        [Tooltip("留空自动取同物体上的 Sp01TakeDirector")]
        public Sp01TakeDirector director;
        [Tooltip("留空自动取同物体上的 Sp01ExportBridge（白模参考帧从它抓）")]
        public Sp01ExportBridge exportBridge;

        [Header("离线拆解")]
        [Tooltip("留空用内置样例剧本；样例刻意带场次标题与对白，让离线规则能命中")]
        [TextArea(6, 12)] public string sampleScript = "";

        [Header("只读状态（每次请求前刷新）")]
        public bool llmConfigured;
        public string llmProvider = "";
        public bool tripoConfigured;

        [Tooltip("演示/断网保险：勾上后即使配了 Key 也不发网络请求，直接走离线规则")]
        public bool forceOffline;

        /// <summary>内置样例：场次标题 + 两段对白 + 三句动作，离线规则可切出 4 个排演段落。</summary>
        public const string SampleScriptDefault =
            "《五毛钱的微光》\n" +
            "场1 便利店 夜 内景\n" +
            "阿明（低声）：关东煮还有吗？\n" +
            "店员：最后一串，五毛。\n" +
            "阿明掏出硬币，指尖在柜台上顿了一下。\n" +
            "店员把串递过来，热气糊住了玻璃。\n" +
            "阿明走出店门，雨里举起那串关东煮，像举着一盏灯。";

        [NonSerialized] public ProposalContractDto lastProposal;
        [NonSerialized] public ChainProposalDto lastChain;
        [NonSerialized] public ScriptAnalysisResult lastAnalysis;
        [NonSerialized] public string lastProposalPath = "";

        /// <summary>本次请求的路线：在线 / 离线降级（原因）。</summary>
        public string lastRoute = "未运行";

        /// <summary>本次回执；每行都是实际状态，没做就写没做。</summary>
        public List<string> LastReport { get; } = new List<string>();

        public string AiRoot => Path.Combine(Sp01Root.SaveDirOverride, "Ai");

        void Awake()
        {
            BindOwners();
            SnapshotConfig();
        }

        void BindOwners()
        {
            if (rig == null) rig = GetComponent<Sp01ShotRig>();
            if (director == null) director = GetComponent<Sp01TakeDirector>();
            if (exportBridge == null) exportBridge = GetComponent<Sp01ExportBridge>();
        }

        /// <summary>只读配置快照：读不到也只记一行，不抛异常、不阻塞启动、不打印 Key。</summary>
        public void SnapshotConfig()
        {
            try
            {
                var llm = DeepSeekConfig.Load();
                llmConfigured = llm != null && llm.IsConfigured;
                llmProvider = llm == null ? "未配置" : llm.DisplayName;
            }
            catch (Exception ex)
            {
                llmConfigured = false;
                llmProvider = "读取失败";
                Cite("[SP01AI] LLM 配置读取失败：" + ex.GetType().Name);
            }

            try
            {
                var tripo = TripoConfig.Load();
                tripoConfigured = tripo != null && tripo.IsConfigured;
            }
            catch (Exception ex)
            {
                tripoConfigured = false;
                Cite("[SP01AI] Tripo 配置读取失败：" + ex.GetType().Name);
            }
        }

        public string EffectiveScript(string script) =>
            !string.IsNullOrWhiteSpace(script) ? script
            : !string.IsNullOrWhiteSpace(sampleScript) ? sampleScript
            : !string.IsNullOrWhiteSpace(ProjectStory) ? ProjectStory
            : SampleScriptDefault;

        /// <summary>
        /// 当前项目的故事文本。交付条上的「AI 提案」不传剧本，原先直接落到内置样例，
        /// 结果把别人的剧本写进这个项目的提案与分镜（2026-12-14 实测：《最后一班车》的分镜被改成《五毛钱的微光》）。
        /// </summary>
        string ProjectStory
        {
            get
            {
                var meta = Sp01Projects.ReadMeta(Sp01Projects.CurrentId);
                return meta != null ? meta.story : null;
            }
        }

        /// <summary>对外唯一提案入口：有 Key 走在线，没 Key 立刻离线，绝不阻塞主线程。</summary>
        public void RequestProposal(string script = null)
        {
            LastReport.Clear();
            BindOwners();
            SnapshotConfig();
            if (Paused)
            {
                Cite("[SP01AI] 已暂停：本次提案请求未发起（点「恢复AI」可继续）。");
                return;
            }
            m_ProposalGen++;
            string text = EffectiveScript(script);
            Cite("[SP01AI] 提案请求｜LLM=" + (llmConfigured ? llmProvider + " 已配置" : "未配置")
                 + (forceOffline ? "｜强制离线" : ""));
            if (forceOffline)
            {
                DegradeToOffline(text, "强制离线开关");
                return;
            }
            if (!llmConfigured)
            {
                DegradeToOffline(text, "无 Key / 未配置端点");
                return;
            }
            RequestProposalLive(text, m_ProposalGen, Sp01Projects.CurrentId);
        }

        int m_ProposalGen;
        bool m_ProposalInFlight;

        /// <summary>是否有在线提案请求正在进行中。</summary>
        public bool IsProposalInFlight => m_ProposalInFlight;

        /// <summary>人类创作权保护：暂停后不再发起 AI 请求，在途与迟到的提案一律作废。</summary>
        public bool Paused { get; private set; }

        public string TogglePaused()
        {
            Paused = !Paused;
            m_ProposalGen++;   // 代次 +1：在途提案立刻过期，恢复后也不会被它覆盖
            Cite("[SP01AI] " + (Paused ? "已暂停：在途提案作废，新请求不再发起。" : "已恢复：可以再次请求提案。"));
            return Paused ? "AI：已暂停" : "AI：已恢复";
        }

        async void RequestProposalLive(string text, int gen, string expectedProjectId)
        {
            m_ProposalInFlight = true;
            try
            {
                var parser = DeepSeekConfig.CreateParser(false);
                var contract = await parser.BuildProposalAsync(text);
                if (this == null) return;
                if (gen != m_ProposalGen || !string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                {
                    Cite("[SP01AI] STALE 异步提案已过期，已隔离不覆盖当前作品。");
                    return;
                }
                if (Paused)
                {
                    Cite("[SP01AI] 已暂停：迟到的在线提案已丢弃，不写入当前作品。");
                    return;
                }
                AdoptContract(contract, text, "在线(" + llmProvider + ")");
            }
            catch (ScriptParseException ex)
            {
                if (this != null && gen == m_ProposalGen && string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                    DegradeToOffline(text, "在线失败 " + ex.ErrorCode);
            }
            catch (Exception ex)
            {
                if (this != null && gen == m_ProposalGen && string.Equals(Sp01Projects.CurrentId, expectedProjectId, StringComparison.Ordinal))
                    DegradeToOffline(text, "在线异常 " + ex.GetType().Name);
            }
            finally
            {
                m_ProposalInFlight = false;
            }
        }

        /// <summary>离线降级：Core 的 BuildOfflineContract，标 offline-template，不冒充在线结论。</summary>
        public void DegradeToOffline(string script, string why)
        {
            try
            {
                var parser = DeepSeekConfig.CreateParser(true);
                var contract = parser.BuildOfflineContract(script);
                AdoptContract(contract, script, "离线降级(" + why + ")");
            }
            catch (Exception ex)
            {
                lastRoute = "离线失败";
                Cite("[SP01AI] 离线降级本身失败：" + ex.GetType().Name + " " + ex.Message);
            }
        }

        /// <summary>显式离线自检：不读 Key、不发请求，直接跑本地规则并落盘。</summary>
        public void RunOfflineProposal(string script = null)
        {
            LastReport.Clear();
            SnapshotConfig();
            DegradeToOffline(EffectiveScript(script), "显式离线自检");
        }

        void Cite(string line)
        {
            // 脱敏兜底：密钥本身从不进日志，但网络异常偶尔会把请求头回显在 ex.Message 里，
            // 而 Cite 是本组件唯一的出站口（既进 Console，也进落盘的提案报告）。
            line = Redact(line);
            LastReport.Add(line);
            Debug.Log(line);
        }

        /// <summary>把 sk- 开头与 Bearer 后面的凭据替换成掩码；不改变其它内容。</summary>
        static string Redact(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            s = System.Text.RegularExpressions.Regex.Replace(s, @"(sk-[A-Za-z0-9_\-]{3})[A-Za-z0-9_\-]+", "$1***");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"(tsk_[A-Za-z0-9_\-]{3})[A-Za-z0-9_\-]+", "$1***");
            return System.Text.RegularExpressions.Regex.Replace(s, @"(?i)(Bearer\s+)[A-Za-z0-9_\-\.]{8,}", "$1***");
        }
    }
}
