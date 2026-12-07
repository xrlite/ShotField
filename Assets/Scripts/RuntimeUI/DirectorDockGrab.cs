using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace ShotField.RuntimeUI
{
    /// <summary>
    /// 导演机面板的空间拖拽（Vision Pro 式窗口）：抓面板任意处即可挪位，松手保持原位，
    /// 距离夹在 0.40–3.00m；抓完自动摆正朝向使用者。另提供 <see cref="SnapInFront"/> 供「居中」入口调用。
    /// 之所以放在面板自己的 Canvas 上而不是另起根节点：本工程 ScaleToggleCapsule 承担显隐与相对定位，
    /// 面板只需能改自己的世界位姿，不改父子关系就不会打乱既有布局。
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public sealed class DirectorDockGrab : MonoBehaviour
    {
        // 实测面板世界宽 0.925m：1.35m 处约占水平 37.8°/垂直 20.1°，
        // 是 Vision Pro 那种「一臂内、不用转头」的舒适窗口尺寸。贴到 0.8m 会糊满视野。
        public float MinDistance = 0.55f;
        public float MaxDistance = 3.00f;
        public float DefaultDistance = 1.35f;

        private XRGrabInteractable _grab;
        private Rigidbody _body;
        private Transform _focus;
        private bool _dragged;

        /// <summary>用户亲手摆过位置。一旦为真，DirectorDockPanel.PlaceForEye 就不再把它拉回去。</summary>
        public bool ManualPlacement { get; private set; }

        public bool HasBeenDragged => _dragged;

        /// <summary>真正代表「窗口中心」的矩形：面板本体在 Canvas 下还带偏移，量距要拿它。</summary>
        private Transform Focus
        {
            get
            {
                if (_focus == null)
                {
                    var panel = transform.Find("DirectorDockPanel");
                    _focus = panel != null ? panel : transform;
                }
                return _focus;
            }
        }

        private void Awake()
        {
            _grab = GetComponent<XRGrabInteractable>();
            _body = GetComponent<Rigidbody>();
            KeepKinematic();
            if (_grab == null) return;
            // 关掉惯性抛掷：面板被甩出去是 VR 里最劝退的体验之一。
            _grab.useDynamicAttach = false;
            _grab.throwOnDetach = false;
            _grab.selectEntered.AddListener(OnGrabbed);
            _grab.selectExited.AddListener(OnReleased);
        }

        private void KeepKinematic()
        {
            if (_body == null) return;
            _body.useGravity = false;
            _body.isKinematic = true;
        }

        /// <summary>
        /// 脱离父级胶囊自成一块。父级 ScaleToggleCapsule 每帧按头部位置 Lerp 自己，
        /// 面板挂在它下面等于被钉死；一旦用户动手就断开，位置完全归用户。
        /// worldPositionStays=true 会把 0.001 的父级缩放折进本地缩放，不会瞬间放大一千倍。
        /// </summary>
        private void DetachFromAnchor()
        {
            if (transform.parent == null) return;
            Vector3 lossy = transform.lossyScale;
            transform.SetParent(null, true);
            transform.localScale = lossy;
        }

        private void OnGrabbed(SelectEnterEventArgs args)
        {
            _dragged = true;
            ManualPlacement = true;
            DetachFromAnchor();
            KeepKinematic();
        }

        /// <summary>给编辑器取证用：只做脱钩，不碰位置；正式交互走 OnGrabbed。</summary>
        public void DetachForTest()
        {
            ManualPlacement = true;
            DetachFromAnchor();
        }

        /// <summary>只脱钩、不把位置判给用户：用于打开面板时按自动规则重新落位。</summary>
        public void DetachKeepingLayout() => DetachFromAnchor();

        private void OnReleased(SelectExitEventArgs args)
        {
            KeepKinematic();
            ClampDistance();
            FaceHead();
        }

        /// <summary>抓完把面板拉回可交互范围，避免被推到 3m 外点不到。</summary>
        public void ClampDistance()
        {
            var head = Head();
            if (head == null) return;
            Vector3 to = Focus.position - head.position;
            float d = to.magnitude;
            if (d < 0.01f) return;
            float clamped = Mathf.Clamp(d, MinDistance, MaxDistance);
            if (Mathf.Abs(clamped - d) > 0.01f)
                transform.position += to / d * (clamped - d);
        }

        /// <summary>松手后让面板大致正对使用者，但不强行贴脸。</summary>
        public void FaceHead()
        {
            var head = Head();
            if (head == null) return;
            Vector3 dir = Focus.position - head.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0004f) return;
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        /// <summary>把面板摆到视线正前方 DefaultDistance 处，供「居中」入口调用。</summary>
        public void SnapInFront() => PlaceInView(true);

        internal void PlaceDefault(Transform observer = null) => PlaceInView(false, observer);

        private void PlaceInView(bool manual, Transform observer = null)
        {
            var head = observer != null ? observer : Head();
            if (head == null) return;
            ManualPlacement = manual;
            DetachFromAnchor();

            float distance = DefaultDistance;
            if (head.TryGetComponent<Camera>(out var camera) && Focus is RectTransform panel)
            {
                float halfFov = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
                float width = Mathf.Abs(panel.rect.width * panel.lossyScale.x);
                float height = Mathf.Abs(panel.rect.height * panel.lossyScale.y);
                float halfWindow = Mathf.Max(height, width / Mathf.Max(.5f, camera.aspect)) * .5f;
                distance = Mathf.Clamp(halfWindow / Mathf.Max(.01f, halfFov * .78f), DefaultDistance, MaxDistance);
            }
            Vector3 target = head.position + head.forward * distance;
            transform.position += target - Focus.position;
            // 朝向沿用画布约定：+Z 朝外时文字才是正的（实测取反向会整块镜像）。
            transform.rotation = Quaternion.LookRotation(Focus.position - head.position, head.up);
        }

        private static Transform Head()
        {
            // 出画面的不一定是 Camera.main：本工程 Camera.main 是 fov 55 的沙盘预览机，
            // Game 视图 / 头显那一台 fov 只有 30，两者位置朝向都不同。按 depth 取真正渲染的那台。
            UnityEngine.Camera best = null;
            foreach (var c in UnityEngine.Camera.allCameras)
            {
                if (!c.enabled || c.targetTexture != null) continue;
                if (best == null || c.depth > best.depth) best = c;
            }
            if (best == null) best = UnityEngine.Camera.main;
            return best != null ? best.transform : null;
        }
    }
}
