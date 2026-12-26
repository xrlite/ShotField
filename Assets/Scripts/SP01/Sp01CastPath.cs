// 演员走位路径：把「从哪走到哪」画出来，并给用户两个入口把当前站位记成起点 / 终点。
//
// 做法：用 V5SpatialLine（ModelBlock/Quad 拼段，兼容 SpatialAdapter 6.3.0）
// 在沙盘里画品牌金折线；录制时 Sp01Performance 按这些路线同时推进多位演员。
//
// 边界：只写 Sp01Performance 的端点并画线，不改表演推进、不写镜头护照、不动其它演员。

using System.Collections.Generic;
using UnityEngine;
using ShotField.RuntimeUI;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01CastPath : MonoBehaviour
    {
        public string LastNote { get; private set; } = "路径：未设置";

        sealed class LineCache
        {
            public readonly List<Vector3> worldPoints = new List<Vector3>();
            public Vector3 camPos;
            public bool valid;
        }

        Sp01Performance m_Perf;
        Sp01ShotRig m_Rig;
        readonly List<V5.V5SpatialLine> m_Lines = new List<V5.V5SpatialLine>();
        readonly List<LineCache> m_Cache = new List<LineCache>();
        readonly List<Vector3> m_TempPoints = new List<Vector3>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Spawn() => Ensure();

        public static Sp01CastPath Ensure()
        {
            var found = FindAnyObjectByType<Sp01CastPath>();
            return found != null ? found : new GameObject("[Sp01CastPath]").AddComponent<Sp01CastPath>();
        }

        public void Reload() { m_Loaded = false; m_Attempts = 0; Load(); }

        /// <summary>把当前选中演员的站位记成起点（toEnd=false）或终点（toEnd=true）。</summary>
        public string SetEnd(bool toEnd)
        {
            if (m_Perf == null) m_Perf = FindAnyObjectByType<Sp01Performance>();
            if (m_Perf == null) return LastNote = "路径：没有表演组件";
            var ctx = FindAnyObjectByType<Sp01ObjectContext>();
            var bound = ctx != null ? ctx.Bound : null;
            if (!bound && V5.V5StudioShellBridge.Instance) bound = V5.V5StudioShellBridge.Instance.SelectedPiece;
            if (bound == null) return LastNote = "路径：先选中一位演员";
            var actor = bound.transform;
            if (!actor.GetComponentInChildren<Animator>() && !actor.GetComponent<V5.V5CharacterSwapper>()
                && !(bound.pieceId?.StartsWith("user.actor.") ?? false))
                return LastNote = "路径：这个对象不是演员";
            m_Perf.SetLead(actor);
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            if (rig != null && rig.lookTarget != actor) rig.lookTarget = actor;
            if (!m_Perf.SetRouteEnd(actor, toEnd)) return LastNote = "路径：设置失败";
            SaveRoutes();
            LastNote = (toEnd ? "路径：终点已设" : "路径：起点已设") + " · " + actor.name
                     + " · 全长 " + m_Perf.RouteLength(actor).ToString("F2") + " m";
            return LastNote;
        }

        public void SaveRoutes()
        {
            if (!m_Perf) m_Perf = FindAnyObjectByType<Sp01Performance>();
            Save();
        }

        static string EntityIdOf(Transform t)
        {
            if (t == null) return "";
            if (t.TryGetComponent<Sp01Piece>(out var p) && !string.IsNullOrEmpty(p.pieceId)) return p.pieceId;
            return Sp01EntityRegistry.Resolve(t.name)?.id ?? "";
        }

        const string kFileName = "cast_routes.json";

        [System.Serializable]
        sealed class RouteEntry
        {
            public string entityId;
            public string actor;
            public Vector3 from;
            public Vector3 to;
            public List<Vector3> waypoints;
        }

        [System.Serializable]
        sealed class RouteFile { public List<RouteEntry> routes = new List<RouteEntry>(); }

        static string FilePath =>
            System.IO.Path.Combine(ShotField.Core.SceneEditStateStore.ResolveFolder(), kFileName);

        void Save()
        {
            if (m_Perf == null) return;
            var f = new RouteFile();
            if (m_Perf.lead != null && m_Perf.leadRouteSet)
            {
                var wp = m_Perf.leadWaypoints != null && m_Perf.leadWaypoints.Count >= 2
                    ? new List<Vector3>(m_Perf.leadWaypoints) : null;
                f.routes.Add(new RouteEntry
                {
                    entityId = EntityIdOf(m_Perf.lead),
                    actor = m_Perf.lead.name,
                    from = m_Perf.leadFrom,
                    to = m_Perf.leadTo,
                    waypoints = wp
                });
            }
            for (int i = 0; i < m_Perf.routes.Count; i++)
            {
                var r = m_Perf.routes[i];
                if (r == null || r.actor == null) continue;
                var wp = r.waypoints != null && r.waypoints.Count >= 2 ? new List<Vector3>(r.waypoints) : null;
                f.routes.Add(new RouteEntry
                {
                    entityId = EntityIdOf(r.actor),
                    actor = r.actor.name,
                    from = r.from,
                    to = r.to,
                    waypoints = wp
                });
            }
            var folder = ShotField.Core.SceneEditStateStore.ResolveFolder();
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(FilePath, JsonUtility.ToJson(f, true));
        }

        void Load()
        {
            if (m_Perf == null) return;
            if (!System.IO.File.Exists(FilePath)) { m_Loaded = true; return; }
            RouteFile f = null;
            try { f = JsonUtility.FromJson<RouteFile>(System.IO.File.ReadAllText(FilePath)); }
            catch { m_Loaded = true; return; }
            if (f == null || f.routes == null || f.routes.Count == 0) { m_Loaded = true; return; }
            var stage = Sp01EntityRegistry.Stage;
            var worldItems = FindObjectsByType<Sp01WorldItem>(FindObjectsInactive.Include);
            bool leadTaken = false;
            int restored = 0;
            for (int i = 0; i < f.routes.Count; i++)
            {
                var e = f.routes[i];
                if (e == null || (string.IsNullOrEmpty(e.entityId) && string.IsNullOrEmpty(e.actor))) continue;
                Transform actor = !string.IsNullOrEmpty(e.entityId) ? Sp01EntityRegistry.Resolve(e.entityId)?.Anchor : null;
                if (actor == null && !string.IsNullOrEmpty(e.actor))
                {
                    int matches = 0;
                    Transform uniqueMatch = null;
                    for (int j = 0; j < worldItems.Length; j++)
                    {
                        if (worldItems[j] != null && worldItems[j].name == e.actor) { uniqueMatch = worldItems[j].transform; matches++; }
                    }
                    if (matches == 1) actor = uniqueMatch;
                    else if (matches == 0 && stage != null) actor = stage.Find(e.actor);
                }
                if (actor == null) continue;
                if (!leadTaken) { m_Perf.SetLead(actor); leadTaken = true; }
                m_Perf.SetRoute(actor, e.from, e.to, e.waypoints);
                restored++;
            }
            m_Attempts++;
            m_Loaded = restored > 0 || m_Attempts > 300;
        }

        bool m_Loaded;
        int m_Attempts;

        void Update()
        {
            if (m_Perf == null) m_Perf = FindAnyObjectByType<Sp01Performance>();
            if (m_Perf == null) return;
            if (!m_Loaded) Load();
            if (m_Perf.leadRouteSet || m_Perf.routes.Count > 0)
            {
                if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
                if (m_Rig != null && m_Rig.lookTarget != m_Perf.lead) m_Rig.lookTarget = m_Perf.lead;
            }
            Draw();
        }

        void Draw()
        {
            if (m_Perf == null || m_Perf.lead == null) { HideFrom(0); return; }
            var root = m_Perf.lead.parent;
            if (root == null) { HideFrom(0); return; }
            int need = 1 + m_Perf.routes.Count;
            while (m_Lines.Count < need)
            {
                m_Lines.Add(V5.V5SpatialLine.Create(transform, "Sp01CastPathLine" + m_Lines.Count, SpatialUiKit.Gold, 0.006f));
                m_Cache.Add(new LineCache());
            }

            if (m_Perf.leadRouteSet) SetLine(0, root, m_Perf.leadFrom, m_Perf.leadTo, m_Perf.leadWaypoints);
            else DeactivateLine(0);

            for (int i = 0; i < m_Perf.routes.Count; i++)
            {
                var r = m_Perf.routes[i];
                if (r == null || r.actor == null) { DeactivateLine(1 + i); continue; }
                SetLine(1 + i, r.actor.parent != null ? r.actor.parent : root, r.from, r.to, r.waypoints);
            }
            HideFrom(need);
        }

        void SetLine(int i, Transform space, Vector3 from, Vector3 to, IReadOnlyList<Vector3> waypoints)
        {
            var line = m_Lines[i];
            if (line == null) return;
            m_TempPoints.Clear();
            if (waypoints != null && waypoints.Count >= 2)
            {
                for (int k = 0; k < waypoints.Count; k++)
                {
                    var pt = waypoints[k];
                    m_TempPoints.Add(space.TransformPoint(new Vector3(pt.x, Mathf.Max(0.012f, pt.y + 0.012f), pt.z)));
                }
            }
            else
            {
                m_TempPoints.Add(space.TransformPoint(new Vector3(from.x, Mathf.Max(0.012f, from.y + 0.012f), from.z)));
                m_TempPoints.Add(space.TransformPoint(new Vector3(to.x, Mathf.Max(0.012f, to.y + 0.012f), to.z)));
            }

            float len = 0f;
            for (int k = 1; k < m_TempPoints.Count; k++) len += Vector3.Distance(m_TempPoints[k - 1], m_TempPoints[k]);
            if (len <= 0.005f) { DeactivateLine(i); return; }

            bool wasActive = line.gameObject.activeSelf;
            if (!wasActive) line.gameObject.SetActive(true);

            var cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
            var cache = m_Cache[i];
            if (!NeedsRebuild(cache, wasActive, m_TempPoints, camPos)) return;

            cache.worldPoints.Clear();
            cache.worldPoints.AddRange(m_TempPoints);
            cache.camPos = camPos;
            cache.valid = true;

            if (m_TempPoints.Count == 2) line.SetSegment(m_TempPoints[0], m_TempPoints[1]);
            else line.SetPolyline(m_TempPoints);
        }

        static bool NeedsRebuild(LineCache cache, bool wasActive, List<Vector3> pts, Vector3 camPos)
        {
            if (!cache.valid || !wasActive) return true;
            if ((camPos - cache.camPos).sqrMagnitude > 1e-8f) return true;
            if (cache.worldPoints.Count != pts.Count) return true;
            for (int i = 0; i < pts.Count; i++)
                if ((cache.worldPoints[i] - pts[i]).sqrMagnitude > 1e-8f) return true;
            return false;
        }

        void DeactivateLine(int i)
        {
            if (i < 0 || i >= m_Lines.Count) return;
            if (m_Lines[i] != null && m_Lines[i].gameObject.activeSelf) m_Lines[i].gameObject.SetActive(false);
            if (i < m_Cache.Count) m_Cache[i].valid = false;
        }

        void HideFrom(int from)
        {
            for (int i = from; i < m_Lines.Count; i++) DeactivateLine(i);
        }
    }
}
