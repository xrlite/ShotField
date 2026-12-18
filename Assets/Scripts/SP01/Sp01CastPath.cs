// 演员走位路径：把「从哪走到哪」画出来，并给用户两个入口把当前站位记成起点 / 终点。
//
// 为什么需要（2026-12-13 真实任务 A 缺口）：Sp01Performance 的 leadFrom / leadTo 一直只是
// Inspector 字段，演员气泡的「走位」只是把进度循环 +15%，用户没有任何办法安排演员怎么走。
// 施工令 04「安排演员移动」、05「编辑人物路径」、06「至少两条运动路径」都卡在这里。
//
// 做法：用户把演员拖到位 → 点「设为起点」；再拖到位 → 点「设为终点」。每条路径用一条金线画在
// 沙盘里，录制时 Sp01Performance 按这些线同时推进多位演员（推进链本来就有，这里只补入口与呈现）。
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

        Sp01Performance m_Perf;
        Sp01ShotRig m_Rig;
        readonly List<LineRenderer> m_Lines = new List<LineRenderer>();
        Material m_Mat;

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
            // 走位是「当前这一位」的：选中谁就排谁，不写死主演。
            m_Perf.SetLead(actor);
            // 相机锁定的拍摄主体要跟着走位的人走：否则排了朋友的走位，
            // 相机却还对着另一位演员，走位的人全程在画外（2026-12-14 实测偏轴 41.8°→53.8°）。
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

        // ── 存档：走位是导演排的调度，重开必须还在（施工令 04「退出 → 重新打开 → 继续修改」）──
        // 2026-12-13 实测：走位只存在于内存，冷启动后 routes=0、主演路径回到 Inspector 默认值。

        const string kFileName = "cast_routes.json";

        [System.Serializable]
        sealed class RouteEntry { public string entityId; public string actor; public Vector3 from; public Vector3 to; }

        [System.Serializable]
        sealed class RouteFile { public List<RouteEntry> routes = new List<RouteEntry>(); }

        static string FilePath =>
            System.IO.Path.Combine(ShotField.Core.SceneEditStateStore.ResolveFolder(), kFileName);

        void Save()
        {
            if (m_Perf == null) return;
            var f = new RouteFile();
            if (m_Perf.lead != null && m_Perf.leadRouteSet)
                f.routes.Add(new RouteEntry { entityId = EntityIdOf(m_Perf.lead), actor = m_Perf.lead.name, from = m_Perf.leadFrom, to = m_Perf.leadTo });
            for (int i = 0; i < m_Perf.routes.Count; i++)
            {
                var r = m_Perf.routes[i];
                if (r == null || r.actor == null) continue;
                f.routes.Add(new RouteEntry { entityId = EntityIdOf(r.actor), actor = r.actor.name, from = r.from, to = r.to });
            }
            var folder = ShotField.Core.SceneEditStateStore.ResolveFolder();
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(FilePath, JsonUtility.ToJson(f, true));
        }

        void Load()
        {
            if (m_Perf == null) return;
            // 没有存档 / 存档读不懂：直接算加载完，不能每帧重试。
            if (!System.IO.File.Exists(FilePath)) { m_Loaded = true; return; }
            RouteFile f = null;
            try { f = JsonUtility.FromJson<RouteFile>(System.IO.File.ReadAllText(FilePath)); }
            catch { m_Loaded = true; return; }
            if (f == null || f.routes == null || f.routes.Count == 0) { m_Loaded = true; return; }
            // 优先按稳定实体 ID 还原（改名不丢路径）；旧档缺失 entityId 时再退回唯一名称匹配。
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
                m_Perf.SetRoute(actor, e.from, e.to);
                restored++;
            }
            // 一条都没恢复出来多半是演员还没生成完：下一帧再试，但最多试 300 帧，
            // 免得存档里写的是已改名的演员时永远重试。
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
            // 排了走位的那位就是拍摄主体：相机锁定必须跟着他。
            // 否则重开项目后 BindActor 会把相机锁回「第一个演员」，走位的人全程在画外
            // （2026-12-14 实测：走位的是朋友，相机锁的是年轻人，偏轴 41.8°→53.8°）。
            if (m_Perf.leadRouteSet || m_Perf.routes.Count > 0)
            {
                if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
                if (m_Rig != null && m_Rig.lookTarget != m_Perf.lead) m_Rig.lookTarget = m_Perf.lead;
            }
            Draw();
        }

        void Draw()
        {
            // 没有主演时直接收线：场景还没建完 / 这个项目没有演员时 lead 为空，
            // 原先这里每帧抛 NullReferenceException（2026-12-14 日志探针实测：一次进项目 60+ 条）。
            if (m_Perf == null || m_Perf.lead == null) { HideFrom(0); return; }
            var root = m_Perf.lead.parent;
            if (root == null) { HideFrom(0); return; }
            int need = 1 + m_Perf.routes.Count;
            while (m_Lines.Count < need) m_Lines.Add(NewLine(m_Lines.Count));

            // 主演一条（仅在用户设置过路径时绘制，避免未排路径时按旧场景坐标悬空画线），其余演员各一条。
            if (m_Perf.leadRouteSet) SetLine(0, root, m_Perf.leadFrom, m_Perf.leadTo);
            else m_Lines[0].enabled = false;
            for (int i = 0; i < m_Perf.routes.Count; i++)
            {
                var r = m_Perf.routes[i];
                if (r == null || r.actor == null) { m_Lines[1 + i].enabled = false; continue; }
                SetLine(1 + i, r.actor.parent != null ? r.actor.parent : root, r.from, r.to);
            }
            HideFrom(need);
        }

        void SetLine(int i, Transform space, Vector3 from, Vector3 to)
        {
            var line = m_Lines[i];
            // 抬到脚踝高度，免得被地面吃掉。
            line.SetPosition(0, space.TransformPoint(new Vector3(from.x, 0.012f, from.z)));
            line.SetPosition(1, space.TransformPoint(new Vector3(to.x, 0.012f, to.z)));
            // 起点终点重合就不画：一条零长度的线在沙盘里只是一个噪点。
            line.enabled = Vector3.Distance(from, to) > 0.005f;
        }

        void HideFrom(int from)
        {
            for (int i = from; i < m_Lines.Count; i++) if (m_Lines[i] != null) m_Lines[i].enabled = false;
        }

        LineRenderer NewLine(int index)
        {
            var go = new GameObject("Sp01CastPathLine" + index);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = line.endWidth = 0.006f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 4;
            line.sharedMaterial = PathMaterial();
            return line;
        }

        Material PathMaterial()
        {
            if (m_Mat != null) return m_Mat;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            m_Mat = new Material(shader) { name = "M_Sp01CastPath" };
            // 走位线用品牌金：它是「演员要走的路」，不是警告也不是装饰。
            if (m_Mat.HasProperty("_BaseColor")) m_Mat.SetColor("_BaseColor", SpatialUiKit.Gold);
            if (m_Mat.HasProperty("_Color")) m_Mat.SetColor("_Color", SpatialUiKit.Gold);
            m_Mat.renderQueue = 2950;
            return m_Mat;
        }
    }
}
