// Sp01AiBridge 的提案落地（partial）：采纳提案、映射链提案、落盘 JSON + MD。
//
// 链提案走 Core 的 ProposalModel.BuildFromAnalysis，输入是 Core 的离线结构化结果，
// 与提案契约同源同文本，不额外造一份镜头表。

using System;
using System.IO;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01AiBridge
    {
        void AdoptContract(ProposalContractDto contract, string script, string route)
        {
            if (contract == null)
            {
                lastRoute = "空提案";
                Cite("[SP01AI] 解析器返回空提案，未采用。");
                return;
            }

            // 预览差异确认：开启后提案先挂起，导演点「采纳」才真正写进项目（落盘 + 分镜入项目）。
            // AI 只能提建议，不能替导演拍板——这是指令第九节「不允许 AI 擅自覆盖导演确认的创作决定」。
            if (ConfirmMode && !m_ApplyingPending)
            {
                m_Pending = contract;
                m_PendingScript = script;
                m_PendingRoute = route;
                lastRoute = "待确认";
                Cite("[SP01AI] 提案待确认｜" + PendingSummary + "（点「采纳」写入项目，点「拒绝」丢弃）");
                return;
            }

            lastProposal = contract;
            lastRoute = route;

            try
            {
                var offline = DeepSeekConfig.CreateParser(true);
                lastAnalysis = offline.ParseOfflineStructured(script);
                lastChain = ProposalModel.BuildFromAnalysis(lastAnalysis, script);
            }
            catch (Exception ex)
            {
                Cite("[SP01AI] 链提案映射失败：" + ex.GetType().Name);
            }

            Cite("[SP01AI] 提案已生成｜路线=" + route + " source=" + contract.source
                 + " 标题=" + contract.projectTitle + " 推荐=" + contract.recommendedMode);
            Cite("[SP01AI] 计数｜场次=" + CountOf(contract.scenes)
                 + " 角色=" + CountOf(contract.characters)
                 + " 道具=" + CountOf(contract.props)
                 + " 镜头=" + CountOf(contract.shots)
                 + " 风险=" + CountOf(contract.risks));
            if (lastChain != null)
                Cite("[SP01AI] 链提案｜条目=" + lastChain.items.Count
                     + " 缺资产=" + lastChain.missingAssets.Count
                     + (lastChain.missingAssets.Count > 0 ? "（" + string.Join(",", lastChain.missingAssets) + "）" : ""));
            Cite("[SP01AI] 推荐理由｜" + contract.modeRationale);

            if (contract.shots != null)
            {
                for (int i = 0; i < contract.shots.Count && i < 3; i++)
                {
                    var s = contract.shots[i];
                    if (s == null) continue;
                    Cite("[SP01AI] 镜头 " + s.shotId + "｜" + s.cameraStyle + " 人数=" + s.characterCount
                         + "｜" + Trim(s.summary, 40));
                }
            }

            string path = PersistProposal(contract, route);
            if (!string.IsNullOrEmpty(path)) Cite("[SP01AI] 提案落盘 " + path + " bytes=" + new FileInfo(path).Length);

            // 创意必须真正进入项目：镜头表写进 project_doc.json 的分镜段落，建景按提案角色与道具落位。
            var board = Sp01Storyboard.FromProposal(contract);
            if (board != null)
            {
                Sp01Storyboard.Save(board);
                Cite("[SP01AI] 分镜入项目｜镜头=" + board.shots.Count + " 场次=" + board.sceneTitle);
            }
        }

        /// <summary>提案落盘：JSON 机器可读，MD 导演可读，两份都落在 SaveDirOverride/Ai 下。</summary>
        string PersistProposal(ProposalContractDto contract, string route)
        {
            try
            {
                Directory.CreateDirectory(AiRoot);
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string json = Path.Combine(AiRoot, "SP01_proposal_" + stamp + ".json");
                File.WriteAllText(json, JsonUtility.ToJson(contract, true));

                string md = Path.Combine(AiRoot, "SP01_proposal_" + stamp + ".md");
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("# SP01 提案 · " + contract.projectTitle);
                sb.AppendLine();
                sb.AppendLine("- 路线：" + route);
                sb.AppendLine("- source：" + contract.source);
                sb.AppendLine("- 推荐形态：" + contract.recommendedMode);
                sb.AppendLine("- 理由：" + contract.modeRationale);
                sb.AppendLine("- 镜头数：" + CountOf(contract.shots));
                sb.AppendLine();
                if (contract.shots != null)
                {
                    for (int i = 0; i < contract.shots.Count; i++)
                    {
                        var s = contract.shots[i];
                        if (s == null) continue;
                        sb.AppendLine((i + 1) + ". " + s.shotId + "｜" + s.summary);
                    }
                }
                File.WriteAllText(md, sb.ToString());
                lastProposalPath = json;
                return json;
            }
            catch (Exception ex)
            {
                Cite("[SP01AI] 提案落盘失败：" + ex.GetType().Name + " " + ex.Message);
                return null;
            }
        }

        static int CountOf<T>(System.Collections.Generic.List<T> list) => list == null ? 0 : list.Count;

        // —— 预览差异确认（人类创作权保护）——
        /// <summary>开启后提案不再直接写进项目，先挂起等导演点「采纳」。默认关：保持既有「点一次就落地」的行为。</summary>
        public bool ConfirmMode { get; private set; }

        ProposalContractDto m_Pending;
        string m_PendingScript = "";
        string m_PendingRoute = "";
        bool m_ApplyingPending;

        public bool HasPending => m_Pending != null;

        public string PendingSummary => m_Pending == null ? "" :
            $"标题={m_Pending.projectTitle} 镜头={CountOf(m_Pending.shots)} 角色={CountOf(m_Pending.characters)} 道具={CountOf(m_Pending.props)}";

        public string ToggleConfirmMode()
        {
            ConfirmMode = !ConfirmMode;
            if (!ConfirmMode) m_Pending = null;
            Cite("[SP01AI] " + (ConfirmMode ? "需确认：提案先挂起，等导演点「采纳」才写入项目。" : "已回到直接采纳。"));
            return ConfirmMode ? "AI：需确认（提案先挂起）" : "AI：直接采纳";
        }

        public string ConfirmPending()
        {
            if (m_Pending == null) return "AI：没有待确认的提案";
            var contract = m_Pending;
            string script = m_PendingScript, route = m_PendingRoute;
            m_Pending = null;
            m_ApplyingPending = true;
            try { AdoptContract(contract, script, route); }
            finally { m_ApplyingPending = false; }
            return "AI：已采纳并写入项目";
        }

        public string RejectPending()
        {
            if (m_Pending == null) return "AI：没有待确认的提案";
            m_Pending = null;
            Cite("[SP01AI] 提案被导演拒绝，未写入项目。");
            return "AI：已拒绝，未写入项目";
        }

        static string Trim(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string flat = text.Replace('\n', ' ').Replace('\r', ' ');
            return flat.Length <= max ? flat : flat.Substring(0, max) + "…";
        }
    }
}
