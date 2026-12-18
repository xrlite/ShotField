// 空间输入：触碰/指向一个物件 → 拖动 → 松手即放置并写盘。
//
// 通道：
//   A 触摸（模拟器与真机的空间触摸屏）：Input System EnhancedTouch。
//   B 鼠标（Editor / Play-to-PICO 预览）：同一套状态机，仅在没有触摸时启用。
//   两条通道走完全相同的 TryBegin / Drag / Drop，证据层级只差输入设备，不差代码路径。
//
// 边界：不生成物件（Sp01World 负责），不建 UI，不做旋转手势；只做「选中—平移—确认」。

using System.Collections.Generic;
using ShotField.Core;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;
#endif

namespace ShotField.SP01
{
    [DisallowMultipleComponent]
    public sealed partial class Sp01PointerInput : MonoBehaviour
    {
        [Tooltip("射线用的相机；留空取 Camera.main")]
        public Camera rayCamera;
        [Tooltip("射线最远距离（米）")]
        public float maxRayDistance = 8f;
        [Tooltip("启动后自动套用 sp01_layout.json 里保存的摆位")]
        public bool applySavedOnStart = true;
        [Tooltip("由 Sp01SpatialChannel 接管后，本组件的鼠标/触摸通道不再自己跑")]
        public bool spatialDriven;

        Sp01Piece m_Dragging;
        Sp01ControlDrag m_Control;
        Vector3 m_GrabOffset;
        Plane m_Plane;
        int m_ActiveFinger = -1;
        // 按下后是否真的移动过。纯点选（按下→抬起不动）只算选中，不写盘、不报「已放置」。
        bool m_HasMoved;

        public Sp01Piece Current => m_Dragging;

        /// <summary>当前指针悬停的热区 id（按钮三态用）。设备端空间指针暂无悬停概念，真机前记 pending-真机。</summary>
        public string HoveredId { get; private set; }
        /// <summary>指针是否按着；只有悬停在热区上时按钮才进按下态。</summary>
        public bool PointerDown { get; private set; }

        void OnEnable()
        {
#if ENABLE_INPUT_SYSTEM
            EnhancedTouchSupport.Enable();
#endif
        }

        void OnDisable()
        {
#if ENABLE_INPUT_SYSTEM
            EnhancedTouchSupport.Disable();
            if (m_Control) m_Control.Cancel();
            m_Control = null;
#endif
            if (m_Dragging != null) { m_Dragging.SetSelected(false); m_Dragging = null; }
        }

        void Start()
        {
            if (!applySavedOnStart) return;
            // 世界由 Sp01World 运行时生成时，由它的 Start 统一套用（物件生成完才套得上），这里不重复。
            // 世界已在场景里静态摆好（buildOnAwake=false）时，就必须由这里套用。
            var world = GetComponent<Sp01World>();
            if (world != null && world.buildOnAwake) return;
            ApplySaved();
        }

        /// <summary>把项目文档里的摆位套回场景（ProjectDoc 优先，旧 sp01_layout 只迁移一次）。</summary>
        public int ApplySaved()
        {
            int n = Sp01ProjectDocument.LoadAndApply();
            if (n > 0) Debug.Log($"[SP01] layout applied pieces={n} file={ProjectDocumentStore.ResolvePath()}");
            return n;
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            // 设备端由 Sp01SpatialChannel 走官方 SpatialInputSupport，本通道让位，避免双触发。
            UpdateHover();
            if (spatialDriven) return;
            if (EnhancedTouchSupport.enabled && Touch.activeTouches.Count > 0) HandleTouch(); else HandleMouse();
#endif
        }

#if ENABLE_INPUT_SYSTEM
        void HandleTouch()
        {
            var touches = Touch.activeTouches;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                if (t.phase == TouchPhase.Began)
                {
                    if (!m_Control && m_Dragging == null && TryBegin(t.screenPosition)) m_ActiveFinger = t.touchId;
                }
                else if ((m_Control || m_Dragging != null) && m_ActiveFinger == t.touchId)
                {
                    if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary) Drag(t.screenPosition);
                    else if (t.phase == TouchPhase.Canceled && m_Control) { m_Control.Cancel(); m_Control = null; m_ActiveFinger = -1; }
                    else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) Drop();
                }
            }
        }

        void HandleMouse()
        {
            var m = Mouse.current;
            if (m == null) return;

            if (m.leftButton.wasPressedThisFrame) TryBegin(m.position.ReadValue());
            else if (m.leftButton.isPressed) Drag(m.position.ReadValue());
            else if (m.leftButton.wasReleasedThisFrame) Drop();
        }
#endif

        void UpdateHover()
        {
#if ENABLE_INPUT_SYSTEM
            if (spatialDriven) { HoveredId = null; PointerDown = false; return; }
            var m = Mouse.current;
            if (m == null || m_Dragging != null) { HoveredId = null; PointerDown = false; return; }
            PointerDown = m.leftButton.isPressed;
            var cam = Cam();
            if (cam == null) { HoveredId = null; return; }
            var ray = cam.ScreenPointToRay(m.position.ReadValue());
            var piece = PickThroughGlass(ray, maxRayDistance);
            HoveredId = piece != null ? piece.pieceId : null;
#endif
        }

        Camera Cam()
        {
            if (rayCamera != null) return rayCamera;
            return Camera.main;
        }

        bool TryBegin(Vector2 screen)
        {
            var cam = Cam();
            if (cam == null) return false;

            var ray = cam.ScreenPointToRay(screen);
            var piece = PickThroughGlass(ray, maxRayDistance, out var tapPoint);
            if (piece == null)
            {
                if (TryWorldTap(ray)) return false;
                NotifyBlankTap();
                return false;
            }

            // ACT_* / TRK_* / WIN_* 控制热区：点是「执行/选中」不是拖动，桌面必须与设备同链。
            if (IsCommandId(piece.pieceId))
            {
                if (piece.TryGetComponent<Sp01ControlDrag>(out m_Control))
                {
                    m_Control.FeedRay(UnityEngine.InputSystem.TouchPhase.Began, ray);
                    return true;
                }
                if (piece.pieceId.StartsWith("ACT_ASSET_")) { BeginLibraryPending(piece, screen); return true; }
                var ch = FindAnyObjectByType<Sp01SpatialChannel>();
                if (ch != null) { ch.LastTapPoint = tapPoint; ch.HandleActionTap(piece.pieceId); }
                return false;
            }

            m_Dragging = piece;
            m_HasMoved = false;
            piece.SetSelected(true);
            piece.GetComponent<Sp01CamBody>()?.NoteDragStart();
            CaptureDragStart(piece);
            // 水平面过物件当前高度：拖动只改水平位置，高度先由生成器/存档决定。
            m_Plane = new Plane(Vector3.up, piece.transform.position);
            m_GrabOffset = piece.transform.position - OnPlane(ray, piece.transform.position);
            NotifyFeedback($"已选中：{piece.pieceId}");
            Debug.Log($"[SP01] select id={piece.pieceId}");
            return true;
        }

        Vector3 OnPlane(Ray ray, Vector3 fallback)
        {
            return m_Plane.Raycast(ray, out float d) ? ray.GetPoint(d) : fallback;
        }

        void Drag(Vector2 screen)
        {
            if (m_Control)
            {
                var view = Cam();
                if (view) m_Control.FeedRay(UnityEngine.InputSystem.TouchPhase.Moved, view.ScreenPointToRay(screen));
                return;
            }
            if (m_PendingLibrary != null && LibraryDrag(screen)) return;
            if (m_Dragging == null) return;
            var cam = Cam();
            if (cam == null) return;

            var ray = cam.ScreenPointToRay(screen);
            if (!m_Plane.Raycast(ray, out float d)) return;

            Vector3 world = ray.GetPoint(d) + m_GrabOffset;
            NoteMove(world);
            // 统一走桌面边界夹持并写本地坐标，与空间通道保持一致，避免双尺度错位或拖出台面。
            ApplyClampedWorld(world);
        }

        void Drop()
        {
            if (m_Control) { m_Control.Finish(); m_Control = null; m_ActiveFinger = -1; return; }
            if (m_PendingLibrary != null) { LibraryDrop(); return; }
            if (m_Dragging == null) return;

            var placed = m_Dragging;
            m_Dragging = null;
            m_ActiveFinger = -1;
            if (!m_HasMoved)
            {
                // 纯点选：保持选中，不落盘、不发「已放置」，也不进撤销流水。
                placed.SetSelected(true);
                V5.V5CoastalIslandCase.OnPieceTapped(placed);
                V5.V5AtollJellyCase.OnPieceTapped(placed);
                Debug.Log($"[SP01] select-only id={placed.pieceId}");
                return;
            }
            m_HasMoved = false;
            placed.SetSelected(false);
            V5.V5CoastalIslandCase.OnPiecePlaced(placed);
            V5.V5AtollJellyCase.OnPiecePlaced(placed);
            V5.V5OutdoorKit.Land(placed);

            // 机位机身拖的是机位、不是道具：拍摄中算手持运镜，非拍摄时把位移写回轨迹（走导演链，可撤销）。
            if (placed.TryGetComponent<Sp01CamBody>(out var body) && body.CommitDrag()) return;

            // 单一契约：写 project_doc.json（read-only 迁移 sp01_layout.json 已停写），并记入统一撤销流水。
            RecordDragUndo(placed);
            string path = Sp01ProjectDocument.SaveFromScene();
            var pieces = Object.FindObjectsByType<Sp01Piece>();
            FindAnyObjectByType<Sp01SpatialChannel>()?.PublishLayout(pieces);
            NotifyFeedback(!string.IsNullOrEmpty(path) ? $"已放置：{placed.pieceId}（已保存）" : $"已放置：{placed.pieceId}");
            Debug.Log($"[SP01] placed id={placed.pieceId} local={placed.transform.localPosition.ToString("F3")} saved={!string.IsNullOrEmpty(path)} -> {path}");
        }
    }
}
