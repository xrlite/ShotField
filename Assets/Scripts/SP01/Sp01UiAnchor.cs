// 空间窗口把内容裁在 SpatialCamera 的 Dimensions 立方体内，而工作台 UI（工具列、监视器卡、
// 时间轴、状态条）全部按「头位 + 前向 × 距离」摆放。头一旦站在立方体外——模拟器默认就站在
// 2.6m 处，真机开窗也在身前 1.5m 以上——整套 UI 落到立方体外面，被窗口直接裁掉。
// 用户看到的就是「界面不见了」「UI 藏在建筑底下」。
//
// 这个代理头做的事只有一件：位置按立方体内缩 0.18m 夹紧，朝向仍用真实头。
// 于是所有沿用「头位偏移」口径的 UI 自动落回可见体积里，组件摆放逻辑一行都不用重写。
// 2026-12-15 补充：1:1 片场在设备上仍然是窗口（空间视口里能看到窗口的回退/关闭/最小化控件），
// 按真实相机位姿摆的片场控件同样会被裁掉，所以 1:1 也走这个代理头；只有 Full Space 才用真实头。
// 只读相机与窗口参数，不改窗口、不改业务状态。

using ByteDance.PICO.SpatialAdapter;
using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01UiAnchor : MonoBehaviour
    {
        const float kMargin = 0.18f;

        static Sp01UiAnchor s_Instance;
        Camera m_Cam;

        /// <summary>取窗口内的代理头；拿不到窗口时退回真实相机。</summary>
        public static Transform Of(Camera cam)
        {
            if (cam == null) return null;
            if (s_Instance == null)
            {
                var go = new GameObject("[Sp01UiAnchor]");
                DontDestroyOnLoad(go);
                s_Instance = go.AddComponent<Sp01UiAnchor>();
            }
            s_Instance.m_Cam = cam;
            s_Instance.Tick();
            return s_Instance.transform;
        }

        /// <summary>窗口切换到 Full Space（Unconstrained）时为 true：此时不裁剪，代理头直接跟随真实头。</summary>
        public static bool IsFullSpace
        {
            get { var vol = Volume(); return vol != null && !Clamps(vol); }
        }

        /// <summary>切窗后立即刷新代理头：让 HUD/Clamp 立刻按新窗口模式重新计算。</summary>
        public static void RefreshAll(Camera cam)
        {
            if (cam == null) cam = Camera.main;
            if (s_Instance == null)
            {
                if (cam != null) Of(cam);
                return;
            }
            if (cam != null) s_Instance.m_Cam = cam;
            s_Instance.Tick();
        }

        /// <summary>把一个世界坐标夹进窗口立方体；Full Space 或拿不到窗口时原样返回。</summary>
        public static Vector3 Clamp(Vector3 world, float margin = 0.05f)
        {
            var vol = Volume();
            if (vol == null || !Clamps(vol)) return world;
            Vector3 half = vol.Dimensions * 0.5f - Vector3.one * margin;
            var c = vol.transform;
            Vector3 local = c.InverseTransformPoint(world);
            local.x = Mathf.Clamp(local.x, -half.x, half.x);
            local.y = Mathf.Clamp(local.y, -half.y, half.y);
            local.z = Mathf.Clamp(local.z, -half.z, half.z);
            return c.TransformPoint(local);
        }

        static SpatialCamera Volume()
            => Sp01Root.Instance != null && Sp01Root.Instance.Volume != null
                ? Sp01Root.Instance.Volume : FindAnyObjectByType<SpatialCamera>();

        // 只有窗口模式（Shared Space）才裁剪；Full Space 整场可见，夹紧反而会把 UI 推离用户。
        static bool Clamps(SpatialCamera vol)
        {
            var cfg = vol.CurrentConfiguration;
            return cfg == null || cfg.mode != SpatialCamera.CameraMode.Unconstrained;
        }

        void LateUpdate() => Tick();

        void Tick()
        {
            if (m_Cam == null) return;
            var vol = Volume();
            var head = m_Cam.transform;
            if (vol == null || !Clamps(vol))
            {
                transform.SetPositionAndRotation(head.position, head.rotation);
                return;
            }
            Vector3 half = vol.Dimensions * 0.5f - Vector3.one * kMargin;
            var c = vol.transform;
            Vector3 local = c.InverseTransformPoint(head.position);
            local.x = Mathf.Clamp(local.x, -half.x, half.x);
            local.y = Mathf.Clamp(local.y, -half.y, half.y);
            local.z = Mathf.Clamp(local.z, -half.z, half.z);
            transform.SetPositionAndRotation(c.TransformPoint(local), head.rotation);
        }
    }
}
