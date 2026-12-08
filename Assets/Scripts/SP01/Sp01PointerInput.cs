// 空间输入：触碰/指向一个物件 → 拖动 → 松手即放置并写盘。
//
// 通道：
//   A 触摸（模拟器与真机的空间触摸屏）：Input System EnhancedTouch。
//   B 鼠标（Editor / Play-to-PICO 预览）：同一套状态机，仅在没有触摸时启用。
//   两条通道走完全相同的 TryBegin / Drag / Drop，证据层级只差输入设备，不差代码路径。
//
// 边界：不生成物件（Sp01World 负责），不建 UI，不做旋转手势；只做「选中—平移—确认」。

using System.Collections.Generic;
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
    public sealed class Sp01PointerInput : MonoBehaviour
    {
        [Tooltip("射线用的相机；留空取 Camera.main")]
        public Camera rayCamera;
        [Tooltip("射线最远距离（米）")]
        public float maxRayDistance = 8f;
        [Tooltip("启动后自动套用 sp01_layout.json 里保存的摆位")]
        public bool applySavedOnStart = true;

        Sp01Piece m_Dragging;
        Vector3 m_GrabOffset;
        Plane m_Plane;
        int m_ActiveFinger = -1;

        public Sp01Piece Current => m_Dragging;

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
#endif
            if (m_Dragging != null) { m_Dragging.SetSelected(false); m_Dragging = null; }
        }

        void Start()
        {
            if (!applySavedOnStart) return;
            // 有 Sp01World 时由它的 Start 统一套用（物件在 Awake 生成完才套得上），这里不重复。
            if (GetComponent<Sp01World>() != null) return;
            ApplySaved();
        }

        /// <summary>把存档里的摆位套回场景（按 pieceId 匹配，缺的不动）。</summary>
        public int ApplySaved()
        {
            if (!Sp01LayoutStore.TryLoad(out var map)) return 0;
            int n = 0;
            var pieces = Object.FindObjectsByType<Sp01Piece>(FindObjectsSortMode.None);
            for (int i = 0; i < pieces.Length; i++)
            {
                if (!map.TryGetValue(pieces[i].pieceId, out var pose)) continue;
                var t = pieces[i].transform;
                t.localPosition = pose.Position;
                t.localRotation = Quaternion.Euler(0f, pose.yaw, 0f);
                n++;
            }
            Debug.Log($"[SP01] layout applied pieces={n} file={Sp01LayoutStore.FilePath}");
            return n;
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (Touch.activeTouches.Count > 0) HandleTouch();
            else HandleMouse();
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
                    if (m_Dragging == null && TryBegin(t.screenPosition)) m_ActiveFinger = t.touchId;
                }
                else if (m_Dragging != null && m_ActiveFinger == t.touchId)
                {
                    if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary) Drag(t.screenPosition);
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
            if (!Physics.Raycast(ray, out var hit, maxRayDistance, ~0, QueryTriggerInteraction.Ignore)) return false;

            var piece = hit.collider.GetComponentInParent<Sp01Piece>();
            if (piece == null) return false;

            m_Dragging = piece;
            piece.SetSelected(true);
            // 水平面过物件当前高度：拖动只改水平位置，高度先由生成器/存档决定。
            m_Plane = new Plane(Vector3.up, piece.transform.position);
            m_GrabOffset = piece.transform.position - OnPlane(ray, piece.transform.position);
            Debug.Log($"[SP01] select id={piece.pieceId}");
            return true;
        }

        Vector3 OnPlane(Ray ray, Vector3 fallback)
        {
            return m_Plane.Raycast(ray, out float d) ? ray.GetPoint(d) : fallback;
        }

        void Drag(Vector2 screen)
        {
            if (m_Dragging == null) return;
            var cam = Cam();
            if (cam == null) return;

            var ray = cam.ScreenPointToRay(screen);
            if (!m_Plane.Raycast(ray, out float d)) return;

            Vector3 world = ray.GetPoint(d) + m_GrabOffset;
            var parent = m_Dragging.transform.parent;
            // 存的是 Stage 本地坐标，所以拖动也要落到本地，否则双尺度（1.25/3.8）一换就错位。
            m_Dragging.transform.localPosition = parent != null ? parent.InverseTransformPoint(world) : world;
        }

        void Drop()
        {
            if (m_Dragging == null) return;

            var placed = m_Dragging;
            placed.SetSelected(false);
            m_Dragging = null;
            m_ActiveFinger = -1;

            var poses = new List<KeyValuePair<string, Sp01LayoutStore.Pose>>();
            var pieces = Object.FindObjectsByType<Sp01Piece>(FindObjectsSortMode.None);
            for (int i = 0; i < pieces.Length; i++)
            {
                var t = pieces[i].transform;
                poses.Add(new KeyValuePair<string, Sp01LayoutStore.Pose>(
                    pieces[i].pieceId,
                    new Sp01LayoutStore.Pose(t.localPosition, t.localEulerAngles.y)));
            }

            bool ok = Sp01LayoutStore.Save(poses, out string path);
            Debug.Log($"[SP01] placed id={placed.pieceId} local={placed.transform.localPosition.ToString("F3")} saved={ok} -> {path}");
        }
    }
}
