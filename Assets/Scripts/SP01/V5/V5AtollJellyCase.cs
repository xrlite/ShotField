// 蓝洞海岛（Atoll Jelly）：马尔代夫绿松石果冻泻湖微缩切块（1:20 沙盘 1.40m×1.40m ≈ 28m×28m 真实泻湖）。
//  · 4 层糖果地质切面（白沙/贝壳粉/焦糖/巧克力）+ 半透明果冻水体 + 蓝洞 + 8 座珊瑚礁 + 2 群小鱼；
//  · 后左沙岛（8 椰子树、2 茅草伞、2 躺椅）+ 斜穿栈桥（2.0m 宽）+ 5 间侧别墅 + 1 间主别墅；
//  · 水上飞机日程循环、小木船巡航、别墅暖灯开关、点水波纹、果冻 Q 弹；
//  · 既有 user.actor.* 演员按 1.7m=0.085m 比例精准落在沙滩迎宾位与栈桥观景位，配可行走地面碰撞。
// 约束：Awake 不实例化任何物体；构建发生在 Sp01ProjectStage.Start 或显式 Build()；无 MaterialPropertyBlock/LineRenderer。

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    [DisallowMultipleComponent]
    public sealed partial class V5AtollJellyCase : MonoBehaviour
    {
        public static V5AtollJellyCase Instance { get; private set; }
        public const string Prefix = "atoll.";
        public const float IslandSize = 1.40f;
        public const float HalfSize = 0.70f;
        public const float GroundTop = 0.074f;
        public const float WaterTop = 0.050f;
        public const float BoardwalkWidthLocal = 0.10f;
        public const float ActorSandboxHeight = 0.085f;
        public const float LayerTopWhite = 0.018f;
        public const int ExpectedPalms = 8;
        public const int ExpectedVillas = 6;
        public const int ExpectedCorals = 8;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatic() { Instance = null; }

        // 糖果色地质分层 + 泻湖/珊瑚/植被配色
        static readonly Color kWhiteSand = new Color32(245,235,220,255);      // #F5EBDC
        static readonly Color kShellPink = new Color32(238,214,196,255);      // #EED6C4
        static readonly Color kCaramel = new Color32(198,139,89,255);        // #C68B59
        static readonly Color kChocolate = new Color32(92,61,46,255);      // #5C3D2E
        static readonly Color kLagoonCyan = new Color32(92,225,230,255);     // #5CE1E6
        static readonly Color kBlueHoleDeep = new Color32(13,79,107,255);   // #0D4F6B
        static readonly Color kBlueHoleMid = new Color32(43,179,199,255);
        static readonly Color kWood = new Color32(158,107,64,255);
        static readonly Color kWoodLight = new Color32(209,158,97,255);
        static readonly Color kWoodDark = new Color32(115,77,46,255);
        static readonly Color kCream = new Color32(247,237,214,255);
        static readonly Color kWarm = new Color32(255,194,97,255);
        static readonly Color kWindowOff = new Color32(61,87,102,255);
        static readonly Color kRoofOrange = new Color32(237,140,92,255);
        static readonly Color kRoofPink = new Color32(240,158,168,255);
        static readonly Color kRoofStraw = new Color32(219,186,122,255);
        static readonly Color kMint = new Color32(143,209,189,255);
        static readonly Color kLeaf = new Color32(77,166,97,255);
        static readonly Color kLeafLight = new Color32(115,194,117,255);
        static readonly Color kCoralPink = new Color32(245,158,158,255);
        static readonly Color kCoralOrange = new Color32(242,166,107,255);
        static readonly Color kCoralLilac = new Color32(199,163,230,255);
        static readonly Color kFishOrange = new Color32(255,163,56,255);
        static readonly Color kFishYellow = new Color32(255,219,92,255);
        static readonly Color kPlaneWhite = new Color32(245,240,224,255);
        static readonly Color kPlaneRed = new Color32(230,82,71,255);
        static readonly Color kPlaneYellow = new Color32(250,199,64,255);

        Transform m_World;
        V5AtollLife m_Life;
        V5WaterSurface m_Water;
        readonly List<Light> m_Lights = new List<Light>();
        readonly List<MeshRenderer> m_Windows = new List<MeshRenderer>();
        readonly List<Transform> m_Actors = new List<Transform>();
        bool m_LightsOn;

        public bool Built { get; private set; }
        public int EntityCount { get; private set; }
        public int LayerCount { get; private set; }
        public int PalmCount { get; private set; }
        public int VillaCount { get; private set; }
        public int CoralCount { get; private set; }
        public int ActorCount => m_Actors.Count;
        public bool LightsOn => m_LightsOn;
        public Transform WorldRoot => m_World;
        public V5AtollLife Life => m_Life;
        public V5WaterSurface Water => m_Water;
        public Transform PlaneTransform => m_Life != null ? m_Life.PlaneTransform : null;
        public Transform BoatTransform => m_Life != null ? m_Life.BoatTransform : null;
        public string LastNote { get; private set; } = "蓝洞海岛：待建造";
        public Transform ActorAt(int i) => i >= 0 && i < m_Actors.Count ? m_Actors[i] : null;
        public Light VillaLightAt(int i) => i >= 0 && i < m_Lights.Count ? m_Lights[i] : null;
        public MeshRenderer VillaWindowAt(int i) => i >= 0 && i < m_Windows.Count ? m_Windows[i] : null;

        void Awake() { if (Instance == null) Instance = this; }

        public static V5AtollJellyCase Build(Transform stage)
        {
            if (Instance != null && Instance.Built) return Instance;
            if (stage == null && Sp01Root.Instance != null) stage = Sp01Root.Instance.Stage;
            if (stage == null) return null;
            var go = new GameObject("[V5AtollJellyCase]");
            go.transform.SetParent(stage, false);
            var inst = go.AddComponent<V5AtollJellyCase>();
            inst.BuildInternal(stage);
            return inst;
        }

        void BuildInternal(Transform stage)
        {
            Built = true;
            m_Life = gameObject.AddComponent<V5AtollLife>();
            if (Application.isMobilePlatform) LoadDeviceSet(stage);
            else
            {
                m_World = new GameObject("ProjectPreview").transform;
                m_World.SetParent(stage, false);
                BuildScenery();
            }
            SpawnActors();
            if (FindAnyObjectByType<Sp01PropStage>() == null) gameObject.AddComponent<Sp01PropStage>();
            V5WaterRippleAndBounce.Ensure();
            SetLights(false);
            m_Life.RestoreLayout(this);
            LastNote = "蓝洞海岛：已建造 · 实体 " + EntityCount + " · 真实泻湖 " + (IslandSize * 20f).ToString("F0") + "m";
            Debug.Log("[ATOLL] built entities=" + EntityCount + " layers=" + LayerCount + " palms=" + PalmCount
                + " villas=" + VillaCount + " corals=" + CoralCount + " actors=" + ActorCount);
        }

        // ── 灯光 / 暖光窗 / 撤销 ──
        void SetVilla(Light light,bool on)
        {
            if (!light) return;
            light.enabled = on;
            foreach (var window in m_Windows)
                if (window && window.transform.parent == light.transform.parent)
                    window.sharedMaterial = Paint(on ? kWarm : kWindowOff);
            m_LightsOn = m_Lights.Exists(l => l && l.enabled);
        }

        public string SetLights(bool on)
        {
            foreach (var light in m_Lights) SetVilla(light,on);
            return LastNote = on ? "别墅亮灯" : "别墅熄灯";
        }

        public Vector3 WalkPoint(Vector3 p)
        {
            p.y = GroundTop;
            var best = p;
            float distance = float.MaxValue;
            foreach (var box in m_WalkColliders)
            {
                var t = box.transform;
                var q = t.InverseTransformPoint(m_World.TransformPoint(p)) - box.center;
                var half = box.size*.5f;
                q.x = Mathf.Clamp(q.x,.013f-half.x,half.x-.013f);
                q.z = Mathf.Clamp(q.z,.013f-half.z,half.z-.013f);
                q.y = half.y;
                var candidate = m_World.InverseTransformPoint(t.TransformPoint(q+box.center));
                float d = (p-candidate).sqrMagnitude;
                if (d < distance) { best=candidate; distance=d; }
            }
            return best;
        }

        public Vector3 WalkRoute(Vector3 start,Vector3 end,float u)
        {
            Vector3 a=WalkPoint(start), b=WalkPoint(end);
            var joint = new Vector3(m_BoardA.x,GroundTop,m_BoardA.y);
            bool Sand(Vector3 p) => p.x <= -.213f && p.z >= .193f;
            if (Sand(a)==Sand(b)) return WalkPoint(Vector3.Lerp(a,b,u));
            float left = Vector3.Distance(a,joint);
            float right = Vector3.Distance(joint,b);
            float distance = u*(left+right);
            return WalkPoint(distance<left ? Vector3.Lerp(a,joint,distance/left)
                : Vector3.Lerp(joint,b,(distance-left)/Mathf.Max(.0001f,right)));
        }

        public void BridgeView(out Vector3 eye,out Vector3 look)
        {
            eye = m_BoardwalkRoot.TransformPoint(new Vector3(.018f,.084f,-.20f));
            look = m_BoardwalkRoot.TransformPoint(new Vector3(0,.060f,.10f));
        }

        public static Transform PaintTarget(Sp01Piece piece)
        {
            string id = piece.pieceId;
            return piece.transform.Find(id.Contains("villa") ? "Roof" : id.Contains("plane") ? "WingTop" :
                id.Contains("palm") ? "Frond" : id.Contains("lounge") ? "Cushion" : id.Contains("boat") ? "Hull" : "Canopy");
        }

        public void RestoreStyle(Sp01Piece piece,string paint,bool lit)
        {
            SetVilla(piece.GetComponentInChildren<Light>(true),lit);
            var target=PaintTarget(piece);
            if (!target || string.IsNullOrEmpty(paint)) return;
            foreach (var c in new[]{kMint,kCoralPink,kPlaneYellow,kLeaf})
                if (Paint(c).name==paint)
                    foreach (var part in piece.GetComponentsInChildren<MeshRenderer>(true))
                        if (part.name==target.name) part.sharedMaterial=Paint(c);
        }

        public string Edit(Sp01Piece piece,string action)
        {
            var shell = V5StudioShellBridge.Instance;
            string id=piece.pieceId;
            bool locked=Harness.HarnessState.IsHostEntityLocked(id);
            if (action=="ACT_V5_ATOLL_LOCK")
            {
                Harness.HarnessState.SetHostEntityLock(id,!locked);
                shell?.PushUndo(id,()=>Harness.HarnessState.SetHostEntityLock(id,locked));
                return locked ? "已解锁" : "已锁定";
            }
            if (locked) return "先解锁再编辑";
            if (action=="ACT_V5_ATOLL_HIDE")
            {
                piece.gameObject.SetActive(false);
                shell?.PushUndo(id,()=>{ if(piece) piece.gameObject.SetActive(true); });
                return "已移除，可撤销";
            }
            if (action=="ACT_V5_ATOLL_COLOR")
            {
                var target = PaintTarget(piece);
                if (!target) return "请重新选择";
                var parts=new List<MeshRenderer>();
                var previous=new List<Material>();
                var colors=new[]{Paint(kMint),Paint(kCoralPink),Paint(kPlaneYellow),Paint(kLeaf)};
                var next=colors[(Array.IndexOf(colors,target.GetComponent<MeshRenderer>().sharedMaterial)+1)%colors.Length];
                foreach (var part in piece.GetComponentsInChildren<MeshRenderer>())
                    if (part.name==target.name) { parts.Add(part); previous.Add(part.sharedMaterial); part.sharedMaterial=next; }
                shell?.PushUndo(id,()=>{ for(int i=0;i<parts.Count;i++) if(parts[i]) parts[i].sharedMaterial=previous[i]; });
                return "已换色";
            }
            return LastNote;
        }

        public static bool OnPieceTapped(Sp01Piece piece)
        {
            var inst = Instance;
            if (inst == null || piece == null) return false;
            string id = piece.pieceId ?? "";
            if (Harness.HarnessState.IsHostEntityLocked(id)) return false;
            if (id.StartsWith("atoll.villa", StringComparison.Ordinal))
            {
                var lamp=piece.GetComponentInChildren<Light>();
                if (lamp)
                {
                    bool old=lamp.enabled;
                    inst.SetVilla(lamp,!old);
                    Debug.Log("[ATOLL] tap "+id+" lit="+lamp.enabled);
                    V5StudioShellBridge.Instance?.PushUndo(id,()=>inst.SetVilla(lamp,old));
                }
                V5WaterRippleAndBounce.Bounce(piece.transform);
                V5WaterRippleAndBounce.PlayWood();
                return true;
            }
            if (id == "atoll.plane")
            {
                if (inst.m_Life != null)
                {
                    inst.m_Life.CyclePlaneSpeed();
                    inst.LastNote = "水上飞机：" + (inst.m_Life.PlanePaused ? "已暂停拍戏" : "巡航速度 " + inst.m_Life.CurrentPlaneSpeed.ToString("F2"));
                }
                V5WaterRippleAndBounce.Bounce(piece.transform);
                V5WaterRippleAndBounce.PlayWood();
                return true;
            }
            if (id == "atoll.boat")
            {
                if (inst.m_Life != null)
                {
                    inst.m_Life.AdjustBoatSpeed(0.015f);
                    inst.LastNote = "小木船：巡航速度 " + inst.m_Life.BoatSpeed.ToString("F3");
                }
                V5WaterRippleAndBounce.Bounce(piece.transform);
                V5WaterRippleAndBounce.PlayWood();
                return true;
            }
            if (id.StartsWith(Prefix, StringComparison.Ordinal))
            {
                V5WaterRippleAndBounce.Bounce(piece.transform);
                V5WaterRippleAndBounce.PlayWood();
                inst.LastNote = "果冻反馈：" + piece.name;
                return true;
            }
            return false;
        }

        public static void OnPiecePlaced(Sp01Piece piece)
        {
            if (Instance == null || piece == null) return;
            if (!(piece.pieceId ?? "").StartsWith(Prefix, StringComparison.Ordinal)) return;
            V5WaterRippleAndBounce.Bounce(piece.transform);
            V5WaterRippleAndBounce.PlayWood();
        }

        public void OnWaterTapped(Vector3 world)
        {
            Debug.Log("[ATOLL] water tap at "+world+" ripple="+V5WaterRippleAndBounce.RippleSerial);
            if (m_Life == null) return;
            var ctx = FindAnyObjectByType<Sp01ObjectContext>();
            var sel = ctx != null ? ctx.Bound : null;
            if (sel == null && V5StudioShellBridge.Instance != null) sel = V5StudioShellBridge.Instance.SelectedPiece;
            if (sel == null) return;
            string id = sel.pieceId ?? "";
            if (Harness.HarnessState.IsHostEntityLocked(id)) return;
            if (id == "atoll.plane")
            {
                m_Life.TogglePlanePause();
                LastNote = "水上飞机：" + (m_Life.PlanePaused ? "已暂停，点水面继续" : "继续绕岛巡航");
            }
            else if (id == "atoll.boat")
            {
                m_Life.AdjustBoatSpeed(0.015f);
                LastNote = "小木船：已提速 " + m_Life.BoatSpeed.ToString("F3");
            }
        }

        public static string RouteCommand(string cmd)
        {
            var inst = Instance;
            if (inst == null) return "蓝洞海岛：未加载";
            if (cmd == "light") return inst.SetLights(!inst.m_LightsOn);
            if (cmd == "plane" && inst.m_Life != null)
            {
                inst.m_Life.CyclePlaneSpeed();
                return inst.LastNote = "水上飞机：" + (inst.m_Life.PlanePaused ? "已暂停拍戏" : "速度 " + inst.m_Life.CurrentPlaneSpeed.ToString("F2"));
            }
            if (cmd == "plane_pause" && inst.m_Life != null)
            {
                inst.m_Life.TogglePlanePause();
                return inst.LastNote = "水上飞机：" + (inst.m_Life.PlanePaused ? "已暂停" : "继续巡航");
            }
            if (cmd == "plane_speed_up" && inst.m_Life != null) { inst.m_Life.SetPlaneSpeed(inst.m_Life.CurrentPlaneSpeed + 0.25f); return inst.LastNote = "水上飞机速度 " + inst.m_Life.CurrentPlaneSpeed.ToString("F2"); }
            if (cmd == "plane_speed_down" && inst.m_Life != null) { inst.m_Life.SetPlaneSpeed(inst.m_Life.CurrentPlaneSpeed - 0.25f); return inst.LastNote = "水上飞机速度 " + inst.m_Life.CurrentPlaneSpeed.ToString("F2"); }
            return inst.LastNote;
        }

        public void OnScaleSwitched(bool oneToOne)
        {
            if (oneToOne) LastNote = "1:1 片场：已站上泻湖木栈桥";
        }

        void OnDestroy()
        {
            foreach (var mesh in shapes.Values)
                if (mesh) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            if (Instance == this) Instance = null;
        }
    }
}
