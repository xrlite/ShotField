using System;
using System.Collections;
using System.Collections.Generic;
using ShotField.Core;
using ShotField.RuntimeUI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShotField.SP01
{
    /// <summary>
    /// SP01 多人联机总控桥接层（跨场景常驻单例）：
    /// 复用 Core/NetworkSession 与 RuntimeUI/NetworkSessionController，
    /// 负责场景重载重绑、1:20↔1:1 基准坐标换算（ToBase/FromBase）、机位/护照同步与角色权限守卫。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Sp01NetworkBridge : MonoBehaviour
    {
        public const string DefaultSceneId = "SP01";
        public static readonly string[] PresetComments = { "推进一点", "动作慢半拍", "光线刚好" };

        public static Sp01NetworkBridge Instance { get; private set; }

        public NetworkSessionController Controller { get; private set; }
        public NetworkSession Session => Controller != null ? Controller.Session : null;
        public ParticipantRole SelectedRole { get; private set; } = ParticipantRole.Director;
        public ParticipantRole CurrentRole => IsLive && Session != null ? Session.LocalRole : SelectedRole;
        public bool IsLive => Session != null &&
            (Session.State == NetworkSession.SessionState.Hosting ||
             Session.State == NetworkSession.SessionState.Connected);

        public string SelectedActorId { get; private set; } = "actor.lead";
        public string LastReceipt { get; private set; } = "联机：未连接";
        public string LastComment { get; private set; } = "";
        public string StatusText => Controller != null ? Controller.Status : "未连接";
        public int LastAppliedCount { get; private set; }
        public List<LanRoomAnnouncement> DiscoveredRooms { get; } = new List<LanRoomAnnouncement>();

        public bool CanWriteDirectorAuthority =>
            !IsLive || (Session != null && Session.State == NetworkSession.SessionState.Hosting && Session.LocalRole == ParticipantRole.Director);

        public bool CanSyncActor =>
            !IsLive || CurrentRole == ParticipantRole.Director || CurrentRole == ParticipantRole.Actor;

        public bool IsReadOnlyParticipant =>
            IsLive && (CurrentRole == ParticipantRole.Observer || CurrentRole == ParticipantRole.Producer);

        public event Action StateChanged;

        Sp01Root m_Root;
        Sp01ShotRig m_Rig;
        Sp01TakeDirector m_Director;
        Sp01SpatialChannel m_Channel;
        Func<string, Transform> m_OwnResolver;
        bool m_SubscribedState;
        bool m_ApplyingRemote;
        Vector3 m_LastCamBasePos;
        Quaternion m_LastCamBaseRot = Quaternion.identity;
        float m_LastCamFov;
        string m_LastCamId = "";
        int m_LastShotRevision = -1;
        string m_LastShotId = "";
        float m_NextPollTime;
        float m_NextActorBroadcastTime;
        int m_LocalEditRevision = 1;
        int m_LocalPoseSeq;
        Coroutine m_SelfTestRoutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn()
        {
            if (Instance != null) return;
            if (!SpatialSceneGate.IsSpatialScene() && FindAnyObjectByType<Sp01Root>() == null) return;
            Ensure();
        }

        public static Sp01NetworkBridge Ensure()
        {
            if (Instance != null) return Instance;
            var existing = FindAnyObjectByType<Sp01NetworkBridge>(FindObjectsInactive.Include);
            if (existing != null) return existing;
            var go = new GameObject("[Sp01NetworkBridge]");
            return go.AddComponent<Sp01NetworkBridge>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            Controller = GetComponent<NetworkSessionController>() ?? gameObject.AddComponent<NetworkSessionController>();
            Controller.Session.SceneId = DefaultSceneId;
            Controller.Changed += HandleControllerChanged;

            var s = Controller.Session;
            s.OnClientJoined += HandleClientJoined;
            s.OnCameraSyncReceived += HandleCameraSyncReceived;
            s.OnPassportSyncReceived += HandlePassportSyncReceived;
            s.OnCommentReceived += HandleCommentReceived;
            s.OnSceneEditReceived += HandleSceneEditReceived;
            s.OnActorPoseReceived += HandleActorPoseReceived;

            m_OwnResolver = ResolveSp01Transform;
            if (RemoteActorSync.OverrideTransformResolver == null)
                RemoteActorSync.OverrideTransformResolver = m_OwnResolver;

            SceneManager.sceneLoaded += OnSceneLoaded;
            SubscribeProjectState();
            BindSceneReferences();
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                if (RemoteActorSync.OverrideTransformResolver == m_OwnResolver)
                    RemoteActorSync.OverrideTransformResolver = null;
                SceneManager.sceneLoaded -= OnSceneLoaded;
                UnsubscribeProjectState();
                Instance = null;
            }
            if (Controller != null)
            {
                Controller.Changed -= HandleControllerChanged;
                var s = Controller.Session;
                s.OnClientJoined -= HandleClientJoined;
                s.OnCameraSyncReceived -= HandleCameraSyncReceived;
                s.OnPassportSyncReceived -= HandlePassportSyncReceived;
                s.OnCommentReceived -= HandleCommentReceived;
                s.OnSceneEditReceived -= HandleSceneEditReceived;
                s.OnActorPoseReceived -= HandleActorPoseReceived;
            }
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (RemoteActorSync.OverrideTransformResolver == null)
                RemoteActorSync.OverrideTransformResolver = m_OwnResolver;
            SubscribeProjectState();
            BindSceneReferences();
            NotifyChanged();
        }

        public void BindSceneReferences()
        {
            m_Root = Sp01Root.Instance != null ? Sp01Root.Instance : FindAnyObjectByType<Sp01Root>();
            m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            m_Director = FindAnyObjectByType<Sp01TakeDirector>();
            m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (m_Rig != null && m_Rig.filmCamera != null)
            {
                m_LastCamBasePos = Sp01EntityRegistry.ToBase(m_Rig.filmCamera.transform.position);
                m_LastCamBaseRot = Sp01EntityRegistry.BaseRotation(m_Rig.filmCamera.transform);
                m_LastCamFov = m_Rig.filmCamera.fieldOfView;
                m_LastCamId = m_Rig.ActiveCamera;
            }
        }

        void SubscribeProjectState()
        {
            if (m_SubscribedState) return;
            UnifiedProjectState.Current.OnSceneRevisionChanged += HandleSceneRevisionChanged;
            m_SubscribedState = true;
        }

        void UnsubscribeProjectState()
        {
            if (!m_SubscribedState) return;
            UnifiedProjectState.Current.OnSceneRevisionChanged -= HandleSceneRevisionChanged;
            m_SubscribedState = false;
        }

        void Update()
        {
            if (!IsLive || Session == null) return;
            if (Time.unscaledTime < m_NextPollTime) return;
            m_NextPollTime = Time.unscaledTime + 0.1f;

            if (m_Rig == null || m_Root == null) BindSceneReferences();

            if (Session.State == NetworkSession.SessionState.Hosting && Session.LocalRole == ParticipantRole.Director)
            {
                PollDirectorCameraBroadcast();
                PollDirectorPassportBroadcast();
            }
            else if (Session.State == NetworkSession.SessionState.Connected &&
                     Session.LocalRole == ParticipantRole.Actor &&
                     Time.unscaledTime >= m_NextActorBroadcastTime)
            {
                m_NextActorBroadcastTime = Time.unscaledTime + 0.12f;
                BroadcastActorPoseNow(SelectedActorId, "actor_sync");
            }
        }

        public void SetRole(ParticipantRole role)
        {
            SelectedRole = role;
            SetReceipt($"身份：{RoleLabel(role)}");
        }

        public ParticipantRole CycleRole()
        {
            switch (SelectedRole)
            {
                case ParticipantRole.Director: SelectedRole = ParticipantRole.Actor; break;
                case ParticipantRole.Actor: SelectedRole = ParticipantRole.Observer; break;
                default: SelectedRole = ParticipantRole.Director; break;
            }
            SetReceipt($"切换身份：{RoleLabel(SelectedRole)}");
            return SelectedRole;
        }

        public void SetSelectedActorId(string actorId)
        {
            if (!string.IsNullOrWhiteSpace(actorId)) SelectedActorId = actorId.Trim();
        }

        public static string RoleLabel(ParticipantRole role)
        {
            switch (role)
            {
                case ParticipantRole.Director: return "导演（主导机位/护照）";
                case ParticipantRole.Actor: return "演员（同步自身位姿）";
                case ParticipantRole.Producer: return "制片（只读+批注）";
                default: return "观众试看（只读+批注）";
            }
        }

        public bool StartHost(int port = 7777)
        {
            if (Controller == null) return false;
            SelectedRole = ParticipantRole.Director;
            Controller.Port = port;
            Controller.Session.SceneId = DefaultSceneId;
            bool ok = Controller.StartHost();
            if (ok)
            {
                LabFeatureFlags.SetMultiplayerLabEnabled(true);
                SetReceipt($"已开局（端口 {port} · 场景 {DefaultSceneId}）");
                BroadcastCameraNow();
            }
            else
            {
                SetReceipt("开局失败：" + Controller.Status);
            }
            return ok;
        }

        public List<LanRoomAnnouncement> ScanLanRooms()
        {
            DiscoveredRooms.Clear();
            if (Controller == null) return DiscoveredRooms;
            var rooms = Controller.ScanLanRooms();
            if (rooms != null) DiscoveredRooms.AddRange(rooms);
            SetReceipt(DiscoveredRooms.Count > 0
                ? $"发现 {DiscoveredRooms.Count} 个房：{DiscoveredRooms[0].hostIp}:{DiscoveredRooms[0].port}"
                : "未发现局域网房间（可用回环自测）");
            return DiscoveredRooms;
        }

        public bool Join(string ip, int port = 7777, ParticipantRole? roleOverride = null)
        {
            if (Controller == null) return false;
            var joinRole = roleOverride ?? SelectedRole;
            // NetworkSession.HandleJoin 禁止客户端以 Director 加入，主动降级为 Actor 并明示回执。
            if (joinRole == ParticipantRole.Director) joinRole = ParticipantRole.Actor;
            SelectedRole = joinRole;
            Controller.Port = port;
            Controller.Session.SceneId = DefaultSceneId;
            bool ok = Controller.Join(ip, joinRole);
            if (ok) LabFeatureFlags.SetMultiplayerLabEnabled(true);
            SetReceipt(ok ? $"加入 {ip}:{port}（{RoleLabel(joinRole)}）" : "加入失败：" + Controller.Status);
            return ok;
        }

        public bool JoinFirstLanOrLocalhost(int port = 7777)
        {
            if (DiscoveredRooms.Count == 0) ScanLanRooms();
            if (DiscoveredRooms.Count > 0)
                return Join(DiscoveredRooms[0].hostIp, DiscoveredRooms[0].port);
            return Join("127.0.0.1", port);
        }

        public bool StartLoopbackSelfTest()
        {
            if (m_SelfTestRoutine != null)
            {
                SetReceipt("联机：回环自测正在进行中");
                return false;
            }
            if (Controller == null) return false;
            if (!IsLive) StartHost(Controller.Port);
            m_SelfTestRoutine = StartCoroutine(LoopbackSelfTestRoutine());
            return true;
        }

        IEnumerator LoopbackSelfTestRoutine()
        {
            var probe = new NetworkSession { SceneId = DefaultSceneId };
            bool joined = false;
            bool camSynced = false;
            bool commentSynced = false;
            probe.OnCameraSyncReceived += _ => camSynced = true;
            probe.OnCommentReceived += _ => commentSynced = true;
            try
            {
                probe.Connect("127.0.0.1", Controller.Port, ParticipantRole.Observer, "SelfTestObserver");
                float deadline = Time.unscaledTime + 2.5f;
                while (Time.unscaledTime < deadline && probe.State != NetworkSession.SessionState.Connected)
                {
                    Controller.TickNow();
                    probe.Tick();
                    yield return null;
                }
                joined = probe.State == NetworkSession.SessionState.Connected;
                if (joined)
                {
                    BroadcastCameraNow();
                    probe.SendComment("回环自测批注", "SC01-S01");
                    deadline = Time.unscaledTime + 1.5f;
                    while (Time.unscaledTime < deadline && (!camSynced || !commentSynced))
                    {
                        Controller.TickNow();
                        probe.Tick();
                        yield return null;
                    }
                }
                SetReceipt(joined && camSynced && commentSynced
                    ? $"回环自测 PASS：场景={DefaultSceneId} 握手/机位/批注全通"
                    : $"回环自测未完成：joined={joined} cam={camSynced} comment={commentSynced}");
            }
            finally
            {
                probe.Disconnect();
                m_SelfTestRoutine = null;
            }
        }

        public void Disconnect()
        {
            if (Controller == null) return;
            Controller.Disconnect();
            SetReceipt("联机：已断开");
        }

        public bool SendComment(string text, string shotId = null)
        {
            if (!IsLive || Session == null)
            {
                SetReceipt("批注失败：尚未联机");
                return false;
            }
            if (string.IsNullOrWhiteSpace(text)) return false;
            string sid = string.IsNullOrEmpty(shotId)
                ? (m_Root != null && m_Root.ActiveShot != null ? m_Root.ActiveShot.shotId : Sp01ShotRig.ShotIdA)
                : shotId;
            Session.SendComment(text.Trim(), sid);
            SetReceipt($"已发批注：{text.Trim()}");
            return true;
        }

        public bool SendPresetComment(int index)
        {
            if (index < 0 || index >= PresetComments.Length) return false;
            return SendComment(PresetComments[index]);
        }

        public bool BroadcastCameraNow()
        {
            if (!IsLive || Session == null) return false;
            if (!CanWriteDirectorAuthority)
            {
                SetReceipt("权限拦截：仅导演可广播机位");
                return false;
            }
            if (m_Rig == null) BindSceneReferences();
            if (m_Rig == null || m_Rig.filmCamera == null) return false;

            var cam = m_Rig.filmCamera;
            Vector3 basePos = Sp01EntityRegistry.ToBase(cam.transform.position);
            Quaternion baseRot = Sp01EntityRegistry.BaseRotation(cam.transform);
            int idx = m_Rig.ActiveCamera == "B" ? 1 : 0;
            Session.BroadcastCamera(idx, basePos, baseRot, cam.fieldOfView);
            m_LastCamBasePos = basePos;
            m_LastCamBaseRot = baseRot;
            m_LastCamFov = cam.fieldOfView;
            m_LastCamId = m_Rig.ActiveCamera;
            return true;
        }

        public bool BroadcastPassportNow(string shotId = null)
        {
            if (!IsLive || Session == null) return false;
            if (!CanWriteDirectorAuthority)
            {
                SetReceipt("权限拦截：仅导演可同步镜头护照");
                return false;
            }
            var active = m_Root != null ? m_Root.ActiveShot : null;
            string sid = !string.IsNullOrEmpty(shotId) ? shotId
                : (active != null && !string.IsNullOrEmpty(active.shotId) ? active.shotId : Sp01ShotRig.ShotIdA);
            int rev = active != null ? Mathf.Max(1, active.savedRevision) : Mathf.Max(1, UnifiedProjectState.Current.SceneRevision);
            string json = active != null ? JsonUtility.ToJson(ShotPassportMapper.FromShot(active, DefaultSceneId, null, active.cameraId)) : "{}";
            Session.BroadcastPassport(sid, rev, json);
            m_LastShotRevision = rev;
            m_LastShotId = sid;
            return true;
        }

        public bool BroadcastActorPoseNow(string actorId = null, string actionTag = "")
        {
            if (!IsLive || Session == null) return false;
            if (!CanSyncActor)
            {
                SetReceipt("权限拦截：当前只读身份不可同步演员");
                return false;
            }
            string id = string.IsNullOrEmpty(actorId) ? SelectedActorId : actorId;
            var target = ResolveSp01Transform(RemoteActorSync.NormalizeId(id));
            if (target == null) return false;

            Vector3 basePos = Sp01EntityRegistry.ToBase(target.position);
            Quaternion baseRot = Sp01EntityRegistry.BaseRotation(target);
            Session.BroadcastActorPose(new ActorPoseData
            {
                actorId = id,
                px = basePos.x, py = basePos.y, pz = basePos.z,
                rx = baseRot.x, ry = baseRot.y, rz = baseRot.z, rw = baseRot.w,
                actionTag = actionTag ?? "",
                sequence = ++m_LocalPoseSeq
            });
            return true;
        }

        public bool SubmitActorSceneEdit(string actorId = null, int revision = -1, string actionTag = "edit")
        {
            if (!IsLive || Session == null) return false;
            if (!CanSyncActor)
            {
                SetReceipt("权限拦截：当前只读身份不可提交场景修改");
                return false;
            }
            string id = string.IsNullOrEmpty(actorId) ? SelectedActorId : actorId;
            var target = ResolveSp01Transform(RemoteActorSync.NormalizeId(id));
            if (target == null) return false;

            Vector3 basePos = Sp01EntityRegistry.ToBase(target.position);
            Quaternion baseRot = Sp01EntityRegistry.BaseRotation(target);
            int rev = revision > 0 ? revision : ++m_LocalEditRevision;
            Session.BroadcastSceneEdit(new SceneEditData
            {
                actorId = id,
                px = basePos.x, py = basePos.y, pz = basePos.z,
                rx = baseRot.x, ry = baseRot.y, rz = baseRot.z, rw = baseRot.w,
                fullRotation = true,
                actionTag = actionTag ?? "edit",
                revision = rev,
                clientTimestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            });
            return true;
        }

        public string HandleCommand(string commandId)
        {
            if (string.IsNullOrEmpty(commandId)) return "联机：空命令";
            if (commandId == "ACT_NET_TOGGLE")
            {
                var panel = FindAnyObjectByType<Sp01NetworkPanel>(FindObjectsInactive.Include);
                if (panel == null) panel = Sp01NetworkPanel.Ensure();
                return panel.Toggle() ? "联机面板：已打开" : "联机面板：已收起";
            }
            if (commandId == "ACT_NET_HOST") { StartHost(Controller != null ? Controller.Port : 7777); return LastReceipt; }
            if (commandId == "ACT_NET_SCAN") { ScanLanRooms(); return LastReceipt; }
            if (commandId == "ACT_NET_JOIN") { JoinFirstLanOrLocalhost(Controller != null ? Controller.Port : 7777); return LastReceipt; }
            if (commandId == "ACT_NET_LOOPBACK") { StartLoopbackSelfTest(); return LastReceipt; }
            if (commandId == "ACT_NET_DISCONNECT") { Disconnect(); return LastReceipt; }
            if (commandId == "ACT_NET_ROLE") { CycleRole(); return LastReceipt; }
            if (commandId.StartsWith("ACT_NET_COMMENT_") &&
                int.TryParse(commandId.Substring("ACT_NET_COMMENT_".Length), out int idx))
            {
                SendPresetComment(idx);
                return LastReceipt;
            }
            return "联机：未知命令 " + commandId;
        }

        void PollDirectorCameraBroadcast()
        {
            if (m_Rig == null || m_Rig.filmCamera == null) return;
            var cam = m_Rig.filmCamera;
            Vector3 basePos = Sp01EntityRegistry.ToBase(cam.transform.position);
            Quaternion baseRot = Sp01EntityRegistry.BaseRotation(cam.transform);
            bool changed = m_Rig.ActiveCamera != m_LastCamId ||
                           Vector3.Distance(basePos, m_LastCamBasePos) > 0.002f ||
                           Quaternion.Angle(baseRot, m_LastCamBaseRot) > 0.5f ||
                           Mathf.Abs(cam.fieldOfView - m_LastCamFov) > 0.25f;
            if (changed) BroadcastCameraNow();
        }

        void PollDirectorPassportBroadcast()
        {
            var shot = m_Root != null ? m_Root.ActiveShot : null;
            if (shot == null) return;
            if (shot.shotId != m_LastShotId || shot.savedRevision != m_LastShotRevision)
                BroadcastPassportNow(shot.shotId);
        }

        void HandleSceneRevisionChanged(int revision, string reason)
        {
            if (m_ApplyingRemote || !IsLive || Session == null) return;
            if (!CanWriteDirectorAuthority) return;
            foreach (var rec in UnifiedProjectState.Current.Entities.Values)
            {
                if (rec == null || string.IsNullOrEmpty(rec.entityId)) continue;
                Session.BroadcastSceneEdit(new SceneEditData
                {
                    actorId = rec.entityId,
                    px = rec.position.x, py = rec.position.y, pz = rec.position.z,
                    rx = rec.rotation.x, ry = rec.rotation.y, rz = rec.rotation.z, rw = rec.rotation.w,
                    fullRotation = true,
                    actionTag = reason ?? "rev",
                    revision = Mathf.Max(revision, ++m_LocalEditRevision),
                    clientTimestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });
            }
        }

        void HandleControllerChanged() => NotifyChanged();

        void HandleClientJoined(string id, string role)
        {
            SetReceipt($"成员加入：{role}（{id}）");
        }

        void HandleCameraSyncReceived(CameraSyncData data)
        {
            if (data == null || Session == null || Session.State != NetworkSession.SessionState.Connected) return;
            if (m_Rig == null) BindSceneReferences();
            if (m_Rig == null) return;

            string wantCam = data.shotIndex == 1 ? "B" : "A";
            var cam = m_Rig.CameraOf(wantCam);
            if (cam == null) cam = m_Rig.filmCamera;
            if (cam == null) return;

            m_Rig.SetActiveCamera(cam);
            var stage = Sp01EntityRegistry.Stage;
            Vector3 worldPos = Sp01EntityRegistry.FromBase(data.Position);
            Quaternion worldRot = (stage != null ? stage.rotation : Quaternion.identity) * data.Rotation;
            cam.transform.SetPositionAndRotation(worldPos, worldRot);
            if (data.fov > 5f) cam.fieldOfView = data.fov;
            LastAppliedCount++;
        }

        void HandlePassportSyncReceived(PassportSyncData data)
        {
            if (data == null || Session == null || Session.State != NetworkSession.SessionState.Connected) return;
            SetReceipt($"同步护照：{data.shotId} rev={data.revision}");
        }

        void HandleCommentReceived(CommentData comment)
        {
            if (comment == null) return;
            LastComment = $"{comment.sender}: {comment.text}";
            SetReceipt("批注 " + LastComment);
        }

        void HandleSceneEditReceived(SceneEditData data)
        {
            if (data == null || string.IsNullOrEmpty(data.actorId)) return;
            ApplyBasePoseToSp01(data.actorId, new Vector3(data.px, data.py, data.pz), data.Rotation);
        }

        void HandleActorPoseReceived(ActorPoseData data)
        {
            if (data == null || string.IsNullOrEmpty(data.actorId)) return;
            ApplyBasePoseToSp01(data.actorId, data.Position, data.Rotation);
        }

        void ApplyBasePoseToSp01(string actorId, Vector3 basePos, Quaternion baseRot)
        {
            if (Sp01EntityRegistry.Stage == null) return;
            m_ApplyingRemote = true;
            try
            {
                var entity = ResolveEntity(actorId);
                var stage = Sp01EntityRegistry.Stage;
                Vector3 worldPos = Sp01EntityRegistry.FromBase(basePos);
                Quaternion worldRot = (stage != null ? stage.rotation : Quaternion.identity) * baseRot;
                if (entity != null && entity.views.Count > 0)
                {
                    for (int i = 0; i < entity.views.Count; i++)
                    {
                        var v = entity.views[i];
                        if (v != null) v.SetPositionAndRotation(worldPos, worldRot);
                    }
                    LastAppliedCount++;
                    return;
                }
                var t = ResolveSp01Transform(RemoteActorSync.NormalizeId(actorId));
                if (t != null)
                {
                    t.SetPositionAndRotation(worldPos, worldRot);
                    LastAppliedCount++;
                }
            }
            finally { m_ApplyingRemote = false; }
        }

        static Sp01Entity ResolveEntity(string actorId)
        {
            var direct = Sp01EntityRegistry.Resolve(actorId);
            if (direct != null) return direct;
            string key = RemoteActorSync.NormalizeId(actorId);
            if (string.IsNullOrEmpty(key)) return null;
            var all = Sp01EntityRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (RemoteActorSync.NormalizeId(e.id) == key) return e;
                for (int j = 0; j < e.aliases.Count; j++)
                    if (RemoteActorSync.NormalizeId(e.aliases[j]) == key) return e;
            }
            return null;
        }

        static Transform ResolveSp01Transform(string normalizedKey)
        {
            if (string.IsNullOrEmpty(normalizedKey)) return null;
            var all = Sp01EntityRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (RemoteActorSync.NormalizeId(e.id) == normalizedKey && e.Anchor != null) return e.Anchor;
                for (int j = 0; j < e.aliases.Count; j++)
                    if (RemoteActorSync.NormalizeId(e.aliases[j]) == normalizedKey && e.Anchor != null) return e.Anchor;
            }
            foreach (var item in FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Include))
            {
                if (item == null) continue;
                if (RemoteActorSync.NormalizeId(item.Id) == normalizedKey ||
                    RemoteActorSync.NormalizeId(item.name) == normalizedKey)
                    return item.transform;
            }
            return null;
        }

        void SetReceipt(string text)
        {
            LastReceipt = text;
            if (m_Channel == null) m_Channel = FindAnyObjectByType<Sp01SpatialChannel>();
            if (m_Channel != null) m_Channel.FeedbackText = text;
            NotifyChanged();
        }

        void NotifyChanged() => StateChanged?.Invoke();
    }
}
