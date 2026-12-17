using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace ShotField.SP01.Harness
{
    public sealed partial class HarnessProposalSession
    {
        public HarnessReceipt AcceptStep(int stepIndex)
        {
            if (stepIndex < 0 || stepIndex >= m_Entries.Count) return Reject(null, HarnessErrorCode.INVALID, "步骤不存在");
            var entry = m_Entries[stepIndex];
            if (m_TakenOver) return Reject(entry, HarnessErrorCode.STALE, "导演已接管，请重新读取并新建提案");
            if (entry.status == ProposalStepStatus.Applied) return CopyReceipt(entry.receipt);
            if (!CanAccept || entry.status != ProposalStepStatus.Pending)
                return Reject(entry, HarnessErrorCode.DENIED, "步骤已跳过、撤销，或不在待评审状态");
            var preview = Preview(entry);
            if (preview.IsLocked) return Reject(entry, HarnessErrorCode.LOCKED, preview.lockReason);
            if (!Fresh()) { Takeover(); return Reject(entry, HarnessErrorCode.STALE, m_Error.message); }
            if (m_Exec.ProposalBusy) return Reject(entry, HarnessErrorCode.BUSY, "拍摄、回看或导出中");
            if (!string.IsNullOrEmpty(preview.unavailableReason))
                return Reject(entry, HarnessErrorCode.UNSUPPORTED, preview.unavailableReason);
            if (m_Exec.State.Mode == HarnessMode.Director)
                return Reject(entry, HarnessErrorCode.DENIED, "专业导演模式仅查看，不执行 AI 写入");

            // Compare the reviewed before/diff against a fresh snapshot. An earlier accepted step
            // may have changed this target without an external revision.
            var live = m_Exec.ReadProposalScene(m_Project, m_Task, m_Version);
            if (!live.ok)
            {
                if (!Enum.TryParse(live.error?.code, out HarnessErrorCode code)) code = HarnessErrorCode.VERIFY_FAILED;
                if (code == HarnessErrorCode.STALE) Takeover();
                return Reject(entry, code, live.error?.message ?? "无法重新读取场景");
            }
            var now = HarnessProposalPreview.Build(entry.index, entry.step, (SceneReadDataDto)live.resultData);
            if (entry.step.intent.tool == HarnessToolNames.ActorSetRoute && m_Exec.ProjectRoutePreview(entry.step.intent) == null)
                return Reject(entry, HarnessErrorCode.UNSUPPORTED, "演员路线缺少地面坐标");
            if (now.targetName != preview.targetName || now.unavailableReason != preview.unavailableReason ||
                JsonConvert.SerializeObject(now.before) != JsonConvert.SerializeObject(preview.before))
                return Reject(entry, HarnessErrorCode.STALE, "该项改前状态已变化，请重新提案确认");

            var req = new HarnessRequest { projectId = m_Project, taskId = m_Task, requestId = RequestId(entry),
                baseVersion = m_Version, intent = entry.step.intent };
            var grant = m_Exec.State.IssueApproval(m_Project, m_Version, req.intent, 1);
            HarnessReceipt receipt;
            try { receipt = m_Exec.ExecuteProposal(req); }
            catch (Exception)
            {
                entry.status = ProposalStepStatus.Failed;
                Phase = HarnessProposalPhase.Failed;
                m_Error = Error(HarnessErrorCode.RECOVERY_REQUIRED, "写入未能核实；停止本会话，请检查项目状态", req.intent.tool);
                return Reject(entry, HarnessErrorCode.RECOVERY_REQUIRED, m_Error.message);
            }
            finally { m_Exec.State.RevokeApproval(grant); }
            if (!receipt.ok)
            {
                if (receipt.error?.code == "STALE") Takeover();
                if (receipt.error?.retryable == false &&
                    receipt.error.code != "LOCKED" && receipt.error.code != "DENIED")
                    entry.status = ProposalStepStatus.Failed;
                return CopyReceipt(receipt);
            }
            m_Version = receipt.observedVersion;
            entry.status = ProposalStepStatus.Applied;
            entry.receipt = receipt;
            m_Applied.Add(entry);
            SetAppliedPhase();
            return CopyReceipt(receipt);
        }

        public bool SkipStep(int stepIndex)
        {
            if (!CanAccept || stepIndex < 0 || stepIndex >= m_Entries.Count || m_Entries[stepIndex].status != ProposalStepStatus.Pending)
                return false;
            m_Entries[stepIndex].status = ProposalStepStatus.Skipped;
            if (m_Applied.Count != 0) SetAppliedPhase();
            return true;
        }

        public IReadOnlyList<HarnessReceipt> AcceptAllUnlocked()
        {
            var receipts = new List<HarnessReceipt>();
            foreach (var entry in m_Entries)
                if (entry.status == ProposalStepStatus.Pending)
                    receipts.Add(AcceptStep(entry.index)); // Locked entries produce a receipt, never a write.
            return receipts.AsReadOnly();
        }

        public HarnessReceipt UndoLastAiAction()
        {
            if (m_Applied.Count == 0) return Reject(null, HarnessErrorCode.NOT_FOUND, "本会话没有可撤销的 AI 写入");
            var entry = m_Applied[m_Applied.Count - 1];
            var result = m_Exec.UndoProposalStep(m_Project, m_Task, RequestId(entry), TargetTouched);
            if (result.ok)
            {
                m_Applied.RemoveAt(m_Applied.Count - 1);
                entry.status = ProposalStepStatus.RolledBack;
                m_Version = result.observedVersion;
                m_TakenOver = true; // Never resume the old proposal after an undo.
                m_Error = null;
                Phase = m_Applied.Count == 0 ? HarnessProposalPhase.RolledBack : HarnessProposalPhase.TakenOverByDirector;
            }
            return result;
        }

        public IReadOnlyList<HarnessReceipt> UndoSessionAiChanges()
        {
            var results = new List<HarnessReceipt>();
            while (m_Applied.Count != 0)
            {
                var result = UndoLastAiAction();
                results.Add(result);
                if (!result.ok) break; // Successful earlier undos remain reported; no forced partial overwrite.
            }
            return results.AsReadOnly();
        }

        bool TargetTouched(string target) => m_Manual.Contains(target) ||
            (target.StartsWith("route:", StringComparison.Ordinal) && m_Manual.Contains(target.Substring(6))) ||
            (target.StartsWith("cam:", StringComparison.Ordinal) && m_Manual.Contains(target.Substring(4)));

        void SetAppliedPhase()
        {
            Phase = m_Applied.Count > 0 && m_Entries.TrueForAll(e => e.status == ProposalStepStatus.Applied || e.status == ProposalStepStatus.Skipped)
                ? HarnessProposalPhase.Applied : HarnessProposalPhase.PartiallyApplied;
        }

        string RequestId(Entry entry) => entry == null ? "" : m_Task + "_" + entry.index;
        HarnessReceipt Reject(Entry entry, HarnessErrorCode code, string message) => new HarnessReceipt
        { projectId = m_Project, taskId = m_Task, requestId = RequestId(entry), baseVersion = m_Version,
            error = Error(code, message, entry?.step.intent.tool) };

        static HarnessReceipt CopyReceipt(HarnessReceipt r)
        {
            object data = r.resultData switch
            {
                EntitySummaryDto e => Copy(e),
                RouteSummaryDto route => Copy(route),
                TrackSummaryDto track => Copy(track),
                _ => r.resultData
            };
            return new HarnessReceipt { protocol = r.protocol, projectId = r.projectId, taskId = r.taskId,
                requestId = r.requestId, baseVersion = r.baseVersion, observedVersion = r.observedVersion,
                ok = r.ok, error = Copy(r.error), resultData = data };
        }
    }
}
