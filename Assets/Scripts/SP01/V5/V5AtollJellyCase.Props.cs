// 果冻泻湖岛 · 构建层（partial）：地质切块/水体/蓝洞/沙岛/栈桥/别墅/椰子树/珊瑚/演员。
using System.Collections.Generic;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed partial class V5AtollJellyCase
    {
        readonly List<BoxCollider> m_WalkColliders = new List<BoxCollider>();
        Transform m_BoardwalkRoot, m_MainPlatformRoot;
        Vector2 m_BoardA, m_BoardB;
        Vector3 m_BoardDir, m_BoardPerp;
        float m_BoardLen, m_BoardYaw;
        public int WalkColliderCount => m_WalkColliders.Count;
        public BoxCollider WalkColliderAt(int i) => i >= 0 && i < m_WalkColliders.Count ? m_WalkColliders[i] : null;
        public int BoardwalkPlankCount { get; private set; }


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

        BoxCollider AddWalkCollider(GameObject host, Vector3 center, Vector3 size)
        {
            var box = host.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
            m_WalkColliders.Add(box);
            return box;
        }

        static GameObject MakeHost(Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            return go;
        }


        // ── 地质切块 + 果冻水体 + 蓝洞 ──
        void BuildBaseAndWater()
        {
            VisualBox(m_World, "Deck", new Vector3(0f,.0065f,0f), new Vector3(IslandSize,.001f,IslandSize), kWhiteSand);
            LagoonBed();
            VisualBox(m_World, "StrataShell", new Vector3(0f, -.002f, 0f), new Vector3(IslandSize, .016f, IslandSize), kShellPink);
            VisualBox(m_World, "StrataCaramel", new Vector3(0f, -.020f, 0f), new Vector3(IslandSize, .020f, IslandSize), kCaramel);
            VisualBox(m_World, "StrataChocolate", new Vector3(0f, -.044f, 0f), new Vector3(IslandSize, .028f, IslandSize), kChocolate);
            LayerCount = 4;

            var water = VisualBox(m_World, "LagoonWater", new Vector3(0f,.029f,0f), new Vector3(IslandSize,.042f,IslandSize), kWater);
            var wbox = water.gameObject.AddComponent<BoxCollider>();
            wbox.enabled = true;
            m_Water = water.gameObject.AddComponent<V5WaterSurface>();
            water.gameObject.layer = 0;


        }

        // ── 沙质小岛 + 椰子树 + 遮阳伞 + 躺椅 ──
        void BuildIslandAndProps()
        {
            const float cx = -0.38f, cz = 0.36f;
            Disc(m_World, "IslandShore", new Vector3(cx, .038f, cz), .64f, .040f, new Color(0.91f, 0.83f, 0.71f));
            Disc(m_World, "IslandSand", new Vector3(cx, .057f, cz), .52f, .034f, kWhiteSand);
            var walk = MakeHost(m_World, "Walk_Sand", new Vector3(cx, GroundTop - .01f, cz), Quaternion.identity);
            AddWalkCollider(walk, Vector3.zero, new Vector3(.36f, .02f, .36f));

            Vector3[] palms =
            {
                new Vector3(-.56f, GroundTop, .50f), new Vector3(-.50f, GroundTop, .58f),
                new Vector3(-.36f, GroundTop, .60f), new Vector3(-.22f, GroundTop, .54f),
                new Vector3(-.16f, GroundTop, .40f), new Vector3(-.51f, GroundTop, .16f),
                new Vector3(-.42f, GroundTop, .12f), new Vector3(-.27f, GroundTop, .16f)
            };
            for (int i = 0; i < palms.Length; i++) BuildPalm(i, palms[i], .275f + (i % 4) * .025f);
            BuildUmbrella("atoll.umbrella.0", new Vector3(-.50f, GroundTop, .28f));
            BuildUmbrella("atoll.umbrella.1", new Vector3(-.36f, GroundTop, .50f));
            BuildLounge("atoll.lounge.0", new Vector3(-.48f, GroundTop, .42f), 28f);
            BuildLounge("atoll.lounge.1", new Vector3(-.25f, GroundTop, .44f), -18f);
        }

        void BuildPalm(int index, Vector3 basePos, float height)
        {
            var piece = Entity("Palm" + index, Prefix + "palm." + index, basePos, new Vector3(.042f, height * .92f, .042f));
            var r = piece.transform;
            PalmCrown(r,index,height);
            PalmCount++;
        }

        void BuildUmbrella(string id, Vector3 basePos)
        {
            var piece = Entity("Umbrella_" + id, id, basePos, new Vector3(.085f, .125f, .085f));
            var r = piece.transform;
            Disc(r, "Pole", new Vector3(0f, .0525f, 0f), .012f, .105f, kWoodLight);
            Frustum(r,"Canopy",new Vector3(0f,.099f,0f),.060f,.004f,.021f,12,kRoofStraw);
            Disc(r, "Fringe", new Vector3(0f, .102f, 0f), .092f, .008f, kCream);
        }

        void BuildLounge(string id, Vector3 basePos, float yaw)
        {
            var piece = Entity("Lounge_" + id, id, basePos, new Vector3(.048f, .065f, .105f));
            var r = piece.transform;
            r.localRotation = Quaternion.Euler(0f, yaw, 0f);
            VisualBox(r, "Frame", new Vector3(0f, .010f, 0f), new Vector3(.034f, .008f, .095f), kWood);
            VisualBox(r, "Cushion", new Vector3(0f, .018f, -.002f), new Vector3(.030f, .008f, .070f), kMint);
            var back = VisualBox(r, "Backrest", new Vector3(0f, .034f, .044f), new Vector3(.032f, .007f, .046f), kCream);
            back.localRotation = Quaternion.Euler(-62f, 0f, 0f);
            VisualBox(r, "LegL", new Vector3(-.013f, .005f, 0f), new Vector3(.008f, .010f, .085f), kWood);
            VisualBox(r, "LegR", new Vector3(.013f, .005f, 0f), new Vector3(.008f, .010f, .085f), kWood);
        }

        // ── 斜穿木栈桥 + 6 间水上别墅 ──
        void ConfigureBridge()
        {
            m_BoardA = new Vector2(-0.23f, 0.25f);
            m_BoardB = new Vector2(0.40f, -0.27f);
            Vector2 dv = m_BoardB - m_BoardA;
            m_BoardLen = dv.magnitude;
            Vector2 d2 = dv / Mathf.Max(.001f, m_BoardLen);
            m_BoardDir = new Vector3(d2.x, 0f, d2.y);
            m_BoardPerp = new Vector3(-d2.y, 0f, d2.x);
            m_BoardYaw = Mathf.Atan2(d2.x, d2.y) * Mathf.Rad2Deg;
        }

        void BuildBoardwalkAndVillas()
        {
            ConfigureBridge();
            Vector3 mid = new Vector3((m_BoardA.x + m_BoardB.x) * .5f, .070f, (m_BoardA.y + m_BoardB.y) * .5f);
            var rot = Quaternion.Euler(0f, m_BoardYaw, 0f);
            m_BoardwalkRoot = MakeHost(m_World, "Boardwalk", mid, rot).transform;
            AddWalkCollider(m_BoardwalkRoot.gameObject, Vector3.zero, new Vector3(BoardwalkWidthLocal, .008f, m_BoardLen));
            int planks = 34;
            BoardwalkPlankCount = planks;
            float step = m_BoardLen / planks;
            for (int i = 0; i < planks; i++)
                VisualBox(m_BoardwalkRoot, "Plank" + i, new Vector3(0f, 0f, -m_BoardLen * .5f + (i + .5f) * step),
                    new Vector3(BoardwalkWidthLocal, .008f, step - .0009f), i % 2 == 0 ? kWoodLight : kWood);
            for (int i = 0; i < 6; i++)
            {
                float z = -m_BoardLen * .42f + i * (m_BoardLen * .84f / 5f);
                VisualBox(m_BoardwalkRoot, "PileL" + i, new Vector3(-.042f, -.032f, z), new Vector3(.012f, .064f, .012f), kWoodDark);
                VisualBox(m_BoardwalkRoot, "PileR" + i, new Vector3(.042f, -.032f, z), new Vector3(.012f, .064f, .012f), kWoodDark);
            }

            Vector3 P = new Vector3(m_BoardB.x + m_BoardDir.x * .055f, .070f, m_BoardB.y + m_BoardDir.z * .055f);
            m_MainPlatformRoot = MakeHost(m_World, "Walk_MainDeck", P, rot).transform;
            AddWalkCollider(m_MainPlatformRoot.gameObject, Vector3.zero, new Vector3(.228f, .008f, .24f));
            for (int i = 0; i < 6; i++)
                VisualBox(m_MainPlatformRoot, "DeckPlank" + i, new Vector3(-.095f + i * .038f, 0f, 0f), new Vector3(.0378f, .008f, .24f), i % 2 == 0 ? kWoodLight : kWood);
            for (int i = 0; i < 4; i++)
                VisualBox(m_MainPlatformRoot, "MainPile" + i, new Vector3(i < 2 ? -.10f : .10f, -.034f, (i % 2 == 0) ? -.10f : .10f), new Vector3(.014f, .068f, .014f), kWoodDark);

            float[] sList = { .22f, .36f, .50f, .64f, .78f };
            float[] sides = { 1f, -1f, 1f, -1f, 1f };
            Color[] roofs = { kRoofOrange, kRoofStraw, kRoofPink, kRoofOrange, kRoofStraw };
            for (int i = 0; i < sList.Length; i++)
            {
                Vector3 bp = new Vector3(m_BoardA.x, 0f, m_BoardA.y) + m_BoardDir * (sList[i] * m_BoardLen) + m_BoardPerp * (sides[i] * .145f);
                Vector3 away = m_BoardPerp * sides[i];
                var link = VisualBox(m_World,"Porch",bp-away*.086f+Vector3.up*.070f,new Vector3(.067f,.008f,.048f),kWoodLight);
                link.localRotation = rot;
                float yaw = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg;
                BuildVilla("Villa" + i, Prefix + "villa." + i, new Vector3(bp.x, GroundTop, bp.z), yaw, .14f, .12f, .123f, roofs[i], false);
            }
            Vector3 mainPos = P + m_BoardDir * .035f;
            BuildVilla("VillaMain", Prefix + "villa.main", new Vector3(mainPos.x, GroundTop, mainPos.z), m_BoardYaw, .19f, .15f, .13f, kRoofOrange, true);
        }

        void BuildVilla(string name, string id, Vector3 basePos, float yaw, float width, float depth, float wallH, Color roofColor, bool isMain)
        {
            float totalH = wallH + .075f;
            var piece = Entity(name, id, basePos, new Vector3(width * 1.05f, totalH, depth * 1.08f));
            var r = piece.transform;
            r.localRotation = Quaternion.Euler(0f, yaw, 0f);
            VisualBox(r, "Deck", new Vector3(0f, -.004f, 0f), new Vector3(width + .04f, .008f, depth + .04f), kWoodLight);
            for (int i = 0; i < 4; i++)
                VisualBox(r, "Stilt" + i, new Vector3((i % 2 == 0 ? -1 : 1) * width * .36f, -.032f, (i < 2 ? -1 : 1) * depth * .32f),
                    new Vector3(.012f, .058f, .012f), kWoodDark);
            VisualBox(r, "Walls", new Vector3(0f, wallH * .5f, 0f), new Vector3(width * .84f, wallH, depth * .76f), isMain ? kCream : kCream);
            VisualBox(r, "Band", new Vector3(0f, wallH * .74f, 0f), new Vector3(width * .87f, .014f, depth * .79f), isMain ? kMint : kRoofStraw);
            VillaCount++;
            Roof(r,wallH,width,depth,roofColor);
            float frontZ = -depth * .385f;
            const float doorH = .115f, doorW = .042f;
            VisualBox(r, "DoorL", new Vector3(-doorW * .62f, doorH * .5f, frontZ), new Vector3(.010f, doorH, .010f), kWood);
            VisualBox(r, "DoorR", new Vector3(doorW * .62f, doorH * .5f, frontZ), new Vector3(.010f, doorH, .010f), kWood);
            VisualBox(r, "DoorLintel", new Vector3(0f, doorH + .006f, frontZ), new Vector3(doorW * 1.5f, .012f, .012f), kWood);
            VisualBox(r, "Door", new Vector3(0f, doorH * .49f, frontZ - .001f), new Vector3(doorW, doorH - .004f, .005f), kWoodDark);
            float winX = width * .29f;
            var win = VisualBox(r, "WindowFront", new Vector3(winX, .068f, frontZ - .003f), new Vector3(.022f, .026f, .005f), kWarm);
            m_Windows.Add(win.GetComponent<MeshRenderer>());
            var sideWin = VisualBox(r, "WindowSide", new Vector3(width * .425f + .002f, .068f, 0f), new Vector3(.005f, .024f, .026f), kWarm);
            m_Windows.Add(sideWin.GetComponent<MeshRenderer>());
            if (isMain)
            {
                var win2 = VisualBox(r, "WindowFront2", new Vector3(-winX, .068f, frontZ - .003f), new Vector3(.022f, .026f, .005f), kWarm);
                m_Windows.Add(win2.GetComponent<MeshRenderer>());
            }
            var lgo = new GameObject("WarmLight");
            lgo.transform.SetParent(r, false);
            lgo.transform.localPosition = new Vector3(0f, .085f, frontZ - .025f);
            AddVillaLamp(lgo);
        }

        void AddVillaLamp(GameObject lgo)
        {
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = kWarm;
            l.intensity = .42f;
            l.range = .16f;
            l.shadows = LightShadows.None;
            m_Lights.Add(l);
        }

        // ── 水上飞机 / 小木船 / 鱼群 ──
        void BuildPlaneBoatAndFish()
        {
            // Floatplane berth off the beach, clear of the main walking lane.
            var jetty = MakeHost(m_World,"Jetty",new Vector3(-.46f,.061f,-.012f),Quaternion.identity);
            for (int i=0;i<14;i++)
                VisualBox(jetty.transform,"Dock",new Vector3(0,0,(i-6.5f)*.026f),new Vector3(.065f,.006f,.025f),i%2==0?kWoodLight:kWood);
            for (int i=-1;i<=1;i+=2)
                Disc(jetty.transform,"Bollard",new Vector3(i*.026f,-.009f,-.169f),.011f,.053f,kWoodDark);
            var plane = Entity("FloatPlane", Prefix + "plane", new Vector3(-.46f, .052f, -.42f), new Vector3(.42f, .105f, .30f));
            var pr = plane.transform;
            Cockpit(pr);
            VisualBox(pr, "FloatL", new Vector3(-.048f, .004f, 0f), new Vector3(.024f, .008f, .21f), kPlaneWhite);
            VisualBox(pr, "FloatR", new Vector3(.048f, .004f, 0f), new Vector3(.024f, .008f, .21f), kPlaneWhite);
            VisualBox(pr, "FloatTip", new Vector3(0f, .004f, .10f), new Vector3(.11f, .008f, .012f), kPlaneRed);
            VisualBox(pr, "Fuselage", new Vector3(0f, .036f, 0f), new Vector3(.036f, .030f, .27f), kPlaneWhite);
            VisualBox(pr, "Nose", new Vector3(0f, .038f, .135f), new Vector3(.042f, .032f, .03f), kPlaneRed);
            VisualBox(pr, "Stripe", new Vector3(0f, .040f, -.02f), new Vector3(.039f, .009f, .11f), kPlaneRed);
            VisualBox(pr, "TailFin", new Vector3(0f, .068f, -.125f), new Vector3(.008f, .046f, .036f), kPlaneRed);
            VisualBox(pr, "TailPlane", new Vector3(0f, .050f, -.125f), new Vector3(.13f, .006f, .034f), kPlaneYellow);
            VisualBox(pr, "WingLow", new Vector3(0f, .054f, .005f), new Vector3(.42f, .007f, .072f), kPlaneYellow);
            VisualBox(pr, "WingTop", new Vector3(0f, .078f, .005f), new Vector3(.42f, .007f, .066f), kPlaneWhite);
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -1 : 1) * .105f;
                float z = i < 2 ? -.018f : .022f;
                VisualBox(pr, "Strut" + i, new Vector3(x, .066f, z), new Vector3(.006f, .026f, .006f), kWoodDark);
            }
            m_Life.SetupPlane(plane.transform);

            var boat = Entity("Boat", Prefix + "boat", new Vector3(.14f, .052f, -.46f), new Vector3(.07f, .096f, .20f));
            var br = boat.transform;
            VisualBox(br, "Hull", new Vector3(0f, .012f, 0f), new Vector3(.058f, .022f, .19f), kWood);
            VisualBox(br, "Rim", new Vector3(0f, .024f, 0f), new Vector3(.066f, .007f, .20f), kCream);
            VisualBox(br, "Inner", new Vector3(0f, .027f, 0f), new Vector3(.044f, .006f, .16f), kWoodDark);
            VisualBox(br, "Bench", new Vector3(0f, .028f, 0f), new Vector3(.050f, .004f, .018f), kWoodLight);
            VisualBox(br, "Mast", new Vector3(0f, .060f, -.02f), new Vector3(.006f, .070f, .006f), kWoodDark);
            VisualBox(br, "Sail", new Vector3(.005f, .068f, -.02f), new Vector3(.003f, .050f, .060f), kCream);
            SetupBoatRoute(boat.transform);

            BuildFishSchool("FishSchoolA", new Vector3(-0.42f, 0.035f, -0.40f), 0.17f, 0.34f, 0.3f, kFishOrange, 4);
            BuildFishSchool("FishSchoolB", new Vector3(0.46f, 0.035f, 0.26f), 0.10f, 0.28f, 1.4f, kFishYellow, 3);
        }

        void SetupBoatRoute(Transform boat)
        {
            var boatRoute = new[]
            {
                new Vector3(.06f, .052f, -.46f), new Vector3(.14f, .052f, -.39f),
                new Vector3(.22f, .052f, -.46f), new Vector3(.14f, .052f, -.53f)
            };
            m_Life.SetupBoat(boat, boatRoute, .15f);
        }

        void BuildFishSchool(string name, Vector3 center, float radius, float speed, float phase, Color color, int count)
        {
            var root = MakeHost(m_World, name, center, Quaternion.identity).transform;
            for (int i = 0; i < count; i++)
            {
                float ox = (i - (count - 1) * .5f) * .022f;
                float oz = ((i % 2 == 0) ? 1f : -1f) * .014f;
                VisualBox(root, "Fish" + i, new Vector3(ox, 0f, oz), new Vector3(.024f, .010f, .011f), i % 2 == 0 ? color : kCream);
                VisualBox(root, "Tail" + i, new Vector3(ox - .014f, 0f, oz), new Vector3(.008f, .008f, .012f), color);
            }
            m_Life.AddFishGroup(root, center, radius, speed, phase);
        }

        // ── 8 座珊瑚礁 ──
        void BuildCoralReefs()
        {
            Vector3[] pts =
            {
                new Vector3(-.60f, .018f, -.20f), new Vector3(-.66f, .018f, .10f),
                new Vector3(-.20f, .018f, -.58f), new Vector3(.04f, .018f, -.60f),
                new Vector3(.40f, .018f, -.58f), new Vector3(.62f, .018f, -.10f),
                new Vector3(.64f, .018f, .34f), new Vector3(.04f, .018f, .58f)
            };
            for (int i = 0; i < pts.Length; i++) BuildCoralReef(i, pts[i]);
            CoralCount = pts.Length;
        }

        void BuildCoralReef(int index, Vector3 p)
        {
            var root = MakeHost(m_World, "CoralReef" + index, p, Quaternion.Euler(0f, index * 37f, 0f)).transform;
            Color baseCol = index % 3 == 0 ? kCoralOrange : kCoralPink;
            Color accent = index % 2 == 0 ? kCoralLilac : kCoralPink;
            float dia = .11f + (index % 3) * .018f;
            Disc(root, "Mound", new Vector3(0f, .009f, 0f), dia, .018f, baseCol);
            Disc(root, "Brain", new Vector3(.012f, .023f, -.008f), dia * .44f, .020f, kCoralOrange);
            VisualBox(root, "BranchA", new Vector3(-.020f, .030f, .006f), new Vector3(.009f, .036f, .009f), accent);
            VisualBox(root, "BranchB", new Vector3(-.010f, .026f, -.018f), new Vector3(.008f, .028f, .008f), kCoralPink);
            var fan = VisualBox(root, "SeaFan", new Vector3(.028f, .027f, .020f), new Vector3(.036f, .026f, .005f), accent);
            fan.localRotation = Quaternion.Euler(0f, 35f, 0f);
            root.localScale = new Vector3(1f,.63f,1f);
            for (int i = -1; i <= 1; i += 2)
                VisualBox(root,"Antler",new Vector3(-.020f+i*.008f,.037f,.006f),new Vector3(.005f,.021f,.006f),accent)
                    .localRotation = Quaternion.Euler(0f,0f,-i*45f);
        }

        // ── 既有 user.actor.* 演员：1.7m 身高 = 0.085m 沙盘比例 ──
        void SpawnActors()
        {
            float yawBoard = Mathf.Atan2(m_BoardDir.x, m_BoardDir.z) * Mathf.Rad2Deg;
            SpawnAtollActor("user.actor.atoll0", "岛民·沙滩迎宾", new Vector3(-.34f, GroundTop, .24f), 78f);
            SpawnAtollActor("user.actor.atoll1", "岛民·栈桥观景", WalkPoint(m_BoardwalkRoot.localPosition), yawBoard + 180f);
            var perf = FindAnyObjectByType<Sp01Performance>();
            if (perf != null && perf.lead == null && m_Actors.Count > 0)
            {
                perf.SetLead(m_Actors[0]);
                if (!perf.leadRouteSet && perf.routes.Count == 0)
                {
                    perf.leadFrom = m_Actors[0].localPosition;
                    perf.leadTo = WalkPoint(new Vector3(-.054f,GroundTop,.11f));
                }
            }
        }

        Transform SpawnAtollActor(string id, string title, Vector3 pos, float yaw)
        {
            var t = Sp01EntityRegistry.Resolve(id)?.Anchor;
            if (!t)
            {
                var item = Sp01WorldItem.Spawn(m_Actors.Count == 0 ? "actor" : "extra", id, title);
                if (!item) item = Sp01WorldItem.Spawn("actor", id, title);
                if (!item) { Debug.LogError("[ATOLL] Actor missing " + id); return null; }
                t = item.transform;
                t.SetLocalPositionAndRotation(WalkPoint(pos), Quaternion.Euler(0f,yaw,0f));
            }
            else t.localPosition = WalkPoint(t.localPosition);
            m_Actors.Add(t);
            return t;
        }
    }
}
