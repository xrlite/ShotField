// Sp01ExportBridge 的成片出口（partial）：把 Core 的 IPrevisVideoRecorder 接到 SP01 的影视相机上。
//
// 录制器本身是 Assets/Scripts/Export/VideoRecorderController（IPrevisVideoRecorder 的既有实现），
// 这里只负责挂载、按轨迹寻道、以及把回执里的实际路径与字节数打出来。
// 审片对照走 Core 的 VideoComparisonPlayer，同样只做挂载与喂路径。

using ShotField.Core;
using ShotField.Export;
using UnityEngine;

namespace ShotField.SP01
{
    public sealed partial class Sp01ExportBridge
    {
        [Tooltip("留空自动取同物体上的 VideoRecorderController")]
        public VideoRecorderController recorder;
        [Tooltip("留空自动取同物体上的 VideoComparisonPlayer")]
        public VideoComparisonPlayer comparison;
        [Tooltip("成片时长（秒）；0 表示按当前机位轨迹全长")]
        public float videoSeconds = 3f;

        static Sp01ExportBridge busy;
        public static bool Exporting => busy != null;
        static VideoComparisonPlayer playing;
        public static bool Reviewing => playing && playing.IsPlaying;
        public static bool FilmBusy => Exporting || Reviewing;
        string m_LastVideoPath;
        /// <summary>上一条成片的路径。重开应用后内存里是空的，从本机记住的路径读回来（文件还在才算）。</summary>
        public string LastVideoPath
        {
            get
            {
                if (!string.IsNullOrEmpty(m_LastVideoPath)) return m_LastVideoPath;
                string saved = UnityEngine.PlayerPrefs.GetString(kLastVideoKey, "");
                return !string.IsNullOrEmpty(saved) && System.IO.File.Exists(saved) ? saved : "";
            }
            private set => m_LastVideoPath = value;
        }

        /// <summary>Core 录制接口的唯一实现入口；缺组件时按需补挂，不改录制器本身。</summary>
        public IPrevisVideoRecorder PrevisRecorder => EnsurePrevisRecorder();

        IPrevisVideoRecorder EnsurePrevisRecorder()
        {
            if (recorder == null) recorder = GetComponent<VideoRecorderController>();
            if (recorder == null) recorder = gameObject.AddComponent<VideoRecorderController>();
            recorder.SetOutputSize(V5.V5ProductionAspectAndDeliver.Width, V5.V5ProductionAspectAndDeliver.Height);
            return recorder;
        }

        VideoComparisonPlayer EnsureComparison()
        {
            if (comparison == null) comparison = GetComponent<VideoComparisonPlayer>();
            if (comparison == null) comparison = gameObject.AddComponent<VideoComparisonPlayer>();
            if (comparison != null) comparison.Initialize();
            return comparison;
        }

        /// <summary>
        /// 沿当前机位轨迹录一段成片；每帧由 seek 把相机摆到轨迹对应时刻。
        ///
        /// 表演也必须一起推进：录制器只管相机，而演员走位只在「开拍录制」期间由
        /// Sp01Performance 自己推进——成片导出不是那种录制，演员会纹丝不动，
        /// 导出来的片子只有镜头在动、人物站着不动（2026-12-13 实测发现）。
        /// 这里在 seek 里按同一时间轴驱动表演，导完把演员放回导出前的摆位，
        /// 不抹掉用户在沙盘里的安排。
        /// </summary>
        public void ExportTimelineVideo(float seconds)
        {
            if (Exporting) return;
            ResolveRefs();
            var cam = FilmCamera;
            var rec = EnsurePrevisRecorder();
            if (rig == null || cam == null)
            {
                Note("[SP01EXP] 成片：缺 Sp01ShotRig 或影视相机。");
                return;
            }
            string active = rig.ActiveCamera;
            var camItem = cam.GetComponent<Sp01CameraItem>();
            string camKey = camItem != null ? (camItem.GetComponent<Sp01Piece>()?.pieceId ?? active) : active;
            var dto = rig.LoadShot(camKey);
            var recTraj = dto?.cameraTrajectory != null ? CameraTrajectory.FromDto(dto.cameraTrajectory) : null;
            var traj = (recTraj != null && recTraj.Count > 0) ? recTraj : rig.TrajectoryOf(active);
            float dur = traj != null ? traj.totalDuration : 0f;
            float total = seconds > 0f ? seconds : (dur > 0.05f ? dur : Mathf.Max(0.5f, videoSeconds));
            // 实录表演回放：旧口径只认 takeId == "SP01_Local_1"，把 SP01_E3 这类世界坐标录制整条丢掉，
            // 导出时演员只走默认表演、不是「拍下来的那一条」。这里改成：只要有关键帧就回放，
            // 本地坐标录制按 local 落位、世界坐标录制按 world 落位；尺度不是沙盘基准（1:1）时放弃世界坐标那份，
            // 否则会把人摆到几米外。
            string takeId = dto?.actorTake?.takeId;
            bool localTake = takeId != null && (takeId.StartsWith("SP01_Local") || takeId == "SP01_AB_Perf01");
            var stageTf = cam != null ? cam.transform.parent : null;
            bool scaleIsBase = stageTf == null || Mathf.Abs(stageTf.lossyScale.x - Sp01ShotRig.BaseScale) < 0.01f;
            var recTake = dto?.actorTake != null && dto.actorTake.keyframes != null && dto.actorTake.keyframes.Count > 0
                && (localTake || scaleIsBase) ? ActorTake.FromDto(dto.actorTake) : null;
            Transform recActor = null;
            if (recTake != null && !string.IsNullOrEmpty(recTake.actorId))
            {
                foreach (var wi in FindObjectsByType<Sp01WorldItem>())
                    if (wi != null && wi.Id == recTake.actorId) { recActor = wi.transform; break; }
                if (recActor == null)
                    foreach (var wi in FindObjectsByType<Sp01WorldItem>())
                        if (wi != null && wi.Actor && wi.transform.name == recTake.actorId) { recActor = wi.transform; break; }
            }

            var cast = perf != null && perf.lead != null ? perf.lead.parent : null;
            var saved = CaptureCast(cast);
            float cursor = rig.Playhead;
            isolation = Sp01CaptureIsolation.Hide(cam);
            busy = this;
            try { rec.ExportTimeline(cam, total,
                t =>
                {
                    if (perf != null) perf.ApplyAt(Mathf.Clamp01(t / Mathf.Max(0.01f, total)));
                    if (recActor != null && recTake.Count > 0)
                    {
                        var key = recTake.Evaluate(t);
                        if (localTake) recActor.SetLocalPositionAndRotation(key.position, key.rotation);
                        else recActor.SetPositionAndRotation(key.position, key.rotation);
                    }
                    V5.V5ActorPerformanceRecorder.Instance?.ApplyTracks(t);
                    if (camItem != null && traj != null && traj.Count > 0)
                    {
                        var pt = traj.Evaluate(Mathf.Clamp(t, 0f, dur));
                        cam.transform.SetPositionAndRotation(pt.position, pt.rotation);
                        cam.fieldOfView = pt.fieldOfView;
                    }
                    else rig.Cut(active, Mathf.Clamp(t, 0f, dur));
                },
                (ok, message) =>
                {
                    EndIsolation();
                    RestoreCast(cast, saved);
                    if (rig) rig.Cut(active, cursor);
                    ReportVideo(ok, message);
                    var channel = FindAnyObjectByType<Sp01SpatialChannel>();
                    // 设备端没有应用内回放入口（回放成片是编辑器专用），所以回执必须告诉用户文件在哪。
                    if (channel) channel.FeedbackText = ok
                        ? "成片已保存到 Exports/：\n" + System.IO.Path.GetFileName(LastVideoPath)
                        : "出片失败，请重试";
                }); }
            catch { EndIsolation(); RestoreCast(cast, saved); if (rig) rig.Cut(active, cursor); throw; }
        }

        System.IDisposable isolation;

        /// <summary>按剪辑台排好的镜头序列出一条成片：每段用该机位自己已存的轨迹，
        /// 段内演员表演从头走，段与段之间是硬切。</summary>
        public void ExportSequence()
        {
            if (Exporting) return;
            ResolveRefs();
            var cam = FilmCamera;
            var rec = EnsurePrevisRecorder();
            if (rig == null || cam == null)
            {
                Note("[SP01EXP] 序列出片：缺 Sp01ShotRig 或影视相机。");
                return;
            }
            var seq = Sp01Sequence.Load();
            if (seq.segments == null || seq.segments.Count == 0)
            {
                Note("[SP01EXP] 序列出片：序列为空。");
                var empty = FindAnyObjectByType<Sp01SpatialChannel>();
                if (empty) empty.FeedbackText = "序列出片：先在剪辑台「序列」页排镜头";
                return;
            }
            // 每段用它自己已落盘的那条轨迹：A/B 仍按「锁主体」落位，用户从素材库拖出来的相机用它自己拍下的位姿。
            var segs = new System.Collections.Generic.List<(string cam, bool custom, CameraTrajectory traj, float from, float to)>();
            float total = 0f;
            for (int i = 0; i < seq.segments.Count; i++)
            {
                var s = seq.segments[i];
                bool custom = s.cam != "A" && s.cam != "B";
                var dto = rig.LoadShot(s.cam, s.take);
                var traj = dto != null && dto.cameraTrajectory != null ? CameraTrajectory.FromDto(dto.cameraTrajectory) : null;
                if (traj == null || traj.Count == 0) { Note("[SP01EXP] 序列出片：跳过没有轨迹的 " + s.cam + " 机"); continue; }
                if (custom && Sp01ShotRig.FindCameraItem(s.cam) == null) { Note("[SP01EXP] 序列出片：找不到相机 " + s.cam + "，跳过"); continue; }
                float full = traj.totalDuration;
                float from = Mathf.Clamp(s.start, 0f, Mathf.Max(0f, full - 0.1f));
                float to = s.end > 0f ? Mathf.Clamp(s.end, from + 0.1f, full) : full;
                segs.Add((s.cam, custom, traj, from, to));
                total += to - from;
            }
            if (segs.Count == 0) { Note("[SP01EXP] 序列出片：序列里的镜头都没有轨迹。"); return; }

            string active = rig.ActiveCamera;
            var cast = perf != null && perf.lead != null ? perf.lead.parent : null;
            var saved = CaptureCast(cast);
            float cursor = rig.Playhead;
            isolation = Sp01CaptureIsolation.Hide(cam);
            busy = this;
            try
            {
                rec.ExportTimeline(cam, total,
                    t =>
                    {
                        float acc = 0f;
                        int idx = segs.Count - 1;
                        float local = segs[idx].to;
                        for (int i = 0; i < segs.Count; i++)
                        {
                            float len = segs[i].to - segs[i].from;
                            if (t < acc + len) { idx = i; local = segs[i].from + Mathf.Clamp(t - acc, 0f, len); break; }
                            acc += len;
                        }
                        float span = Mathf.Max(0.01f, segs[idx].to - segs[idx].from);
                        if (perf != null) perf.ApplyAt(Mathf.Clamp01((local - segs[idx].from) / span));
                        V5.V5ActorPerformanceRecorder.Instance?.ApplyTracks(local);
                        var seg = segs[idx];
                        if (seg.custom)
                        {
                            // 用户自己拖出来的相机：按它这条已存轨迹的位姿摆出片机，不走 A/B 的「锁主体」重瞄。
                            var p = seg.traj.Evaluate(Mathf.Clamp(local, 0f, seg.traj.totalDuration));
                            rig.PlaceCameraAt(cam, p.position, p.rotation, p.fieldOfView);
                        }
                        else
                        {
                            rig.PlaceAt(seg.cam, local);
                            // 录制器只渲染出片机这一台：这一段用的是另一台机位时，把那一台的位姿拷给出片机。
                            if (rig.filmCamera != null && rig.filmCamera != cam)
                            {
                                cam.transform.SetPositionAndRotation(rig.filmCamera.transform.position, rig.filmCamera.transform.rotation);
                                cam.fieldOfView = rig.filmCamera.fieldOfView;
                            }
                        }
                    },
                    (ok, message) =>
                    {
                        EndIsolation();
                        RestoreCast(cast, saved);
                        if (rig) rig.Cut(active, cursor);
                        ReportVideo(ok, message);
                        var channel = FindAnyObjectByType<Sp01SpatialChannel>();
                        if (channel) channel.FeedbackText = ok ? "序列成片已保存（" + segs.Count + " 段）" : "序列出片失败，请重试";
                    });
            }
            catch { EndIsolation(); RestoreCast(cast, saved); if (rig) rig.Cut(active, cursor); throw; }
        }

        void EndIsolation()
        {
            if (busy == this) busy = null;
            isolation?.Dispose();
            isolation = null;
        }
        static (Transform node, Pose pose)[] CaptureCast(Transform cast)
        {
            var nodes = cast ? cast.GetComponentsInChildren<Transform>(true) : System.Array.Empty<Transform>();
            return System.Array.ConvertAll(nodes, t => (t, new Pose(t.localPosition, t.localRotation)));
        }

        static void RestoreCast(Transform cast, (Transform node, Pose pose)[] saved)
        {
            V5.V5ActorPerformanceRecorder.Instance?.Restore();
            if (!cast) return;
            foreach (var item in saved)
                if (item.node && item.node.IsChildOf(cast))
                    item.node.SetLocalPositionAndRotation(item.pose.position, item.pose.rotation);
        }

        void ReportVideo(bool ok, string message)
        {
            var result = recorder != null ? recorder.LastResult : null;
            if (!ok || result == null || !result.Ok)
            {
                Note("[SP01EXP] 成片失败：" + (result != null ? result.ErrorMessage : message));
                return;
            }
            LastVideoPath = result.AbsolutePath;
            UnityEngine.PlayerPrefs.SetString(kLastVideoKey, result.AbsolutePath);
            Note("[SP01EXP] 成片 path=" + result.AbsolutePath + " bytes=" + result.ByteSize +
                 " frames=" + result.FrameCount + " durationMs=" + result.DurationMs);
        }

        static bool reviewing;
        /// <summary>成片回放屏是否正开着（播放中或定格）。剪辑台据此让路，别压住画面上缘。
        /// 这个属性必须在所有平台可见：剪辑台无条件读它，藏在 #if UNITY_EDITOR_WIN 里会把 Android 打包编译打断
        /// （2026-12-14 实测：BuildPipeline 报 CS0117 'Sp01ExportBridge' does not contain a definition for 'ReviewActive'）。</summary>
        public static bool ReviewActive => reviewing;

#if UNITY_EDITOR_WIN
        GameObject screen;
        Material reviewMaterial;
        void HideReview(UnityEngine.Video.VideoPlayer p) { reviewing = false; if (screen) screen.SetActive(false); }
        void ReviewError(UnityEngine.Video.VideoPlayer p, string reason)
        {
            HideReview(p);
            Debug.LogWarning("[SP01EXP] " + reason);
        }
        void LateUpdate()
        {
            if (!screen || !comparison) return;
            // 暂停时也要留着画面：导演要定格看一帧，不能一点暂停屏幕就消失
            // （2026-12-14 实测：暂停后回放屏立刻隐藏，拖播放头时什么都看不到）。
            bool show = reviewing && !Exporting && !Sp01ToolRail.Recording;
            if (screen.activeSelf != show) screen.SetActive(show);
        }
#endif
        void OnDestroy()
        {
            EndIsolation();
#if UNITY_EDITOR_WIN
            if (playing == comparison) playing = null;
            if (reviewMaterial) Destroy(reviewMaterial);
            if (!comparison || !comparison.videoPlayer) return;
            comparison.videoPlayer.loopPointReached -= HideReview;
            comparison.videoPlayer.errorReceived -= ReviewError;
#endif
        }
        const string kLastVideoKey = "sp01_last_video";

        public void ReviewLastVideo()
        {
            if (string.IsNullOrEmpty(LastVideoPath))
            {
                // 重开应用后 LastVideoPath 是空的，但上一条成片还在盘上：记住路径，别让导演重出一遍。
                string saved = UnityEngine.PlayerPrefs.GetString(kLastVideoKey, "");
                if (!string.IsNullOrEmpty(saved) && System.IO.File.Exists(saved)) LastVideoPath = saved;
            }
            if (string.IsNullOrEmpty(LastVideoPath))
            {
                Note("[SP01EXP] 审片：还没有成片。");
                var emptyCh = FindAnyObjectByType<Sp01SpatialChannel>();
                if (emptyCh) emptyCh.FeedbackText = "审片：尚未导出成片，先点「成片」";
                return;
            }
#if UNITY_EDITOR_WIN
            var player = EnsureComparison();
            if (!screen)
            {
                screen = new GameObject("ShotReviewScreen");
                screen.transform.SetParent(transform, false);
                screen.layer = 5;
                screen.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                reviewMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                reviewMaterial.mainTexture = player.comparisonOutput;
                var face = screen.AddComponent<MeshRenderer>();
                face.sharedMaterial = reviewMaterial;
                face.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                player.videoPlayer.loopPointReached += HideReview;
                player.videoPlayer.errorReceived += ReviewError;
            }
            screen.SetActive(false);
            reviewing = true;
            playing = player;
            player.Stop();
            player.videoPlayer.isLooping = false;
            var eye = Camera.main != null ? Camera.main.transform : transform;
            screen.transform.SetPositionAndRotation(eye.position + eye.forward * .48f, eye.rotation);
            var display = V5.V5ProductionAspectAndDeliver.Fit(.55f, .309375f);
            screen.transform.localScale = new Vector3(display.x, display.y, 1f) / Mathf.Max(.001f, transform.lossyScale.x);
            player.LoadVideo(LastVideoPath);
            player.Play();
            Note("[SP01EXP] 审片：已载入 " + LastVideoPath);
#else
            // 设备端/非 Editor 平台绝不将 RenderTexture 绑定到材质（SpatialAdapter 6.3 限制），
            // 改为回显已落盘路径与字节数，并切入审片静帧模式安全预览。
            long bytes = System.IO.File.Exists(LastVideoPath) ? new System.IO.FileInfo(LastVideoPath).Length : 0L;
            string fileName = System.IO.Path.GetFileName(LastVideoPath);
            string msg = $"成片已就绪：{fileName}（{bytes / 1024} KB）";
            var host = FindAnyObjectByType<Sp01WorkspaceHost>();
            if (host != null && host.Ready) host.SetMode(Sp01WorkspaceHost.Mode.Review);
            var ch = FindAnyObjectByType<Sp01SpatialChannel>();
            if (ch != null) ch.FeedbackText = msg + "\n路径：" + LastVideoPath;
            Note("[SP01EXP] 审片（静态回执）：" + LastVideoPath + " bytes=" + bytes);
#endif
        }
    }
}
