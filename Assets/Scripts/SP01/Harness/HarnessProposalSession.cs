using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace ShotField.SP01.Harness
{
    /// <summary>One director review; call on the Unity main thread. No UI or auto-execute callbacks.</summary>
    public sealed partial class HarnessProposalSession
    {
        readonly Sp01HarnessExecutor m_Exec;
        readonly string m_Task = "proposal_" + Guid.NewGuid().ToString("N");
        readonly List<Entry> m_Entries = new List<Entry>();
        readonly List<Entry> m_Applied = new List<Entry>();
        readonly HashSet<string> m_Manual = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        SceneReadDataDto m_Reviewed;
        string m_Project = "", m_Version = "", m_ReviewVersion = "", m_Adapter = "";
        HarnessErrorDto m_Error;
        bool m_TakenOver;

        sealed class Entry
        {
            public int index;
            public ProposedStep step;
            public ProposalStepStatus status;
            public HarnessReceipt receipt;
        }

        public HarnessProposalPhase Phase { get; private set; }
        public HarnessProposalSession(Sp01HarnessExecutor executor) =>
            m_Exec = executor ?? throw new ArgumentNullException(nameof(executor));

        public async Task<HarnessProposalReview> ProposeAsync(string instruction, IHarnessModelAdapter adapter,
            CancellationToken cancellation = default)
        {
            if (Phase == HarnessProposalPhase.ReadingScene || Phase == HarnessProposalPhase.Proposing ||
                m_Entries.Count > 0 || m_TakenOver)
                return View(Error(HarnessErrorCode.BUSY, "当前会话正在生成、已有提案或已接管；请另开评审，不覆盖此会话"));
            Phase = HarnessProposalPhase.ReadingScene;
            m_Error = null;
            try
            {
                cancellation.ThrowIfCancellationRequested();
                if (adapter == null) return ProposalFailed(HarnessErrorCode.INVALID, "请选择提案来源");
                m_Adapter = adapter.AdapterId;
                m_Project = m_Exec.ActiveProjectId();
                m_Version = m_Exec.CurrentVersion();
                var read = m_Exec.ReadProposalScene(m_Project, m_Task, m_Version);
                if (!read.ok)
                {
                    Phase = HarnessProposalPhase.Failed;
                    m_Error = read.error;
                    return View();
                }
                var snapshot = (SceneReadDataDto)read.resultData;
                Phase = HarnessProposalPhase.Proposing;
                var plan = await adapter.ProposeAsync(instruction, Copy(snapshot), cancellation);
                cancellation.ThrowIfCancellationRequested();
                if (m_TakenOver || !Fresh())
                {
                    Takeover();
                    return View();
                }
                if (plan == null || plan.Count == 0 || plan.Count > 16)
                    return ProposalFailed(HarnessErrorCode.INVALID, "没有可展示的有效提案；可切换离线规则重试");
                var next = new List<Entry>();
                for (int i = 0; i < plan.Count; i++)
                {
                    var step = plan[i];
                    if (step == null || string.IsNullOrWhiteSpace(step.rationale) ||
                        step.rationale.Length > 400 || !HarnessValidator.ValidateIntent(step.intent, out _, out _))
                        return ProposalFailed(HarnessErrorCode.INVALID, $"第 {i + 1} 项参数非法，未采纳任何项");
                    next.Add(new Entry { index = i, step = Copy(step) });
                }
                m_Entries.Clear();
                m_Entries.AddRange(next);
                m_Reviewed = snapshot;
                m_ReviewVersion = read.observedVersion;
                Phase = HarnessProposalPhase.ReadyForReview;
                return View();
            }
            catch (OperationCanceledException) { return ProposalFailed(HarnessErrorCode.CANCELLED, "提案已取消"); }
            catch (TimeoutException) { return ProposalFailed(HarnessErrorCode.TIMEOUT, "在线提案超时；可用离线规则重试"); }
            catch (Exception) { return ProposalFailed(HarnessErrorCode.VERIFY_FAILED, "提案生成失败；检查配置或用离线规则重试"); }
        }

        public HarnessProposalReview GetReview()
        {
            if ((Phase == HarnessProposalPhase.ReadyForReview || Phase == HarnessProposalPhase.PartiallyApplied ||
                Phase == HarnessProposalPhase.Applied) && !Fresh()) Takeover();
            return View();
        }

        HarnessProposalReview View(HarnessErrorDto error = null)
        {
            var view = new HarnessProposalReview { phase = Phase, adapterId = m_Adapter,
                projectId = m_Project, baseVersion = m_Version, reviewVersion = m_ReviewVersion, error = Copy(error ?? m_Error) };
            if (m_Reviewed == null) return view;
            foreach (var entry in m_Entries)
            {
                var item = Preview(entry);
                item.status = item.IsLocked && entry.status == ProposalStepStatus.Pending ? ProposalStepStatus.Locked : entry.status;
                view.steps.Add(item);
            }
            return view;
        }

        ProposalStepPreview Preview(Entry e)
        {
            var item = HarnessProposalPreview.Build(e.index, e.step, m_Reviewed);
            if (SameProject())
            {
                item.lockReason = m_Exec.ProposalLockReason(e.step.intent);
                if (e.step.intent.tool == HarnessToolNames.ActorSetRoute)
                {
                    var floor = m_Exec.ProjectRoutePreview(e.step.intent);
                    if (floor != null) item.after = floor;
                    else item.unavailableReason = "演员路线缺少可验证的地面坐标";
                }
            }
            return item;
        }

        public void NotifyDirectorTakeover(params string[] manuallyTouchedTargetKeys)
        {
            if (manuallyTouchedTargetKeys != null)
                foreach (var key in manuallyTouchedTargetKeys)
                    if (!string.IsNullOrEmpty(key)) m_Manual.Add(key);
            Takeover();
        }

        void Takeover()
        {
            m_TakenOver = true;
            Phase = HarnessProposalPhase.TakenOverByDirector;
            m_Error = Error(HarnessErrorCode.STALE, "导演已接管或场景已变化；剩余提案不再写入");
        }

        bool SameProject() => m_Exec.ProposalAlive && m_Project == m_Exec.ActiveProjectId();
        bool Fresh() => SameProject() && m_Version == m_Exec.CurrentVersion();
        bool CanAccept => Phase == HarnessProposalPhase.ReadyForReview || Phase == HarnessProposalPhase.PartiallyApplied;

        HarnessProposalReview ProposalFailed(HarnessErrorCode code, string message)
        {
            if (!m_TakenOver)
            {
                Phase = HarnessProposalPhase.Failed;
                m_Entries.Clear();
                m_Reviewed = null;
                m_ReviewVersion = "";
                m_Error = Error(code, message);
            }
            return View();
        }

        static HarnessErrorDto Error(HarnessErrorCode code, string message, string tool = "") =>
            new HarnessErrorDto { code = code.ToString(), message = message, tool = tool,
                retryable = code == HarnessErrorCode.BUSY || code == HarnessErrorCode.TIMEOUT || code == HarnessErrorCode.STALE };
        static T Copy<T>(T dto) where T : class => dto == null ? null :
            JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(dto));
    }
}
