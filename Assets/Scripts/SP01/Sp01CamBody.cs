// 机位机身：给「只有 Camera 组件的片场摄影机」补一个看得见、点得到的机身。
//
// 为什么需要（2026-12-15 模拟器实测）：SP01ShotCam 只有 Camera + 碰撞体，没有模型，
// 用户在沙盘里既看不到机位在哪、朝哪，也点不中它 —— 「调整机位」在设备上根本没有入口。
// 机身挂在相机自己身上，所以它永远在机位的真实位姿上，不需要任何同步代码。
// 机身放在 UI 层（5）：拍摄机抓帧与出片都按既有口径剔掉 UI 层，机身不会进镜头。
//
// 拖动语义：
//   · 拍摄中拖 = 手持运镜。轨迹由录制器逐帧采样，这里只让相机跟着走，不改任何参数。
//   · 非拍摄时拖 = 改机位。松手时把位移写回这台机的整条轨迹（走导演链，可撤销）。
// 转向同理：拍摄中直接转相机（录下来），非拍摄时写回轨迹并把这台机转成自由朝向。

using UnityEngine;

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01CamBody : MonoBehaviour
    {
        const int kUiLayer = 5;

        [Tooltip("这台机位是 A 还是 B")]
        public string camId = "A";

        Sp01ShotRig m_Rig;
        Vector3 m_StartLocal;

        /// <summary>给一台机位相机补机身与热区；重复调用不会叠第二份。</summary>
        public static void Ensure(UnityEngine.Camera cam, string id)
        {
            if (cam == null) return;
            var body = cam.GetComponent<Sp01CamBody>();
            if (body == null) body = cam.gameObject.AddComponent<Sp01CamBody>();
            body.camId = id == "B" ? "B" : "A";
            var piece = cam.GetComponent<Sp01Piece>();
            if (piece == null) piece = cam.gameObject.AddComponent<Sp01Piece>();
            if (string.IsNullOrEmpty(piece.pieceId) || !piece.pieceId.StartsWith("CAM_SP01")) piece.pieceId = "CAM_SP01_" + body.camId;
            if (cam.GetComponent<Collider>() == null)
            {
                var box = cam.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(0.18f, 0.18f, 0.30f);
            }
        }

        // ResolveCameras calls Ensure from Awake. Wait for Start before building any geometry.
        UnityEngine.Camera m_Camera;
        Transform m_Tally;

        void Start()
        {
            m_Camera = GetComponent<UnityEngine.Camera>();
            var view = transform.Find("CamBody");
            if (view == null)
            {
                view = new GameObject("CamBody").transform;
                view.SetParent(transform, false);
                view.localPosition = Vector3.down * .033f;
                m_Tally = BuildCinemaBody(view, camId);
            }
            else m_Tally = view.Find("Tally");
        }

        void LateUpdate()
        {
            if (!m_Tally) return;
            bool lit = Sp01ToolRail.Recording && Rig() && m_Rig.filmCamera == m_Camera;
            if (m_Tally.gameObject.activeSelf != lit) m_Tally.gameObject.SetActive(lit);
        }

        // Dimensions in mm. Each finish uses one shared mesh, including small fittings.
        sealed class Housing
        {
            readonly System.Collections.Generic.List<Vector3> vertices = new();
            readonly System.Collections.Generic.List<int> indices = new();

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = vertices.Count;
                vertices.Add(a*.001f); vertices.Add(b*.001f);
                vertices.Add(c*.001f); vertices.Add(d*.001f);
                indices.Add(i); indices.Add(i+1); indices.Add(i+2);
                indices.Add(i); indices.Add(i+2); indices.Add(i+3);
            }

            void Extrude(Vector3 center, Vector2[] rim, float depth, Quaternion rotation)
            {
                Vector3 back = center - rotation * Vector3.forward * (depth*.5f);
                Vector3 front = center + rotation * Vector3.forward * (depth*.5f);
                for (int i = 0; i < rim.Length; i++)
                {
                    var a = rotation * (Vector3)rim[i];
                    var b = rotation * (Vector3)rim[(i+1)%rim.Length];
                    Face(back+a,back+b,front+b,front+a);
                    if (i%2 != 0) continue;
                    var c = rotation * (Vector3)rim[(i+2)%rim.Length];
                    Face(front,front+a,front+b,front+c);
                    Face(back,back+c,back+b,back+a);
                }
            }

            public void Block(float x,float y,float z,float width,float height,float depth,float bevel=0,float yaw=0)
            {
                float w = width*.5f, h = height*.5f, b = bevel;
                Vector2[] rim = b == 0
                    ? new Vector2[] { new(-w,-h), new(w,-h), new(w,h), new(-w,h) }
                    : new Vector2[] { new(-w+b,-h),new(w-b,-h),new(w,-h+b),new(w,h-b),
                        new(w-b,h),new(-w+b,h),new(-w,h-b),new(-w,-h+b) };
                Extrude(new Vector3(x,y,z),rim,depth,Quaternion.Euler(0,yaw,0));
            }

            public void Barrel(float z,float diameter,float depth,bool baseDisc=false)
            {
                var rim = new Vector2[32];
                for (int i=0; i<rim.Length; i++)
                {
                    float a = i*2*Mathf.PI/rim.Length;
                    rim[i] = new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(diameter*.5f);
                }
                Extrude(baseDisc ? new Vector3(0,z,0) : new Vector3(0,33,z),rim,depth,
                    baseDisc ? Quaternion.Euler(-90,0,0) : Quaternion.identity);
            }

            public Mesh Bake(string name)
            {
                var mesh = new Mesh { name = "SP01_" + name };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(indices,0);
                mesh.uv = new Vector2[vertices.Count];
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        static readonly System.Collections.Generic.Dictionary<string,Mesh> Parts = new();

        internal static Transform BuildCinemaBody(Transform view, string id, bool tabletop = false)
        {
            Color graphite = new Color32(43,45,49,255), rubber = new Color32(23,25,29,255);
            Color alloy = new Color32(65,71,79,255);
            Color mark = id == "A" ? new Color32(240,156,60,255) :
                id == "B" ? new Color32(37,141,248,255) : new Color32(89,188,176,255);

            Transform Part(string name, Color color, System.Action<Housing> draw, bool preset = false)
            {
                if (!Parts.TryGetValue(name,out var mesh) || !mesh)
                {
                    var model = new Housing();
                    draw(model);
                    mesh = Parts[name] = model.Bake(name);
                }
                var go = new GameObject(name) { layer = kUiLayer };
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                Material mat = null;
                if (Application.isMobilePlatform && !preset)
                {
                    mat = Sp01RailGfx.UiPlateMaterial(color);
                    if (mat) Sp01DeviceMaterial.EnsureAssetMapped(mat);
                }
                renderer.sharedMaterial = mat ? mat : Sp01RailGfx.BlockMaterial(color);
                go.transform.SetParent(view,false);
                if (Application.isMobilePlatform)
                {
                    Sp01DeviceRegister.Ensure(go);
                    Sp01DeviceMesh.Attach(go);
                }
                return go.transform;
            }

            Part("Body",graphite,m =>
            {
                m.Block(0,33,-4,57,45,59,5);
                m.Block(0,34,-43,44,40,15,3);
                m.Barrel(31,44,11);
                m.Barrel(52,37,8);
                m.Block(33,30,-12,11,32,31,3);
            });
            Part("Lens",rubber,m =>
            {
                m.Barrel(42,42,11);
                m.Barrel(62,44,12);
                m.Barrel(71,39,7);
                m.Block(0,33,-35,47,42,4,3);
                for (int i=0; i<6; i++) m.Block(0,21+i*4,-51,29,1.7f,1.5f);
                m.Block(0,57,-6,35,4,39,1);
            });
            Part("MatteBox",rubber,m =>
            {
                m.Block(0,58,77,67,4,18,1);
                m.Block(0,8,77,67,4,18,1);
                m.Block(-31.5f,33,77,4,46,18);
                m.Block(31.5f,33,77,4,46,18);
                m.Block(0,33,69,61,48,2,2);
            });
            Part("TopHandle",graphite,m =>
            {
                m.Block(0,64,-21,11,13,7,1);
                m.Block(0,64,10,11,13,7,1);
                m.Block(0,72,-7,14,7,53,2);
            });
            Part("QuickRelease",alloy,m =>
            {
                m.Block(0,8,-4,33,6,55,2);
                m.Block(0,2.5f,-5,46,5,63,1);
                m.Block(-35,35,0,14,6,8,1);
                m.Barrel(35.5f,45,2);
                m.Barrel(56,43,2);
                m.Barrel(75,36,2);
                for (int i=0; i<4; i++) m.Block(-29,21+i*5,-14,2,2,18);
            });
            Part("SideMonitor",rubber,m => m.Block(-43,39,0,39,25,5,2,67));
            Part("Optics",new Color32(36,98,111,255),m =>
            {
                m.Block(-46,39,-1.28f,34,20,2,1,67);
                m.Barrel(76,31,2);
            },true);
            Part("CameraRing",mark,m =>
            {
                m.Barrel(49,40,4);
                m.Block(0,56,-29,38,2,5);
                m.Block(39,31,-7,2,15,4);
            },id != "B");
            if (tabletop) Part("BaseDisc",rubber,m => m.Barrel(-3,91,6,true));
            var tally = Part("Tally",new Color32(255,59,48,255),
                m => m.Block(0,55,-48,21,5,6,1));
            tally.gameObject.SetActive(false);
            return tally;
        }

        Sp01ShotRig Rig()
        {
            if (m_Rig == null) m_Rig = FindAnyObjectByType<Sp01ShotRig>();
            return m_Rig;
        }

        /// <summary>指针按下时记下起点：松手时按它算位移。</summary>
        public void NoteDragStart() => m_StartLocal = transform.localPosition;

        /// <summary>松手。返回 true = 这是一台机位机身，已由本组件处理（调用方不要再按道具落盘）。</summary>
        public bool CommitDrag()
        {
            var rig = Rig();
            var cam = GetComponent<UnityEngine.Camera>();
            if (rig == null || cam == null || cam != rig.CameraOf(camId)) return false;
            var ch = FindAnyObjectByType<Sp01SpatialChannel>();

            if (Sp01ToolRail.Recording)
            {
                if (cam != rig.filmCamera)
                {
                    transform.localPosition = m_StartLocal;
                    Note(ch, "拍摄中：只能移动正在拍的那台机位");
                    return true;
                }
                Note(ch, $"手持运镜：机位{camId} 的位移已记录");
                return true;
            }
            if (Sp01Session.Replaying || Sp01ExportBridge.FilmBusy)
            {
                transform.localPosition = m_StartLocal;
                Note(ch, "回看或出片中，机位已还原");
                return true;
            }

            Vector3 delta = (transform.localPosition - m_StartLocal) * Sp01ShotRig.BaseScale;
            if (delta.sqrMagnitude < 1e-8f) { Note(ch, $"机位{camId}：没有移动"); return true; }
            var traj = rig.CaptureTrajectory(camId);
            if (traj == null || traj.Count == 0) return false;
            // 先把这台机切回它自己停着的那一拍（不能拿当前机的播放头去落它），
            // 再把位移写进整条轨迹并落位 —— 落点与用户松手的位置一致。
            rig.Cut(camId, rig.TimeOf(camId));
            for (int i = 0; i < traj.points.Count; i++)
            {
                var p = traj.points[i];
                p.position += delta;
                traj.points[i] = p;
            }
            var dir = FindAnyObjectByType<Sp01TakeDirector>();
            bool ok = dir != null && dir.ApplyDirectorTrajectory(camId, traj, true);
            Note(ch, ok ? $"机位{camId} · 已移动 · {dir.LastVerdict}" : "调机位：失败");
            return true;
        }

        /// <summary>水平转一格。拍摄中直接转相机（录进这一条），非拍摄时写回轨迹。</summary>
        public string Turn(float degrees)
        {
            var rig = Rig();
            var cam = GetComponent<UnityEngine.Camera>();
            if (rig == null || cam == null || cam != rig.CameraOf(camId)) return "相机：先点选一台机位";
            if (Sp01ToolRail.Recording)
            {
                if (cam != rig.filmCamera) return "拍摄中：只能转正在拍的那台机位";
                transform.Rotate(Vector3.up, degrees);
                return $"手持运镜：机位{camId} 转 {Mathf.Abs(degrees):F0}°";
            }
            if (Sp01Session.Replaying || Sp01ExportBridge.FilmBusy) return "回看或出片中，先退出";
            var dir = FindAnyObjectByType<Sp01TakeDirector>();
            return dir != null ? dir.Adjust(degrees > 0f ? "yawl" : "yawr", camId, Mathf.Abs(degrees)) : "调机位：未就绪";
        }

        static void Note(Sp01SpatialChannel ch, string text)
        {
            if (ch != null) ch.FeedbackText = text;
            Debug.Log("[SP01BODY] " + text);
        }
    }
}
