// A/B 双机位导演闭环：一段表演，两种镜头语言，两条独立镜头记录。
//
// 为什么只做一台影视相机：
//   Spatial 端多路实时渲染要多个 RenderTexture + 多份材质，且动态纹理通道在设备端已实证崩溃
//   （见 Sp01MonitorFeed 注释）。A/B 在这里是"两套机位数据"，切换机位 = 换轨迹喂同一台相机，
//   监视器始终显示这台相机的画面，因此天然可切 A/B，不新增任何 RT。
//
// 位置与朝向分开求值：
//   轨迹只负责位置与 fov（运镜的"走位"），朝向由 lookTarget 锁定主体决定（导演的"注意力"）。
//   关掉 lookTarget 就退回纯轨迹朝向，手持/固定机位都是这条求值路径。
//
// 尺度口径（2026-12-09 修正，勿再改回世界坐标）：
//   SP01ShotCam 是 Stage 的子物体，Stage.localScale 在沙盘 1.25 与 1:1 3.8 之间切换。
//   轨迹点与护照里存的是「沙盘基准下的世界坐标」，落地时统一除以 BaseScale 转成相机本地坐标，
//   于是场景放大时机位同步放大，两种尺度取景等比一致。实测旧写法在 1:1 下机位被推远 3.04 倍
//   （(0,1.18,-1.08) → (0,3.59,-3.28)），回沙盘又掉到 (0.10,0.12,-0.20)。

using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01
{
    [DefaultExecutionOrder(-35)]
    [DisallowMultipleComponent]
    public sealed partial class Sp01ShotRig : MonoBehaviour
    {
        [Tooltip("影视相机；留空则找 Stage/SP01ShotCam")]
        public UnityEngine.Camera filmCamera;

        [Tooltip("锁主体：B 机全程朝它（导演改注意力就改这里）")]
        public Transform lookTarget;

        [Tooltip("锁主体时瞄向的高度（世界米）。0 = 旧行为（瞄脚底，会把头顶切掉）；1.2 ≈ 真人胸口")]
        public float aimHeight = 1.2f;

        [Header("A · 全景固定机位")]
        public Vector3 aEye = new Vector3(0.30f, 0.34f, -1.70f);
        [Tooltip("A 机终点：与 aEye 不同即为慢推特写；相同则退回固定机位")]
        public Vector3 aTo = new Vector3(0.30f, 0.28f, -0.78f);
        public Vector3 aLookAt = new Vector3(0.10f, 0.22f, 0.20f);
        public float aFov = 52f;
        public float aFovTo = 38f;

        [Header("B · 低机位近景，A 位置推到 B 位置")]
        public Vector3 bFrom = new Vector3(0.10f, 0.34f, -1.60f);
        public Vector3 bTo = new Vector3(0.40f, 0.24f, -0.66f);
        public float bFovFrom = 52f;
        public float bFovTo = 34f;
        public float bDuration = 3f;
        [Tooltip("B 机朝向相对「行进方向」的偏转：用户亲手转过 B 之后，重建 B 轨（改时长）也认这个偏转")]
        public Quaternion bTurn = Quaternion.identity;

        /// <summary>沙盘态 Stage 缩放，轨迹坐标的基准。改这个值等于整体改机位口径。</summary>
        public const float BaseScale = 1.25f;

        // 护照 ID 走工程既定格式 SC<场次>-S<镜头序号>（ShotPassportStore.ValidateId 校验）。
        // 场次仍是 SC01：SP01 只是空间版场景，拍的是同一个场次的两个镜头，不另立场次口径。
        public const string ShotIdA = "SC01-S01";
        public const string ShotIdB = "SC01-S02";
        public const string CameraIdA = "CAM_A";
        public const string CameraIdB = "CAM_B";

        string m_Active = "A";
        public string ActiveCamera => m_Active;

        /// <summary>相机停在哪一拍（Cut / PlayTo 写入）。撤销按它回位，否则一律回轨迹起点。</summary>
        public float Playhead { get; private set; }

        // 每台机各自停在哪一拍：Playhead 只记当前机。拖另一台机的机身时不能拿当前机的播放头去落它，
        // 否则 A 会被摆到 B 留下的时间点上（2026-12-15 实测：撤销后 A 停在推近终点而不是起点）。
        float m_TimeA, m_TimeB;
        public float TimeOf(string id) => id == "B" ? m_TimeB : m_TimeA;
        void RememberTime(string id, float t) { if (id == "B") m_TimeB = t; else m_TimeA = t; }

        public CameraTrajectory TrajectoryA { get; private set; }
        public CameraTrajectory TrajectoryB { get; private set; }

        /// <summary>设计机位（Awake 时按 Inspector 参数建出的那两条）：「复位」回到这里。
        /// 必须在任何护照回读之前留底，否则复位会把用户上一版当成默认值。</summary>
        public CameraTrajectory DefaultA { get; private set; }
        public CameraTrajectory DefaultB { get; private set; }

        void Awake()
        {
            ResolveCameras();
            if (lookTarget == null) lookTarget = Sp01EntityRegistry.FindLeadActor();

            TrajectoryA = BuildA();
            TrajectoryB = BuildB();
            DefaultA = TrajectoryA.Clone();
            DefaultB = TrajectoryB.Clone();

            if (filmCamera == null)
            {
                Debug.LogError("[SP01RIG] 缺影视相机（Stage/SP01ShotCam），AB 机位停用。");
                enabled = false;
            }
        }

        bool m_PassportRestored;
        internal void MarkPassportRestored() => m_PassportRestored = true;

        /// <summary>项目绑定（Sp01Root.Awake → Sp01Projects.Bind）之后才读得到正确的存档目录，
        /// 所以 B 轨恢复放在 Start 而不是 Awake；DefaultExecutionOrder(-35) 确保早于 TakeDirector/SpatialChannel。</summary>
        void Start()
        {
            // Two opening shots only on a fresh lagoon. Existing takes always win.
            if (Sp01Projects.Atoll && !m_PassportRestored &&
                LoadShot("A")?.cameraTrajectory == null && LoadShot("B")?.cameraTrajectory == null)
            {
                aEye = new Vector3(-.14f,1.12f,-1.40f) * BaseScale;
                aTo = new Vector3(.24f,.78f,-.98f) * BaseScale;
                aLookAt = new Vector3(0,.10f,0) * BaseScale;
                aFov = 55f;
                aFovTo = 46f;
                bFrom = new Vector3(-.105f,.24f,.05f) * BaseScale;
                bTo = new Vector3(-.19f,.151f,.165f) * BaseScale;
                bFovFrom = 48f;
                bFovTo = 36f;
                RebuildTrajectories();
                DefaultA = TrajectoryA.Clone();
                DefaultB = TrajectoryB.Clone();
            }
            RestoreBFromPassport();
        }

        /// <summary>重开后把 B 机推镜轨从存档读回来：否则 bFrom/bTo/bDuration 停在 Inspector 默认值，
        /// 剪辑台与回看播的是默认轨而不是实拍轨（2026-12-14 实测 bDuration 回落到 3 秒）。
        /// 只恢复 B：A 可能是从护照读回的多点轨迹，重建会把用户的 A 压成单点。</summary>
        void RestoreBFromPassport()
        {
            if (m_PassportRestored) return;
            m_PassportRestored = true;
            try
            {
                var saved = LoadShot("B", Sp01Sequence.SelectedTakeFor("B"));
                if (saved == null || saved.cameraTrajectory == null) return;
                var traj = CameraTrajectory.FromDto(saved.cameraTrajectory);
                if (traj == null || traj.Count == 0) return;
                SyncParamsB(traj);
                TrajectoryB = traj.Count > 2 ? traj.Clone() : BuildB();
                Debug.Log($"[SP01RIG] 恢复 B 轨 dur={bDuration:F2}s samples={traj.Count}");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[SP01RIG] 恢复 B 轨失败 " + e.GetType().Name);
            }
        }

        /// <summary>A：缓慢推近（引擎 A 机）。起点 aEye → 终点 aTo，fov aFov → aFovTo；
        /// 两点重合时自动退化为单点固定机位（旧行为保留）。</summary>
        public CameraTrajectory BuildA()
        {
            var traj = new CameraTrajectory();
            var rot = Quaternion.LookRotation((aLookAt - aEye).normalized, Vector3.up);
            if ((aTo - aEye).sqrMagnitude < 0.0001f)
            {
                traj.AddPoint(0f, aEye, rot, aFov);
                return traj;
            }
            int n = 30;
            for (int i = 0; i <= n; i++)
            {
                float k = (float)i / n;
                traj.AddPoint(bDuration * k, Vector3.Lerp(aEye, aTo, k), rot, Mathf.Lerp(aFov, aFovTo, k));
            }
            return traj;
        }

        /// <summary>B：低机位近景从起点推到终点，朝向交给 lookTarget，所以这里只写占位朝向。
        /// 用户亲手转过 B 之后占位朝向要带上 bTurn，否则改一次时长就把用户的转向抹掉。</summary>
        public CameraTrajectory BuildB()
        {
            var traj = new CameraTrajectory();
            int n = 30;
            var dir = (bTo - bFrom).normalized;
            var rot = dir.sqrMagnitude > 0.0001f ? bTurn * Quaternion.LookRotation(dir, Vector3.up) : Quaternion.identity;
            for (int i = 0; i <= n; i++)
            {
                float k = (float)i / n;
                float s = Mathf.SmoothStep(0f, 1f, k);
                traj.AddPoint(bDuration * k, Vector3.Lerp(bFrom, bTo, s), rot, Mathf.Lerp(bFovFrom, bFovTo, s));
            }
            return traj;
        }

        public CameraTrajectory TrajectoryOf(string id) => id == "B" ? TrajectoryB : TrajectoryA;

        /// <summary>改完 aEye/bTo 等字段后调用，按新参数重建两条轨迹（导演改机位就靠它生效）。</summary>
        public void RebuildTrajectories()
        {
            TrajectoryA = BuildA();
            TrajectoryB = BuildB();
        }

        /// <summary>只求轨迹值（基准世界坐标 + 轨迹朝向 + fov）；锁主体由 ApplyPlacement 处理。</summary>
        public void EvaluateAt(CameraTrajectory traj, float t, out Vector3 pos, out Quaternion rot, out float fov)
        {
            var p = traj.Evaluate(t);
            pos = p.position;
            rot = p.rotation;
            fov = p.fieldOfView;
        }

        /// <summary>落位到「当前机」（A/B 各一台真实相机，见 partial MultiCam）。</summary>
        public void ApplyPlacement(Vector3 posBase, Quaternion rotBase, float fov)
        {
            ApplyPlacementTo(filmCamera, posBase, rotBase, fov);
        }

        /// <summary>切换机位并立刻把该机摆到 t 时刻；另一台原地不动。返回是否成功。</summary>
        public bool Cut(string id, float t = 0f)
        {
            var cam = CameraOf(id);
            if (cam == null) return false;
            var traj = TrajectoryOf(id);
            if (traj == null || traj.Count == 0) return false;

            EvaluateAt(traj, t, out var pos, out var rot, out var fov);
            SetActiveCamera(cam);
            ApplyPlacementTo(cam, pos, rot, fov);
            m_Active = id == "B" ? "B" : "A";
            Playhead = t;
            RememberTime(m_Active, t);
            Debug.Log($"[SP01RIG] cut {m_Active} t={t:F2} cam={cam.name} local={cam.transform.localPosition.ToString("F3")} fov={fov:F1}");
            return true;
        }

        /// <summary>沿当前机位轨迹推进到归一化进度 u（0..1），表演与镜头共用同一进度。</summary>
        public bool PlayTo(float u)
        {
            var traj = TrajectoryOf(m_Active);
            if (traj == null || traj.Count == 0) return false;
            // 当前机是素材库拖出来的相机时，A/B 的轨迹不属于它：不能拿别人的轨去推它
            // （2026-12-15 盘点：剪辑台一播放，自建相机就被 A 的轨迹劫持）。
            if (filmCamera == null || filmCamera != CameraOf(m_Active)) return false;
            float t = Mathf.Clamp01(u) * traj.totalDuration;
            EvaluateAt(traj, t, out var pos, out var rot, out var fov);
            ApplyPlacement(pos, rot, fov);
            Playhead = t;
            RememberTime(m_Active, t);
            return true;
        }
    }
}
