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
        float m_NextNote;
        float m_NextStill;
        float m_LastStillPlayhead = -1f;
        bool m_ReplayDone;
        Sp01Performance m_ReplayPerf;
        Sp01WorkspaceHost m_ReplayHost;
        Sp01SpatialChannel m_ReplayChannel;
        int m_ReplayRefreshes;
        float m_ReplayFirstRefresh = -1f;
        float m_ReplayLastRefresh = -1f;
        float m_ReplayMaxGap;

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
            if (dto == null && selectedTake > 0) dto = rig.LoadShot(query, 0);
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
            m_LastStillPlayhead = -1f;
            m_ReplayDone = false;
            m_NextNote = 0f;
            m_NextStill = 0f;
            m_ReplayRefreshes = 0;
            m_ReplayFirstRefresh = -1f;
            m_ReplayLastRefresh = -1f;
            m_ReplayMaxGap = 0f;

            if (string.IsNullOrEmpty(customId)) rig.ApplyTrajectory(m_ReplayCam, traj, true);

            if (m_ReplayPerf == null) m_ReplayPerf = FindAnyObjectByType<Sp01Performance>();
            if (m_ReplayHost == null) m_ReplayHost = FindAnyObjectByType<Sp01WorkspaceHost>();
            if (m_ReplayChannel == null) m_ReplayChannel = FindAnyObjectByType<Sp01SpatialChannel>();

            // 回看要有「看得见的地方」：没有监视器卡时只在沙盘里回放机位，不硬切布局。
            if (m_ReplayHost != null) m_ReplayHost.SetMode(Sp01WorkspaceHost.Mode.Review);

            Sp01Session.Duration = m_ReplayDuration;
            Sp01Session.Playhead = 0f;
            Sp01Session.Playing = true;
            Sp01Session.Replaying = true;

            ApplyFrame(0f);
            Debug.Log($"[SP01REPLAY] start cam={m_ReplayCam} dur={m_ReplayDuration:F2} samples={traj.Count}");
            return true;
        }

        /// <summary>停止回看：演员回原位，会话播放头归零，审片布局由调用方决定是否退出。</summary>
        public void StopPlayback()
        {
            bool was = IsReplaying;
            recordedActor = null;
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
                        Transform target = m_ReplayPerf.lead;
                        if (target == null || target.GetComponent<Sp01WorldItem>()?.Id != recordedActor.actorId)
                        {
                            target = null;
                            foreach (var wi in FindObjectsByType<Sp01WorldItem>())
                                if (wi != null && wi.Id == recordedActor.actorId) { target = wi.transform; break; }
                            if (target == null)
                                foreach (var wi in FindObjectsByType<Sp01WorldItem>())
                                    if (wi != null && wi.Actor && wi.transform.name == recordedActor.actorId) { target = wi.transform; break; }
                        }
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

        void Update()
        {
            if (m_ReplayTraj == null) return;
            if (Sp01ToolRail.Recording) { StopPlayback(); return; }

            // Tick 在 Sp01WorkspaceHost.Update 里推进播放头；这里每帧把 Duration 钉成这条的长度，
            // 否则被 SyncFromRig 按 rig.bDuration 盖掉，长镜头会被提前截断。
            Sp01Session.Duration = m_ReplayDuration;
            bool atEnd = Sp01Session.Playhead >= m_ReplayDuration - 0.01f;
            // 播完后再按播放、或点进度轨定位到别处：把「完毕」标志清掉，否则监视器不再刷新、
            // 回执也不再更新（2026-12-14 实测：定位后演员已经动了，监视器还停在末帧）。
            if (m_ReplayDone && !atEnd) m_ReplayDone = false;

            ApplyFrame(Sp01Session.Playhead);

            float lastHead = m_LastStillPlayhead;
            bool playheadMoved = Mathf.Abs(Sp01Session.Playhead - lastHead) > 0.002f;
            float interval = Application.isMobilePlatform ? 0.08f : 0.05f;
            if (!m_ReplayDone && (atEnd || (playheadMoved && (Application.isEditor || Time.unscaledTime >= m_NextStill))))
            {
                m_NextStill = Time.unscaledTime + interval;
                m_LastStillPlayhead = Sp01Session.Playhead;
                if (m_ReplayHost != null && m_ReplayHost.Monitor != null && m_ReplayHost.Monitor.IsOpen)
                {
                    Sp01MonitorStill.Apply(m_ReplayHost.Monitor.ContentRoot);
                    float now = Time.unscaledTime;
                    if (m_ReplayFirstRefresh < 0f) m_ReplayFirstRefresh = now;
                    else m_ReplayMaxGap = Mathf.Max(m_ReplayMaxGap, now - m_ReplayLastRefresh);
                    m_ReplayLastRefresh = now;
                    m_ReplayRefreshes++;
                }
            }

            if (!m_ReplayDone && Time.unscaledTime >= m_NextNote)
            {
                m_NextNote = Time.unscaledTime + 0.4f;
                Note($"回看：{m_ReplayCam} {Sp01Session.Playhead:F1}s / {m_ReplayDuration:F1}s");
            }

            if (atEnd && !Sp01Session.Playing && !m_ReplayDone)
            {
                m_ReplayDone = true;
                Note($"回看：完毕 {m_ReplayDuration:F1}s · 点叉回沙盘");
                float span = m_ReplayFirstRefresh >= 0f ? Mathf.Max(0.001f, m_ReplayLastRefresh - m_ReplayFirstRefresh) : 0f;
                float hz = m_ReplayRefreshes > 1 ? (m_ReplayRefreshes - 1) / span : 0f;
                Debug.Log($"[SP01REPLAY] done cam={m_ReplayCam} take={LastReplayTake} rev={LastReplayRevision} dur={m_ReplayDuration:F2} refreshes={m_ReplayRefreshes} hz={hz:F2} maxGapMs={m_ReplayMaxGap * 1000f:F0}");
            }
        }

        void Note(string text)
        {
            if (m_ReplayChannel != null) m_ReplayChannel.FeedbackText = text;
        }
    }
}
