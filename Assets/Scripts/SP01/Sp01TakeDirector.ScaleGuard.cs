// Sp01TakeDirector 的尺度守卫（partial）：录制中切换双尺度时的明确策略。
//
// 任务书 7.3：手持拍摄期间的瞬移必须具有明确暂停、结束或切镜策略。
// 本工程采用「结束并保存当前镜头」：影视相机虽与用户视角解耦，但录制中的取景
// 会随舞台尺度整体跳变，继续录只会得到一段混合尺度、无法回看的轨迹。
// 策略选「结束」而不是「暂停」，是因为暂停需要恢复点与续录语义，当前没有对应实现。

using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01TakeDirector
    {
        /// <summary>最近一次尺度切换是否触发了自动停录（供反馈行与日志回显）。</summary>
        public static bool LastSwitchAutoStopped { get; private set; }

        /// <summary>尺度切换前调用。录制中则先停录并保存，返回是否发生了自动停录。</summary>
        public static bool OnScaleSwitching()
        {
            LastSwitchAutoStopped = false;

            var root = Sp01Root.Instance;
            if (root == null || root.Recorder == null) return false;
            if (root.Recorder.CurrentState != CameraMotionRecorder.State.Recording) return false;

            bool saved = root.StopTake();
            LastSwitchAutoStopped = true;

            var ch = FindAnyObjectByType<Sp01SpatialChannel>();
            if (ch != null)
                ch.FeedbackText = saved ? "切换：已自动停录并保存" : "切换：已自动停录（保存失败，可重试）";

            Debug.Log($"[SP01DIR] 录制中切换尺度 -> 自动停录 saved={saved}");
            return true;
        }
    }
}
