// SP01 唯一入口（一场景一入口）。
//
// 为什么需要：SP01 里任何组件都能自己去 FindAnyObjectByType 抢相机、改 Stage.localScale，
// 一旦有两处同时改，双尺度和录制的对错就说不清。这里把引用和四个动作收在一处，
// 其他组件只调本类，不再自己找。
//
// 约定路径（名字解析，不 Inspector 硬拖；跨场景拖引用必断）：
//   Stage                   ← 本组件的父级
//   Stage/ScaleRig          ← 双尺度控制器
//   Stage/SpatialPanel      ← 世界空间面板
//   Stage/ExhibitShadow     ← 沙盘专有假阴影（可选，缺了只记一次提示）
//   SpatialCamera           ← 场景内唯一的空间体积（根物体）
//   SpatialFlowProbe        ← 空间层探针（可选）
//
// 边界：本类不改 Stage.localScale、不搬 Camera，全部交给 ScaleRig；
//       StartTake / StopTake 已接真实录制链路（E3），本类只保留入口与引用收口。

using ByteDance.PICO.SpatialAdapter;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(-400)]
    [DisallowMultipleComponent]
    public sealed partial class Sp01Root : MonoBehaviour
    {
        public static Sp01Root Instance { get; private set; }

        public ScaleRig        Scale    { get; private set; }
        public SpatialCamera   Volume   { get; private set; }
        public Transform       Panel    { get; private set; }
        public SpatialFlowProbe Probe   { get; private set; }
        public Transform       Stage    { get; private set; }

        /// <summary>引用是否齐（面板与探针可选，不计入）。</summary>
        public bool IsReady => Stage != null && Scale != null && Volume != null;

        public bool IsOneToOne => Scale != null && Scale.IsOneToOne;

        /// <summary>带原因的就绪说明，供 HUD / 日志直接打。</summary>
        public string Status => IsReady
            ? $"ready stage={Stage.name} scale={(IsOneToOne ? "1:1" : "sandbox")} volume={Volume.Mode}"
            : "not-ready " + string.Join(";", m_Missing);

        readonly System.Collections.Generic.List<string> m_Missing = new System.Collections.Generic.List<string>();

        // E3/i4: 拍摄数据链路（SaveDirOverride/环境变量可隔离；回退 ShotPassportStore.ProjectFolder）
        static string s_SaveDirOverride;
        public static string SaveDirOverride { get => !string.IsNullOrEmpty(s_SaveDirOverride) ? s_SaveDirOverride : (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("SHOTFIELD_SAVE_DIR")) ? System.Environment.GetEnvironmentVariable("SHOTFIELD_SAVE_DIR") : ShotPassportStore.ProjectFolder); set => s_SaveDirOverride = value; }
        CameraMotionRecorder m_Recorder;
        ShotLibrary m_Library;
        ShotData m_ActiveShot;
        ActorTake m_ActiveTake;
        UnityEngine.Camera m_FilmCamera;
        UnityEngine.Camera m_ObserverCamera;
        Transform m_Actor;
        public Sp01Piece[] cameraPieces; public string activeCameraPieceId = "CAM_SP01_01";
        public CameraMotionRecorder Recorder => m_Recorder;
        public ShotData ActiveShot => m_ActiveShot;

        void Awake()
        {
            if (!SpatialSceneGate.IsSpatialScene())
            {
                // SC01 等老场景里不该出现本组件；静默退出，行为不变。
                enabled = false;
                return;
            }

            Instance = this;
            Sp01Projects.Bind();
            Resolve();
            Debug.Log("[SP01ROOT] " + Status);
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Sp01Projects.Unbind();
                Instance = null;
            }
        }

        void Resolve()
        {
            m_Missing.Clear();

            Stage = transform.parent != null ? transform.parent : transform;
            if (Stage == transform)
                m_Missing.Add("Stage（本组件应挂在 Stage/SP01Root 下）");

            Scale = Stage.GetComponent<ScaleRig>() ?? Stage.GetComponentInChildren<ScaleRig>(true);
            if (Scale == null) m_Missing.Add("Stage/ScaleRig（ScaleRig 组件）");

            Panel = Stage.Find("SpatialPanel");
            if (Panel == null) m_Missing.Add("Stage/SpatialPanel");

            var volumeGo = GameObject.Find("SpatialCamera");
            if (volumeGo != null) Volume = volumeGo.GetComponent<SpatialCamera>();
            if (Volume == null) m_Missing.Add("SpatialCamera（场景根物体 + SpatialCamera 组件）");
            else if (m_Missing.Count == 0 && Object.FindObjectsByType<SpatialCamera>().Length > 1)
                Debug.LogError("[SP01ROOT] 场景内存在多个 SpatialCamera（官方只允许一个），先报不删。");

            var probeGo = GameObject.Find("SpatialFlowProbe");
            if (probeGo != null) Probe = probeGo.GetComponent<SpatialFlowProbe>();

            if (m_Missing.Count > 0)
                Debug.LogError("[SP01ROOT] 缺件：" + string.Join("；", m_Missing) + "。入口停用，请补齐后再跑。");
        }

        // ——— 四个对外动作（其他组件只调这里）———

        public void EnterSandbox() => Enter(false);

        public void EnterOneToOne() => Enter(true);

        void Enter(bool oneToOne)
        {
            if (Scale == null)
            {
                Debug.LogError("[SP01ROOT] Enter 失败：ScaleRig 缺失。");
                return;
            }
            // 录制中切换双尺度：先按明确策略结束并保存当前镜头（任务书 7.3）。
            Sp01TakeDirector.OnScaleSwitching();
            if (oneToOne) Scale.ApplyInstant(true);
            else Scale.ApplyInstant(false);
            Debug.Log($"[SP01ROOT] enter {(oneToOne ? "1:1" : "sandbox")} stageScale={Stage.lossyScale.x:F3}");
        }

        /// <summary>开始真实 Take：录机位轨迹 + 主角关键帧，护照落点取 Sp01PassportData。</summary>
        public bool StartTake()
        {
            if (!IsReady) { Debug.LogError("[SP01ROOT] StartTake 失败：入口未就绪。"); return false; }
            if (Sp01ToolRail.Recording) { Debug.LogWarning("[SP01ROOT] StartTake 忽略：已在录制中。"); return false; }
            var libGo = transform.Find("Sp01PassportData");
            m_Library = libGo != null ? libGo.GetComponent<ShotLibrary>() : null;
            if (m_Library == null) { Debug.LogError("[SP01ROOT] StartTake 失败：缺少 Sp01PassportData/ShotLibrary。"); return false; }
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            var camPiece = cameraPieces != null ? System.Array.Find(cameraPieces, p => p != null && p.pieceId == activeCameraPieceId) : null;
            m_FilmCamera = rig != null && rig.filmCamera != null ? rig.filmCamera : camPiece?.GetComponentInChildren<UnityEngine.Camera>(true);
            m_ObserverCamera = GameObject.Find("MainCamera")?.GetComponent<UnityEngine.Camera>();
            if (camPiece != null) Debug.Log($"[SP01] select id={camPiece.pieceId} via=spatial");
            if (m_FilmCamera == null || m_ObserverCamera == null) { Debug.LogError("[SP01ROOT] StartTake 失败：三路相机绑定凑不齐。"); return false; }
            var performance = GetComponent<Sp01Performance>();
            m_Actor = performance && performance.lead && performance.lead.gameObject.activeInHierarchy
                ? performance.lead : Sp01EntityRegistry.FindLeadActor(Stage);
            // 0.2.4：刚进项目立刻开拍时，Sp01ProjectStage.BindActor 可能还没扫描到主演；
            // 这里兜底按场景里在场的演员绑定，避免录出一条 0 关键帧的空表演。
            if (m_Actor == null)
            {
                foreach (var wi in FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Exclude))
                {
                    if (wi == null || !wi.Actor) continue;
                    m_Actor = wi.transform;
                    if (performance != null && performance.lead == null) performance.SetLead(m_Actor);
                    break;
                }
            }

            m_Recorder = GetComponent<CameraMotionRecorder>() ?? gameObject.AddComponent<CameraMotionRecorder>();
            m_Recorder.poseSource = m_FilmCamera.transform;
            m_Recorder.filmCamera = m_FilmCamera;
            m_Recorder.hmdObserver = m_ObserverCamera;
            m_Recorder.useDeviceInput = false; m_Recorder.sampleRate = 30; m_Recorder.smoothEnabled = true;
            m_Recorder.StartRecording(Time.time);

            m_ActiveShot = m_Library.CreateShot(SceneCaptureMode.Empty, "SP01 StartTake");
            // 镜头要记下「是哪台相机拍的」：拖出来的相机实体用它的 pieceId，不再一律记成 A/B。
            var camItem = m_FilmCamera != null ? m_FilmCamera.GetComponent<Sp01CameraItem>() : null;
            string camPieceId = camItem != null ? camItem.GetComponent<Sp01Piece>()?.pieceId : null;
            m_ActiveShot.cameraId = !string.IsNullOrEmpty(camPieceId) ? camPieceId
                : (rig != null ? (rig.ActiveCamera == "B" ? Sp01ShotRig.CameraIdB : Sp01ShotRig.CameraIdA) : camPiece?.pieceId);
            // 0.2.4：A/B 内置机位固定归属 SC01-S01 / SC01-S02；同一机位重拍 = 同一 shot 递增 revision（保留旧版本），
            // 不再每次开拍都新开 S03/S04，导致「重拍后选旧版本」无从谈起。素材库拖出的自建相机仍用各自分配的 shotId。
            if (string.IsNullOrEmpty(camPieceId))
                m_ActiveShot.shotId = m_ActiveShot.cameraId == Sp01ShotRig.CameraIdB ? Sp01ShotRig.ShotIdB : Sp01ShotRig.ShotIdA;
            m_ActiveShot.camera = ShotCameraState.FromCamera(m_FilmCamera);
            // 先把表演摆到走位起点再记第一帧：否则 take_start 记的是开拍前的站位，
            // 下一帧表演一开始演员就跳到起点，护照里的表演轨首尾对不上（2026-12-14 实测）。
            if (performance != null) performance.ApplyAt(0f);
            m_ActiveTake = BeginActorTrack();
            SampleActor(0f, "take_start");
            m_ActiveShot.take = m_ActiveTake;
            Debug.Log($"[SP01ROOT] StartTake ok shot={m_ActiveShot.shotId} film={m_FilmCamera.name} observer={m_ObserverCamera.name}");
            return true;
        }

        /// <summary>编辑器内探针推进采样用；设备输入仍由 CameraMotionRecorder 自身处理。</summary>
        public bool TickTakeAt(float now) =>
            m_Recorder != null && m_Recorder.CurrentState == CameraMotionRecorder.State.Recording && m_Recorder.TickRecordingAt(now);

        public bool StopTake()
        {
            if (m_Recorder == null || m_Recorder.CurrentState != CameraMotionRecorder.State.Recording ||
                m_ActiveShot == null || m_Library == null)
            {
                Debug.LogError("[SP01ROOT] StopTake 失败：没有进行中的 Take。");
                return false;
            }
            m_Recorder.StopRecording(Time.time);
            m_Recorder.ApplyToShot(m_ActiveShot);
            NormalizeAndSyncRig();
            m_ActiveShot.camera = ShotCameraState.FromCamera(m_FilmCamera);
            FillPassportContext(m_ActiveShot);
            float end = m_ActiveShot.trajectory != null ? m_ActiveShot.trajectory.totalDuration : 0f;
            if (m_Actor != null && m_ActiveTake != null)
                SampleActor(end, "take_end");

            // 表演时长跟随这条实拍：演员走位、B 机推镜与成片导出都以「拍了几秒」为准。
            // 固定 3 秒会把成片压成一段（2026-12-14 实测：录了 28.6 秒，成片只有 3.0 秒）。
            var perf = GetComponent<Sp01Performance>();
            if (perf != null && end > 0.5f) perf.duration = Mathf.Clamp(end, 3f, 120f);

            string folder = SaveDirOverride;
            if (string.IsNullOrEmpty(folder)) folder = System.Environment.GetEnvironmentVariable("SHOTFIELD_SAVE_DIR");
            if (string.IsNullOrEmpty(folder)) folder = ShotPassportStore.ProjectFolder;
            var dto = ShotPassportMapper.FromShot(m_ActiveShot, "SC01", null, m_ActiveShot.cameraId);
            FillPassportObjects(dto);
            string path = ShotPassportStore.SaveNextRevision(dto, folder);
            // 0.2.4：停拍同时落盘场景文档，重启后演员/道具与实拍结束状态一致（此前只有护照落盘，场景状态会回退到上次打开时）。
            try { Sp01ProjectDocument.SaveFromScene(); }
            catch (System.Exception e) { Debug.LogWarning("[SP01ROOT] save project doc after take failed: " + e.GetType().Name); }
            Debug.Log($"[SP01ROOT] StopTake ok shot={dto.shot_id} rev={dto.revision} takeFrames={(dto.actorTake != null ? dto.actorTake.keyframes.Count : 0)} trajSamples={(dto.cameraTrajectory != null ? dto.cameraTrajectory.samples.Count : 0)} actors={(dto.actors != null ? dto.actors.Count : 0)} path={path}");
            return true;
        }

        /// <summary>护照要能回答「这条拍的是哪个项目、谁改的」：原先 stage 恒为 IndoorLiving、updated_by=unknown。</summary>
        void FillPassportContext(ShotData shot)
        {
            if (shot == null) return;
            string projectId = Sp01Projects.CurrentId;
            shot.stage = new StageReference(string.IsNullOrEmpty(projectId) ? "SP01" : projectId, 1);
            shot.updatedBy = "SP01";
        }

        /// <summary>
        /// 演员、道具与所用资产在落盘前直接写进 DTO。
        /// 不能走 shot.snapshot.actors：SP01 实体只有 Sp01Piece 的 user.* ID，没有 SemanticMarker，
        /// ShotPassportMapper.MapObjects 会抛「找不到语义标记」，结果是录制器已停、这条 take 却没落盘
        /// （2026-12-14 实测：点停止后无 StopTake ok，护照仍是上一条 rev003）。
        /// </summary>
        void FillPassportObjects(ShotPassportDto dto)
        {
            if (dto == null) return;
            var assets = new System.Collections.Generic.List<ShotStageAsset>();
            foreach (var item in FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Include))
            {
                if (item == null) continue;
                string id = item.Id;
                if (string.IsNullOrEmpty(id)) continue;
                var t = item.transform;
                if (item.Actor)
                    dto.actors.Add(new ShotPassportDto.ActorFields { id = id, pos = ShotPassportMapper.Pack(t.localPosition), rot = t.localRotation.eulerAngles.y });
                else if (id.StartsWith("user.prop.", System.StringComparison.Ordinal))
                    dto.props.Add(new ShotPassportDto.PropFields { id = id, pos = ShotPassportMapper.Pack(t.localPosition), state = t.gameObject.activeSelf ? "visible" : "hidden" });
                var entry = Sp01AssetCatalog.FindBySource(item.Source);
                if (entry != null) assets.Add(new ShotStageAsset { assetId = entry.id, entityId = id });
            }
            if (assets.Count > 0) dto.stageAssets = assets.ToArray();
        }
    }
}
