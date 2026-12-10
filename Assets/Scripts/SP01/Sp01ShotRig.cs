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
        public Vector3 aEye = new Vector3(0f, 1.18f, -1.08f);
        public Vector3 aLookAt = new Vector3(0f, 0.04f, 0.02f);
        public float aFov = 52f;

        [Header("B · 低机位近景，A 位置推到 B 位置")]
        public Vector3 bFrom = new Vector3(0f, 1.18f, -1.08f);
        public Vector3 bTo = new Vector3(0.30f, 0.36f, -0.62f);
        public float bFovFrom = 52f;
        public float bFovTo = 28f;
        public float bDuration = 3f;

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

        public CameraTrajectory TrajectoryA { get; private set; }
        public CameraTrajectory TrajectoryB { get; private set; }

        void Awake()
        {
            if (filmCamera == null)
            {
                var go = GameObject.Find("Stage/SP01ShotCam");
                if (go != null) filmCamera = go.GetComponent<UnityEngine.Camera>();
            }
            if (lookTarget == null)
            {
                var go = GameObject.Find("Stage/SP01Cast/Cast_Red_Protagonist");
                if (go != null) lookTarget = go.transform;
            }

            TrajectoryA = BuildA();
            TrajectoryB = BuildB();

            if (filmCamera == null)
            {
                Debug.LogError("[SP01RIG] 缺影视相机（Stage/SP01ShotCam），AB 机位停用。");
                enabled = false;
            }
        }

        /// <summary>A：单点轨迹 —— 任意时刻求值都落在同一机位，即固定机位。</summary>
        public CameraTrajectory BuildA()
        {
            var traj = new CameraTrajectory();
            var rot = Quaternion.LookRotation((aLookAt - aEye).normalized, Vector3.up);
            traj.AddPoint(0f, aEye, rot, aFov);
            return traj;
        }

        /// <summary>B：低机位近景从起点推到终点，朝向交给 lookTarget，所以这里只写占位朝向。</summary>
        public CameraTrajectory BuildB()
        {
            var traj = new CameraTrajectory();
            int n = 30;
            var dir = (bTo - bFrom).normalized;
            var rot = dir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(dir, Vector3.up) : Quaternion.identity;
            for (int i = 0; i <= n; i++)
            {
                float k = (float)i / n;
                traj.AddPoint(bDuration * k, Vector3.Lerp(bFrom, bTo, k), rot, Mathf.Lerp(bFovFrom, bFovTo, k));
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

        /// <summary>落位：位置写本地空间（随 Stage 等比），朝向按主体世界位置重算。</summary>
        public void ApplyPlacement(Vector3 posBase, Quaternion rotBase, float fov)
        {
            if (filmCamera == null) return;
            var t = filmCamera.transform;
            var stage = t.parent;
            Vector3 local = posBase / BaseScale;
            t.localPosition = local;
            Vector3 world = stage != null ? stage.TransformPoint(local) : local;

            Quaternion rot = rotBase;
            if (lookTarget != null)
            {
                // 瞄胸口而不是脚底：锁脚底会让 2.25m 高的演员在任何近机位都切头，
                // 表现就是「构图偏空、人只占下半、判据一直报出画」。aimHeight=0 可退回旧行为。
                var aim = lookTarget.position + Vector3.up * aimHeight;
                var d = aim - world;
                if (d.sqrMagnitude > 1e-6f) rot = Quaternion.LookRotation(d.normalized, Vector3.up);
            }
            t.rotation = rot;
            filmCamera.fieldOfView = fov;
        }

        /// <summary>切换机位并立刻把相机摆到该机位的 t 时刻。返回是否成功。</summary>
        public bool Cut(string id, float t = 0f)
        {
            if (filmCamera == null) return false;
            var traj = TrajectoryOf(id);
            if (traj == null || traj.Count == 0) return false;

            EvaluateAt(traj, t, out var pos, out var rot, out var fov);
            ApplyPlacement(pos, rot, fov);
            m_Active = id == "B" ? "B" : "A";
            Playhead = t;
            Debug.Log($"[SP01RIG] cut {m_Active} t={t:F2} local={filmCamera.transform.localPosition.ToString("F3")} fov={fov:F1}");
            return true;
        }

        /// <summary>沿当前机位轨迹推进到归一化进度 u（0..1），表演与镜头共用同一进度。</summary>
        public bool PlayTo(float u)
        {
            var traj = TrajectoryOf(m_Active);
            if (traj == null || traj.Count == 0) return false;
            float t = Mathf.Clamp01(u) * traj.totalDuration;
            EvaluateAt(traj, t, out var pos, out var rot, out var fov);
            ApplyPlacement(pos, rot, fov);
            Playhead = t;
            return true;
        }
    }
}
