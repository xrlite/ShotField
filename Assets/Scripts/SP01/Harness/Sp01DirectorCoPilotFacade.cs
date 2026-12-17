using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ShotField.SP01.Harness
{
    public enum ProposalChoice { AcceptOne, SkipOne, AcceptUnlocked }

    /// <summary>Create one instance per project panel. Product UI calls this on the Unity main thread.</summary>
    public sealed class Sp01DirectorCoPilotFacade
    {
        readonly HarnessProposalSession m_Session;
        readonly IHarnessModelAdapter m_Offline = new OfflineRuleHarnessAdapter();

        public Sp01DirectorCoPilotFacade(Sp01HarnessExecutor executor = null) =>
            m_Session = new HarnessProposalSession(executor ?? Sp01HarnessExecutor.Shared);

        // Null means fully offline. Supply an online adapter only after the director authorizes sending this scene summary.
        public Task<HarnessProposalReview> ProposeAsync(string instruction, IHarnessModelAdapter online = null,
            CancellationToken cancellation = default) => m_Session.ProposeAsync(instruction, online ?? m_Offline, cancellation);

        public HarnessProposalReview Review() => m_Session.GetReview();

        public IReadOnlyList<HarnessReceipt> Decide(ProposalChoice choice, int stepIndex = -1)
        {
            switch (choice)
            {
                case ProposalChoice.AcceptOne: return new[] { m_Session.AcceptStep(stepIndex) };
                case ProposalChoice.AcceptUnlocked: return m_Session.AcceptAllUnlocked();
                case ProposalChoice.SkipOne:
                    bool skipped = m_Session.SkipStep(stepIndex);
                    return new[] { new HarnessReceipt { ok = skipped, resultData = skipped ? "已跳过" : null,
                        error = skipped ? null : new HarnessErrorDto { code = "DENIED", message = "该项不能跳过" } } };
                default: return new[] { new HarnessReceipt { error = new HarnessErrorDto { message = "未知操作" } } };
            }
        }

        public void TakeOver(params string[] manuallyTouchedTargetKeys) => m_Session.NotifyDirectorTakeover(manuallyTouchedTargetKeys);
        public IReadOnlyList<HarnessReceipt> Undo(bool all = false) => all ? m_Session.UndoSessionAiChanges()
            : new[] { m_Session.UndoLastAiAction() };
    }
}
