// V5 VR 空间计算专属高频操控：
// 1) 腕表式极简快捷菜单：6 个高频动作一次直达（三级磁吸 / 1:20↔1:1 / 弧面画布 / AI 预演粗剪 / 保存 / 撤销）；
//    设备端优先挂到左手（XR LeftHand）姿态，编辑器/无手部追踪时固定到右下视域快捷位。
// 2) 实体视点相机道具：A/B 摄影机具象为可抓取（Sp01Piece + BoxCollider 走既有指针拖拽）、可复制、
//    可直观调 FOV 的空间实体，一键走入该机位/副本视点取景器，退出回沙盘。
// 3) 空间直观删除与保护：选中非锁定临时道具可快捷删除并撤销；锁定主体/对象自动拒绝并提示。

using System.Collections.Generic;
using ShotField.RuntimeUI;
using ShotField.SP01.Harness;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace ShotField.SP01.V5
{
    public sealed class V5ViewpointCamera : MonoBehaviour
    {
        public string cameraId = "A";
        public float fovDeg = 52f;
        public bool isCopy;
        public string displayName = "视点 A";

        V5StudioShellBridge m_Shell;
        Sp01Piece m_Piece;
        Transform m_Tag;
        TextMeshPro m_TagLabel;

        public Sp01Piece Piece => m_Piece != null ? m_Piece : (m_Piece = GetComponent<Sp01Piece>());
        public string PieceId => Piece != null ? Piece.pieceId : "";
        public Transform Tag => m_Tag;

        public static V5ViewpointCamera Create(Transform stage, string camId, bool copy, Vector3 basePos,
            float yawDeg, float fovDeg, V5StudioShellBridge shell)
        {
            var go = new GameObject("V5视点_" + camId);
            if (stage != null) go.transform.SetParent(stage, false);
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.055f, 0f);
            box.size = new Vector3(0.16f, 0.12f, 0.18f);
            var piece = go.AddComponent<Sp01Piece>();
            piece.pieceId = "user.prop.vp_" + camId + "_" + System.Guid.NewGuid().ToString("N").Substring(0, 6);
            var vp = go.AddComponent<V5ViewpointCamera>();
            vp.m_Shell = shell;
            vp.cameraId = camId;
            vp.isCopy = copy;
            vp.fovDeg = Mathf.Clamp(fovDeg, 18f, 90f);
            vp.displayName = (copy ? "视点 " : "视点 ") + camId;
            // 复用既有摄影机机身拼装（显式初始化方法，不在 Awake 中创建任何对象）。
            var visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform, false);
            visual.transform.localScale = Vector3.one * 1.55f;
            Sp01CameraItem.BuildBody(visual.transform, 0);
            foreach (var col in visual.GetComponentsInChildren<Collider>(true)) if (col != null) col.enabled = false;
            Color bodyColor = copy ? new Color(0.55f, 0.70f, 0.86f, 1f)
                : (camId == "A" ? new Color(0.86f, 0.75f, 0.50f, 1f) : new Color(0.58f, 0.70f, 0.86f, 1f));
            foreach (var r in visual.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r == null) continue;
                r.sharedMaterial = Sp01RailGfx.BlockMaterial(r.name == "Lens"
                    ? new Color(0.08f, 0.09f, 0.10f, 1f) : bodyColor);
            }
            var baseDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseDisc.name = "BaseDisc";
            baseDisc.transform.SetParent(go.transform, false);
            baseDisc.transform.localScale = new Vector3(0.19f, 0.006f, 0.19f);
            baseDisc.transform.localPosition = new Vector3(0f, 0.006f, 0f);
            var baseCol = baseDisc.GetComponent<Collider>();
            if (baseCol != null) baseCol.enabled = false;
            var baseMr = baseDisc.GetComponent<MeshRenderer>();
            if (baseMr != null) baseMr.sharedMaterial = Sp01RailGfx.BlockMaterial(bodyColor);

            var tag = V5SpatialKit.CreateCard(go.transform, "Tag", "", new Vector2(0.24f, 0.055f),
                V5SpatialKit.CardDark, false, SpatialUiKit.CornerControl);
            tag.localPosition = new Vector3(0f, 0.155f, 0f);
            var lab = V5SpatialKit.AddLabel(tag, "Label", vp.displayName + (V5ProductExperience.IsProMode ? " · FOV " : " · 视角 ") + vp.fovDeg.ToString("0") + "°",
                0.22f, 0.040f, 28f, V5SpatialKit.GoldSoft, TextAlignmentOptions.Center, 0f, 0f);
            vp.m_Tag = tag;
            vp.m_TagLabel = lab != null ? lab.GetComponentInChildren<TextMeshPro>(true) : null;
            V5SpatialKit.SetLayer(tag.gameObject, 5);
            Vector3 world = Sp01EntityRegistry.FromBase(basePos);
            go.transform.position = world;
            var stageRot = stage != null ? stage.rotation : Quaternion.identity;
            go.transform.rotation = stageRot * Quaternion.Euler(0f, yawDeg, 0f);
            return vp;
        }

        public void SetFov(float value)
        {
            fovDeg = Mathf.Clamp(value, 18f, 90f);
            if (m_TagLabel != null)
                m_TagLabel.text = displayName + (V5ProductExperience.IsProMode ? " · FOV " : " · 视角 ") + fovDeg.ToString("0") + "°";
        }

        public void SetActiveTint(bool active)
        {
            if (m_Tag != null) V5SpatialKit.SetCardColor(m_Tag, active ? V5SpatialKit.CardSelected : V5SpatialKit.CardDark);
        }

        public Vector3 CameraPosePosition() => transform.position + transform.up * 0.085f;

        void LateUpdate()
        {
            if (m_Tag == null) return;
            if (m_TagLabel != null)
            {
                string want = displayName + (V5ProductExperience.IsProMode ? " · FOV " : " · 视角 ") + fovDeg.ToString("0") + "°";
                if (m_TagLabel.text != want) m_TagLabel.text = want;
            }
            var cam = Camera.main;
            if (cam == null) return;
            m_Tag.rotation = Quaternion.LookRotation(m_Tag.position - cam.transform.position, Vector3.up);
        }
    }

    public sealed class V5WristMenuAndViewpoint : MonoBehaviour
    {
        const float kWristW = 0.285f;
        const float kWristH = 0.175f;
        const float kCtxW = 0.44f;
        const float kCtxH = 0.24f;

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_WristCard, m_CtxCard;
        TextMeshPro m_SnapLabel, m_ScaleLabel, m_CanvasLabel, m_AiLabel, m_SaveLabel, m_UndoLabel;
        TextMeshPro m_CtxTitle, m_CtxFov;
        Transform m_CtxFovMinus, m_CtxFovPlus;
        bool m_Built;
        bool m_Visible;
        Transform m_Stage;
        readonly List<V5ViewpointCamera> m_Viewpoints = new List<V5ViewpointCamera>();
        V5ViewpointCamera m_ActiveViewpoint;
        V5ViewpointCamera m_ViewFinderProp;
        float m_PrevMainFov = 45f;
        int m_CopySeq;

        public V5ViewpointCamera ActiveViewpoint => m_ActiveViewpoint;
        public V5ViewpointCamera ViewFinderProp => m_ViewFinderProp;
        public int ViewpointCount => m_Viewpoints.Count;
        public string LastNote { get; private set; } = "腕表：待运行";
        public Transform WristRoot => m_WristCard;
        public Transform ContextRoot => m_CtxCard;

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5WristMenuAndViewpoint]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;

            m_WristCard = V5SpatialKit.CreateCard(m_Root, "WristCard", "", new Vector2(kWristW, kWristH),
                new Color32(25, 28, 34, 247), false, SpatialUiKit.CornerCard);
            float bx = 0.070f, by = 0.052f, bw = 0.124f, bh = 0.043f;
            var snap = V5SpatialKit.AddChip(m_WristCard, "Btn_Snap", new Vector3(-bx, by, 0f),
                new Vector2(bw, bh), "磁吸·贴地", "ACT_V5_W_SNAP");
            var scale = V5SpatialKit.AddChip(m_WristCard, "Btn_Scale", new Vector3(bx, by, 0f),
                new Vector2(bw, bh), "1:1 片场", "ACT_V5_W_SCALE");
            var canvas = V5SpatialKit.AddChip(m_WristCard, "Btn_Canvas", new Vector3(-bx, 0f, 0f),
                new Vector2(bw, bh), "空间画布", "ACT_V5_W_CANVAS");
            var ai = V5SpatialKit.AddChip(m_WristCard, "Btn_Ai", new Vector3(bx, 0f, 0f),
                new Vector2(bw, bh), "AI 预演", "ACT_V5_W_AI", true);
            var save = V5SpatialKit.AddChip(m_WristCard, "Btn_Save", new Vector3(-bx, -by, 0f),
                new Vector2(bw, bh), "保存", "ACT_V5_W_SAVE");
            var undo = V5SpatialKit.AddChip(m_WristCard, "Btn_Undo", new Vector3(bx, -by, 0f),
                new Vector2(bw, bh), "撤销", "ACT_V5_W_UNDO");
            EnlargeCollider(snap); EnlargeCollider(scale); EnlargeCollider(canvas);
            EnlargeCollider(ai); EnlargeCollider(save); EnlargeCollider(undo);
            m_SnapLabel = V5SpatialKit.LabelOf(snap);
            m_ScaleLabel = V5SpatialKit.LabelOf(scale);
            m_CanvasLabel = V5SpatialKit.LabelOf(canvas);
            m_AiLabel = V5SpatialKit.LabelOf(ai);
            m_SaveLabel = V5SpatialKit.LabelOf(save);
            m_UndoLabel = V5SpatialKit.LabelOf(undo);
            V5SpatialKit.SetLayer(m_WristCard.gameObject, 5);

            m_CtxCard = V5SpatialKit.CreateCard(m_Root, "ViewpointCard", "", new Vector2(kCtxW, kCtxH),
                new Color32(25, 28, 34, 247), false, SpatialUiKit.CornerCard);
            m_CtxTitle = V5SpatialKit.AddLabel(m_CtxCard, "Title", "实体视点相机", kCtxW - 0.05f, 0.044f, 40f,
                V5SpatialKit.GoldSoft, TextAlignmentOptions.Left, 0f, 0.086f).GetComponentInChildren<TextMeshPro>(true);
            m_CtxFov = V5SpatialKit.AddLabel(m_CtxCard, "Fov", "FOV 52°", kCtxW - 0.05f, 0.030f, 27f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.046f).GetComponentInChildren<TextMeshPro>(true);
            m_CtxFovMinus = MakeCtxBtn("FovMinus", V5ProductExperience.IsProMode ? "FOV-" : "收窄", "ACT_V5_VP_FOV_MINUS", -0.128f, -0.008f);
            m_CtxFovPlus = MakeCtxBtn("FovPlus", V5ProductExperience.IsProMode ? "FOV+" : "拉宽", "ACT_V5_VP_FOV_PLUS", 0f, -0.008f);
            MakeCtxBtn("Copy", "复制", "ACT_V5_VP_COPY", 0.128f, -0.008f);
            MakeCtxBtn("Walk", "走入", "ACT_V5_VP_WALKIN", -0.128f, -0.068f, true);
            MakeCtxBtn("Delete", "删除", "ACT_V5_VP_DELETE", 0f, -0.068f);
            MakeCtxBtn("Close", "关闭", "ACT_V5_VP_CLOSE", 0.128f, -0.068f);
            V5SpatialKit.SetLayer(m_CtxCard.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_WristCard.gameObject.SetActive(false);
            m_CtxCard.gameObject.SetActive(false);
            m_Built = true;
        }

        static void EnlargeCollider(Transform chip, float factor = 1.06f)
        {
            if (chip == null) return;
            var bc = chip.GetComponent<BoxCollider>();
            if (bc == null) return;
            bc.size = new Vector3(bc.size.x * factor, bc.size.y * factor, bc.size.z);
        }

        Transform MakeCtxBtn(string name, string label, string id, float x, float y, bool primary = false)
        {
            return V5SpatialKit.AddChip(m_CtxCard, "Btn_" + name, new Vector3(x, y, 0f),
                new Vector2(0.125f, 0.048f), label, id, primary);
        }

        public void SetVisible(bool visible)
        {
            m_Visible = visible;
            if (!m_Built || m_Root == null) return;
            bool wrist = visible && m_Shell != null;
            if (m_WristCard != null && m_WristCard.gameObject.activeSelf != wrist)
                m_WristCard.gameObject.SetActive(wrist);
            bool ctx = visible && m_ActiveViewpoint != null && m_ActiveViewpoint.gameObject.activeInHierarchy;
            if (m_CtxCard != null && m_CtxCard.gameObject.activeSelf != ctx)
                m_CtxCard.gameObject.SetActive(ctx);
            if (!wrist && m_CtxCard != null) m_CtxCard.gameObject.SetActive(false);
        }

        public void OnProjectChanged()
        {
            m_Viewpoints.Clear();
            m_ActiveViewpoint = null;
            m_ViewFinderProp = null;
            m_Stage = null;
        }

        public void FocusViewpoint(V5ViewpointCamera vp)
        {
            if (vp == null) return;
            if (m_ActiveViewpoint != null && m_ActiveViewpoint != vp) m_ActiveViewpoint.SetActiveTint(false);
            m_ActiveViewpoint = vp;
            vp.SetActiveTint(true);
            RefreshCtx();
        }

        public void ClearActiveViewpoint()
        {
            if (m_ActiveViewpoint != null) m_ActiveViewpoint.SetActiveTint(false);
            m_ActiveViewpoint = null;
            if (m_CtxCard != null) m_CtxCard.gameObject.SetActive(false);
        }

        void EnsureViewpoints()
        {
            var stage = Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null;
            if (stage == null || Sp01Projects.Home) return;
            bool need = stage != m_Stage || m_Viewpoints.Count == 0;
            if (!need)
            {
                for (int i = 0; i < m_Viewpoints.Count; i++)
                    if (m_Viewpoints[i] == null || !m_Viewpoints[i].gameObject.activeInHierarchy) { need = true; break; }
            }
            if (!need) return;
            m_Viewpoints.RemoveAll(v => v == null);
            if (stage != m_Stage)
            {
                m_Stage = stage;
                m_Viewpoints.Clear();
                m_ActiveViewpoint = null;
            }
            if (m_Viewpoints.Count == 0)
            {
                float fovA = 52f, fovB = 52f;
                var rig = FindAnyObjectByType<Sp01ShotRig>();
                if (rig != null)
                {
                    if (rig.filmCamera != null) fovA = rig.filmCamera.fieldOfView;
                    fovB = fovA;
                }
                var a = V5ViewpointCamera.Create(stage, "A", false, new Vector3(-0.50f, 0.02f, -0.20f), 62f, fovA, m_Shell);
                var b = V5ViewpointCamera.Create(stage, "B", false, new Vector3(0.50f, 0.02f, -0.20f), -62f, fovB, m_Shell);
                m_Viewpoints.Add(a);
                m_Viewpoints.Add(b);
            }
        }

        public string HandleCommand(string cmd)
        {
            if (!m_Built) return "腕表：未就绪";
            switch (cmd)
            {
                case "ACT_V5_W_SNAP":
                    var next = (V5SnapLevel)(((int)m_Shell.SnapMode + 1) % 3);
                    m_Shell.SetSnapMode(next);
                    if (m_Shell.Inspector != null && m_Shell.Inspector.Target != null)
                        m_Shell.Inspector.Target.ApplySnap(next);
                    LastNote = "腕表：磁吸 → " + SnapLabel(next);
                    break;
                case "ACT_V5_W_SCALE": LastNote = ToggleSite(); break;
                case "ACT_V5_W_CANVAS":
                    m_Shell.ToggleCanvas();
                    LastNote = m_Shell.CanvasOpen ? "腕表：空间画布已展开" : "腕表：空间画布已收起";
                    break;
                case "ACT_V5_W_AI": LastNote = WristAi(); break;
                case "ACT_V5_W_SAVE": LastNote = SaveChain(); break;
                case "ACT_V5_W_UNDO": LastNote = m_Shell.UndoLastStep(); break;
                case "ACT_V5_VP_FOV_MINUS": LastNote = ChangeFov(-4f); break;
                case "ACT_V5_VP_FOV_PLUS": LastNote = ChangeFov(4f); break;
                case "ACT_V5_VP_COPY": LastNote = CopyViewpoint(); break;
                case "ACT_V5_VP_WALKIN": LastNote = EnterViewfinder(); break;
                case "ACT_V5_VP_DELETE": LastNote = DeleteActiveViewpoint(); break;
                case "ACT_V5_VP_CLOSE":
                    ClearActiveViewpoint();
                    LastNote = "视点相机：已收起";
                    break;
                case "ACT_V5_DELETE": LastNote = DeleteSelected(); break;
                default: LastNote = "腕表：未知命令 " + cmd; break;
            }
            if (m_Shell != null && m_Shell.Inspector != null && m_Shell.Inspector.Visible) m_Shell.Inspector.Refresh();
            RefreshCtx();
            return LastNote;
        }

        static string SnapLabel(V5SnapLevel mode)
        {
            if (mode == V5SnapLevel.Grid) return "网格";
            if (mode == V5SnapLevel.Surface) return "贴面";
            return "贴地";
        }

        string ToggleSite()
        {
            var site = FindAnyObjectByType<Sp01OnSite>();
            if (site == null) return "腕表：片场控制器未就绪";
            if (site.Inside)
            {
                site.Exit();
                return "腕表：已回到 1:20 沙盘";
            }
            bool ok = site.Enter();
            return ok ? "腕表：已进入 1:1 片场" : "腕表：进入 1:1 失败";
        }

        string WristAi()
        {
            var kernel = V5HarnessKernel.Shared;
            var tl = kernel.GetTimeline(m_Shell.ActiveProjectId());
            bool humanProtected = false;
            if (tl != null && tl.VideoTrack != null)
                for (int i = 0; i < tl.VideoTrack.clips.Count; i++)
                    if (tl.VideoTrack.clips[i].humanEdited || tl.VideoTrack.clips[i].locked) humanProtected = true;
            if (humanProtected)
            {
                if (m_Shell.TimelinePanel != null) m_Shell.TimelinePanel.Open();
                return "AI 预演：已打开人工精剪稿（保护手改，不覆盖）";
            }
            m_Shell.RunAiOneSentence();
            if (m_Shell.TimelinePanel != null)
            {
                string r = m_Shell.TimelinePanel.OneClickAutoCut("Balanced");
                return "AI 预演：" + r;
            }
            return m_Shell.LastNote;
        }

        string SaveChain()
        {
            var dir = FindAnyObjectByType<Sp01TakeDirector>();
            string msg = dir != null ? dir.SaveBoth() : "无导演链";
            string scene = Sp01ProjectDocument.SaveFromScene();
            return "保存：" + msg + (string.IsNullOrEmpty(scene) ? "" : " · 场景已保存");
        }

        string ChangeFov(float delta)
        {
            EnsureViewpoints();
            if (m_ActiveViewpoint == null) m_ActiveViewpoint = m_Viewpoints.Count > 0 ? m_Viewpoints[0] : null;
            if (m_ActiveViewpoint == null) return "视点相机：道具未就绪";
            m_ActiveViewpoint.SetFov(m_ActiveViewpoint.fovDeg + delta);
            if (m_ViewFinderProp == m_ActiveViewpoint && Camera.main != null)
                Camera.main.fieldOfView = m_ActiveViewpoint.fovDeg;
            return "视点 " + m_ActiveViewpoint.cameraId + "：" + (V5ProductExperience.IsProMode ? "FOV " : "视角 ")
                   + m_ActiveViewpoint.fovDeg.ToString("0") + "°";
        }

        string CopyViewpoint()
        {
            EnsureViewpoints();
            var src = m_ActiveViewpoint != null ? m_ActiveViewpoint : (m_Viewpoints.Count > 0 ? m_Viewpoints[0] : null);
            var stage = m_Stage != null ? m_Stage : (Sp01Root.Instance != null ? Sp01Root.Instance.Stage : null);
            if (src == null || stage == null) return "视点相机：无可复制机位";
            m_CopySeq++;
            string id = "C" + m_CopySeq;
            Vector3 basePos = FindCopySpot(src);
            basePos.y = 0.02f;
            float yaw = src.transform.eulerAngles.y;
            var copy = V5ViewpointCamera.Create(stage, id, true, basePos, yaw, src.fovDeg, m_Shell);
            m_Viewpoints.Add(copy);
            m_Shell.PushUndo(copy.PieceId, () =>
            {
                if (copy != null) copy.gameObject.SetActive(false);
                if (m_ActiveViewpoint == copy) ClearActiveViewpoint();
            });
            FocusViewpoint(copy);
            return "视点相机：已复制为 " + id + "（FOV " + copy.fovDeg.ToString("0") + "°）";
        }

        Vector3 FindCopySpot(V5ViewpointCamera src)
        {
            Vector2[] cands =
            {
                new Vector2(0f, 0.26f), new Vector2(-0.30f, 0.16f), new Vector2(0.30f, 0.16f),
                new Vector2(0f, -0.06f), new Vector2(-0.34f, -0.04f), new Vector2(0.34f, -0.04f)
            };
            Vector2 best = cands[0];
            float bestScore = -1f;
            for (int i = 0; i < cands.Length; i++)
            {
                float min = 9f;
                for (int j = 0; j < m_Viewpoints.Count; j++)
                {
                    var v = m_Viewpoints[j];
                    if (v == null) continue;
                    Vector3 bp = Sp01EntityRegistry.ToBase(v.transform.position);
                    min = Mathf.Min(min, Vector2.Distance(cands[i], new Vector2(bp.x, bp.z)));
                }
                if (min > bestScore) { bestScore = min; best = cands[i]; }
            }
            return new Vector3(best.x, 0.02f, best.y);
        }

        string EnterViewfinder()
        {
            EnsureViewpoints();
            var vp = m_ActiveViewpoint != null ? m_ActiveViewpoint : (m_Viewpoints.Count > 0 ? m_Viewpoints[0] : null);
            if (vp == null) return "走入视点：未选中视点相机";
            var site = FindAnyObjectByType<Sp01OnSite>();
            if (site == null) return "走入视点：片场控制器未就绪";
            if (!site.Inside && !site.Enter()) return "走入视点：进入 1:1 失败";
            var main = Camera.main;
            if (main != null) m_PrevMainFov = main.fieldOfView;
            var rig = FindAnyObjectByType<Sp01ShotRig>();
            if (!vp.isCopy && (vp.cameraId == "A" || vp.cameraId == "B") && rig != null)
            {
                rig.Cut(vp.cameraId, vp.cameraId == "B" ? rig.bDuration : 0f);
                if (main != null && rig.filmCamera != null)
                    main.transform.SetPositionAndRotation(rig.filmCamera.transform.position, rig.filmCamera.transform.rotation);
            }
            else if (main != null)
            {
                main.transform.SetPositionAndRotation(vp.CameraPosePosition(), vp.transform.rotation);
            }
            if (main != null) main.fieldOfView = vp.fovDeg;
            m_ViewFinderProp = vp;
            return "走入视点 " + vp.displayName + (V5ProductExperience.IsProMode ? " · FOV " : " · 视角 ")
                   + vp.fovDeg.ToString("0") + "°（回沙盘退出）";
        }

        public string DeleteSelected()
        {
            if (m_Shell == null) return "删除：未就绪";
            var piece = m_Shell.SelectedPiece;
            if (piece == null) return "删除：请先选中沙盘物体";
            var vp = piece.GetComponent<V5ViewpointCamera>();
            if (vp != null) { FocusViewpoint(vp); return DeleteActiveViewpoint(); }
            if (IsProtected(piece, out string why))
            {
                LastNote = "删除：拒绝删除 " + piece.gameObject.name + "（" + why + "）";
                return LastNote;
            }
            Vector3 pos = piece.transform.localPosition;
            Quaternion rot = piece.transform.localRotation;
            string name = piece.gameObject.name;
            piece.gameObject.SetActive(false);
            Sp01ProjectDocument.SaveFromScene();
            m_Shell.PushUndo(piece.pieceId, () =>
            {
                if (piece != null)
                {
                    piece.transform.localPosition = pos;
                    piece.transform.localRotation = rot;
                    piece.gameObject.SetActive(true);
                    Sp01ProjectDocument.SaveFromScene();
                }
                m_Shell.RefreshAfterMutation();
            });
            m_Shell.RefreshAfterMutation();
            LastNote = "删除：已移除 " + name + "（可一键撤销）";
            return LastNote;
        }

        bool IsProtected(Sp01Piece piece, out string why)
        {
            why = "";
            if (piece == null) return false;
            if (HarnessState.IsHostEntityLocked(piece.pieceId)) { why = "宿主锁定"; return true; }
            var pe = piece.GetComponent<V5ParametricEntity>();
            if (pe != null && pe.locked) { why = "参数体已锁定"; return true; }
            var wi = piece.GetComponent<Sp01WorldItem>();
            if (wi != null)
            {
                string proj = m_Shell != null ? m_Shell.ActiveProjectId() : V5HarnessKernel.Shared.ActiveProjectId();
                var list = V5HarnessKernel.Shared.Vault.ListProject(proj);
                for (int i = 0; i < list.Count; i++)
                {
                    var e = list[i];
                    if (e == null || !e.locked) continue;
                    if (!string.IsNullOrEmpty(e.sourceKey) && wi.Source == e.sourceKey)
                    { why = "主体已锁定：" + e.displayName; return true; }
                }
            }
            return false;
        }

        string DeleteActiveViewpoint()
        {
            var vp = m_ActiveViewpoint;
            if (vp == null) return "删除视点：未选中视点相机";
            if (!vp.isCopy)
            {
                LastNote = "删除：基础机位 A/B 受保护，可复制后删除副本";
                return LastNote;
            }
            vp.gameObject.SetActive(false);
            m_Viewpoints.Remove(vp);
            if (m_ActiveViewpoint == vp) ClearActiveViewpoint();
            m_Shell.PushUndo(vp.PieceId, () =>
            {
                if (vp != null)
                {
                    vp.gameObject.SetActive(true);
                    if (!m_Viewpoints.Contains(vp)) m_Viewpoints.Add(vp);
                    FocusViewpoint(vp);
                }
            });
            return "删除：已移除视点副本 " + vp.cameraId + "（可一键撤销）";
        }

        void RefreshCtx()
        {
            if (!m_Built) return;
            if (m_ActiveViewpoint == null)
            {
                if (m_CtxCard != null) m_CtxCard.gameObject.SetActive(false);
                return;
            }
            if (m_CtxTitle != null) m_CtxTitle.text = "实体视点 · " + m_ActiveViewpoint.cameraId + (m_ActiveViewpoint.isCopy ? "（副本）" : "");
            if (m_CtxFov != null)
                m_CtxFov.text = (V5ProductExperience.IsProMode ? "FOV " : "视角 ") + m_ActiveViewpoint.fovDeg.ToString("0") + "° · 可抓取 · 可复制";
            if (m_CtxFovMinus != null)
            {
                var l = V5SpatialKit.LabelOf(m_CtxFovMinus);
                if (l != null) l.text = V5ProductExperience.IsProMode ? "FOV-" : "收窄";
            }
            if (m_CtxFovPlus != null)
            {
                var l = V5SpatialKit.LabelOf(m_CtxFovPlus);
                if (l != null) l.text = V5ProductExperience.IsProMode ? "FOV+" : "拉宽";
            }
            if (m_CtxCard != null && m_Visible) m_CtxCard.gameObject.SetActive(true);
        }

        void Update()
        {
            if (!m_Built || m_Shell == null) return;
            EnsureViewpoints();
            var pointer = FindAnyObjectByType<Sp01PointerInput>();
            var cur = pointer != null ? pointer.Current : null;
            if (cur != null)
            {
                var vp = cur.GetComponent<V5ViewpointCamera>();
                if (vp != null) FocusViewpoint(vp);
            }
            var site = FindAnyObjectByType<Sp01OnSite>();
            bool modal = (m_Shell.TimelinePanel != null && m_Shell.TimelinePanel.IsOpen)
                || (m_Shell.RetakeFlow != null && m_Shell.RetakeFlow.IsOpen)
                || (m_Shell.Canvas != null && m_Shell.Canvas.IsOpen && m_Shell.TimelinePanel != null && m_Shell.TimelinePanel.IsOpen);
            for (int i = 0; i < m_Viewpoints.Count; i++)
            {
                var vp = m_Viewpoints[i];
                if (vp == null || vp.Tag == null) continue;
                bool showTag = m_Visible && !modal && vp.gameObject.activeInHierarchy
                    && (m_ActiveViewpoint == null ? !V5ProductExperience.IsProMode : vp == m_ActiveViewpoint);
                if (vp.Tag.gameObject.activeSelf != showTag) vp.Tag.gameObject.SetActive(showTag);
            }
            if (m_ViewFinderProp != null && (site == null || !site.Inside))
            {
                if (Camera.main != null) Camera.main.fieldOfView = m_PrevMainFov;
                m_ViewFinderProp = null;
            }
            if (m_SnapLabel != null && m_Shell != null) m_SnapLabel.text = "磁吸·" + SnapLabel(m_Shell.SnapMode);
            if (m_ScaleLabel != null) m_ScaleLabel.text = (site != null && site.Inside) ? "回沙盘" : "1:1 片场";
            if (m_CanvasLabel != null) m_CanvasLabel.text = m_Shell.CanvasOpen ? "收起画布" : "空间画布";
            if (m_AiLabel != null) m_AiLabel.text = "AI 预演";
            if (m_ActiveViewpoint != null && (m_ActiveViewpoint.gameObject == null || !m_ActiveViewpoint.gameObject.activeInHierarchy))
                ClearActiveViewpoint();
            if (m_CtxCard != null && m_CtxCard.gameObject.activeSelf && m_ActiveViewpoint != null)
            {
                RefreshCtx();
                LayoutCtx();
            }
            if (m_WristCard != null && m_WristCard.gameObject.activeSelf) LayoutWrist();
        }

        void LayoutWrist()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 pos;
            Quaternion rot;
            bool hand = TryLeftHandPose(out Vector3 handPos, out Quaternion handRot);
            if (hand && Application.isMobilePlatform)
            {
                pos = handPos + handRot * new Vector3(0.02f, 0.05f, 0.06f);
                rot = Quaternion.LookRotation(pos - cam.transform.position, Vector3.up);
            }
            else
            {
                Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
                pos = basis.position + basis.forward * 0.86f + basis.right * 0.33f - basis.up * 0.10f;
                if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
                rot = Quaternion.LookRotation(pos - basis.position, basis.up);
            }
            m_WristCard.position = Vector3.Lerp(m_WristCard.position, pos, 0.45f);
            m_WristCard.rotation = Quaternion.Slerp(m_WristCard.rotation, rot, 0.45f);
            m_WristCard.localScale = Vector3.one;
        }

        void LayoutCtx()
        {
            var cam = Camera.main;
            if (cam == null || m_ActiveViewpoint == null) return;
            Transform basis = Application.isMobilePlatform ? (V5SpatialKit.Head(cam) ?? cam.transform) : cam.transform;
            Vector3 pos = basis.position + basis.forward * 1.05f + basis.right * 0.34f + basis.up * 0.16f;
            if (Application.isMobilePlatform) pos = Sp01UiAnchor.Clamp(pos, 0.10f);
            m_CtxCard.position = pos;
            m_CtxCard.rotation = Quaternion.LookRotation(pos - basis.position, basis.up);
            m_CtxCard.localScale = Vector3.one * 0.92f;
        }

        static bool TryLeftHandPose(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero;
            rot = Quaternion.identity;
            var dev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (!dev.isValid) return false;
            return dev.TryGetFeatureValue(CommonUsages.devicePosition, out pos)
                && dev.TryGetFeatureValue(CommonUsages.deviceRotation, out rot);
        }
    }
}
