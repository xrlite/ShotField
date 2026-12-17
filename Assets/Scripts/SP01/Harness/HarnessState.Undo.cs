using System;
using System.Collections.Generic;

namespace ShotField.SP01.Harness
{
    public sealed class HarnessUndoStep
    {
        public string requestId = "";
        public string tool = "";
        public string targetId = "";
        public string expectedVersionAfterAgent = "";
        public string expectedVersionBeforeAgent = "";
        public string taskId = "";
        public string projectId = "";
        public Func<bool> undoAction;
    }

    public sealed partial class HarnessState
    {
        readonly List<HarnessUndoStep> m_UndoSteps = new List<HarnessUndoStep>();
        public int UndoCount => m_UndoSteps.Count;

        public void PushUndo(HarnessUndoStep step)
        {
            if (step != null && step.undoAction != null) m_UndoSteps.Add(step);
        }

        public void ClearUndo() => m_UndoSteps.Clear();

        public bool UndoLastStep(Func<string, string> currentTargetDigest, out string detail) =>
            UndoOwnedStep(null, null, currentTargetDigest, null, out detail) == null;

        internal HarnessErrorCode? UndoOwnedStep(string task, string request, Func<string, string> digest,
            Func<HarnessUndoStep, string> blocked, out string detail)
        {
            if (m_UndoSteps.Count == 0) { detail = "无 AI 修改可撤销"; return HarnessErrorCode.NOT_FOUND; }
            var step = m_UndoSteps[m_UndoSteps.Count - 1];
            if ((task != null && step.taskId != task) || (request != null && step.requestId != request))
            { detail = "撤销栈顶属于其他操作，本次未修改场景"; return HarnessErrorCode.KEY_CONFLICT; }
            string reason = blocked?.Invoke(step);
            if (!string.IsNullOrEmpty(reason)) { detail = reason; return HarnessErrorCode.LOCKED; }
            if (string.IsNullOrEmpty(step.expectedVersionAfterAgent) || digest?.Invoke(step.targetId) != step.expectedVersionAfterAgent)
            {
                detail = $"目标 {step.targetId} 已改变，保留导演现有编辑";
                return HarnessErrorCode.STALE;
            }
            try
            {
                if (!step.undoAction() || (step.expectedVersionBeforeAgent.Length != 0 &&
                    digest(step.targetId) != step.expectedVersionBeforeAgent))
                { detail = "逆操作未确认完成，已停止后续撤销"; return HarnessErrorCode.RECOVERY_REQUIRED; }
            }
            catch (Exception)
            { detail = "逆操作失败，已停止后续撤销，请核对项目状态"; return HarnessErrorCode.RECOVERY_REQUIRED; }
            m_UndoSteps.RemoveAt(m_UndoSteps.Count - 1);
            detail = $"已撤销 {step.tool} ({step.targetId})";
            return null;
        }

    }
}
