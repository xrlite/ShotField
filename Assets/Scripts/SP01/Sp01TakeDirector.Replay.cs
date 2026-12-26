// Sp01TakeDirector 的回看层（partial）：把「刚拍下的这一条」真的演一遍。
//
// 旧实现只把影视相机摆到存档轨迹的起点，画面里没有任何回放动作，用户点了「回看」只看到
// 沙盘原地不动（实测 recorder=Idle、无回执更新），等于没有回看。这里改成：
//   进审片布局 → 监视器卡里逐帧抓取这一条 → 播放条推进进度 → 播完停在末帧并回执。
//
// 时间轴只有一条：Sp01Session.Playhead 由 Sp01WorkspaceHost 每帧 Tick 推进，
// 本类只「按当前播放头把机位与表演摆到位」，不自己再推一份时间，避免两套时钟打架。
// 边界：只借机位与表演摆位，不写护照、不改轨迹参数；停看时演员回原位。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01TakeDirector
    {
        ActorTake recordedActor;
        bool m_ReplayLocalTake;
        CameraTrajectory m_ReplayTraj;
        string m_ReplayCam = "A";
        float m_ReplayDuration = 3f;
        double m_NextStill;
        float m_LastPose;
        bool m_WasPlaying, m_WasVisible;
        Transform m_RecordedTarget;
        float m_LastStillPlayhead = -1f;
        bool m_ReplayDone;
        Sp01Performance m_ReplayPerf;
        Sp01WorkspaceHost m_ReplayHost;
        Sp01SpatialChannel m_ReplayChannel;
        int m_ReplayRun, m_ReplayRefreshes, m_ReplayIntervals, m_ReplayFailures;
        double m_ReplayLastRefresh, m_ReplaySpan, m_ReplayMaxGap;
        double m_RenderSeconds, m_ReadSeconds, m_PushSeconds, m_RegisterSeconds, m_ApplySeconds, m_PeakApply;
        int m_MotionEdge, m_CostSamples;
        double m_MotionCost;

        /// <summary>回看是否在进行（含播完后停在末帧）。</summary>
        public bool IsReplaying => m_ReplayTraj != null;

        /// <summary>0.2.4：最近一次回看选中的 Take 序号与落盘 revision（供反馈行/测试回读）。</summary>
        public int LastReplayTake { get; private set; }
        public int LastReplayRevision { get; private set; }
        public float LastReplayDuration => m_ReplayDuration;

        /// <summary>回看只读取已保存的镜头。未拍摄的默认机位不充当录像。
        /// take &lt; 0 时使用序列中该机位明确选中的 Take（无选择则最新一条）；绝不覆盖任何历史 revision。</summary>
        public bool PlayBack(string cam, int take = -1)
        {
            if (rig == null || Sp01ToolRail.Recording || Sp01ExportBridge.FilmBusy) return false;

            var camItem = rig.filmCamera != null ? rig.filmCamera.GetComponent<Sp01CameraItem>() : null;
            string customId = camItem != null ? camItem.GetComponent<Sp01Piece>()?.pieceId : null;
            string query = !string.IsNullOrEmpty(customId) ? customId : cam;
            int selectedTake = take >= 0 ? take : Sp01Sequence.SelectedTakeFor(query);
            var dto = rig.LoadShot(query, selectedTake);
            if (dto == null && selectedTake > 0) { selectedTake = 0; dto = rig.LoadShot(query, 0); }
            var traj = dto != null && dto.cameraTrajectory != null
                ? CameraTrajectory.FromDto(dto.cameraTrajectory) : null;
            if (traj == null || traj.Count == 0) return false;

            LastReplayTake = selectedTake;
            LastReplayRevision = dto != null ? dto.revision : 0;
            m_ReplayCam = !string.IsNullOrEmpty(customId) ? customId : (cam == "B" ? "B" : "A");
            string takeId = dto?.actorTake?.takeId;
            m_ReplayLocalTake = takeId != null && (takeId.StartsWith("SP01_Local") || takeId == "SP01_AB_Perf01");
            var stageTf = rig.filmCamera != null ? rig.filmCamera.transform.parent : null;
            bool scaleIsBase = stageTf == null || Mathf.Abs(stageTf.lossyScale.x - Sp01ShotRig.BaseScale) < 0.01f;
            recordedActor = dto?.actorTake != null && dto.actorTake.keyframes != null && dto.actorTake.keyframes.Count > 0
                && (m_ReplayLocalTake || scaleIsBase) ? ActorTake.FromDto(dto.actorTake) : null;
            m_ReplayTraj = traj;
            m_ReplayDuration = Mathf.Max(0.2f, traj.totalDuration);
            m_RecordedTarget = null;
            m_ReplayRun = 0;
            m_MotionEdge = 384;
            BeginReplayRun();

            if (string.IsNullOrEmpty(customId)) rig.ApplyTrajectory(m_ReplayCam, traj, true);

            if (m_ReplayPerf == null) m_ReplayPerf = FindAnyObjectByType<Sp01Performance>();
            if (m_ReplayHost == null) m_ReplayHost = FindAnyObjectByType<Sp01WorkspaceHost>();
            if (m_ReplayChannel == null) m_ReplayChannel = FindAnyObjectByType<Sp01SpatialChannel>();

            Sp01Session.Duration = m_ReplayDuration;
            Sp01Session.Playhead = 0f;
            Sp01Session.Replaying = true;
            Sp01Session.Play();
            if (m_ReplayHost != null) m_ReplayHost.SetMode(Sp01WorkspaceHost.Mode.Review);
            ApplyFrame(0f);
            m_LastPose = 0f;
            Debug.Log($"[SP01REPLAY] start cam={m_ReplayCam} dur={m_ReplayDuration:F2} samples={traj.Count} rev={LastReplayRevision} run={m_ReplayRun}");
            return true;
        }

        /// <summary>停止回看：演员回原位，会话播放头归零，审片布局由调用方决定是否退出。</summary>
        public void StopPlayback()
        {
            bool was = IsReplaying;
            recordedActor = null;
            m_RecordedTarget = null;
            m_ReplayLocalTake = false;
            m_ReplayTraj = null;
            m_ReplayDone = false;
            Sp01Session.Playing = false;
            Sp01Session.Replaying = false;
            Sp01Session.Playhead = 0f;
            if (was && m_ReplayPerf != null)
            {
                m_ReplayPerf.Restore();
                // 0.2.4：回看结束演员回原位，把还原后的场景状态一并落盘，重启后不跳回旧摆位。
                try { if (!Sp01Projects.Home) Sp01ProjectDocument.SaveFromScene(); } catch { }
            }
            if (was) Debug.Log("[SP01REPLAY] stop");
        }

        void ApplyFrame(float t)
        {
            if (m_ReplayTraj == null) return;
            // 先把演员摆到 t 时刻的位置，再让机位重瞄主体——否则机位永远慢演员一帧产生微抖。
            if (m_ReplayPerf != null && m_ReplayPerf.IsReady)
            {
                m_ReplayPerf.ApplyAt(Mathf.Clamp01(t / m_ReplayDuration));
                if (recordedActor != null && recordedActor.Count > 0)
                {
                    var stageTf = rig != null && rig.filmCamera != null ? rig.filmCamera.transform.parent : null;
                    bool scaleIsBase = stageTf == null || Mathf.Abs(stageTf.lossyScale.x - Sp01ShotRig.BaseScale) < 0.01f;
                    if (m_ReplayLocalTake || scaleIsBase)
                    {
                        if (m_RecordedTarget == null) m_RecordedTarget = FindRecordedTarget();
                        var target = m_RecordedTarget;
                        if (target != null)
                        {
                            var pose = recordedActor.Evaluate(t);
                            if (m_ReplayLocalTake) target.SetLocalPositionAndRotation(pose.position, pose.rotation);
                            else target.SetPositionAndRotation(pose.position, pose.rotation);
                        }
                    }
                }
            }
            V5.V5ActorPerformanceRecorder.Instance?.ApplyTracks(t);
            if (m_ReplayCam == "A" || m_ReplayCam == "B") rig.PlaceAt(m_ReplayCam, t);
            else if (rig.filmCamera != null)
            {
                var pt = m_ReplayTraj.Evaluate(Mathf.Clamp(t, 0f, m_ReplayDuration));
                rig.filmCamera.transform.SetPositionAndRotation(pt.position, pt.rotation);
                rig.filmCamera.fieldOfView = pt.fieldOfView;
            }
        }

        Transform FindRecordedTarget()
        {
            var lead = m_ReplayPerf.lead;
            if (lead != null && lead.GetComponent<Sp01WorldItem>()?.Id == recordedActor.actorId) return lead;
            Transform byName = null;
            foreach (var item in FindObjectsByType<Sp01WorldItem>())
            {
                if (item == null) continue;
                if (item.Id == recordedActor.actorId) return item.transform;
                if (item.Actor && item.transform.name == recordedActor.actorId) byName = item.transform;
            }
            return byName;
        }

        void BeginReplayRun()
        {
            ++m_ReplayRun;
            m_ReplayDone = m_WasPlaying = m_WasVisible = false;
            m_LastPose = m_LastStillPlayhead = -1f;
            m_NextStill = 0;
            m_ReplayRefreshes = m_ReplayIntervals = m_ReplayFailures = 0;
            m_ReplayLastRefresh = -1;
            m_ReplaySpan = m_ReplayMaxGap = 0;
            m_RenderSeconds = m_ReadSeconds = m_PushSeconds = m_RegisterSeconds = m_ApplySeconds = m_PeakApply = 0;
            m_CostSamples = 0;
            m_MotionCost = 0;
        }

        // WorkspaceHost.Update owns the clock. Present the pose after this frame's tick and input.
        void LateUpdate()
        {
            if (!IsReplaying) return;
            if (Sp01ToolRail.Recording) { StopPlayback(); return; }
            Sp01Session.Duration = m_ReplayDuration;
            float head = Sp01Session.Playhead;
            bool playing = Sp01Session.Playing;
            bool atEnd = !playing && head >= m_ReplayDuration - 0.0001f;
            if (m_ReplayDone && !atEnd)
            {
                BeginReplayRun();
                Debug.Log($"[SP01REPLAY] restart run={m_ReplayRun} head={head:F2} rev={LastReplayRevision}");
            }

            bool visible = m_ReplayHost != null && m_ReplayHost.MonitorVisible;
            bool visibilityChanged = visible != m_WasVisible;
            bool transportChanged = playing != m_WasPlaying;
            if (!transportChanged && !visibilityChanged && head == m_LastPose && (!visible || head == m_LastStillPlayhead)) return;

            if (head != m_LastPose)
            {
                ApplyFrame(head);
                m_LastPose = head;
            }
            if (visibilityChanged || (!atEnd && transportChanged))
            {
                // A new contiguous sample window. A paused seek is a still, not a playback interval.
                m_ReplayLastRefresh = -1;
                m_NextStill = 0;
                if (!atEnd)
                    Debug.Log($"[SP01REPLAY] state run={m_ReplayRun} playing={playing} visible={visible} head={head:F2} refreshes={m_ReplayRefreshes}");
            }
            m_WasPlaying = playing;
            m_WasVisible = visible;

            double now = Time.realtimeSinceStartupAsDouble;
            bool finishMotion = Application.isMobilePlatform && transportChanged && !playing;
            if (visible && (visibilityChanged || finishMotion || head != m_LastStillPlayhead)
                && (now >= m_NextStill || !playing))
            {
                bool sample = playing || (atEnd && !m_ReplayDone);
                PresentStill(head, now, sample);
            }
            if (!atEnd || m_ReplayDone) return;

            m_ReplayDone = true;
            Note($"回看完毕 · {m_ReplayDuration:F1}s · 可重播或退出回看");
            double hz = m_ReplaySpan > 0 ? m_ReplayIntervals / m_ReplaySpan : 0;
            Debug.Log($"[SP01REPLAY] done cam={m_ReplayCam} take={LastReplayTake} rev={LastReplayRevision} dur={m_ReplayDuration:F2} refreshes={m_ReplayRefreshes} hz={hz:F2} maxGapMs={m_ReplayMaxGap * 1000:F0} run={m_ReplayRun} intervals={m_ReplayIntervals} activeSpan={m_ReplaySpan:F3} fail={m_ReplayFailures}");
            if (m_ReplayRefreshes == 0) return;
            double ms = 1000d / m_ReplayRefreshes;
            Debug.Log($"[SP01COST] run={m_ReplayRun} n={m_ReplayRefreshes} applyMs={m_ApplySeconds * ms:F2} renderMs={m_RenderSeconds * ms:F2} readMs={m_ReadSeconds * ms:F2} pushMs={m_PushSeconds * ms:F2} registerMs={m_RegisterSeconds * ms:F2} peakMs={m_PeakApply * 1000:F2} edge={m_MotionEdge}");
        }

        void PresentStill(float head, double now, bool sample)
        {
            // Advance a fixed cadence without carrying late frames forward or rendering catch-up bursts.
            double period = Application.isMobilePlatform ? 0.08 : 0.05;
            if (m_NextStill <= 0 || now - m_NextStill >= period) m_NextStill = now;
            m_NextStill += period;
            m_LastStillPlayhead = head;
            if (!Sp01MonitorStill.RenderPreview(m_ReplayHost.MonitorSurface, m_MotionEdge))
            {
                ++m_ReplayFailures;
                if (m_ReplayFailures == 1) Debug.LogWarning("[SP01REPLAY] preview unavailable, keeping previous frame");
                return;
            }
            if (!sample) return;
            double delivered = Time.realtimeSinceStartupAsDouble;
            m_ApplySeconds += delivered - now;
            m_PeakApply = System.Math.Max(m_PeakApply, delivered - now);
            m_RenderSeconds += Sp01MonitorStill.LastRenderSeconds;
            if (Application.isMobilePlatform)
            {
                m_ReadSeconds += Sp01DeviceStill.LastReadSeconds;
                m_PushSeconds += Sp01DeviceStill.LastPushSeconds;
                m_RegisterSeconds += Sp01DeviceStill.LastRegisterSeconds;
                if (Sp01Session.Playing) BudgetMotionPreview(delivered - now);
            }
            if (m_ReplayLastRefresh >= 0)
            {
                double gap = delivered - m_ReplayLastRefresh;
                m_ReplaySpan += gap;
                m_ReplayMaxGap = System.Math.Max(m_ReplayMaxGap, gap);
                m_ReplayIntervals++;
            }
            m_ReplayLastRefresh = delivered;
            m_ReplayRefreshes++;
        }

        void BudgetMotionPreview(double seconds)
        {
            // Budget ~50 ms of each 80 ms sample for render + readback + submission. Keep
            // the measured size for replays of this take. Never resize on a single slow frame.
            if (m_MotionEdge <= 192 || m_ReplayDuration - m_LastPose < .5f) return;
            m_MotionCost += seconds;
            if (++m_CostSamples < 6) return;
            double average = m_MotionCost / m_CostSamples;
            m_MotionCost = 0;
            m_CostSamples = 0;
            if (average < .064) return;
            float scale = Mathf.Sqrt(.050f / (float)average);
            int edge = Mathf.Clamp(Mathf.RoundToInt(m_MotionEdge * scale / 32f) * 32, 192, m_MotionEdge - 32);
            Debug.Log($"[SP01REPLAY] resize run={m_ReplayRun} from={m_MotionEdge} to={edge} avgMs={average * 1000:F1}");
            m_MotionEdge = edge;
        }

        void Note(string text)
        {
            if (m_ReplayChannel != null) m_ReplayChannel.FeedbackText = text;
        }
    }
}
