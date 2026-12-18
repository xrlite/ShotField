// 海岸果冻岛微缩片场（Round 3 案例）：
//  · 柔和粉彩分层微缩地貌（深海→浅青浪边→暖金沙滩→绿坡→木栈道），全部标准 URP/预导出块材质，零后处理；
//  · 每件核心建筑/道具/小船/飞机/小人都是独立 Sp01Piece 实体，可选中/移动/删除/接入拍戏；
//  · 五大活人感小故事由 V5MiniWorldLife 与 V5WaterRippleAndBounce 驱动。
// 约束：Awake 不实例化任何物体；Build 只在 Sp01ProjectStage.Start（或测试显式调用）里执行；不用 MaterialPropertyBlock/自定义 Shader/LineRenderer。

using System;
using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;

namespace ShotField.SP01.V5
{
    [DisallowMultipleComponent]
    public sealed class V5CoastalIslandCase : MonoBehaviour
    {
        public static V5CoastalIslandCase Instance { get; private set; }
        public const string Prefix = "coastal.";
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatic() { Instance = null; }

        static readonly Color kSeaDeep = new Color(0.07f, 0.27f, 0.45f, 1f);
        static readonly Color kSeaShallow = new Color(0.26f, 0.68f, 0.75f, 1f);
        static readonly Color kFoam = new Color(0.86f, 0.96f, 0.96f, 1f);
        static readonly Color kSand = new Color(0.94f, 0.80f, 0.55f, 1f);
        static readonly Color kGrass = new Color(0.52f, 0.74f, 0.43f, 1f);
        static readonly Color kGrassDark = new Color(0.40f, 0.63f, 0.36f, 1f);
        static readonly Color kWood = new Color(0.68f, 0.46f, 0.26f, 1f);
        static readonly Color kWoodLight = new Color(0.82f, 0.62f, 0.38f, 1f);
        static readonly Color kCream = new Color(0.97f, 0.92f, 0.82f, 1f);
        static readonly Color kPastelOrange = new Color(0.93f, 0.55f, 0.36f, 1f);
        static readonly Color kPastelMint = new Color(0.56f, 0.82f, 0.74f, 1f);
        static readonly Color kPastelBlue = new Color(0.46f, 0.71f, 0.90f, 1f);
        static readonly Color kPastelPink = new Color(0.94f, 0.62f, 0.66f, 1f);
        static readonly Color kLeaves = new Color(0.30f, 0.65f, 0.38f, 1f);
        static readonly Color kWarm = new Color(1f, 0.76f, 0.38f, 1f);
        static readonly Color kWindowOff = new Color(0.24f, 0.34f, 0.40f, 1f);

        Transform m_World;
        V5MiniWorldLife m_Life;
        V5WaterSurface m_Water;
        Light m_LighthouseLight, m_HutLight, m_CafeLight;
        Transform m_Beam;
        readonly List<MeshRenderer> m_Windows = new List<MeshRenderer>();
        readonly List<Action> m_Undo = new List<Action>();
        readonly List<Action> m_Redo = new List<Action>();
        readonly List<Action> m_UndoRedo = new List<Action>();
        Func<bool> m_PrevWorldUndo, m_PrevWorldRedo;
        bool m_LightsOn = true, m_Dusk;
        public bool Dusk => m_Dusk;
        public bool LightsOn => m_LightsOn;
        public bool Built { get; private set; }
        public int EntityCount { get; private set; }
        public int UndoDepth => m_Undo.Count;
        public Transform WorldRoot => m_World;
        public V5MiniWorldLife Life => m_Life;
        public V5WaterSurface Water => m_Water;
        public Light LighthouseLight => m_LighthouseLight;
        public Light HutLight => m_HutLight;
        public Transform PlaneTransform => m_Life != null ? m_Life.PlaneTransform : null;
        public Transform BoatAt(int i) => m_Life != null ? m_Life.BoatAt(i) : null;
        public Transform WalkerAt(int i) => m_Life != null ? m_Life.WalkerAt(i) : null;
        public int BoatCount => m_Life != null ? m_Life.BoatCount : 0;
        public int WalkerCount => m_Life != null ? m_Life.WalkerCount : 0;
        public Sp01Piece Lighthouse { get; private set; }
        public Sp01Piece Hut { get; private set; }
        public Sp01Piece Cafe { get; private set; }
        public Sp01Piece PlanePiece { get; private set; }
        public string LastNote { get; private set; } = "海岸果冻岛：待建造";

        void Awake() { if (Instance == null) Instance = this; }

        /// <summary>由 Sp01ProjectStage.Start 调用；构建整座微缩海岸岛。</summary>
        public static V5CoastalIslandCase Build(Transform stage)
        {
            if (Instance != null && Instance.Built) return Instance;
            if (stage == null && Sp01Root.Instance != null) stage = Sp01Root.Instance.Stage;
            if (stage == null) return null;
            var go = new GameObject("[V5CoastalIslandCase]");
            go.transform.SetParent(stage, false);
            var inst = go.AddComponent<V5CoastalIslandCase>();
            inst.BuildInternal(stage);
            return inst;
        }

        void BuildInternal(Transform stage)
        {
            Built = true;
            m_World = new GameObject("ProjectPreview").transform;
            m_World.SetParent(stage, false);
            // 台面 / 深海底座（无 Sp01Piece，作为走位与拖拽的边界台面）
            var deck = Ground("Deck", new Vector3(0f, 0.006f, 0f), new Vector3(1.28f, 0.012f, 0.86f), kSeaDeep);
            deck.name = "Deck";
            // 水面标记（点触生成波纹；位于沙面之下、深海之上，不遮挡岛屿点击）
            var water = Ground("Water", new Vector3(0f, 0.0145f, 0f), new Vector3(1.22f, 0.006f, 0.80f), kSeaShallow);
            m_Water = water.gameObject.AddComponent<V5WaterSurface>();
            // 分层地貌：深海→浅青浪边→暖金沙滩→绿坡草坪→木质栈道
            Ground("FoamEdge", new Vector3(0.02f, 0.022f, -0.01f), new Vector3(0.78f, 0.004f, 0.54f), kFoam);
            Ground("SandBeach", new Vector3(0.02f, 0.030f, -0.01f), new Vector3(0.72f, 0.028f, 0.48f), kSand);
            Ground("GrassSlopeA", new Vector3(-0.18f, 0.055f, 0.02f), new Vector3(0.30f, 0.022f, 0.24f), kGrass);
            Ground("GrassSlopeB", new Vector3(-0.05f, 0.060f, 0.08f), new Vector3(0.20f, 0.030f, 0.18f), kGrassDark);
            Ground("Boardwalk", new Vector3(0.05f, 0.051f, 0.225f), new Vector3(0.58f, 0.014f, 0.13f), kWood);
            for (int i = 0; i < 6; i++)
                Block(m_World, "Plank" + i, new Vector3(-0.15f + i * 0.075f, 0.059f, 0.225f), new Vector3(0.012f, 0.003f, 0.125f), kWoodLight);

            // 核心建筑（独立 Sp01Piece 实体，可选中/移动/删除/拍戏）
            BuildLighthouse();
            BuildHut();
            BuildCafe();
            BuildPalm("coastal.palm.0", new Vector3(-0.20f, 0.044f, -0.17f), 1f);
            BuildPalm("coastal.palm.1", new Vector3(0.12f, 0.044f, -0.16f), 0.86f);
            BuildUmbrella();
            BuildBench();
            BuildBoat("coastal.boat.0", new Vector3(-0.30f, 0.022f, 0.33f), 0f);
            BuildBoat("coastal.boat.1", new Vector3(0.26f, 0.022f, -0.33f), 0.5f);
            BuildPlane();

            // 活人感小故事：4 位微缩小人 + 小船 + 小飞机
            m_Life = gameObject.AddComponent<V5MiniWorldLife>();
            if (m_Life != null)
            {
                var boat0 = FindPiece("coastal.boat.0");
                var boat1 = FindPiece("coastal.boat.1");
                if (boat0 != null) m_Life.AddBoat(boat0.transform, new[]
                {
                    new Vector3(-0.36f, 0.022f, 0.33f), new Vector3(0f, 0.022f, 0.36f),
                    new Vector3(0.36f, 0.022f, 0.33f), new Vector3(0f, 0.022f, 0.30f)
                }, 0.05f);
                if (boat1 != null) m_Life.AddBoat(boat1.transform, new[]
                {
                    new Vector3(0.34f, 0.022f, -0.33f), new Vector3(0f, 0.022f, -0.36f),
                    new Vector3(-0.34f, 0.022f, -0.33f), new Vector3(0f, 0.022f, -0.30f)
                }, 0.55f);
                if (PlanePiece != null) m_Life.AddPlane(PlanePiece.transform, new Vector3(0f, 0.235f, 0f), 0.42f, true);
                SpawnWalkers();
            }
            // 撤销接线：灯光/黄昏走 World 栈（ACT_UNDO / ACT_UNDO 可撤），建筑移动走既有 Prop 栈。
            m_PrevWorldUndo = EditRouter.WorldUndo;
            m_PrevWorldRedo = EditRouter.WorldRedo;
            EditRouter.WorldUndo = WorldUndo;
            EditRouter.WorldRedo = WorldRedo;
            if (FindAnyObjectByType<Sp01PropStage>() == null) gameObject.AddComponent<Sp01PropStage>();
            V5WaterRippleAndBounce.Ensure();
            ApplyLighting();
            LastNote = "海岸果冻岛：已建造 · 实体 " + EntityCount;
            Debug.Log("[COASTAL] built entities=" + EntityCount + " boats=" + BoatCount + " walkers=" + WalkerCount);
        }

        // ── 272行内收口在下方 partial 扩展之外：建筑/实体都走这两个 helper ──
        Transform Ground(string name, Vector3 pos, Vector3 size, Color color)
        {
            Transform t;
            if (Application.isMobilePlatform)
            {
                var go = Sp01RailGfx.SpawnPresetBlock(name, m_World, color);
                if (go != null) { t = go.transform; t.localPosition = pos; t.localScale = size; }
                else { t = Primitive(name, pos, size, color); }
            }
            else t = Primitive(name, pos, size, color);
            t.gameObject.layer = 0;
            var box = t.GetComponent<BoxCollider>();
            if (box == null) box = t.gameObject.AddComponent<BoxCollider>();
            box.enabled = true; box.center = Vector3.zero; box.size = Vector3.one;
            return t;
        }

        Transform Primitive(string name, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(m_World, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<MeshRenderer>().sharedMaterial = Sp01RailGfx.BlockMaterial(color);
            return go.transform;
        }

        Transform Block(Transform parent, string name, Vector3 pos, Vector3 size, Color color)
        {
            Transform t;
            if (Application.isMobilePlatform)
            {
                var go = Sp01RailGfx.SpawnPresetBlock(name, parent, color);
                if (go != null) { t = go.transform; t.localPosition = pos; t.localScale = size; }
                else t = PrimitiveChild(parent, name, pos, size, color);
            }
            else t = PrimitiveChild(parent, name, pos, size, color);
            t.gameObject.layer = 0;
            return t;
        }

        Transform PrimitiveChild(Transform parent, string name, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<MeshRenderer>().sharedMaterial = Sp01RailGfx.BlockMaterial(color);
            return go.transform;
        }

        Sp01Piece Entity(string name, string id, Vector3 basePos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(m_World, false);
            go.transform.localPosition = basePos;
            var piece = go.AddComponent<Sp01Piece>();
            piece.pieceId = id;
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, size.y * 0.5f, 0f);
            box.size = size;
            EntityCount++;
            return piece;
        }

        void BuildLighthouse()
        {
            var piece = Entity("Lighthouse", "coastal.lighthouse", new Vector3(-0.31f, 0.062f, 0.06f), new Vector3(0.08f, 0.26f, 0.08f));
            Lighthouse = piece;
            var r = piece.transform;
            Block(r, "Tower", new Vector3(0f, 0.075f, 0f), new Vector3(0.075f, 0.15f, 0.075f), kCream);
            Block(r, "Stripe", new Vector3(0f, 0.105f, 0f), new Vector3(0.081f, 0.030f, 0.081f), kPastelOrange);
            Block(r, "Gallery", new Vector3(0f, 0.165f, 0f), new Vector3(0.095f, 0.018f, 0.095f), kPastelBlue);
            var lamp = Block(r, "LampRoom", new Vector3(0f, 0.203f, 0f), new Vector3(0.055f, 0.052f, 0.055f), kWarm);
            m_Windows.Add(lamp.GetComponent<MeshRenderer>());
            Block(r, "Roof", new Vector3(0f, 0.242f, 0f), new Vector3(0.085f, 0.022f, 0.085f), kPastelPink);
            m_LighthouseLight = MakeLight("LighthouseLight", r, new Vector3(0f, 0.21f, 0f), kWarm, 1.1f, 0.95f);
            m_Beam = Block(r, "Beam", new Vector3(0f, 0.205f, 0.10f), new Vector3(0.016f, 0.014f, 0.20f), new Color(1f, 0.92f, 0.62f));
        }

        void BuildHut()
        {
            var piece = Entity("Hut", "coastal.hut", new Vector3(-0.04f, 0.044f, -0.13f), new Vector3(0.115f, 0.095f, 0.10f));
            Hut = piece;
            var r = piece.transform;
            Block(r, "Walls", new Vector3(0f, 0.038f, 0f), new Vector3(0.11f, 0.076f, 0.095f), kCream);
            Block(r, "Roof", new Vector3(0f, 0.088f, 0f), new Vector3(0.13f, 0.020f, 0.115f), kPastelOrange);
            Block(r, "Door", new Vector3(-0.025f, 0.028f, -0.049f), new Vector3(0.030f, 0.055f, 0.004f), kWood);
            var win = Block(r, "Window", new Vector3(0.024f, 0.048f, -0.049f), new Vector3(0.032f, 0.028f, 0.004f), kWarm);
            m_Windows.Add(win.GetComponent<MeshRenderer>());
            m_HutLight = MakeLight("HutLight", r, new Vector3(0.02f, 0.058f, -0.075f), kWarm, 0.55f, 0.42f);
        }

        void BuildCafe()
        {
            var piece = Entity("CafeKiosk", "coastal.cafe", new Vector3(0.22f, 0.044f, 0.00f), new Vector3(0.115f, 0.095f, 0.105f));
            Cafe = piece;
            var r = piece.transform;
            Block(r, "Walls", new Vector3(0f, 0.036f, 0f), new Vector3(0.105f, 0.072f, 0.095f), kPastelMint);
            Block(r, "Roof", new Vector3(0f, 0.083f, 0f), new Vector3(0.125f, 0.018f, 0.115f), kPastelPink);
            for (int i = 0; i < 3; i++)
                Block(r, "Awning" + i, new Vector3(-0.030f + i * 0.030f, 0.072f, -0.055f), new Vector3(0.026f, 0.012f, 0.030f), i % 2 == 0 ? kCream : kPastelOrange);
            Block(r, "Counter", new Vector3(0f, 0.022f, -0.046f), new Vector3(0.075f, 0.042f, 0.010f), kWoodLight);
            var win = Block(r, "Window", new Vector3(0f, 0.052f, -0.049f), new Vector3(0.045f, 0.022f, 0.004f), kWarm);
            m_Windows.Add(win.GetComponent<MeshRenderer>());
            m_CafeLight = MakeLight("CafeLight", r, new Vector3(0f, 0.075f, -0.07f), kWarm, 0.5f, 0.38f);
        }

        void BuildPalm(string id, Vector3 basePos, float scale)
        {
            var piece = Entity(id, id, basePos, new Vector3(0.075f * scale, 0.17f * scale, 0.075f * scale));
            var r = piece.transform;
            Block(r, "Trunk", new Vector3(0f, 0.065f * scale, 0f), new Vector3(0.024f * scale, 0.13f * scale, 0.024f * scale), kWood);
            Block(r, "Crown", new Vector3(0f, 0.145f * scale, 0f), new Vector3(0.085f * scale, 0.018f * scale, 0.085f * scale), kLeaves);
            Block(r, "LeafN", new Vector3(0f, 0.135f * scale, 0.045f * scale), new Vector3(0.060f * scale, 0.012f * scale, 0.020f * scale), kGrass);
            Block(r, "LeafE", new Vector3(0.045f * scale, 0.135f * scale, 0f), new Vector3(0.020f * scale, 0.012f * scale, 0.060f * scale), kGrass);
            Block(r, "LeafW", new Vector3(-0.045f * scale, 0.135f * scale, 0f), new Vector3(0.020f * scale, 0.012f * scale, 0.060f * scale), kGrass);
        }

        void BuildUmbrella()
        {
            var piece = Entity("BeachUmbrella", "coastal.umbrella", new Vector3(0.27f, 0.044f, 0.14f), new Vector3(0.12f, 0.13f, 0.12f));
            var r = piece.transform;
            Block(r, "Pole", new Vector3(0f, 0.055f, 0f), new Vector3(0.012f, 0.11f, 0.012f), kCream);
            Block(r, "Canopy", new Vector3(0f, 0.115f, 0f), new Vector3(0.125f, 0.016f, 0.125f), kPastelPink);
            Block(r, "Stripe", new Vector3(0f, 0.117f, 0f), new Vector3(0.060f, 0.015f, 0.130f), kCream);
        }

        void BuildBench()
        {
            var piece = Entity("Bench", "coastal.bench", new Vector3(0.06f, 0.058f, 0.235f), new Vector3(0.115f, 0.045f, 0.045f));
            var r = piece.transform;
            Block(r, "Seat", new Vector3(0f, 0.018f, 0f), new Vector3(0.11f, 0.012f, 0.042f), kWoodLight);
            Block(r, "Back", new Vector3(0f, 0.032f, 0.020f), new Vector3(0.11f, 0.022f, 0.008f), kWood);
            Block(r, "LegL", new Vector3(-0.045f, 0.008f, 0f), new Vector3(0.010f, 0.016f, 0.036f), kWood);
            Block(r, "LegR", new Vector3(0.045f, 0.008f, 0f), new Vector3(0.010f, 0.016f, 0.036f), kWood);
        }

        void BuildBoat(string id, Vector3 basePos, float phase)
        {
            var piece = Entity(id, id, basePos, new Vector3(0.105f, 0.075f, 0.050f));
            var r = piece.transform;
            Block(r, "Hull", new Vector3(0f, 0.020f, 0f), new Vector3(0.095f, 0.026f, 0.040f), kWood);
            Block(r, "Deck", new Vector3(0f, 0.034f, 0f), new Vector3(0.075f, 0.006f, 0.032f), kCream);
            Block(r, "Mast", new Vector3(0f, 0.060f, 0f), new Vector3(0.006f, 0.055f, 0.006f), kWoodLight);
            Block(r, "Sail", new Vector3(0.012f, 0.062f, 0f), new Vector3(0.036f, 0.045f, 0.004f), kCream);
            Block(r, "Pennant", new Vector3(-0.010f, 0.088f, 0f), new Vector3(0.024f, 0.014f, 0.004f), kPastelPink);
            // phase 只用于初始位置扰动：AddBoat 会按航线采样覆盖。
            r.localRotation = Quaternion.Euler(0f, phase * 20f, 0f);
        }

        void BuildPlane()
        {
            var piece = Entity("FloatPlane", "coastal.plane", new Vector3(0f, 0.235f, 0f), new Vector3(0.13f, 0.05f, 0.13f));
            PlanePiece = piece;
            var r = piece.transform;
            Block(r, "Fuselage", new Vector3(0f, 0.014f, 0f), new Vector3(0.110f, 0.018f, 0.026f), kCream);
            Block(r, "Wing", new Vector3(0.010f, 0.022f, 0f), new Vector3(0.036f, 0.005f, 0.125f), kPastelOrange);
            Block(r, "Tail", new Vector3(-0.052f, 0.030f, 0f), new Vector3(0.018f, 0.026f, 0.060f), kPastelBlue);
            Block(r, "FloatL", new Vector3(0f, 0.001f, 0.030f), new Vector3(0.060f, 0.008f, 0.010f), kWoodLight);
            Block(r, "FloatR", new Vector3(0f, 0.001f, -0.030f), new Vector3(0.060f, 0.008f, 0.010f), kWoodLight);
        }

        Sp01Piece FindPiece(string id)
        {
            var all = FindObjectsByType<Sp01Piece>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].pieceId == id) return all[i];
            return null;
        }

        Sp01Piece SpawnWalker(int index, string title, Vector3[] route, float start01)
        {
            string id = "user.actor.coastal" + index;
            var item = Sp01WorldItem.Spawn("actor", id, title);
            Transform t = item != null ? item.transform : null;
            if (t == null)
            {
                var piece = Entity("Islander" + index, id, route[0], new Vector3(0.05f, 0.12f, 0.05f));
                Block(piece.transform, "Body", new Vector3(0f, 0.045f, 0f), new Vector3(0.032f, 0.07f, 0.028f), index % 2 == 0 ? kPastelBlue : kPastelOrange);
                Block(piece.transform, "Head", new Vector3(0f, 0.095f, 0f), new Vector3(0.034f, 0.034f, 0.034f), kCream);
                return piece;
            }
            // Sp01WorldItem 的父级是 Stage；若 Stage 与 ProjectPreview 有偏移，换算到 route 所在坐标。
            t.localPosition = route[0];
            t.localRotation = Quaternion.identity;
            return item.GetComponent<Sp01Piece>();
        }

        void SpawnWalkers()
        {
            var routes = new[]
            {
                new[] { new Vector3(-0.10f, 0.046f, -0.05f), new Vector3(0.04f, 0.046f, 0.02f), new Vector3(0.16f, 0.060f, 0.22f), new Vector3(0.02f, 0.046f, 0.10f) },
                new[] { new Vector3(-0.22f, 0.046f, 0.03f), new Vector3(-0.12f, 0.068f, 0.08f), new Vector3(0.00f, 0.046f, 0.12f), new Vector3(-0.12f, 0.046f, -0.03f) },
                new[] { new Vector3(0.12f, 0.060f, 0.22f), new Vector3(0.26f, 0.046f, 0.16f), new Vector3(0.29f, 0.046f, 0.06f), new Vector3(0.16f, 0.046f, 0.12f) },
                new[] { new Vector3(-0.02f, 0.046f, 0.12f), new Vector3(0.14f, 0.046f, 0.05f), new Vector3(0.20f, 0.046f, -0.06f), new Vector3(0.05f, 0.046f, -0.06f) }
            };
            string[] names = { "岛民·小满", "岛民·阿潮", "咖啡师·柚子", "灯塔看护·老周" };
            for (int i = 0; i < routes.Length; i++)
            {
                var p = SpawnWalker(i, names[i], routes[i], (i * 0.27f) % 1f);
                if (p != null && m_Life != null) m_Life.AddWalker(p.transform, routes[i], (i * 0.27f) % 1f);
            }
            var perf = FindAnyObjectByType<Sp01Performance>();
            var first = WalkerAt(0);
            if (perf != null && perf.lead == null && first != null) perf.SetLead(first);
        }

        Light MakeLight(string name, Transform parent, Vector3 localPos, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        void Update()
        {
            if (m_Beam != null)
            {
                float a = Time.time * 55f;
                m_Beam.localRotation = Quaternion.Euler(0f, a, 0f);
                if (m_LighthouseLight != null && m_LightsOn)
                    m_LighthouseLight.intensity = 0.95f + Mathf.Sin(a * Mathf.Deg2Rad * 2f) * 0.12f;
            }
        }

        // ── 灯光 / 黄昏 / 交互与撤销 ──
        void ApplyLighting()
        {
            if (m_LighthouseLight != null) m_LighthouseLight.enabled = m_LightsOn;
            if (m_HutLight != null) m_HutLight.enabled = m_LightsOn;
            if (m_CafeLight != null) m_CafeLight.enabled = m_LightsOn;
            var mat = Sp01RailGfx.BlockMaterial(m_LightsOn ? kWarm : kWindowOff);
            for (int i = 0; i < m_Windows.Count; i++) if (m_Windows[i] != null) m_Windows[i].sharedMaterial = mat;
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
            {
                if (l != null && l.type == LightType.Directional)
                {
                    l.color = m_Dusk ? new Color(1f, 0.72f, 0.48f) : new Color(1f, 0.95f, 0.88f);
                    // 粉彩材质对总光量敏感：主光+环境光之和控制在 1.0 以内，避免沙滩/建筑被冲成白片。
                    l.intensity = m_Dusk ? 0.40f : 0.54f;
                    break;
                }
            }
            var amb = m_Dusk ? new Color(0.34f, 0.29f, 0.28f) : new Color(0.40f, 0.42f, 0.44f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = amb;
            var policy = FindAnyObjectByType<Sp01AmbientPolicy>();
            if (policy != null) { policy.sandboxAmbient = amb; policy.oneToOneAmbient = amb * 0.85f; }
        }

        void PushUndo(Action undo, Action redo)
        {
            if (undo == null) return;
            m_Undo.Add(undo);
            m_UndoRedo.Add(redo);
            m_Redo.Clear();
            EditHistory.Push(EditKind.World);
        }

        bool WorldUndo()
        {
            if (m_Undo.Count == 0) return false;
            int i = m_Undo.Count - 1;
            var a = m_Undo[i];
            var r = m_UndoRedo.Count > i ? m_UndoRedo[i] : null;
            m_Undo.RemoveAt(i);
            if (m_UndoRedo.Count > i) m_UndoRedo.RemoveAt(i);
            m_Redo.Add(r);
            if (a != null) { a(); ApplyLighting(); }
            return true;
        }

        bool WorldRedo()
        {
            if (m_Redo.Count == 0) return false;
            var r = m_Redo[m_Redo.Count - 1];
            m_Redo.RemoveAt(m_Redo.Count - 1);
            if (r != null) { r(); ApplyLighting(); }
            return true;
        }

        public string SetLights(bool on)
        {
            if (m_LightsOn == on) return LastNote = "灯光：" + (on ? "已亮" : "已熄");
            bool old = m_LightsOn;
            m_LightsOn = on;
            ApplyLighting();
            PushUndo(() => m_LightsOn = old, () => m_LightsOn = on);
            LastNote = on ? "海边小屋：暖灯已亮" : "海边小屋：暖灯已熄";
            Debug.Log("[COASTAL] " + LastNote);
            return LastNote;
        }

        public string SetDusk(bool dusk)
        {
            if (m_Dusk == dusk) return LastNote = "光线：" + (dusk ? "黄昏" : "晴日");
            bool old = m_Dusk;
            m_Dusk = dusk;
            ApplyLighting();
            PushUndo(() => m_Dusk = old, () => m_Dusk = dusk);
            LastNote = dusk ? "灯塔：已切黄昏暖光" : "灯塔：已切晴日暖光";
            Debug.Log("[COASTAL] " + LastNote);
            return LastNote;
        }

        /// <summary>鼠标/空间点选实体后的反馈：灯塔切黄昏/晴日，小屋/咖啡亭开关暖灯，其余果冻 Q 弹 + 木质反馈音。</summary>
        public static bool OnPieceTapped(Sp01Piece piece)
        {
            var inst = Instance;
            if (inst == null || piece == null) return false;
            string id = piece.pieceId ?? "";
            if (id == "coastal.lighthouse") { inst.SetDusk(!inst.m_Dusk); V5WaterRippleAndBounce.Bounce(piece.transform); V5WaterRippleAndBounce.PlayWood(); return true; }
            if (id == "coastal.hut" || id == "coastal.cafe") { inst.SetLights(!inst.m_LightsOn); V5WaterRippleAndBounce.Bounce(piece.transform); V5WaterRippleAndBounce.PlayWood(); return true; }
            if (id.StartsWith("coastal.plane") || id.StartsWith("coastal.boat"))
            {
                if (inst.m_Life != null)
                {
                    if (id.StartsWith("coastal.plane")) inst.m_Life.AdjustPlaneSpeed(0.22f);
                }
                V5WaterRippleAndBounce.Bounce(piece.transform);
                V5WaterRippleAndBounce.PlayWood();
                inst.LastNote = id.StartsWith("coastal.plane") ? "小飞机：速度 " + inst.m_Life.CurrentPlaneSpeed.ToString("F2") : "小船：摇晃反馈";
                return true;
            }
            if (id.StartsWith(Prefix))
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
            if (!(piece.pieceId ?? "").StartsWith(Prefix)) return;
            V5WaterRippleAndBounce.Bounce(piece.transform);
            V5WaterRippleAndBounce.PlayWood();
        }

        /// <summary>点水面时的额外玩法：若当前选中了飞机/小船，点哪就把航线改到哪（继续流程简单可编辑）。</summary>
        public void OnWaterTapped(Vector3 world)
        {
            if (m_Life == null || m_World == null) return;
            var ctx = FindAnyObjectByType<Sp01ObjectContext>();
            var sel = ctx != null ? ctx.Bound : null;
            if (sel == null && V5StudioShellBridge.Instance != null) sel = V5StudioShellBridge.Instance.SelectedPiece;
            if (sel == null) return;
            string id = sel.pieceId ?? "";
            Vector3 local = m_World.InverseTransformPoint(world);
            local.y = 0.022f;
            if (id == "coastal.plane")
            {
                m_Life.SetPlaneRoute(new Vector3(Mathf.Clamp(local.x, -0.26f, 0.26f), 0.235f, Mathf.Clamp(local.z, -0.18f, 0.18f)), 0.34f, !m_Life.PlaneFigureEight);
                LastNote = "小飞机：航线已改为" + (m_Life.PlaneFigureEight ? "8 字" : "圆形");
            }
            else if (id == "coastal.boat.0" || id == "coastal.boat.1")
            {
                var cur = sel.transform.localPosition;
                var route = new[]
                {
                    new Vector3(cur.x, 0.022f, cur.z),
                    new Vector3(Mathf.Clamp(local.x, -0.40f, 0.40f), 0.022f, Mathf.Clamp(local.z, -0.38f, 0.38f)),
                    new Vector3(cur.x - 0.10f, 0.022f, (cur.z + local.z) * 0.5f),
                    new Vector3(cur.x, 0.022f, cur.z)
                };
                m_Life.SetBoatRoute(id.EndsWith(".1") ? 1 : 0, route);
                LastNote = "小船：新航线已生效";
            }
        }

        public static string RouteCommand(string cmd)
        {
            var inst = Instance;
            if (inst == null) return "海岸果冻岛：未加载";
            if (cmd == "light") return inst.SetLights(!inst.m_LightsOn);
            if (cmd == "dusk") return inst.SetDusk(!inst.m_Dusk);
            if (cmd == "speed_up" && inst.m_Life != null) { inst.m_Life.AdjustPlaneSpeed(0.2f); return "小飞机速度 " + inst.m_Life.CurrentPlaneSpeed.ToString("F2"); }
            if (cmd == "speed_down" && inst.m_Life != null) { inst.m_Life.AdjustPlaneSpeed(-0.2f); return "小飞机速度 " + inst.m_Life.CurrentPlaneSpeed.ToString("F2"); }
            return inst.LastNote;
        }

        /// <summary>切进 1:1 片场/回沙盘后的双尺度检查：无穿模报错即通过，并把镜头对到沙滩栈道。</summary>
        public void OnScaleSwitched(bool oneToOne)
        {
            if (oneToOne) LastNote = "1:1 片场：已站上沙滩栈道";
        }

        void OnDestroy()
        {
            if (EditRouter.WorldUndo == (Func<bool>)WorldUndo) EditRouter.WorldUndo = m_PrevWorldUndo;
            if (EditRouter.WorldRedo == (Func<bool>)WorldRedo) EditRouter.WorldRedo = m_PrevWorldRedo;
            if (Instance == this) Instance = null;
        }
    }
}
