// V5 手边参数化建模属性卡（ShapesXR 式）：选中沙盘物体时在其侧上方弹出暗色玻璃轻卡，
// 用一根柔和金引线连回物体；直接调用 V5ParametricEntity / V5ParametricMeshCore / V5HarnessKernel：
// 调倒角、挤出、尺寸、线性阵列、镜像，切三级磁吸（网格/贴地/贴面），从主体库色板一键换色，
// 锁定防 AI 误改，一键撤销。所有修改都压入 Harness 统一撤销栈。

using System.Collections.Generic;
using ShotField.RuntimeUI;
using TMPro;
using UnityEngine;

namespace ShotField.SP01.V5
{
    public sealed class V5ObjectInspectorCard : MonoBehaviour
    {
        const float kW = 0.46f;
        const float kH = 0.642f;
        const float kBh = 0.056f;

        V5StudioShellBridge m_Shell;
        Transform m_Root, m_Card, m_Context, m_CastActions, m_PropActions, m_IslandActions, m_Grab, m_Pass;
        V5PhysicalPropInteract m_Prop;
        TextMeshPro m_ContextTitle;
        V5SpatialLine m_Leader;
        Transform m_BtnBevel, m_BtnExtrude, m_BtnSize, m_BtnArray, m_BtnMirror, m_BtnLock;
        Transform m_BtnUndo, m_BtnClose;
        readonly Transform[] m_SnapBtns = new Transform[3];
        readonly Transform[] m_Swatches = new Transform[4];
        readonly TextMeshPro[] m_SwatchLabels = new TextMeshPro[4];
        readonly string[] m_Palette = new string[4];
        TextMeshPro m_Title, m_Info, m_PaletteLabel;
        bool m_Built;
        Sp01Piece m_BoundPiece;
        V5ParametricEntity m_Target;

        public bool Visible { get; private set; }
        public string LastNote { get; private set; } = "属性卡：待运行";
        public Sp01Piece BoundPiece => m_BoundPiece;
        public V5ParametricEntity Target => m_Target;
        public Transform CardRoot => m_Context && m_Context.gameObject.activeSelf ? m_Context : m_Card;

        public void Build(V5StudioShellBridge shell)
        {
            if (m_Built) return;
            m_Shell = shell;
            var rootGo = new GameObject("[V5ObjectInspectorCard]");
            rootGo.transform.SetParent(transform, false);
            m_Root = rootGo.transform;
            m_Card = V5SpatialKit.CreateCard(m_Root, "Card", "", new Vector2(kW, kH),
                V5SpatialKit.CardDark, false, SpatialUiKit.CornerCard);
            m_Title = V5SpatialKit.AddLabel(m_Card, "Title", "手边建模", kW - 0.06f, 0.066f, 58f,
                SpatialUiKit.TextPrimary, TextAlignmentOptions.Left, 0f, 0.246f).GetComponentInChildren<TextMeshPro>(true);
            m_Info = V5SpatialKit.AddLabel(m_Card, "Info", "选中沙盘物体", kW - 0.06f, 0.042f, 32f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, 0.196f).GetComponentInChildren<TextMeshPro>(true);

            m_BtnBevel = MakeBtn("倒角", "ACT_V5_BEVEL", -0.106f, 0.128f, 0.202f, kBh);
            m_BtnExtrude = MakeBtn("挤出", "ACT_V5_EXTRUDE", 0.106f, 0.128f, 0.202f, kBh);
            m_BtnSize = MakeBtn("尺寸", "ACT_V5_SIZE", -0.106f, 0.062f, 0.202f, kBh);
            m_BtnArray = MakeBtn("阵列", "ACT_V5_ARRAY", 0.106f, 0.062f, 0.202f, kBh);
            m_BtnMirror = MakeBtn("镜像", "ACT_V5_MIRROR", -0.106f, -0.004f, 0.202f, kBh);
            m_BtnLock = MakeBtn("锁定实体", "ACT_V5_LOCK", 0.106f, -0.004f, 0.202f, kBh);

            m_SnapBtns[0] = MakeBtn("网格", "ACT_V5_SNAP_GRID", -0.140f, -0.074f, 0.132f, kBh);
            m_SnapBtns[1] = MakeBtn("贴地", "ACT_V5_SNAP_GROUND", 0f, -0.074f, 0.132f, kBh);
            m_SnapBtns[2] = MakeBtn("贴面", "ACT_V5_SNAP_SURFACE", 0.140f, -0.074f, 0.132f, kBh);

            m_PaletteLabel = V5SpatialKit.AddLabel(m_Card, "PaletteInfo", "色板 · 待选择", kW - 0.06f, 0.036f, 30f,
                V5SpatialKit.TextSoft, TextAlignmentOptions.Left, 0f, -0.124f).GetComponentInChildren<TextMeshPro>(true);
            for (int i = 0; i < 4; i++)
            {
                float x = -0.154f + i * 0.103f;
                var sw = V5SpatialKit.CreateCard(m_Card, "Swatch_" + i, "ACT_V5_COLOR_" + i,
                    new Vector2(0.096f, kBh), V5SpatialKit.Gold, true, SpatialUiKit.CornerControl);
                sw.localPosition = new Vector3(x, -0.172f, -0.002f);
                m_Swatches[i] = sw;
                var lab = V5SpatialKit.AddLabel(sw, "Idx", (i + 1).ToString(), 0.074f, 0.032f, 26f,
                    SpatialUiKit.TextPrimary, TextAlignmentOptions.Center, 0f, 0f);
                m_SwatchLabels[i] = lab != null ? lab.GetComponentInChildren<TextMeshPro>(true) : null;
            }
            m_BtnUndo = MakeBtn("撤销", "ACT_V5_UNDO", -0.144f, -0.238f, 0.132f, kBh);
            MakeBtn("删除", "ACT_V5_DELETE", 0f, -0.238f, 0.132f, kBh);
            BuildContext();
            m_BtnClose = MakeBtn("关闭", "ACT_V5_INSP_CLOSE", 0.144f, -0.238f, 0.132f, kBh);

            m_Leader = V5SpatialKit.CreateLine(m_Root, "Leader", V5SpatialKit.GoldSoft, 0.003f);
            m_Leader.gameObject.SetActive(false);
            V5SpatialKit.SetLayer(m_Root.gameObject, 5);
            V5SpatialKit.EnsureDeviceRegistered(m_Root.gameObject);
            m_Context.gameObject.SetActive(false);
            m_Card.gameObject.SetActive(false);
            Visible = false;
            m_Built = true;
        }

        void BuildContext()
        {
            m_Context = V5SpatialKit.CreateCard(m_Root,"NearObject","",new Vector2(.388f,.306f),
                V5SpatialKit.CardDark,false);
            m_ContextTitle = V5SpatialKit.LabelOf(V5SpatialKit.AddLabel(m_Context,"Object","",.34f,.048f,
                29f,Color.white,TextAlignmentOptions.Center,0,.114f));
            Transform Action(Transform parent,string text,string cmd,float x,float y,float w=.163f) =>
                V5SpatialKit.AddChip(parent,cmd,new Vector3(x,y,-.005f),new Vector2(w,.06f),text,"ACT_V5_"+cmd);
            m_IslandActions = new GameObject("IslandActions").transform;
            m_IslandActions.SetParent(m_Context,false);
            Action(m_IslandActions,"换色","ATOLL_COLOR",-.089f,.048f);
            Action(m_IslandActions,"锁定 / 解锁","ATOLL_LOCK",.089f,.048f);
            Action(m_IslandActions,"移除","ATOLL_HIDE",-.089f,-.026f);
            Action(m_IslandActions,"撤销","UNDO",.089f,-.026f);
            m_CastActions = new GameObject("CastActions").transform;
            m_CastActions.SetParent(m_Context,false);
            Action(m_CastActions,"换内置人物","SWAP_BUILTIN",-.089f,.048f);
            Action(m_CastActions,"换 GLB","SWAP_CHAR",.089f,.048f);
            Action(m_CastActions,"走位起点","ACT_FROM",-.089f,-.026f);
            Action(m_CastActions,"走位终点","ACT_TO",.089f,-.026f);
            m_PropActions = new GameObject("PropActions").transform;
            m_PropActions.SetParent(m_Context,false);
            m_Grab = Action(m_PropActions,"拿起","PROP_TOGGLE",-.089f,.048f);
            m_Pass = Action(m_PropActions,"传给","PROP_PASS",.089f,.048f);
            Action(m_PropActions,"撤回持物","PROP_UNDO",-.089f,-.026f);
            Action(m_PropActions,"建模","INSP_MODEL",.089f,-.026f);
            Action(m_Context,"表演","ACT_EDIT",-.089f,-.102f);
            Action(m_Context,"关闭","INSP_CLOSE",.089f,-.102f);
        }

        Transform MakeBtn(string label, string id, float x, float y, float w, float h)
        {
            return V5SpatialKit.AddChip(m_Card, "Btn_" + id, new Vector3(x, y, 0f), new Vector2(w, h), label, id);
        }

        public void Bind(Sp01Piece piece, V5ParametricEntity entity)
        {
            if (!m_Built) return;
            m_BoundPiece = piece;
            m_Target = entity;
            Visible = piece != null;
            bool cast = piece && Sp01EntityRegistry.Resolve(piece.pieceId)?.kind == Sp01EntityKind.Actor;
            bool island = piece && piece.pieceId != null && piece.pieceId.StartsWith(V5AtollJellyCase.Prefix);
            m_Prop = piece && !island && !cast && !entity ? V5PhysicalPropInteract.For(piece) : null;
            bool context = Visible && (cast || island || m_Prop);
            m_Context.gameObject.SetActive(context);
            m_Card.gameObject.SetActive(Visible && !context);
            if (context)
            {
                m_Shell.Motion?.RememberSelection(piece);
                m_ContextTitle.text = piece.name;
                m_CastActions.gameObject.SetActive(cast);
                m_PropActions.gameObject.SetActive(!cast && !island);
                m_IslandActions.gameObject.SetActive(island);
            }
            if (!Visible)
            {
                if (m_Leader != null) m_Leader.gameObject.SetActive(false);
                return;
            }
            RefreshPalette();
            Refresh();
            LayoutNow();
        }

        public void BindEntity(V5ParametricEntity entity)
        {
            Bind(entity != null ? entity.Piece : null, entity);
        }

        public void Hide() => Bind(null, null);

        public void Refresh()
        {
            if (!m_Built || m_BoundPiece == null) return;
            if (m_Target == null && m_BoundPiece != null) m_Target = m_BoundPiece.GetComponent<V5ParametricEntity>();
            string name = m_BoundPiece != null ? m_BoundPiece.gameObject.name : "对象";
            SetText(m_Title, "手边建模 · " + V5SpatialKit.Shorten(name, 9));
            if (m_Target != null)
            {
                var spec = m_Target.spec;
                SetText(m_Info, V5ProductExperience.IsProMode
                    ? spec.primitive + " · " + m_Target.Summary() + " · " + m_Target.colorHex
                    : "外观可调 · " + m_Target.colorHex);
                SetText(V5SpatialKit.LabelOf(m_BtnBevel), "倒角 " + spec.bevel.ToString("0.###"));
                SetText(V5SpatialKit.LabelOf(m_BtnExtrude), "挤出 " + spec.extrude.ToString("0.##"));
                SetText(V5SpatialKit.LabelOf(m_BtnSize), "尺寸 x" + m_Target.ScaleFactor.ToString("0.##"));
                SetText(V5SpatialKit.LabelOf(m_BtnArray), "阵列 x" + spec.arrayCount);
                SetText(V5SpatialKit.LabelOf(m_BtnMirror), spec.mirror ? "镜像 开" : "镜像 关");
                SetText(V5SpatialKit.LabelOf(m_BtnLock), m_Target.locked ? "已锁" : "锁定");
                SetText(m_PaletteLabel, "色板 · " + m_Target.colorHex);
            }
            else
            {
                SetText(m_Info, "非参数体 · 点「倒角」自动转换");
                SetText(V5SpatialKit.LabelOf(m_BtnBevel), "倒角");
                SetText(V5SpatialKit.LabelOf(m_BtnExtrude), "挤出");
                SetText(V5SpatialKit.LabelOf(m_BtnSize), "尺寸");
                SetText(V5SpatialKit.LabelOf(m_BtnArray), "阵列");
                SetText(V5SpatialKit.LabelOf(m_BtnMirror), "镜像");
                SetText(V5SpatialKit.LabelOf(m_BtnLock), "锁定");
            }
            var mode = m_Shell != null ? m_Shell.SnapMode : V5SnapLevel.Ground;
            SetSnapSelected(m_SnapBtns[0], mode == V5SnapLevel.Grid);
            SetSnapSelected(m_SnapBtns[1], mode == V5SnapLevel.Ground);
            SetSnapSelected(m_SnapBtns[2], mode == V5SnapLevel.Surface);
        }

        public void RefreshPalette()
        {
            if (!m_Built) return;
            var list = new List<string>();
            if (m_Shell != null)
            {
                var kernel = V5HarnessKernel.Shared;
                var entries = kernel.Vault.ListProject(m_Shell.ActiveProjectId());
                for (int i = 0; i < entries.Count && list.Count < 4; i++)
                {
                    var e = entries[i];
                    if (e == null || e.paletteHex == null) continue;
                    for (int j = 0; j < e.paletteHex.Count && list.Count < 4; j++)
                    {
                        string hex = V5SubjectVault.NormalizeHex(e.paletteHex[j]);
                        if (!string.IsNullOrEmpty(hex) && !list.Contains(hex)) list.Add(hex);
                    }
                }
            }
            if (list.Count == 0)
            {
                list.Add("#E5B85C"); list.Add("#F0D08A"); list.Add("#A8A8B2"); list.Add("#F5F5F7");
            }
            for (int i = 0; i < 4; i++)
            {
                m_Palette[i] = i < list.Count ? list[i] : list[list.Count - 1];
                var c = V5SpatialKit.ParseColor(m_Palette[i], V5SpatialKit.Gold);
                if (m_Swatches[i] != null)
                {
                    V5SpatialKit.SetCardColor(m_Swatches[i], c);
                    float lum = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                    if (m_SwatchLabels[i] != null)
                        m_SwatchLabels[i].color = lum > 0.55f ? SpatialUiKit.SelectedAccent : SpatialUiKit.TextPrimary;
                }
            }
        }

        public string HandleCommand(string cmd)
        {
            if (cmd == "ACT_V5_INSP_CLOSE") { Hide(); LastNote = "属性卡：已关闭"; return LastNote; }
            if (m_BoundPiece == null || !Visible) { LastNote = "属性卡：先选中沙盘物体"; return LastNote; }
            if (cmd != null && cmd.StartsWith("ACT_V5_ATOLL_") && V5AtollJellyCase.Instance is { } island)
            {
                LastNote = island.Edit(m_BoundPiece,cmd);
                if (!m_BoundPiece.gameObject.activeSelf) Hide();
                return LastNote;
            }
            if (cmd == "ACT_V5_INSP_MODEL")
            {
                m_Context.gameObject.SetActive(false);
                m_Card.gameObject.SetActive(true);
                LayoutNow();
                return LastNote = "选择建模操作以创建参数体";
            }
            if (cmd == "ACT_V5_UNDO")
            {
                string detail = m_Shell != null ? m_Shell.UndoLastStep() : "撤销：未就绪";
                Refresh();
                LastNote = detail;
                return detail;
            }
            if (m_Target == null)
            {
                m_Target = m_Shell != null ? m_Shell.EnsureParametricFor(m_BoundPiece) : null;
                if (m_Target != null) { m_BoundPiece = m_Target.Piece; RefreshPalette(); Refresh(); }
            }
            if (m_Target == null) { LastNote = "建模：无法转换当前对象"; return LastNote; }
            switch (cmd)
            {
                case "ACT_V5_BEVEL": Mutate("倒角", () => m_Target.CycleBevel()); break;
                case "ACT_V5_EXTRUDE": Mutate("挤出", () => m_Target.CycleExtrude()); break;
                case "ACT_V5_SIZE": Mutate("尺寸", () => m_Target.CycleSize()); break;
                case "ACT_V5_ARRAY": Mutate("阵列", () => m_Target.CycleArray()); break;
                case "ACT_V5_MIRROR": Mutate("镜像", () => m_Target.ToggleMirror()); break;
                case "ACT_V5_SNAP_GRID": MutateSnap(V5SnapLevel.Grid, "贴地网格"); break;
                case "ACT_V5_SNAP_GROUND": MutateSnap(V5SnapLevel.Ground, "贴地"); break;
                case "ACT_V5_SNAP_SURFACE": MutateSnap(V5SnapLevel.Surface, "贴面吸附"); break;
                case "ACT_V5_LOCK":
                    m_Target.locked = !m_Target.locked;
                    Harness.HarnessState.SetHostEntityLock(m_Target.EntityId, m_Target.locked);
                    LastNote = "锁定：" + (m_Target.locked ? "已锁，AI 不可改" : "已解锁");
                    Refresh();
                    break;
                default:
                    if (cmd.StartsWith("ACT_V5_COLOR_") && int.TryParse(cmd.Substring("ACT_V5_COLOR_".Length), out int idx)
                        && idx >= 0 && idx < 4)
                    {
                        string hex = m_Palette[idx];
                        Mutate("换色", () => m_Target.ApplyColorHex(hex));
                        LastNote = "换色：" + hex;
                    }
                    else LastNote = "属性卡：未知操作 " + cmd;
                    break;
            }
            return LastNote;
        }

        void Mutate(string label, System.Action action)
        {
            var target = m_Target;
            var prevSpec = target.CloneSpec();
            string prevHex = target.colorHex;
            bool prevLock = target.locked;
            Vector3 prevPos = target.transform.localPosition;
            Quaternion prevRot = target.transform.localRotation;
            action();
            if (m_Shell != null)
            {
                m_Shell.PushUndo(target.EntityId, () =>
                {
                    if (target == null) return;
                    target.RestoreSnapshot(prevSpec, prevHex, prevLock);
                    target.transform.localPosition = prevPos;
                    target.transform.localRotation = prevRot;
                    Refresh();
                });
            }
            Refresh();
            LastNote = label + "：" + target.Summary();
        }

        void MutateSnap(V5SnapLevel mode, string label)
        {
            var target = m_Target;
            var prevSpec = target.CloneSpec();
            string prevHex = target.colorHex;
            bool prevLock = target.locked;
            Vector3 prevPos = target.transform.localPosition;
            Quaternion prevRot = target.transform.localRotation;
            target.ApplySnap(mode);
            if (m_Shell != null) m_Shell.SetSnapMode(mode);
            if (m_Shell != null)
            {
                m_Shell.PushUndo(target.EntityId, () =>
                {
                    if (target == null) return;
                    target.RestoreSnapshot(prevSpec, prevHex, prevLock);
                    target.transform.localPosition = prevPos;
                    target.transform.localRotation = prevRot;
                    Refresh();
                });
            }
            Refresh();
            LastNote = "磁吸：" + label;
        }

        static void SetText(TextMeshPro tmp, string text)
        {
            if (tmp != null && tmp.text != text) tmp.text = text;
        }

        static void SetSnapSelected(Transform chip, bool selected)
        {
            if (chip == null) return;
            var st = chip.GetComponent<Sp01ChipState>();
            if (st != null) st.selected = selected;
        }

        void LateUpdate()
        {
            if (!m_Built) return;
            // 时间轴/重拍/表演卡/语音/实验室/设置展开/清场时属性卡必须退场，避免残影热区挡住浮层按钮；
            // 弧面画布支持直接编辑实体，画布打开时属性卡仍可跟随选中物体显示。
            bool blocking = m_Shell != null && (
                m_Shell.ChromeCleared
                || (m_Shell.Motion != null && m_Shell.Motion.IsOpen)
                || (m_Shell.TimelinePanel != null && m_Shell.TimelinePanel.IsOpen)
                || (m_Shell.RetakeFlow != null && m_Shell.RetakeFlow.IsOpen)
                || (m_Shell.Voice != null && m_Shell.Voice.IsOpen)
                || (m_Shell.LabEntrances != null && m_Shell.LabEntrances.IsOpen)
                || (m_Shell.Experience != null && m_Shell.Experience.IsModalOpen));
            if (blocking && (Visible || m_Card.gameObject.activeSelf || m_Context.gameObject.activeSelf))
            {
                Hide();
                return;
            }
            // Capture isolation can restore the previous card after the selected object has changed.
            if (!Visible || !m_BoundPiece)
            {
                if (m_Card.gameObject.activeSelf || m_Context.gameObject.activeSelf || Visible) Hide();
                return;
            }
            LayoutNow();
        }

        void LayoutNow()
        {
            var cam = Camera.main;
            if (cam == null || m_BoundPiece == null) return;
            var head = V5SpatialKit.Head(cam);
            if (head == null) head = cam.transform;
            Vector3 eye = head.position;
            Vector3 anchor = AnchorOf(m_BoundPiece);
            var card = CardRoot;
            bool micro = card == m_Context;
            if (micro && m_Prop)
            {
                SetText(V5SpatialKit.LabelOf(m_Grab),m_Prop.Holder ? "放下" : "拿起");
                m_Pass.GetComponent<Sp01ChipState>().disabled = !m_Prop.Holder;
            }
            Vector3 pos = anchor + head.right * (micro ? .285f : .40f) + Vector3.up * .04f;
            pos = ClampCard(cam, pos);
            pos = Sp01UiAnchor.Clamp(pos, 0.12f);
            card.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye, Vector3.up));
            card.localScale = Vector3.one;
            if (m_Leader != null)
            {
                Vector3 from = card.TransformPoint(new Vector3(-.18f, micro ? -.135f : -.25f, -.01f));
                Vector3 to = anchor - Vector3.up * 0.02f;
                V5SpatialKit.SetLine(m_Leader, from, to);
                if (!m_Leader.gameObject.activeSelf) m_Leader.gameObject.SetActive(true);
            }
        }

        static Vector3 ClampCard(Camera cam, Vector3 world)
        {
            Vector3 vp = cam.WorldToViewportPoint(world);
            if (vp.z <= 0.01f) return world;
            float nx = Mathf.Clamp(vp.x, 0.24f, 0.82f);
            float ny = Mathf.Clamp(vp.y, 0.20f, 0.58f);
            if (Mathf.Abs(nx - vp.x) < 1e-4f && Mathf.Abs(ny - vp.y) < 1e-4f) return world;
            return cam.ViewportToWorldPoint(new Vector3(nx, ny, vp.z));
        }

        static Vector3 AnchorOf(Sp01Piece piece)
        {
            Bounds b = new Bounds(piece.transform.position, Vector3.one * 0.12f);
            var rs = piece.GetComponentsInChildren<Renderer>(false);
            bool any = false;
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b.center + Vector3.up * (b.extents.y * 0.85f + 0.05f);
        }
    }
}
