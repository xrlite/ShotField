// 果冻泻湖岛 · 活人感微动态：
//  · 水上飞机：停靠蓝洞水面 → 滑行加速 → 爬升 → 绕岛低空盘旋 → 下降低空进近 → 降落停靠（周期循环，可调速/暂停）；
//  · 小木船：沿泻湖环形航线缓慢巡航并轻柔摇晃；
//  · 2 群微缩小鱼：沿环形缓慢游动。
// 全部使用确定性正弦/贝塞尔采样，不依赖物理与导航；Awake 不实例化任何物体。

using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5AtollLife : MonoBehaviour
    {
        sealed class FishGroup
        {
            public Transform root;
            public Vector3 center;
            public float radius, speed, angle, phase;
        }

        const float WaterY = 0.052f, LaneZ = -0.407f, DockX = -0.46f, TaxiEndX = -0.14f;
        const float FlyY = 0.48f, OrbitR = 0.48f, OrbitZ = 0.08f;
        const float DockDur = 2.3f, TaxiDur = 2.2f, ClimbDur = 2.8f, OrbitDur = 9f, LandDur = 3.5f;
        const float Cycle = DockDur + TaxiDur + ClimbDur + OrbitDur + LandDur;

        Transform m_Plane;
        float m_PlaneTime = 1.0f, m_PlaneSpeed = 1f;
        bool m_PlanePaused, m_BoatHeld;
        public Transform Propeller { get; set; }
        public void Hold(Transform t)
        {
            if (t == m_Plane) m_PlanePaused = true;
            if (t == m_Boat) m_BoatHeld = true;
        }
        Transform m_Boat;
        Vector3[] m_BoatRoute;
        float m_BoatTravel, m_BoatSpeed = 0.035f, m_BoatPhase = 0.2f, m_BoatRouteLen = 1f;
        readonly List<FishGroup> m_Fish = new List<FishGroup>();

        public int FishGroupCount => m_Fish.Count;
        public Transform FishGroupAt(int i) => i >= 0 && i < m_Fish.Count ? m_Fish[i].root : null;
        public Transform PlaneTransform => m_Plane;
        public Transform BoatTransform => m_Boat;
        public bool PlanePaused => m_PlanePaused;
        public float CurrentPlaneSpeed => m_PlaneSpeed;
        public float BoatSpeed => m_BoatSpeed;
        public float PlaneTime => Mathf.Repeat(m_PlaneTime, Cycle);

        public void SetupPlane(Transform plane)
        {
            m_Plane = plane;
            m_PlaneTime = 2.1f;
            ApplyPlane();
        }

        public void SetupBoat(Transform boat, Vector3[] route, float phase = 0.2f)
        {
            m_Boat = boat;
            m_BoatRoute = route;
            m_BoatPhase = phase;
            m_BoatRouteLen = Mathf.Max(0.001f, RouteLength(route));
            m_BoatTravel = Mathf.Repeat(phase, 1f) * m_BoatRouteLen;
            if (m_Boat != null && route != null && route.Length > 1) m_Boat.localPosition = route[0];
        }

        public void AddFishGroup(Transform root, Vector3 center, float radius, float speed, float phase = 0f)
        {
            if (root == null) return;
            m_Fish.Add(new FishGroup { root = root, center = center, radius = Mathf.Max(0.03f, radius), speed = speed, angle = phase, phase = phase });
        }

        public void SetPlaneSpeed(float speed) { m_PlaneSpeed = Mathf.Clamp(speed, 0.2f, 3f); m_PlanePaused = false; }
        public void CyclePlaneSpeed()
        {
            if (m_PlanePaused) { m_PlanePaused = false; m_PlaneSpeed = 0.8f; return; }
            if (m_PlaneSpeed < 0.95f) m_PlaneSpeed = 1.25f;
            else if (m_PlaneSpeed < 1.55f) m_PlaneSpeed = 1.8f;
            else { m_PlanePaused = true; }
        }
        public void TogglePlanePause() => m_PlanePaused = !m_PlanePaused;
        public void AdjustBoatSpeed(float delta) { m_BoatHeld=false; m_BoatSpeed = Mathf.Clamp(m_BoatSpeed + delta, 0.01f, 0.2f); }
        public string PlaneStateLabel()
        {
            if (m_PlanePaused) return "已暂停";
            float t = Mathf.Repeat(m_PlaneTime, Cycle);
            if (t < DockDur) return "停靠";
            if (t < DockDur + TaxiDur) return "水面滑行";
            if (t < DockDur + TaxiDur + ClimbDur) return "起飞爬升";
            if (t < DockDur + TaxiDur + ClimbDur + OrbitDur) return "绕岛盘旋";
            return "降落进近";
        }

        static Vector3 OrbitPoint(float theta)
        {
            return new Vector3(Mathf.Cos(theta) * OrbitR, FlyY + Mathf.Sin(theta * 2f) * 0.012f, OrbitZ + Mathf.Sin(theta) * OrbitR);
        }

        static Vector3 Bezier(Vector3 p0, Vector3 c1, Vector3 c2, Vector3 p3, float t)
        {
            float u = 1f - t;
            return u * u * u * p0 + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * p3;
        }

        static Quaternion Heading(Vector3 dir, float bank = 0f)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-7f) return Quaternion.identity;
            return Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, -bank);
        }

        void ApplyPlane()
        {
            if (m_Plane == null) return;
            float t = Mathf.Repeat(m_PlaneTime, Cycle);
            Vector3 pos; Quaternion rot;
            if (t < DockDur)
            {
                pos = new Vector3(DockX, WaterY + Mathf.Sin(Time.time * 1.8f) * 0.004f, LaneZ);
                rot = Heading(Vector3.right) * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 1.5f) * 2f);
            }
            else if (t < DockDur + TaxiDur)
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - DockDur) / TaxiDur);
                float x = Mathf.Lerp(DockX, TaxiEndX, u);
                pos = new Vector3(x, WaterY + Mathf.Sin(Time.time * 4f) * 0.002f * (1f - u), LaneZ);
                rot = Heading(Vector3.right) * Quaternion.Euler(-2.5f * u, 0f, 0f);
            }
            else if (t < DockDur + TaxiDur + ClimbDur)
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - DockDur - TaxiDur) / ClimbDur);
                Vector3 a = new Vector3(TaxiEndX, WaterY, LaneZ);
                Vector3 b = OrbitPoint(-Mathf.PI * 0.5f);
                pos = Vector3.Lerp(a, b, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.025f;
                rot = Heading(Vector3.right) * Quaternion.Euler(-10f * (1f - u), 0f, Mathf.Lerp(0f, -14f, u));
            }
            else if (t < DockDur + TaxiDur + ClimbDur + OrbitDur)
            {
                float u = (t - DockDur - TaxiDur - ClimbDur) / OrbitDur;
                float theta = -Mathf.PI * 0.5f + u * Mathf.PI * 2f;
                pos = OrbitPoint(theta);
                Vector3 tangent = new Vector3(-Mathf.Sin(theta), 0f, Mathf.Cos(theta));
                rot = Heading(tangent, 14f);
            }
            else
            {
                float u = Mathf.Clamp01((t - DockDur - TaxiDur - ClimbDur - OrbitDur) / LandDur);
                Vector3 p0 = OrbitPoint(-Mathf.PI * 0.5f);
                Vector3 c1 = new Vector3(0.22f, 0.22f, -0.64f);
                Vector3 c2 = new Vector3(-0.66f, 0.09f, -0.42f);
                Vector3 p3 = new Vector3(DockX, WaterY, LaneZ);
                float su = Mathf.SmoothStep(0f, 1f, u);
                pos = Bezier(p0, c1, c2, p3, su);
                Vector3 dir = Bezier(p0, c1, c2, p3, Mathf.Min(1f, su + 0.03f)) - pos;
                float bank = Mathf.Sin(su * Mathf.PI) * 10f;
                rot = Heading(dir, bank) * Quaternion.Euler(-6f * (1f - su), 0f, 0f);
            }
            m_Plane.localPosition = pos;
            m_Plane.localRotation = rot;
        }

        static float RouteLength(Vector3[] route)
        {
            float len = 0f;
            for (int i = 0; i < route.Length; i++)
                len += Vector3.Distance(route[i], route[(i + 1) % route.Length]);
            return len;
        }

        static Vector3 SampleRoute(Vector3[] route, float dist, out Vector3 dir)
        {
            dir = Vector3.forward;
            float total = RouteLength(route);
            dist = Mathf.Repeat(dist, total);
            for (int i = 0; i < route.Length; i++)
            {
                Vector3 a = route[i], b = route[(i + 1) % route.Length];
                float seg = Vector3.Distance(a, b);
                if (seg < 1e-5f) continue;
                if (dist <= seg) { dir = (b - a) / seg; return Vector3.Lerp(a, b, dist / seg); }
                dist -= seg;
            }
            return route[0];
        }

        // Only authored island pieces live here. Actors and cameras stay in the project document.
        [System.Serializable]
        sealed class IslandState
        {
            public float time, speed, boatTravel, boatSpeed;
            public bool paused, boatHeld;
            public List<PieceState> pieces = new List<PieceState>();
        }

        [System.Serializable]
        sealed class PieceState
        {
            public string id, paint;
            public Vector3 position;
            public Quaternion rotation;
            public bool active, lit, locked;
        }

        string layoutPath;
        V5AtollJellyCase owner;

        public void RestoreLayout(V5AtollJellyCase island)
        {
            owner = island;
            if (!Sp01Projects.Atoll) return;
            layoutPath = ShotField.Core.ProjectDocumentStore.ResolvePath() + ".atoll.json";
            if (!System.IO.File.Exists(layoutPath)) return;
            try
            {
                var data = JsonUtility.FromJson<IslandState>(System.IO.File.ReadAllText(layoutPath));
                if (data == null || data.pieces == null) return;
                m_PlaneTime=data.time;
                SetPlaneSpeed(data.speed);
                m_PlanePaused=data.paused;
                m_BoatHeld=data.boatHeld;
                m_BoatTravel=data.boatTravel;
                m_BoatSpeed=Mathf.Clamp(data.boatSpeed,.01f,.2f);
                foreach (var p in owner.WorldRoot.GetComponentsInChildren<Sp01Piece>(true))
                {
                    var state=data.pieces.Find(s=>s.id==p.pieceId);
                    if (state==null) continue;
                    p.transform.SetLocalPositionAndRotation(state.position,state.rotation);
                    Harness.HarnessState.SetHostEntityLock(state.id,state.locked);
                    owner.RestoreStyle(p,state.paint,state.lit);
                    p.gameObject.SetActive(state.active);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[ATOLL] load " + e.Message); }
        }

        public void SaveLayout()
        {
            if (!owner || !owner.WorldRoot || string.IsNullOrEmpty(layoutPath) || !Sp01Projects.Atoll) return;
            try
            {
                var data=new IslandState {time=m_PlaneTime,speed=m_PlaneSpeed,paused=m_PlanePaused,
                    boatHeld=m_BoatHeld,boatTravel=m_BoatTravel,boatSpeed=m_BoatSpeed};
                foreach (var p in owner.WorldRoot.GetComponentsInChildren<Sp01Piece>(true))
                {
                    var light=p.GetComponentInChildren<Light>(true);
                    var target=V5AtollJellyCase.PaintTarget(p);
                    data.pieces.Add(new PieceState {
                        id=p.pieceId,position=p.transform.localPosition,rotation=p.transform.localRotation,
                        active=p.gameObject.activeSelf,lit=light && light.enabled,
                        locked=Harness.HarnessState.IsHostEntityLocked(p.pieceId),
                        paint=target ? target.GetComponent<MeshRenderer>().sharedMaterial.name : ""
                    });
                }
                System.IO.File.WriteAllText(layoutPath,JsonUtility.ToJson(data));
            }
            catch (System.Exception e) { Debug.LogWarning("[ATOLL] save " + e.Message); }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            // ① 水上飞机日程循环
            if (m_Plane && m_Plane.gameObject.activeInHierarchy && !m_PlanePaused && !Harness.HarnessState.IsHostEntityLocked("atoll.plane"))
            {
                m_PlaneTime += dt * m_PlaneSpeed;
                if (Propeller) Propeller.Rotate(0,0,1150f*dt*m_PlaneSpeed);
                ApplyPlane();
            }
            // ② 小木船环形巡航 + 轻柔摇晃
            if (m_Boat && !m_BoatHeld && m_Boat.gameObject.activeInHierarchy && !Harness.HarnessState.IsHostEntityLocked("atoll.boat") && m_BoatRoute != null && m_BoatRoute.Length > 1)
            {
                m_BoatTravel = Mathf.Repeat(m_BoatTravel + m_BoatSpeed * dt, m_BoatRouteLen);
                Vector3 pos = SampleRoute(m_BoatRoute, m_BoatTravel, out var dir);
                pos.y = WaterY + Mathf.Sin(Time.time * 1.7f + m_BoatPhase * 6.28f) * 0.003f;
                m_Boat.localPosition = pos;
                if (dir.sqrMagnitude > 1e-6f)
                {
                    float roll = Mathf.Sin(Time.time * 1.9f + m_BoatPhase * 5.1f) * 5.5f;
                    float pitch = Mathf.Sin(Time.time * 1.3f + 1.1f) * 3f;
                    m_Boat.localRotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z).normalized, Vector3.up) * Quaternion.Euler(pitch, 0f, roll);
                }
            }
            // ③ 鱼群沿环缓慢游动
            for (int i = 0; i < m_Fish.Count; i++)
            {
                var f = m_Fish[i];
                if (f.root == null) continue;
                f.angle += f.speed * dt;
                Vector3 p = f.center + new Vector3(Mathf.Cos(f.angle), 0f, Mathf.Sin(f.angle)) * f.radius;
                p.y = 0.035f + Mathf.Sin(Time.time * 2f + f.phase) * 0.003f;
                f.root.localPosition = p;
                Vector3 tangent = new Vector3(-Mathf.Sin(f.angle), 0f, Mathf.Cos(f.angle));
                f.root.localRotation = Quaternion.LookRotation(tangent, Vector3.up);
            }
        }
    }
}
