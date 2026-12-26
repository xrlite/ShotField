// 海岸果冻岛 · 五大「小故事」活人感微动态（Round 3，低 CPU、非 AI 寻路）：
//  ① 摇晃巡航的小木船（沿可编辑航线）；② 低速盘旋的小飞机（圆形/8 字可切换）；
//  ③ 在沙滩/栈道/咖啡亭间散步、停下交谈、偶发朝用户挥手的小人；
//  ④ 灯塔旋转顶光与暖光窗户（亮灯/黄昏切换由 V5CoastalIslandCase 驱动）；
//  ⑤ 水面波纹与果冻 Q 弹反馈在 V5WaterRippleAndBounce。
// 所有运动都用确定性正弦/折线采样，不依赖物理与导航烘焙；Awake 不实例化任何物体。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5MiniWorldLife : MonoBehaviour
    {
        sealed class BoatState
        {
            public Transform t; public Vector3[] route; public float travel; public float speed; public float phase;
            public float routeLen;
        }
        sealed class PlaneState
        {
            public Transform t; public Vector3 center; public float radius; public bool eight; public float angle; public float speed;
        }
        sealed class WalkerState
        {
            public Transform t; public Vector3[] route; public int next = 1; public float wait; public float speed;
            public float waveClock, waveLeft; public float baseY; public float phase; public bool started;
        }

        readonly List<BoatState> m_Boats = new List<BoatState>();
        readonly List<WalkerState> m_Walkers = new List<WalkerState>();
        PlaneState m_Plane;
        public float BoatSpeed = 0.055f;
        public float WalkerSpeed = 0.045f;
        public float PlaneSpeed = 0.62f;
        public float WaveDuration = 0.9f;
        public int WaveCount { get; private set; }
        public bool WavingAny { get; private set; }
        public int BoatCount => m_Boats.Count;
        public int WalkerCount => m_Walkers.Count;
        public Transform PlaneTransform => m_Plane != null ? m_Plane.t : null;
        public Transform BoatAt(int i) => i >= 0 && i < m_Boats.Count ? m_Boats[i].t : null;
        public Transform WalkerAt(int i) => i >= 0 && i < m_Walkers.Count ? m_Walkers[i].t : null;
        public bool PlaneFigureEight => m_Plane != null && m_Plane.eight;
        public float CurrentPlaneSpeed => m_Plane != null ? m_Plane.speed : PlaneSpeed;
        public Vector3 PlaneCenter => m_Plane != null ? m_Plane.center : Vector3.zero;

        public void AddBoat(Transform t, Vector3[] route, float phase01, float speed = -1f)
        {
            if (t == null || route == null || route.Length < 2) return;
            var b = new BoatState { t = t, route = route, speed = speed > 0f ? speed : BoatSpeed, phase = phase01, routeLen = RouteLength(route) };
            b.travel = Mathf.Repeat(phase01, 1f) * b.routeLen;
            m_Boats.Add(b);
        }

        public void AddPlane(Transform t, Vector3 center, float radius, bool eight, float speed = -1f)
        {
            if (t == null) return;
            m_Plane = new PlaneState { t = t, center = center, radius = Mathf.Max(0.08f, radius), eight = eight, angle = 0f, speed = speed > 0f ? speed : PlaneSpeed };
            m_Plane.t.localPosition = PlanePoint(m_Plane, 0f);
            m_Plane.t.localRotation = PlaneRotation(m_Plane, 0f);
        }

        public void AddWalker(Transform t, Vector3[] route, float start01, float speed = -1f)
        {
            if (t == null || route == null || route.Length < 2) return;
            var w = new WalkerState { t = t, route = route, speed = speed > 0f ? speed : WalkerSpeed, phase = start01 };
            var p = SampleRoute(route, Mathf.Repeat(start01, 1f) * RouteLength(route), out _);
            t.localPosition = new Vector3(p.x, p.y, p.z);
            w.baseY = p.y;
            w.waveClock = 2.2f + start01 * 4.2f;
            w.next = (Mathf.FloorToInt(start01 * route.Length) + 1) % route.Length;
            m_Walkers.Add(w);
        }

        public void SetPlaneSpeed(float speed) { PlaneSpeed = Mathf.Clamp(speed, 0.1f, 2.5f); if (m_Plane != null) m_Plane.speed = PlaneSpeed; }
        public void AdjustPlaneSpeed(float delta) => SetPlaneSpeed(CurrentPlaneSpeed + delta);
        public void SetPlaneRoute(Vector3 center, float radius, bool eight)
        {
            if (m_Plane == null) return;
            m_Plane.center = center; m_Plane.radius = Mathf.Clamp(radius, 0.08f, 0.7f); m_Plane.eight = eight;
        }
        public void SetBoatRoute(int index, Vector3[] route)
        {
            if (route == null || route.Length < 2 || index < 0 || index >= m_Boats.Count) return;
            var b = m_Boats[index];
            b.route = route; b.routeLen = RouteLength(route); b.travel = Mathf.Repeat(b.travel, b.routeLen);
        }
        public void SetWalkerSpeed(float speed) => WalkerSpeed = Mathf.Clamp(speed, 0.01f, 0.5f);

        static float RouteLength(Vector3[] route)
        {
            float len = 0f;
            for (int i = 0; i < route.Length; i++)
            {
                Vector3 a = route[i], b = route[(i + 1) % route.Length];
                len += Vector3.Distance(a, b);
            }
            return Mathf.Max(0.001f, len);
        }

        static Vector3 SampleRoute(Vector3[] route, float dist, out Vector3 dir)
        {
            dir = Vector3.forward;
            int n = route.Length;
            float total = RouteLength(route);
            dist = Mathf.Repeat(dist, total);
            for (int i = 0; i < n; i++)
            {
                Vector3 a = route[i], b = route[(i + 1) % n];
                float seg = Vector3.Distance(a, b);
                if (seg < 1e-5f) continue;
                if (dist <= seg)
                {
                    dir = (b - a) / seg;
                    return Vector3.Lerp(a, b, dist / seg);
                }
                dist -= seg;
            }
            dir = (route[0] - route[n - 1]).normalized;
            return route[0];
        }

        static Vector3 PlanePoint(PlaneState p, float a)
        {
            float x = Mathf.Cos(a) * p.radius;
            float z = p.eight ? Mathf.Sin(a * 2f) * p.radius * 0.45f : Mathf.Sin(a) * p.radius * 0.62f;
            float y = Mathf.Sin(a * 2f) * 0.012f;
            return p.center + new Vector3(x, y, z);
        }

        static Quaternion PlaneRotation(PlaneState p, float a)
        {
            Vector3 p0 = PlanePoint(p, a);
            Vector3 p1 = PlanePoint(p, a + 0.08f);
            Vector3 dir = p1 - p0;
            if (dir.sqrMagnitude < 1e-8f) dir = Vector3.forward;
            Quaternion look = Quaternion.LookRotation(dir.normalized, Vector3.up);
            float bank = p.eight ? Mathf.Sin(a * 2f) * 16f : 14f;
            return look * Quaternion.Euler(0f, 0f, -bank);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float now = Time.time;
            // ① 小船：沿航线巡航 + 柔和摇晃
            for (int i = 0; i < m_Boats.Count; i++)
            {
                var b = m_Boats[i];
                if (b.t == null) continue;
                b.travel = Mathf.Repeat(b.travel + b.speed * dt, b.routeLen);
                Vector3 pos = SampleRoute(b.route, b.travel, out var dir);
                float bob = Mathf.Sin(now * 1.7f + b.phase * 6.28f) * 0.0022f;
                b.t.localPosition = pos + Vector3.up * bob;
                if (dir.sqrMagnitude > 1e-6f)
                {
                    Quaternion yaw = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z).normalized, Vector3.up);
                    float roll = Mathf.Sin(now * 1.9f + b.phase * 5.1f) * 6f;
                    float pitch = Mathf.Sin(now * 1.35f + b.phase * 3.7f) * 3.5f;
                    b.t.localRotation = yaw * Quaternion.Euler(pitch, 0f, roll);
                }
            }
            // ② 小飞机：低速盘旋（圆/8 字），带轻微侧倾
            if (m_Plane != null && m_Plane.t != null)
            {
                m_Plane.angle = Mathf.Repeat(m_Plane.angle + m_Plane.speed * dt, Mathf.PI * 4f);
                m_Plane.t.localPosition = PlanePoint(m_Plane, m_Plane.angle);
                m_Plane.t.localRotation = PlaneRotation(m_Plane, m_Plane.angle);
            }
            // ③ 微缩小人：散步 / 停步交谈 / 偶发向用户抬头挥手
            bool waving = false;
            for (int i = 0; i < m_Walkers.Count; i++)
            {
                var w = m_Walkers[i];
                if (w.t == null) continue;
                if (Sp01ActorWalk.IsMoving(w.t)) { w.waveLeft = 0f; continue; }
                if (w.wait > 0f)
                {
                    w.wait -= dt;
                    if (w.waveLeft > 0f) { w.waveLeft -= dt; waving = true; }
                    w.waveClock -= dt;
                    var cam = Camera.main;
                    if (w.waveLeft > 0f && cam != null)
                    {
                        Vector3 toCam = cam.transform.position - w.t.position; toCam.y = 0f;
                        if (toCam.sqrMagnitude > 1e-5f)
                        {
                            w.t.localRotation = Quaternion.Slerp(w.t.localRotation,
                                Quaternion.LookRotation(new Vector3(toCam.x, 0f, toCam.z).normalized, Vector3.up), Mathf.Clamp01(dt * 6f));
                        }
                        var lp = w.t.localPosition; lp.y = w.baseY + Mathf.Abs(Mathf.Sin(now * 5f)) * 0.008f; w.t.localPosition = lp;
                    }
                    else if (w.waveClock <= 0f)
                    {
                        w.waveClock = 5.2f + (i * 1.7f) % 3.2f;
                        w.waveLeft = WaveDuration;
                        WaveCount++;
                    }
                    if (w.wait <= 0f)
                    {
                        var lp = w.t.localPosition; lp.y = w.baseY; w.t.localPosition = lp;
                    }
                    continue;
                }
                Vector3 target = w.route[w.next % w.route.Length];
                Vector3 cur = w.t.localPosition;
                Vector3 delta = target - cur; delta.y = 0f;
                float step = w.speed * dt;
                if (delta.sqrMagnitude <= step * step)
                {
                    w.t.localPosition = new Vector3(target.x, target.y, target.z);
                    w.next = (w.next + 1) % w.route.Length;
                    w.wait = 0.7f + (w.next % 3) * 0.35f;
                    w.waveClock = Mathf.Min(w.waveClock, 0.8f + (i % 2) * 0.5f);
                }
                else
                {
                    Vector3 np = cur + delta.normalized * step;
                    np.y = target.y;
                    w.t.localPosition = np;
                    Vector3 wd = w.t.parent != null ? w.t.parent.TransformDirection(delta.normalized) : delta.normalized;
                    w.t.localRotation = Quaternion.Slerp(w.t.localRotation, Quaternion.LookRotation(wd, Vector3.up), Mathf.Clamp01(dt * 6f));
                }
            }
            WavingAny = waving;
        }
    }
}
