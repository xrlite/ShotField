// 对象上下文层：选中沙盘里的演员/摄影机/道具后，在它头上浮一小片只属于它的工具。
// 不做常驻标签（世界是界面），标签只在被选中时出现，且落在对象上方不压住它。
// 为什么动作只有三个：吸附在对象上的工具要能一眼读完，复杂编辑仍然回到专业工作台。
// 边界：只看不写权威项目状态；三个动作全部走 Sp01SpatialChannel.HandleActionTap 同一条业务链。
using TMPro;
using UnityEngine;
using UnityEngine.XR;
using ShotField.RuntimeUI;
namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed class Sp01ObjectContext : MonoBehaviour
    {
        public Sp01Piece Bound { get; private set; }
        public bool Visible { get; private set; }
        public string LastNote { get; private set; } = "idle";
        const float kBtnW = 0.075f, kBtnH = 0.032f, kGap = 0.006f;
        // 三类对象三套动作：摄影机给取景，表演者给走位端点，景物给显隐；换对象只换文案与 pieceId。
        static readonly string[][] k_SlotIds =
        {
            new[] { "ACT_CUTA", "ACT_CUTB", "ACT_SHOT_HIDE", "ACT_CTX_CLOSE", "ACT_CTX_LOCK" },
            new[] { "ACT_CAST_PATH_FROM", "ACT_CAST_PATH_TO", "ACT_SHOT_HIDE", "ACT_CTX_CLOSE", "ACT_CTX_LOCK" },
            new[] { "ACT_CTX_ISOLATE", "ACT_CTX_SHOWALL", "ACT_SHOT_HIDE", "ACT_CTX_CLOSE", "ACT_CTX_LOCK" }
        };
        static readonly string[][] k_SlotText =
        {
            new[] { "取景A", "取景B", "不进镜头", "关闭", "锁定" },
            new[] { "设为起点", "设为终点", "不进镜头", "关闭", "锁定" },
            new[] { "只看它", "都显示", "不进镜头", "关闭", "锁定" }
        };
        Sp01PointerInput m_Pointer;
        Transform m_Root;
        Transform m_Head;
        TextMeshPro m_Title;
        Sp01Piece[] m_Btns;
        TextMeshPro[] m_Txt;
        Transform m_Link;
        bool m_HandHeld;
        bool m_CycleHeld;
        // 自己兜底建一次：这个组件是运行时挂上去的，不能指望调用方一定记得调 Build。
        void Awake() { if (m_Root == null) Build(null, null); }
        public void Build(Transform parent, Transform head)
        {
            if (m_Root != null) return;
            m_Head = head;
            var root = new GameObject("[Sp01ObjectContext]");
            if (parent != null) root.transform.SetParent(parent, false);
            m_Root = root.transform;
            // 纵向四行：对象名 + 三个动作。横排在这个尺度下按钮会被板边裁掉，纵排每行都能落进板内。
            // 尺寸按「贴脸 0.85 m」定：卡片离眼睛的距离由 LateUpdate 固定，不随沙盘尺度缩放。
            float w = 0.280f;
            float rowH = 0.036f;
            float gap = 0.007f;
            // 标题 + 五个动作（第五个是「锁定」：导演确认过的东西 AI 不许动）。
            float h = rowH * 6f + gap * 5f + 0.018f;
            Sp01RailGfx.Plate("Plate", m_Root, new Vector2(w, h), SpatialUiKit.Window, 0.002f, SpatialUiKit.CornerCard);
            float yTop = h * 0.5f - 0.009f - rowH * 0.5f;
            m_Btns = new Sp01Piece[5];
            m_Txt = new TextMeshPro[5];
            for (int i = 0; i < 6; i++)
            {
                float y = yTop - i * (rowH + gap);
                if (i == 0)
                {
                    var titleGo = new GameObject("Title");
                    titleGo.transform.SetParent(m_Root, false);
                    titleGo.transform.localPosition = new Vector3(0f, y, -0.003f);
                    Sp01RailGfx.Label(titleGo.transform, "", w - 0.024f, 0.100f, 15f, SpatialUiKit.TextSecondary);
                    m_Title = titleGo.GetComponentInChildren<TextMeshPro>();
                }
                else
                {
                    int idx = i - 1;
                    var btn = Sp01RailGfx.Chip(m_Root, "Btn_" + idx, new Vector3(0f, y, 0f),
                        new Vector2(w - 0.018f, rowH), k_SlotText[2][idx], k_SlotIds[2][idx],
                        Sp01RailGfx.Role.Caption);
                    m_Btns[idx] = btn.GetComponent<Sp01Piece>();
                    m_Txt[idx] = btn.GetComponentInChildren<TextMeshPro>(true);
                }
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
            root.SetActive(false);
        }
        public void Show(Sp01Piece piece)
        {
            if (m_Root == null) return;
            bool wasVisible = Visible;
            bool wasActive = m_Root.gameObject.activeSelf;
            var prev = Bound;
            Bound = piece;
            Visible = piece != null;
            m_Root.gameObject.SetActive(Visible);
            if (piece == null) { LastNote = "ctx:none"; return; }
            int kind = KindOf(piece);
            if (m_Title != null) m_Title.text = k_KindName[kind] + " · " + DisplayName(piece);
            if (m_Btns != null)
            {
                for (int i = 0; i < m_Btns.Length; i++)
                {
                    if (m_Btns[i] != null) m_Btns[i].pieceId = k_SlotIds[kind][i];
                    if (m_Txt != null && m_Txt[i] != null) m_Txt[i].text = k_SlotText[kind][i];
                }
            }
            if (!wasVisible || !wasActive || prev != piece) PlaceContext(true);
            LastNote = "ctx:" + k_KindName[kind] + "/" + piece.pieceId;
        }
        static readonly string[] k_KindName = { "摄影机", "表演者", "景物" };
        // 0 摄影机 / 1 表演者 / 2 景物。只按名字、pieceId 与语义标记判定，不碰任何项目状态。
        static int KindOf(Sp01Piece p)
        {
            var id = p.pieceId ?? "";
            var n = p.gameObject.name;
            if (id.StartsWith("CAM") || n.Contains("Cam") || n.Contains("camera") || p.GetComponent<Sp01CameraItem>() != null) return 0;
            if (id.StartsWith("user.actor.") || (p.TryGetComponent<Sp01WorldItem>(out var wi) && wi.Actor)) return 1;
            // 演员优先按语义标记判：写实演员叫 LinMo / Zhou / SanitationWorker，名字里没有 actor / Cast，
            // 2026-12-13 实测它们全落进「景物」，拿不到走位工具。
            var marker = p.GetComponent<ShotField.Core.SemanticMarker>();
            if (marker != null &&
                (marker.kind == ShotField.Core.SemanticMarker.Kind.ActorPrimary ||
                 marker.kind == ShotField.Core.SemanticMarker.Kind.ActorSecondary)) return 1;
            if (n.Contains("actor") || n.Contains("Actor") || n.Contains("figure")
                || n.Contains("Cast") || n.Contains("Character")) return 1;
            return 2;
        }
        public void Close() { Show(null); }
        /// <summary>巡回选中：没有手追时用键位/手柄逐个体检对象，选中即出上下文工具。</summary>
        public void Cycle()
        {
            var all = Object.FindObjectsByType<Sp01Piece>();
            int start = 0;
            for (int i = 0; i < all.Length; i++) if (all[i] == Bound) { start = i + 1; break; }
            for (int k = 0; k < all.Length; k++)
            {
                var p = all[(start + k) % all.Length];
                if (p == null || p.pieceId == null) continue;
                if (p.pieceId.StartsWith("ACT_")) continue;
                Show(p);
                return;
            }
        }
        static string DisplayName(Sp01Piece p)
        {
            var n = p.gameObject.name;
            return !string.IsNullOrEmpty(n) ? n : p.pieceId;
        }
        Sp01EditDesk m_Desk;
        Sp01OnSite m_Site;
        Sp01AssetPanel m_Assets;
        void Update()
        {
            if (m_Desk == null) m_Desk = FindAnyObjectByType<Sp01EditDesk>();
            if (m_Site == null) m_Site = FindAnyObjectByType<Sp01OnSite>();
            if (m_Assets == null) m_Assets = FindAnyObjectByType<Sp01AssetPanel>();
            bool block = Sp01ToolRail.Recording || Sp01Session.Replaying || Sp01ExportBridge.FilmBusy
                      || Sp01Session.Layout == Sp01WorkspaceHost.Mode.Camera
                      || (m_Desk != null && m_Desk.IsOpen) || (m_Site != null && m_Site.Inside)
                      || (m_Assets != null && m_Assets.Requested);
            if (block) { if (m_Root) m_Root.gameObject.SetActive(false); return; }
            if (Visible && !Bound) Show(null);
            // 机位机身不弹这张卡：它的工具是头顶气泡（调机位 / 左转 / 右转）与机位页，
            // 这张卡按「贴脸 0.95 m + 右移」摆，选中靠边的机身时会被屏幕边裁掉一半。
            if (Visible && Bound != null && Bound.GetComponent<Sp01CamBody>() != null) Show(null);
            if (Visible && m_Root && !m_Root.gameObject.activeSelf) m_Root.gameObject.SetActive(true);
            // 锁定键的文案跟着宿主锁状态走：锁住写「已锁」，AI 改不动它。
            if (Visible && Bound != null && m_Txt != null && m_Txt.Length > 4 && m_Txt[4] != null)
            {
                bool locked = Harness.HarnessState.IsHostEntityLocked(Bound.pieceId) ||
                              Harness.HarnessState.IsHostCameraLocked(Bound.pieceId);
                string want = locked ? "已锁·AI不可改" : "锁定";
                if (m_Txt[4].text != want) m_Txt[4].text = want;
            }
            // 手柄 primaryButton 换腕位档，无手追踪时这就是「手柄替代入口」（施工令 05A）。
            var rail = GetComponent<Sp01ToolRail>();
            bool down = false;
            var hand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (hand.isValid) hand.TryGetFeatureValue(CommonUsages.primaryButton, out down);
            if (down && !m_HandHeld && rail != null) rail.ToggleWrist();
            m_HandHeld = down;
            bool cycle = false;
            if (hand.isValid) hand.TryGetFeatureValue(CommonUsages.secondaryButton, out cycle);
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if ((cycle && !m_CycleHeld) || (kb != null && kb.cKey.wasPressedThisFrame)) Cycle();
            m_CycleHeld = cycle;
            var pointer = m_Pointer != null ? m_Pointer : (m_Pointer = FindAnyObjectByType<Sp01PointerInput>());
            var cur = pointer != null ? pointer.Current : null;
            if (cur != null && cur != Bound && cur.pieceId?.StartsWith("ACT_") != true
                && cur.GetComponent<Sp01CamBody>() == null) Show(cur);
        }
        void LateUpdate()
        {
            if (!Visible || m_Root == null || Bound == null) return;
            PlaceContext(false);
        }

        void PlaceContext(bool snap)
        {
            var cam = m_Head != null ? m_Head : (Camera.main != null ? Camera.main.transform : null);
            if (cam == null) return;
            // 锚点仍在对象头顶，但卡片放在离眼睛固定的距离上。
            // 2026-12-13 实测：卡片按世界尺寸贴在沙盘演员（0.18 m 高）头上时，字只有约 0.28°，
            // 远低于 0.92° 的可读下限，整张卡在暗场景里根本读不出来。贴脸固定距离后字号回到 1.0°。
            var anchor = Bound.transform.position + Vector3.up * (Lift(Bound) + 0.04f);
            var dir = anchor - cam.position;
            if (dir.sqrMagnitude < 1e-5f) return;
            // 卡片中心比锚点再抬高半个卡高，下缘正好落在对象头顶，不压住对象本身；并限制不超出视角顶边。
            var want = cam.position + dir.normalized * 0.95f + cam.right * 0.22f + cam.up * 0.04f;
            var offset = want - (cam.position + cam.forward * 0.95f);
            float upProj = Vector3.Dot(offset, cam.up);
            if (upProj > 0.22f) want -= cam.up * (upProj - 0.22f);
            else if (upProj < -0.14f) want -= cam.up * (upProj + 0.14f);
            var rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            var targetScale = Vector3.one * 0.72f;
            if (snap)
            {
                m_Root.SetPositionAndRotation(want, rot);
                m_Root.localScale = targetScale;
                Physics.SyncTransforms();
                return;
            }
            m_Root.position = Vector3.Lerp(m_Root.position, want, 0.35f);
            // 图元与文字都画在 -Z 面：+Z 必须背对相机，否则整张卡的字是镜像的。
            m_Root.rotation = Quaternion.Slerp(m_Root.rotation, rot, 0.35f);
            m_Root.localScale = Vector3.Lerp(m_Root.localScale, targetScale, 0.25f);
        }
        static float Lift(Sp01Piece p)
        {
            var r = p.GetComponentInChildren<Renderer>();
            if (r != null && r.bounds.size.y > 0.01f) return Mathf.Min(0.45f, r.bounds.size.y);
            var s = p.transform.lossyScale;
            return Mathf.Clamp(s.y * 0.16f, 0.05f, 0.30f);
        }
    }
}